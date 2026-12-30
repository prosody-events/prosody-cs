using System.Diagnostics;
using System.Net;
using System.Runtime.CompilerServices;
using System.Text;
using Prosody.Configuration;
using Prosody.Tests.TestHelpers;

namespace Prosody.Tests.Unit;

/// <summary>
/// Invariants of the generated bindings: transfer of payload bytes, native handle ownership, and cancellation.
/// The clients use in-memory Kafka, so each test runs the real native library and no broker.
/// </summary>
public sealed class NativeBoundaryTests
{
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(30);

    /// <summary>In-memory Kafka creates a topic on the first send, so send before the subscription starts.</summary>
    private static ClientOptions MockOptions(string topic) =>
        new()
        {
            Mock = true,
            BootstrapServers = [TestDefaults.BootstrapServers],
            GroupId = topic,
            SourceSystem = "test-source",
            SubscribedTopics = [topic],
            ProbePort = 0,
            PeerBindAddress = new IPEndPoint(IPAddress.Loopback, 0),
            ShutdownTimeout = TimeSpan.FromSeconds(2),
        };

    [Fact(Timeout = 60_000)]
    public async Task PayloadsOfEachSizeArriveUnchanged()
    {
        const string text = "aé漢🎉";
        var cancellationToken = TestContext.Current.CancellationToken;
        var topic = TopicGenerator.GenerateTopicName();
        // JSON escapes the text, so the largest payload has about 250 KB. The key crosses as raw UTF-8.
        int[] counts = [0, 1, 32, 1_024, 10_000];
        var sent = counts.ToDictionary(
            static count => $"key-{text}-{count}",
            static count => string.Concat(Enumerable.Repeat(text, count)),
            StringComparer.Ordinal
        );
        await using var client = await ProsodyClient.CreateAsync(MockOptions(topic));
        foreach (var (key, payload) in sent)
        {
            await client.SendAsync(topic, key, payload, cancellationToken);
        }

        var messages = new MessageChannel<KeyValuePair<string, string>>();
        await client.SubscribeAsync(
            new LambdaHandler<string>(
                (_, message, _) =>
                {
                    messages.Send(new(message.Key, message.Payload!));
                    return Task.CompletedTask;
                }
            )
        );
        var received = await messages.ReceiveAsync(sent.Count, Deadline, cancellationToken);

        Assert.Equal(sent, received.ToDictionary(StringComparer.Ordinal));
    }

    /// <summary>Native code discards a payload that is not JSON. The bridge rejects a payload of another shape.</summary>
    [Theory(Timeout = 60_000)]
    [InlineData("")]
    [InlineData("{\"a\":")]
    [InlineData("{\"a\":1}")]
    public async Task UnreadablePayloadDoesNotStopTheKey(string unreadable)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var topic = TopicGenerator.GenerateTopicName();
        var options = MockOptions(topic);
        using var producer = await Native.ProsodyClient.ProsodyClientAsync(options.ToNative());
        foreach (var payload in new[] { unreadable, "\"valid\"" })
        {
            await producer.Send(
                topic,
                "key",
                new Native.EventMetadata(),
                Encoding.UTF8.GetBytes(payload),
                TestDefaults.EmptyCarrier,
                cancel: null
            );
        }

        var messages = new MessageChannel<string?>();
        await using var client = await ProsodyClient.CreateAsync(options);
        await client.SubscribeAsync(
            new LambdaHandler<string>(
                (_, message, _) =>
                {
                    messages.Send(message.Payload);
                    return Task.CompletedTask;
                }
            )
        );

        Assert.Equal("valid", await messages.ReceiveAsync(Deadline, cancellationToken));
        await producer.Shutdown();
    }

    /// <summary>A call that races with <c>Dispose</c> succeeds or throws. It never uses the freed object.</summary>
    [Fact]
    public async Task DisposeDuringCallsEndsInSuccessOrObjectDisposedException()
    {
        const int callers = 3;
        var signals = Enumerable.Range(0, 200).Select(static _ => new Native.CancellationSignal()).ToArray();
        using var round = new Barrier(callers + 1);

        // Each round needs all its threads at the same time, so the threads do not come from the pool.
        var disposer = StartThread(() => ForEachSignal(static signal => signal.Dispose()));
        await Task.WhenAll([disposer, .. Enumerable.Range(0, callers).Select(_ => StartThread(CallUntilDisposed))]);

        void CallUntilDisposed() =>
            ForEachSignal(static signal => Assert.Throws<ObjectDisposedException>(() => CallUntilDeadline(signal)));

        static void CallUntilDeadline(Native.CancellationSignal signal)
        {
            var start = Stopwatch.GetTimestamp();
            while (Stopwatch.GetElapsedTime(start) < Deadline)
            {
                signal.Cancel();
            }
        }

        void ForEachSignal(Action<Native.CancellationSignal> action)
        {
            foreach (var signal in signals)
            {
                Assert.True(round.SignalAndWait(Deadline), "A thread left the round.");
                action(signal);
            }
        }

        static Task StartThread(Action body) =>
            Task.Factory.StartNew(
                body,
                TestContext.Current.CancellationToken,
                TaskCreationOptions.LongRunning,
                TaskScheduler.Default
            );
    }

    /// <summary>
    /// A signal that fires before a send cancels it. A signal that fires later cannot leave the send pending.
    /// </summary>
    [Fact(Timeout = 60_000)]
    public async Task SendObeysASignalThatFiresBeforeDuringOrAfterTheCall()
    {
        const int sends = 500;
        var topic = TopicGenerator.GenerateTopicName();
        using var client = await Native.ProsodyClient.ProsodyClientAsync(MockOptions(topic).ToNative());
        var payload = "null"u8.ToArray();

        var before = await CountCancelledAsync(async signal =>
        {
            signal.Cancel();
            await SendAsync(signal);
        });
        var during = await CountCancelledAsync(async signal =>
        {
            var send = SendAsync(signal);
            signal.Cancel();
            await send;
        });
        var after = await CountCancelledAsync(async signal =>
        {
            await SendAsync(signal);
            signal.Cancel();
        });
        await client.Shutdown();

        Assert.Multiple(
            () => Assert.Equal(sends, before),
            () => Assert.InRange(during, 1, sends),
            () => Assert.Equal(0, after)
        );

        Task SendAsync(Native.CancellationSignal signal) =>
            client.Send(topic, "key", new Native.EventMetadata(), payload, TestDefaults.EmptyCarrier, signal);

        static async Task<int> CountCancelledAsync(Func<Native.CancellationSignal, Task> run)
        {
            var results = await Task.WhenAll(Enumerable.Range(0, sends).Select(_ => IsCancelledAsync(run)))
                .WaitAsync(TestContext.Current.CancellationToken);
            return results.Count(static cancelled => cancelled);
        }

        static async Task<bool> IsCancelledAsync(Func<Native.CancellationSignal, Task> run)
        {
            using var signal = new Native.CancellationSignal();
            try
            {
                await run(signal);
                return false;
            }
            catch (Native.FfiException.Cancelled)
            {
                return true;
            }
        }
    }

    /// <summary>
    /// The native client owns the handler from the subscription until its shutdown. A handler that stays
    /// alive after disposal means that native code lost a reference to it.
    /// </summary>
    [Fact(Timeout = 120_000)]
    public async Task DisposalUnderLoadEndsEachHandlerCallAndReleasesTheHandler()
    {
        for (var round = 0; round < 3; round++)
        {
            TestContext.Current.CancellationToken.ThrowIfCancellationRequested();
            var handler = await DisposeUnderLoadAsync();
            // The call above can still be on this stack and hold the handler, so leave the stack first.
            await Task.Yield();

            // The garbage collector has no event to wait on, so poll until the deadline.
            Assert.True(
                SpinWait.SpinUntil(() => IsCollected(handler), Deadline),
                "Native code still owns the handler."
            );
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task<WeakReference> DisposeUnderLoadAsync()
    {
        const int messages = 200;
        const uint concurrency = 16;
        var topic = TopicGenerator.GenerateTopicName();
        var options = MockOptions(topic);
        options.MaxConcurrency = concurrency;
        var (started, ended) = (0, 0);
        var busy = new EventNotifier();
        var handler = new LambdaHandler<int>(
            async (_, _, cancellationToken) =>
            {
                if (Interlocked.Increment(ref started) == concurrency)
                {
                    busy.Signal();
                }

                try
                {
                    await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
                }
                finally
                {
                    Interlocked.Increment(ref ended);
                }
            }
        );

        await using var client = await ProsodyClient.CreateAsync(options);
        await Task.WhenAll(Enumerable.Range(0, messages).Select(i => client.SendAsync(topic, $"key-{i}", i)));
        await client.SubscribeAsync(handler);
        await busy.WaitAsync(TestContext.Current.CancellationToken);
        await client.DisposeAsync();

        Assert.True(
            SpinWait.SpinUntil(() => Volatile.Read(ref ended) == Volatile.Read(ref started), Deadline),
            "A handler call did not end."
        );
        return new WeakReference(handler);
    }

    private static bool IsCollected(WeakReference reference)
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        return !reference.IsAlive;
    }
}
