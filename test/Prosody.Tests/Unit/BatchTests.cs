using System.Text.Json;
using Prosody.Batches;
using Prosody.Configuration;
using Prosody.Errors;
using Prosody.Messaging;
using Prosody.State;
using Prosody.Tests.TestHelpers;

namespace Prosody.Tests.Unit;

/// <summary>
/// Tests the batch definitions, the bridge of batch methods, and the lease guard. None of them needs a broker.
/// </summary>
public sealed class BatchTests
{
    private static ClientOptions MockOptions =>
        new()
        {
            Mock = true,
            BootstrapServers = [TestDefaults.BootstrapServers],
            GroupId = "batch-tests",
            SubscribedTopics = ["batch-tests"],
        };

    public static TheoryData<bool, bool, bool> OptionSets() =>
        new()
        {
            { false, false, false },
            { true, false, false },
            { false, true, false },
            { false, false, true },
            { true, true, true },
        };

    [Theory]
    [MemberData(nameof(OptionSets))]
    public void ToNativeNamesExactlyTheSetOptions(bool wait, bool size, bool messages)
    {
        var options = new BatchOptions
        {
            MaxWait = wait ? TimeSpan.FromMilliseconds(250) : null,
            MaxSize = size ? 500u : null,
            MaxMessages = messages ? 7u : null,
        };

        var native = Batch.Define(() => new FullBatch(), options).ToNative();

        Assert.Multiple(
            () => Assert.Equal(wait, native.Keys.Contains("max_wait")),
            () => Assert.Equal(size, native.Keys.Contains("max_size")),
            () => Assert.Equal(messages, native.Keys.Contains("max_messages")),
            () => Assert.Equal(new[] { wait, size, messages }.Count(set => set), native.Keys.Length),
            () => Assert.Equal(options.MaxWait, native.MaxWait),
            () => Assert.Equal(options.MaxSize, (uint?)native.MaxSize),
            () => Assert.Equal(options.MaxMessages, (uint?)native.MaxMessages),
            () => Assert.Equal(nameof(FullBatch), native.Name)
        );
    }

    [Fact]
    public void NegativeMaxWaitIsRejected() =>
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            Batch.Define(() => new PlainBatch(), new BatchOptions { MaxWait = TimeSpan.FromTicks(-1) }).ToNative()
        );

    [Fact]
    public void ClassDefinitionReadsTheMethodsFromTheInterfaces()
    {
        var full = Batch.Define(() => new FullBatch()).ToNative().Class;
        var plain = Batch.Define(() => new PlainBatch()).ToNative().Class;
        var made = Batch.Define(_ => Task.FromResult(new FullBatch())).ToNative().Class;

        Assert.Multiple(
            () => Assert.Equal(Enum.GetValues<Native.BatchMethod>(), full),
            () => Assert.Equal([], plain),
            () => Assert.Null(made)
        );
    }

    [Fact]
    public void MergeOfAnotherTypeIsNotAMerge() =>
        Assert.Equal([], Batch.Define(() => new WrongMergeBatch()).ToNative().Class);

    [Fact]
    public async Task FactoryReportsTheMethodsOfTheObjectItMade()
    {
        var factory = new BatchFactoryBridge<PlainBatch>(_ => Task.FromResult<PlainBatch>(new SizedPlainBatch()));

        using var signal = new Native.CancellationSignal();
        var made = await factory.Make(signal);

        Assert.Multiple(
            () => Assert.Equal([Native.BatchMethod.Size], made.Methods),
            () => Assert.IsType<SizedPlainBatch>(((BatchCell<PlainBatch>)made.Object).Value)
        );
    }

    [Fact]
    public async Task MethodsForwardToTheObject()
    {
        var left = new FullBatch();
        var right = new FullBatch();
        right.Items.Add(3);
        var cell = new BatchCell<FullBatch>(left);
        using var signal = new Native.CancellationSignal();

        await cell.Merge(new BatchCell<FullBatch>(right));
        await cell.PreFlush(signal);
        await cell.Flush(signal);
        await cell.PostFlush();
        await cell.Abort();
        var size = await cell.Size();

        Assert.Multiple(
            () => Assert.Equal([3], left.Items),
            () => Assert.Equal(1ul, size),
            () => Assert.Equal(["merge", "pre_flush", "flush", "post_flush", "abort"], left.Calls)
        );
    }

    [Fact]
    public async Task FailuresKeepTheirCategory()
    {
        var permanent = new BatchCell<FailingBatch>(new FailingBatch(new PermanentException("bad row")));
        var transient = new BatchCell<FailingBatch>(new FailingBatch(new TimeoutException("slow")));
        using var signal = new Native.CancellationSignal();

        var permanentError = await Assert.ThrowsAsync<Native.BatchException.Permanent>(() => permanent.Flush(signal));
        await Assert.ThrowsAsync<Native.BatchException.Transient>(() => transient.Flush(signal));
        Assert.Contains("bad row", permanentError.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task NegativeSizeIsTransient() =>
        await Assert.ThrowsAsync<Native.BatchException.Transient>(() =>
            new BatchCell<SizedPlainBatch>(new SizedPlainBatch { Count = -1 }).Size()
        );

    [Fact]
    public async Task FlushTokenFiresWhenTheSignalFires()
    {
        var batch = new WaitingBatch();
        using var signal = new Native.CancellationSignal();
#pragma warning disable CA2025 // The test awaits the flush before the using scope disposes the signal
        var flush = new BatchCell<WaitingBatch>(batch).Flush(signal);
#pragma warning restore CA2025
        await batch.Started.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        signal.Cancel();

        await Assert.ThrowsAsync<Native.BatchException.Transient>(() =>
            flush.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken)
        );
    }

    [Fact]
    public async Task LeaseMarkRefusesReentryAndCommitUntilReleased()
    {
        var rows = Batch.Define(() => new PlainBatch());
        var other = Batch.Define(() => new FullBatch());

        var outer = LeaseMark.Enter(rows);
        var inner = LeaseMark.Enter(other);
        await Task.Yield();
        var reentry = Assert.Throws<TransientStateException>(() => LeaseMark.Enter(rows));
        Assert.Throws<TransientStateException>(LeaseMark.CheckCommit);
        inner.Release();
        Assert.Throws<TransientStateException>(LeaseMark.CheckCommit);
        outer.Release();
        LeaseMark.CheckCommit();
        LeaseMark.Enter(rows).Release();

        Assert.Contains(nameof(PlainBatch), reentry.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReleasedMarkInAnotherFlowDoesNotBlock()
    {
        var rows = Batch.Define(() => new PlainBatch());
        var mark = LeaseMark.Enter(rows);

        // The released mark stays current in this flow. Every check skips it.
        await Task.Run(mark.Release, TestContext.Current.CancellationToken);

        LeaseMark.CheckCommit();
        LeaseMark.Enter(rows).Release();
    }

    [Fact]
    public async Task UnregisteredDefinitionIsTransient()
    {
        var error = await Assert.ThrowsAsync<TransientStateException>(() =>
            new ProsodyContext().BatchAsync(Batch.Define(() => new PlainBatch()))
        );

        Assert.Contains(nameof(PlainBatch), error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SubscribeAcceptsValidDefinitions()
    {
        await using var client = await ProsodyClient.CreateAsync(MockOptions);

        await client.SubscribeAsync(
            new LambdaHandler<JsonElement>(),
            Batch.Define(() => new PlainBatch(), new BatchOptions { MaxMessages = 4 }),
            Batch.Define(() => new FullBatch(), new BatchOptions { MaxSize = 100 })
        );
        await client.UnsubscribeAsync();
    }

    public static TheoryData<string> InvalidSubscriptions() => ["missing method", "zero limit", "registered twice"];

    [Theory]
    [MemberData(nameof(InvalidSubscriptions))]
    public async Task SubscribeRejectsInvalidDefinitions(string mistake)
    {
        var rows = Batch.Define(() => new PlainBatch());
        BatchDefinition[] batches = mistake switch
        {
            "missing method" => [Batch.Define(() => new PlainBatch(), new BatchOptions { MaxSize = 10 })],
            "zero limit" => [Batch.Define(() => new PlainBatch(), new BatchOptions { MaxMessages = 0 })],
            _ => [rows, rows],
        };
        await using var client = await ProsodyClient.CreateAsync(MockOptions);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            client.SubscribeAsync(new LambdaHandler<JsonElement>(), batches)
        );
    }

    private class PlainBatch : IBatch
    {
        public Task FlushAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class SizedPlainBatch : PlainBatch, ISized
    {
        public int Count { get; init; }
    }

    private sealed class FullBatch : IBatch, IPreFlush, IPostFlush, IAbort, ISized, IMerge<FullBatch>
    {
        public List<int> Items { get; } = [];

        public List<string> Calls { get; } = [];

        public int Count => Items.Count;

        public Task FlushAsync(CancellationToken cancellationToken) => Record("flush");

        public Task PreFlushAsync(CancellationToken cancellationToken) => Record("pre_flush");

        public Task PostFlushAsync() => Record("post_flush");

        public Task AbortAsync() => Record("abort");

        public void Merge(FullBatch other)
        {
            Items.AddRange(other.Items);
            Calls.Add("merge");
        }

        private Task Record(string call)
        {
            Calls.Add(call);
            return Task.CompletedTask;
        }
    }

    private sealed class WrongMergeBatch : IBatch, IMerge<PlainBatch>
    {
        public Task FlushAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public void Merge(PlainBatch other) { }
    }

    private sealed class FailingBatch(Exception error) : IBatch
    {
        public Task FlushAsync(CancellationToken cancellationToken) => Task.FromException(error);
    }

    private sealed class WaitingBatch : IBatch
    {
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task FlushAsync(CancellationToken cancellationToken)
        {
            Started.SetResult();
            await Task.Delay(Timeout.Infinite, cancellationToken);
        }
    }
}
