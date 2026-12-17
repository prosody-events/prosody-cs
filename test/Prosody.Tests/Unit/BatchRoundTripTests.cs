using System.Text.Json;
using Prosody.Batches;
using Prosody.Configuration;
using Prosody.Messaging;
using Prosody.State;
using Prosody.Tests.TestHelpers;

namespace Prosody.Tests.Unit;

/// <summary>
/// Runs batch bodies, held sends, and commits through the in-process mock cluster. No broker is needed.
/// </summary>
public sealed class BatchRoundTripTests
{
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(60);

    private static readonly ValueStateDefinition<int> Count = StateDefinition.Value<int>("batch-round-trip-count");

    [Fact]
    public async Task HandlerBatchesFlushesHoldsAndCommits()
    {
        var input = TopicGenerator.GenerateTopicName();
        var output = TopicGenerator.GenerateTopicName();
        var flushed = new MessageChannel<string[]>();
        var forwarded = new MessageChannel<string>();
        var refusals = new MessageChannel<string>();
        var outcomes = new MessageChannel<StoreOutcome>();
        var rows = Batch.Define(() => new Rows(flushed));

        await using var client = await CreateClientAsync(input, output);
        await client.SubscribeAsync(
            new LambdaHandler<JsonElement>(
                async (context, message, cancellationToken) =>
                {
                    if (message.Topic == output)
                    {
                        forwarded.Send(message.Payload.GetString()!);
                        return;
                    }

                    await context.BatchAsync(
                        rows,
                        async batch =>
                        {
                            batch.Items.Add(message.Payload.GetString()!);
                            refusals.Send(await RefusalAsync(() => context.BatchAsync(rows, _ => Task.CompletedTask)));
                            refusals.Send(await RefusalAsync(context.CommitAsync));
                            refusals.Send(
                                await RefusalAsync(() => context.State(Count).CommitAsync(cancellationToken))
                            );
                        }
                    );

                    context.Send(output, message.Key, message.Payload.GetString() + "-held");
                    await context.CommitAsync();
                    await context.State(Count).SetAsync(1, cancellationToken);
                    outcomes.Send(await context.State(Count).CommitAsync(cancellationToken));
                }
            ),
            rows
        );

        await client.SendAsync(input, "key-1", "first", TestContext.Current.CancellationToken);

        var batch = await flushed.ReceiveAsync(Deadline, TestContext.Current.CancellationToken);
        var held = await forwarded.ReceiveAsync(Deadline, TestContext.Current.CancellationToken);
        var refused = await refusals.ReceiveAsync(3, Deadline, TestContext.Current.CancellationToken);
        var outcome = await outcomes.ReceiveAsync(Deadline, TestContext.Current.CancellationToken);
        await client.UnsubscribeAsync();

        Assert.Multiple(
            () => Assert.Equal(["first"], batch),
            () => Assert.Equal("first-held", held),
            () => Assert.All(refused, refusal => Assert.Equal(nameof(TransientStateException), refusal)),
            () => Assert.Equal(StoreOutcome.Applied, outcome)
        );
    }

    [Fact]
    public async Task UnfinishedBodyEndsWithTheHandlerCall()
    {
        var input = TopicGenerator.GenerateTopicName();
        var flushed = new MessageChannel<string[]>();
        var rows = Batch.Define(() => new Rows(flushed));
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var finish = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task? body = null;

        await using var client = await CreateClientAsync(input);
        await client.SubscribeAsync(
            new LambdaHandler<JsonElement>(
                async (context, message, _) =>
                {
                    // The handler returns while the body still runs.
                    body = context.BatchAsync(
                        rows,
                        async batch =>
                        {
                            batch.Items.Add(message.Payload.GetString()!);
                            started.SetResult();
                            await finish.Task;
                        }
                    );
                    await started.Task;
                }
            ),
            rows
        );

        await client.SendAsync(input, "key-1", "first", TestContext.Current.CancellationToken);

        var batch = await flushed.ReceiveAsync(Deadline, TestContext.Current.CancellationToken);
        finish.SetResult();
        await body!.WaitAsync(Deadline, TestContext.Current.CancellationToken);
        await client.UnsubscribeAsync();

        Assert.Equal(["first"], batch);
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
                StateCollections = [Count],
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
