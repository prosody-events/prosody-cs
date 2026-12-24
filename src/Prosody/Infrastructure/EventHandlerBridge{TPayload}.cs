using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Prosody.Batches;
using Prosody.Errors;
using Prosody.Messaging;
using Prosody.State;
using NativeHandler = Prosody.Native.EventHandler;
using NativeResult = Prosody.Native.HandlerResult;

namespace Prosody.Infrastructure;

/// <summary>
/// Bridges a typed user-facing <see cref="IProsodyHandler{TPayload}"/> interface
/// to the UniFFI-generated <see cref="NativeHandler"/> interface.
/// </summary>
/// <remarks>
/// <para>
/// Deserializes the payload once per message, inside the protected handler scope so that
/// <see cref="JsonException"/> is classified by the error classification logic on
/// <see cref="IProsodyHandler{TPayload}.OnMessageAsync"/> exactly like any other exception.
/// </para>
/// <para>
/// An exception is permanent when it implements <see cref="IPermanentError"/> or when the
/// bridge's <see cref="IPermanentErrorClassifier"/> classifies it as permanent. Every other
/// exception is transient.
/// </para>
/// </remarks>
internal sealed class EventHandlerBridge<TPayload> : NativeHandler
{
    private readonly Func<ProsodyContext, Message<TPayload>, CancellationToken, Task<byte[]>> _onMessage;
    private readonly Func<ProsodyContext, ExciseMessage, CancellationToken, Task<byte[]>> _onExcise;
    private readonly Func<ProsodyContext, ProsodyTimer, CancellationToken, Task<byte[]>> _onTimer;
    private readonly Func<Exception, bool> _isMessagePermanent;
    private readonly Func<Exception, bool> _isExcisePermanent;
    private readonly Func<Exception, bool> _isTimerPermanent;
    private readonly JsonTypeInfo<TPayload> _payloadTypeInfo;
    private readonly JsonSerializerOptions _jsonOptions;
    private readonly IReadOnlySet<StateDefinition> _stateDefinitions;

    [RequiresUnreferencedCode(
        "Reads PermanentErrorAttribute from handler methods via reflection. Use the constructor that accepts IPermanentErrorClassifier to avoid the reflection path."
    )]
    [RequiresDynamicCode(
        "GetInterfaceMap requires the handler type's methods to be preserved. Use the constructor that accepts IPermanentErrorClassifier to avoid this requirement."
    )]
    public EventHandlerBridge(
        IProsodyHandler<TPayload> userHandler,
        JsonSerializerOptions jsonOptions,
        IReadOnlySet<StateDefinition>? stateDefinitions = null,
        BatchDefinition[]? batches = null
    )
        : this(
            userHandler,
            jsonOptions,
            PermanentErrorResolver.Classifier(userHandler, typeof(IProsodyHandler<TPayload>)),
            stateDefinitions,
            batches
        ) { }

    public EventHandlerBridge(
        IProsodyHandler<TPayload> userHandler,
        JsonSerializerOptions jsonOptions,
        IPermanentErrorClassifier classifier,
        IReadOnlySet<StateDefinition>? stateDefinitions = null,
        BatchDefinition[]? batches = null
    )
        : this(
            jsonOptions,
            stateDefinitions,
            batches,
            BindMessageHandler(userHandler),
            BindExciseHandler(userHandler),
            BindTimerHandler(userHandler),
            classifier
        ) => ArgumentNullException.ThrowIfNull(userHandler);

    private EventHandlerBridge(
        JsonSerializerOptions jsonOptions,
        IReadOnlySet<StateDefinition>? stateDefinitions,
        BatchDefinition[]? batches,
        Func<ProsodyContext, Message<TPayload>, CancellationToken, Task<byte[]>> onMessage,
        Func<ProsodyContext, ExciseMessage, CancellationToken, Task<byte[]>> onExcise,
        Func<ProsodyContext, ProsodyTimer, CancellationToken, Task<byte[]>> onTimer,
        IPermanentErrorClassifier classifier
    )
    {
        ArgumentNullException.ThrowIfNull(jsonOptions);
        ArgumentNullException.ThrowIfNull(classifier);

        _jsonOptions = jsonOptions;
        _stateDefinitions = stateDefinitions ?? new HashSet<StateDefinition>();
        Batches = batches is null ? [] : [.. batches];
        if (Array.Exists(Batches, batch => batch is null))
        {
            throw new ArgumentNullException(nameof(batches));
        }

        if (Batches.Distinct().Count() != Batches.Length)
        {
            throw new ArgumentException("A subscription cannot register one batch definition twice.", nameof(batches));
        }

        _payloadTypeInfo = StateInterop.ResolveTypeInfo<TPayload>(jsonOptions);
        _onMessage = onMessage;
        _onExcise = onExcise;
        _onTimer = onTimer;
        _isMessagePermanent = error => error is IPermanentError || classifier.IsMessageErrorPermanent(error);
        _isExcisePermanent = error => error is IPermanentError || classifier.IsExciseErrorPermanent(error);
        _isTimerPermanent = error => error is IPermanentError || classifier.IsTimerErrorPermanent(error);
    }

    /// <summary>
    /// Gets the batch definitions of the subscription, in the order of their native handles. The bridge
    /// owns this copy, so a later change to the caller's array cannot move an index.
    /// </summary>
    internal BatchDefinition[] Batches { get; }

    private static Func<ProsodyContext, Message<TPayload>, CancellationToken, Task<byte[]>> BindMessageHandler(
        IProsodyHandler<TPayload> handler
    ) =>
        async (context, message, cancellationToken) =>
        {
            await handler.OnMessageAsync(context, message, cancellationToken).ConfigureAwait(false);
            return EventHandlerBridge.JsonNull;
        };

    private static Func<ProsodyContext, ExciseMessage, CancellationToken, Task<byte[]>> BindExciseHandler(
        IProsodyHandler<TPayload> handler
    ) =>
        async (context, message, cancellationToken) =>
        {
            await handler.OnExciseAsync(context, message, cancellationToken).ConfigureAwait(false);
            return EventHandlerBridge.JsonNull;
        };

    private static Func<ProsodyContext, ProsodyTimer, CancellationToken, Task<byte[]>> BindTimerHandler(
        IProsodyHandler<TPayload> handler
    ) =>
        async (context, timer, cancellationToken) =>
        {
            await handler.OnTimerAsync(context, timer, cancellationToken).ConfigureAwait(false);
            return EventHandlerBridge.JsonNull;
        };

    [RequiresUnreferencedCode("Reads PermanentErrorAttribute from handler methods via reflection.")]
    [RequiresDynamicCode("GetInterfaceMap requires handler methods at run time.")]
    internal static EventHandlerBridge<TPayload> Responding<TResponse>(
        IProsodyRequestHandler<TPayload, TResponse> handler,
        JsonSerializerOptions jsonOptions,
        IReadOnlySet<StateDefinition> stateDefinitions,
        BatchDefinition[]? batches = null
    ) =>
        Responding(
            handler,
            jsonOptions,
            stateDefinitions,
            PermanentErrorResolver.Classifier(handler, typeof(IProsodyRequestHandler<TPayload, TResponse>)),
            batches
        );

    internal static EventHandlerBridge<TPayload> Responding<TResponse>(
        IProsodyRequestHandler<TPayload, TResponse> handler,
        JsonSerializerOptions jsonOptions,
        IReadOnlySet<StateDefinition> stateDefinitions,
        IPermanentErrorClassifier classifier,
        BatchDefinition[]? batches = null
    )
    {
        ArgumentNullException.ThrowIfNull(handler);
        ArgumentNullException.ThrowIfNull(jsonOptions);

        var responseTypeInfo = StateInterop.ResolveTypeInfo<TResponse>(jsonOptions);
        return new EventHandlerBridge<TPayload>(
            jsonOptions,
            stateDefinitions,
            batches,
            async (context, message, cancellationToken) =>
                EventHandlerBridge.SerializeResponse(
                    await handler.OnMessageAsync(context, message, cancellationToken).ConfigureAwait(false),
                    responseTypeInfo
                ),
            async (context, message, cancellationToken) =>
                EventHandlerBridge.SerializeResponse(
                    await handler.OnExciseAsync(context, message, cancellationToken).ConfigureAwait(false),
                    responseTypeInfo
                ),
            async (context, timer, cancellationToken) =>
            {
                await handler.OnTimerAsync(context, timer, cancellationToken).ConfigureAwait(false);
                return EventHandlerBridge.JsonNull;
            },
            classifier
        );
    }

    /// <inheritdoc/>
    public Task<NativeResult> OnMessage(
        Native.Context context,
        Native.Message message,
        Dictionary<string, string> carrier
    )
    {
        // Read every native field before the first await. Each accessor crosses the FFI boundary,
        // and the native message is not valid after the handler scope returns to Rust.
        var topic = message.Topic();
        var key = message.Key();
        var partition = message.Partition();
        var offset = message.Offset();
        var timestamp = new DateTimeOffset(message.Timestamp(), TimeSpan.Zero);
        var bytes = message.Payload();
        var sourceSystem = message.SourceSystem();
        var isResponseRequested = message.IsResponseRequested();

        return HandleMessageAsync(
            new ProsodyContext(context, _jsonOptions, _stateDefinitions, Batches),
            topic,
            key,
            partition,
            offset,
            timestamp,
            bytes,
            context.OnCancel,
            carrier,
            message,
            sourceSystem,
            isResponseRequested,
            context.ShouldCancel
        );
    }

    /// <inheritdoc/>
    public Task<NativeResult> OnExcise(
        Native.Context context,
        Native.ExciseMessage message,
        Dictionary<string, string> carrier
    )
    {
        var record = new ExciseMessage(
            message.Topic(),
            message.Key(),
            message.Partition(),
            message.Offset(),
            new DateTimeOffset(message.Timestamp(), TimeSpan.Zero),
            message.SourceSystem(),
            message.IsResponseRequested()
        );
        return HandleExciseAsync(
            new ProsodyContext(context, _jsonOptions, _stateDefinitions, Batches),
            record,
            context.OnCancel,
            carrier,
            context.ShouldCancel
        );
    }

    /// <inheritdoc/>
    public Task<NativeResult> OnTimer(Native.Context context, Native.Timer timer, Dictionary<string, string> carrier) =>
        HandleTimerAsync(
            new ProsodyContext(context, _jsonOptions, _stateDefinitions, Batches),
            new ProsodyTimer(timer),
            context.OnCancel,
            carrier,
            context.ShouldCancel
        );

    /// <summary>
    /// Core message handling logic, decoupled from native types for testability.
    /// Deserialization runs inside the handler closure so <see cref="JsonException"/> is
    /// classified by the bridge's error classification logic exactly like any other exception.
    /// </summary>
    internal Task<NativeResult> HandleMessageAsync(
        ProsodyContext prosodyContext,
        string topic,
        string key,
        int partition,
        long offset,
        DateTimeOffset timestamp,
        byte[] payload,
        Func<Task> onCancel,
        Dictionary<string, string> carrier,
        Native.Message? nativeMessage = null,
        string? sourceSystem = null,
        bool isResponseRequested = false,
        Func<bool>? shouldCancel = null
    ) =>
        EventHandlerBridge.InvokeHandlerAsync(
            async ct =>
            {
                var deserialized = EventHandlerBridge.DeserializePayload(payload, _payloadTypeInfo);
                var msg = new Message<TPayload>(
                    topic,
                    key,
                    partition,
                    offset,
                    timestamp,
                    deserialized,
                    nativeMessage,
                    sourceSystem,
                    isResponseRequested
                );
                return await _onMessage(prosodyContext, msg, ct).ConfigureAwait(false);
            },
            _isMessagePermanent,
            onCancel,
            carrier,
            activityName: EventHandlerBridge.OnMessageActivityName,
            eventType: SentryConstants.TagValues.EventTypeMessage,
            buildSentryContext: SentryIntegration.IsEnabled
                ? () => EventHandlerBridge.BuildMessageSentryContext(topic, key, partition, offset)
                : null,
            shouldCancel: shouldCancel
        );

    /// <summary>
    /// Handles an excise record without access to native objects.
    /// </summary>
    internal Task<NativeResult> HandleExciseAsync(
        ProsodyContext prosodyContext,
        ExciseMessage record,
        Func<Task> onCancel,
        Dictionary<string, string> carrier,
        Func<bool>? shouldCancel = null
    ) =>
        EventHandlerBridge.InvokeHandlerAsync(
            ct => _onExcise(prosodyContext, record, ct),
            _isExcisePermanent,
            onCancel,
            carrier,
            activityName: EventHandlerBridge.OnExciseActivityName,
            eventType: SentryConstants.TagValues.EventTypeExcise,
            buildSentryContext: SentryIntegration.IsEnabled
                ? () =>
                    EventHandlerBridge.BuildMessageSentryContext(
                        record.Topic,
                        record.Key,
                        record.Partition,
                        record.Offset
                    )
                : null,
            shouldCancel: shouldCancel
        );

    /// <summary>
    /// Core timer handling logic, decoupled from native types for testability.
    /// </summary>
    internal Task<NativeResult> HandleTimerAsync(
        ProsodyContext prosodyContext,
        ProsodyTimer wrappedTimer,
        Func<Task> onCancel,
        Dictionary<string, string> carrier,
        Func<bool>? shouldCancel = null
    ) =>
        EventHandlerBridge.InvokeHandlerAsync(
            ct => _onTimer(prosodyContext, wrappedTimer, ct),
            _isTimerPermanent,
            onCancel,
            carrier,
            activityName: EventHandlerBridge.OnTimerActivityName,
            eventType: SentryConstants.TagValues.EventTypeTimer,
            buildSentryContext: SentryIntegration.IsEnabled
                ? () => EventHandlerBridge.BuildTimerSentryContext(wrappedTimer)
                : null,
            shouldCancel: shouldCancel
        );
}
