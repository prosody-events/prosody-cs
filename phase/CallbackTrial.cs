using System.Text.Json;
using Prosody.Configuration;
using Prosody.Tests.TestHelpers;

namespace Prosody.Tests.Unit;

public sealed class CallbackTrial
{
    [Fact]
    public async Task ShutdownWithLiveCallback()
    {
        var ct = TestContext.Current.CancellationToken;
        var topic = TopicGenerator.GenerateTopicName();
        var client = await ProsodyClient.CreateAsync(new ClientOptions
        {
            Mock = true,
            BootstrapServers = [TestDefaults.BootstrapServers],
            GroupId = TopicGenerator.GenerateGroupId(),
            SourceSystem = "callback-trial",
            SubscribedTopics = [topic],
        });
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var exited = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int active = 0, overlap = 0, cancelled = 0;
        await client.SubscribeAsync(new LambdaHandler<JsonElement>(async (_, _, token) =>
        {
            if (Interlocked.Increment(ref active) > 1)
                Interlocked.Increment(ref overlap);
            using var registration = token.Register(() =>
            {
                Interlocked.Increment(ref cancelled);
                release.TrySetResult();
            });
            entered.TrySetResult();
            try { await release.Task.WaitAsync(TimeSpan.FromSeconds(20), ct); }
            finally
            {
                Interlocked.Decrement(ref active);
                exited.TrySetResult();
            }
        }));
        await client.SendAsync(topic, "k", "first", ct);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(20), ct);
        var shutdown = client.ShutdownAsync();
        var closing = Task.WhenAll(shutdown, client.ShutdownAsync(), client.DisposeAsync().AsTask(), client.DisposeAsync().AsTask());
        await Task.WhenAny(exited.Task, Task.Delay(500, ct));
        release.TrySetResult();
        await Task.WhenAll(closing, exited.Task).WaitAsync(TimeSpan.FromSeconds(20), ct);
        TestContext.Current.TestOutputHelper?.WriteLine($"cancellation callback count {cancelled}");
        Assert.Equal(0, active);
        Assert.Equal(0, overlap);
        Assert.Same(shutdown, client.ShutdownAsync());
    }
}
