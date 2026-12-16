using System.Text.Json;
using Prosody.Batches;
using Prosody.Configuration;
using Prosody.Messaging;
using Prosody.State;
using Prosody.Tests.TestHelpers;

namespace Prosody.Tests.Unit;

/// <summary>
/// Runs batch leases, held sends, and commits through the in-process mock cluster. No broker is needed.
/// </summary>
public sealed class BatchRoundTripTests
{
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(60);

    [Fact]
    public async Task HandlerLeasesFlushesHoldsAndCommits()
    {
        var input = TopicGenerator.GenerateTopicName();
        var output = TopicGenerator.GenerateTopicName();
        var flushed = new MessageChannel<string[]>();
        var forwarded = new MessageChannel<string>();
        var refusals = new MessageChannel<string>();
        var rows = Batch.Define(() => new Rows(flushed));

        await using var client = await CreateClientAsync(input, output);
        await client.SubscribeAsync(
            new LambdaHandler<JsonElement>(
                async (context, message, _) =>
                {
                    if (message.Topic == output)
                    {
                        forwarded.Send(message.Payload.GetString()!);
                        return;
                    }

                    await using (var lease = await context.BatchAsync(rows))
                    {
                        lease.Value.Items.Add(message.Payload.GetString()!);
                        refusals.Send(await RefusalAsync(() => context.BatchAsync(rows)));
                        refusals.Send(await RefusalAsync(context.CommitAsync));
                    }

                    context.Send(output, message.Key, message.Payload.GetString() + "-held");
                    await context.CommitAsync();
                }
            ),
            rows
        );

        await client.SendAsync(input, "key-1", "first", TestContext.Current.CancellationToken);

        var batch = await flushed.ReceiveAsync(Deadline, TestContext.Current.CancellationToken);
        var held = await forwarded.ReceiveAsync(Deadline, TestContext.Current.CancellationToken);
        var refused = await refusals.ReceiveAsync(2, Deadline, TestContext.Current.CancellationToken);
        await client.UnsubscribeAsync();

        Assert.Multiple(
            () => Assert.Equal(["first"], batch),
            () => Assert.Equal("first-held", held),
            () => Assert.All(refused, refusal => Assert.Equal(nameof(TransientStateException), refusal))
        );
    }

    [Fact]
    public async Task UndisposedLeaseEndsWithTheHandlerCall()
    {
        var input = TopicGenerator.GenerateTopicName();
        var flushed = new MessageChannel<string[]>();
        var rows = Batch.Define(() => new Rows(flushed));
        List<BatchLease<Rows>> undisposed = [];

        await using var client = await CreateClientAsync(input);
        await client.SubscribeAsync(
            new LambdaHandler<JsonElement>(
                async (context, message, _) =>
                {
                    // The list keeps the lease reachable, so no finalizer ends it.
                    var lease = await context.BatchAsync(rows);
                    lease.Value.Items.Add(message.Payload.GetString()!);
                    undisposed.Add(lease);
                }
            ),
            rows
        );

        await client.SendAsync(input, "key-1", "first", TestContext.Current.CancellationToken);

        var batch = await flushed.ReceiveAsync(Deadline, TestContext.Current.CancellationToken);
        var ended = Assert.Single(undisposed);
        var endedValue = Record.Exception(() => ended.Value);
        await client.UnsubscribeAsync();
        await ended.DisposeAsync();

        Assert.Multiple(
            () => Assert.Equal(["first"], batch),
            () => Assert.IsType<ObjectDisposedException>(endedValue),
            () => Assert.Throws<ObjectDisposedException>(() => ended.Value)
        );
    }

    private static Task<ProsodyClient> CreateClientAsync(params string[] topics) =>
        ProsodyClient.CreateAsync(
            new ClientOptions
            {
                Mock = true,
                BootstrapServers = [TestDefaults.BootstrapServers],
                GroupId = TopicGenerator.GenerateGroupId(),
                SourceSystem = "batch-round-trip",
                SubscribedTopics = topics,
            }
        );

    private static async Task<string> RefusalAsync(Func<Task> call)
    {
        try
        {
            await call();
            return "none";
        }
        catch (StateException error)
        {
            return error.GetType().Name;
        }
    }

    private sealed class Rows(MessageChannel<string[]> flushed) : IBatch
    {
        public List<string> Items { get; } = [];

        public Task FlushAsync(CancellationToken cancellationToken)
        {
            flushed.Send([.. Items]);
            return Task.CompletedTask;
        }
    }
}
