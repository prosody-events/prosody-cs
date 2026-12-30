using Prosody.Errors;
using Prosody.Messaging;
using Prosody.Tests.TestHelpers;

namespace Prosody.Tests.Integration;

/// <summary>
/// Tests for message sending and receiving.
/// </summary>
public sealed class MessageTests(IntegrationTestFixture fixture) : IntegrationTestBase(fixture)
{
    private sealed record RequestResponse(string Key, bool IsResponseRequested, string? SourceSystem);

    private sealed class RequestHandler : IProsodyRequestHandler<TestPayload, RequestResponse>
    {
        public Task<RequestResponse> OnMessageAsync(
            ProsodyContext prosodyContext,
            Message<TestPayload> message,
            CancellationToken cancellationToken
        ) => Task.FromResult(new RequestResponse(message.Key, message.IsResponseRequested, message.SourceSystem));

        public Task<RequestResponse> OnExciseAsync(
            ProsodyContext prosodyContext,
            ExciseMessage message,
            CancellationToken cancellationToken
        ) => Task.FromResult(new RequestResponse(message.Key, message.IsResponseRequested, message.SourceSystem));

        public Task OnTimerAsync(
            ProsodyContext prosodyContext,
            ProsodyTimer timer,
            CancellationToken cancellationToken
        ) => Task.CompletedTask;
    }

    private sealed class RejectingRequestHandler : IProsodyRequestHandler<TestPayload, RequestResponse>
    {
        public Task<RequestResponse> OnMessageAsync(
            ProsodyContext prosodyContext,
            Message<TestPayload> message,
            CancellationToken cancellationToken
        ) => Task.FromException<RequestResponse>(new PermanentException("request rejected"));

        public Task<RequestResponse> OnExciseAsync(
            ProsodyContext prosodyContext,
            ExciseMessage message,
            CancellationToken cancellationToken
        ) => Task.FromException<RequestResponse>(new PermanentException("request rejected"));

        public Task OnTimerAsync(
            ProsodyContext prosodyContext,
            ProsodyTimer timer,
            CancellationToken cancellationToken
        ) => Task.FromException(new PermanentException("request rejected"));
    }

    [Fact(Timeout = 60_000)]
    public async Task RequestReturnsLocalHandlerResponse()
    {
        await using var ctx = await CreateTestContextAsync(options => options.Subsystem = "inventory");
        await ctx.Client.SubscribeAsync(new RequestHandler());

        var results = await ctx.Client.RequestAsync<TestPayload, RequestResponse>(
            ctx.Topic,
            "order-1",
            new TestPayload { Content = "order.created" },
            ["inventory"],
            IntegrationTestFixture.DefaultTimeout,
            cancellationToken: TestContext.Current.CancellationToken
        );

        var result = Assert.IsType<Success<RequestResponse>>(results["inventory"]);
        Assert.Equal(new RequestResponse("order-1", true, ctx.Client.SourceSystem), result.Value);
    }

    [Fact(Timeout = 60_000)]
    public async Task ExciseRequestReturnsLocalHandlerResponse()
    {
        await using var ctx = await CreateTestContextAsync(options => options.Subsystem = "inventory");
        await ctx.Client.SubscribeAsync(new RequestHandler());

        var results = await ctx.Client.RequestExciseAsync<RequestResponse>(
            ctx.Topic,
            "order-1",
            ["inventory"],
            IntegrationTestFixture.DefaultTimeout,
            cancellationToken: TestContext.Current.CancellationToken
        );

        var result = Assert.IsType<Success<RequestResponse>>(results["inventory"]);
        Assert.Equal(new RequestResponse("order-1", true, ctx.Client.SourceSystem), result.Value);
    }

    [Fact(Timeout = 60_000)]
    public async Task RequestReturnsHandlerFailure()
    {
        await using var ctx = await CreateTestContextAsync(options => options.Subsystem = "inventory");
        await ctx.Client.SubscribeAsync(new RejectingRequestHandler());

        var results = await ctx.Client.RequestAsync<TestPayload, RequestResponse>(
            ctx.Topic,
            "order-1",
            new TestPayload { Content = "order.created" },
            ["inventory"],
            IntegrationTestFixture.DefaultTimeout,
            cancellationToken: TestContext.Current.CancellationToken
        );

        var error = Assert.IsType<HandlerError>(Assert.IsType<Failure<RequestResponse>>(results["inventory"]).Error);
        Assert.Contains("request rejected", error.Message, StringComparison.Ordinal);
    }

    [Fact(Timeout = 60_000)]
    public async Task SendsAndReceivesMessage()
    {
        await using var ctx = await CreateTestContextAsync();

        var messages = new MessageChannel<Message<TestPayload>>();
        var handler = new TestProsodyHandler<TestPayload>(
            onMessage: (_, msg, _) =>
            {
                messages.Send(msg);
                return Task.CompletedTask;
            }
        );

        await ctx.Client.SubscribeAsync(handler);

        var testPayload = new TestPayload { Content = "Hello, Kafka!" };
        await ctx.Client.SendAsync(ctx.Topic, "test-key", testPayload, TestContext.Current.CancellationToken);

        var received = await messages.ReceiveAsync(
            IntegrationTestFixture.DefaultTimeout,
            TestContext.Current.CancellationToken
        );

        Assert.Multiple(
            () => Assert.Equal(ctx.Topic, received.Topic),
            () => Assert.Equal("test-key", received.Key),
            () => Assert.Equal("Hello, Kafka!", received.Payload?.Content),
            () => Assert.Equal(ctx.Client.SourceSystem, received.SourceSystem),
            () => Assert.False(received.IsResponseRequested)
        );
    }

    [Fact(Timeout = 60_000)]
    public async Task SendsAndReceivesExciseRecord()
    {
        await using var ctx = await CreateTestContextAsync();
        var messages = new MessageChannel<ExciseMessage>();
        var handler = new TestProsodyHandler<TestPayload>(
            onExcise: (_, message, _) =>
            {
                messages.Send(message);
                return Task.CompletedTask;
            }
        );

        await ctx.Client.SubscribeAsync(handler);
        await ctx.Client.ExciseAsync(ctx.Topic, "obsolete-key", TestContext.Current.CancellationToken);
        var message = await messages.ReceiveAsync(
            IntegrationTestFixture.DefaultTimeout,
            TestContext.Current.CancellationToken
        );

        Assert.Multiple(
            () => Assert.Equal("obsolete-key", message.Key),
            () => Assert.Equal(ctx.Client.SourceSystem, message.SourceSystem),
            () => Assert.False(message.IsResponseRequested)
        );
    }

    [Fact(Timeout = 60_000)]
    public async Task HandlesMultipleMessagesWithCorrectOrdering()
    {
        await using var ctx = await CreateTestContextAsync();

        var messages = new MessageChannel<Message<TestPayload>>();
        var handler = new TestProsodyHandler<TestPayload>(
            onMessage: (_, msg, _) =>
            {
                messages.Send(msg);
                return Task.CompletedTask;
            }
        );

        await ctx.Client.SubscribeAsync(handler);

        var messagesToSend = new[]
        {
            ("key1", new TestPayload { Content = "Message 1", Sequence = 1 }),
            ("key2", new TestPayload { Content = "Message 2", Sequence = 1 }),
            ("key1", new TestPayload { Content = "Message 3", Sequence = 2 }),
            ("key3", new TestPayload { Content = "Message 4", Sequence = 1 }),
            ("key2", new TestPayload { Content = "Message 5", Sequence = 2 }),
        };

        foreach (var (key, payload) in messagesToSend)
        {
            await ctx.Client.SendAsync(ctx.Topic, key, payload, TestContext.Current.CancellationToken);
        }

        var received = await messages.ReceiveAsync(
            messagesToSend.Length,
            IntegrationTestFixture.DefaultTimeout,
            TestContext.Current.CancellationToken
        );

        Assert.Equal(messagesToSend.Length, received.Count);

        var byKey = received.GroupBy(m => m.Key).ToDictionary(g => g.Key, g => g.ToList());

        foreach (var (_, msgs) in byKey)
        {
            var sequences = msgs.Select(m => m.Payload?.Sequence).ToList();
            var sorted = sequences.OrderBy(s => s).ToList();
            Assert.Equal(sorted, sequences);
        }

        Assert.All(received, m => Assert.Equal(ctx.Topic, m.Topic));
    }

    /// <summary>A shutdown does not commit an unfinished message, so the next client of the group handles it.</summary>
    [Fact(Timeout = 60_000)]
    public async Task RedeliversTheUnfinishedMessageToTheNextClient()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var ctx = await CreateTestContextAsync(options =>
            options.ShutdownTimeout = TimeSpan.FromSeconds(2)
        );
        var started = new MessageChannel<int>();
        await ctx.Client.SubscribeAsync(
            new TestProsodyHandler<TestPayload>(
                onMessage: async (_, message, ct) =>
                {
                    started.Send(message.Payload!.Sequence);
                    if (message.Payload.Sequence == 2)
                    {
                        await Task.Delay(Timeout.InfiniteTimeSpan, ct);
                    }
                }
            )
        );
        for (var sequence = 1; sequence <= 3; sequence++)
        {
            await ctx.Client.SendAsync(ctx.Topic, "key", new TestPayload { Sequence = sequence }, cancellationToken);
        }
        Assert.Equal([1, 2], await started.ReceiveAsync(2, IntegrationTestFixture.DefaultTimeout, cancellationToken));
        await ctx.Client.UnsubscribeAsync();

        var redelivered = new MessageChannel<int>();
        await using var next = await ctx.CreateSiblingClientAsync();
        await next.SubscribeAsync(
            new TestProsodyHandler<TestPayload>(
                onMessage: (_, message, _) =>
                {
                    redelivered.Send(message.Payload!.Sequence);
                    return Task.CompletedTask;
                }
            )
        );

        Assert.Equal(
            [2, 3],
            await redelivered.ReceiveAsync(2, IntegrationTestFixture.DefaultTimeout, cancellationToken)
        );
    }

    [Fact(Timeout = 60_000)]
    public async Task SupportsCancellationTokenInHandler()
    {
        await using var ctx = await CreateTestContextAsync();

        var processingStarted = new EventNotifier();
        var processingAborted = new EventNotifier();
        var wasAborted = false;

        var handler = new TestProsodyHandler<TestPayload>(
            onMessage: async (_, _, ct) =>
            {
                processingStarted.Signal();

                try
                {
                    await Task.Delay(Timeout.Infinite, ct);
                }
                catch (OperationCanceledException)
                {
                    wasAborted = true;
                    processingAborted.Signal();
                    throw;
                }
            }
        );

        await ctx.Client.SubscribeAsync(handler);
        await ctx.Client.SendAsync(
            ctx.Topic,
            "hanging-key",
            new TestPayload { Content = "I will hang until aborted" },
            TestContext.Current.CancellationToken
        );

        await processingStarted.WaitAsync(TestContext.Current.CancellationToken);

        var unsubscribeTask = ctx.Client.UnsubscribeAsync();
        await processingAborted.WaitAsync(TestContext.Current.CancellationToken);
        await unsubscribeTask;

        var state = await ctx.Client.GetConsumerStateAsync();
        Assert.Multiple(() => Assert.True(wasAborted), () => Assert.Equal(ConsumerState.Configured, state));
    }

    // The bridge abandons one native OnCancel() future per handler call, and this test calls the same method.
    // Its task completes only after the native future and its async handle-map entry are freed.
    [Fact(Timeout = 60_000)]
    public async Task CompletesOnCancelWhenHandlerCallEnds()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var ctx = await CreateTestContextAsync();

        var onCancelTasks = new MessageChannel<Task>();
        var attempts = 0;
        var handler = new TestProsodyHandler<TestPayload>(
            onMessage: async (context, _, _) =>
            {
                onCancelTasks.Send(context.OnCancelAsync());
                if (Interlocked.Increment(ref attempts) == 1)
                {
                    throw new InvalidOperationException("Fail the first attempt so that the event retries.");
                }
                await context.ScheduleAsync(DateTimeOffset.UtcNow.AddSeconds(1));
            },
            onTimer: (context, _, _) =>
            {
                onCancelTasks.Send(context.OnCancelAsync());
                return Task.CompletedTask;
            }
        );

        await ctx.Client.SubscribeAsync(handler);
        await ctx.Client.SendAsync(ctx.Topic, "key", new TestPayload(), cancellationToken);

        // One task each from the failed attempt, the retry, and the timer.
        await Task.WhenAll(
            await onCancelTasks.ReceiveAsync(3, IntegrationTestFixture.DefaultTimeout, cancellationToken)
        );
    }

    [Fact(Timeout = 60_000)]
    public async Task PayloadRoundTrip_HonorsSnakeCaseOverride()
    {
        await using var ctx = await CreateTestContextAsync(o =>
            o.ConfigureJsonOptions = opts =>
                opts.PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.SnakeCaseLower
        );

        var messages = new MessageChannel<Message<TestPayload>>();
        var handler = new TestProsodyHandler<TestPayload>(
            onMessage: (_, msg, _) =>
            {
                messages.Send(msg);
                return Task.CompletedTask;
            }
        );

        await ctx.Client.SubscribeAsync(handler);

        // MessageContent is a multi-word property: snake_case → "message_content"; camelCase → "messageContent".
        // This asserts that the snake_case override is actually applied end-to-end and not silently ignored.
        var testPayload = new TestPayload
        {
            Content = "snake-case-test",
            Sequence = 7,
            MessageContent = "multi-word-value",
        };
        await ctx.Client.SendAsync(ctx.Topic, "sc-key", testPayload, TestContext.Current.CancellationToken);

        var received = await messages.ReceiveAsync(
            IntegrationTestFixture.DefaultTimeout,
            TestContext.Current.CancellationToken
        );

        Assert.Multiple(
            () => Assert.Equal("snake-case-test", received.Payload?.Content),
            () => Assert.Equal(7, received.Payload?.Sequence),
            () => Assert.Equal("multi-word-value", received.Payload?.MessageContent)
        );
    }
}
