using System.Text.Json;
using Prosody.Batches;
using Prosody.Errors;
using Prosody.Infrastructure;
using Prosody.State;

namespace Prosody.Messaging;

/// <summary>
/// Event context for scheduling timers, checking cancellation, binding keyed-state collections, holding
/// sends, and leasing batch objects. All times are in UTC.
/// </summary>
public sealed partial class ProsodyContext
{
    private readonly Native.Context _native;
    private readonly JsonSerializerOptions? _jsonOptions;
    private readonly IReadOnlySet<StateDefinition>? _stateDefinitions;
    private readonly Dictionary<StateDefinition, object>? _stateHandles;
    private readonly BatchDefinition[] _batches = [];

    internal ProsodyContext(
        Native.Context native,
        JsonSerializerOptions jsonOptions,
        IReadOnlySet<StateDefinition> stateDefinitions,
        BatchDefinition[] batches
    )
    {
        ArgumentNullException.ThrowIfNull(native);
        ArgumentNullException.ThrowIfNull(jsonOptions);
        ArgumentNullException.ThrowIfNull(stateDefinitions);
        ArgumentNullException.ThrowIfNull(batches);
        _native = native;
        _jsonOptions = jsonOptions;
        _stateDefinitions = stateDefinitions;
        _stateHandles = [];
        _batches = batches;
    }

    /// <summary>Creates a stub context for unit tests that do not invoke any context methods.</summary>
    internal ProsodyContext() => _native = null!;

    /// <summary>
    /// Gets a value indicating whether cancellation has been requested.
    /// </summary>
    public bool ShouldCancel => _native.ShouldCancel();

    /// <summary>
    /// Gets the demand that this handler call serves: a first attempt, or a retry after a failure
    /// with its retry count.
    /// </summary>
    public Demand Demand => Demand.FromNative(_native.Demand());

    /// <summary>
    /// Returns a task that completes when cancellation is requested.
    /// </summary>
    public Task OnCancelAsync() => _native.OnCancel();

    /// <summary>
    /// Schedule a new timer at the given time for the current message key.
    /// </summary>
    /// <param name="time">The time to schedule the timer (UTC).</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="time"/> is outside the range that timers support.</exception>
    /// <exception cref="ProsodyException">The timer store failed.</exception>
    public Task ScheduleAsync(DateTimeOffset time)
    {
        Dictionary<string, string> carrier = StateInterop.CreateCarrier();
        return NativeErrors.RunAsync(() => _native.Schedule(time.UtcDateTime, carrier), nameof(time));
    }

    /// <summary>
    /// Unschedule all existing timers, then schedule exactly one new timer.
    /// </summary>
    /// <param name="time">The time to schedule the timer (UTC).</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="time"/> is outside the range that timers support.</exception>
    /// <exception cref="ProsodyException">The timer store failed.</exception>
    public Task ClearAndScheduleAsync(DateTimeOffset time)
    {
        Dictionary<string, string> carrier = StateInterop.CreateCarrier();
        return NativeErrors.RunAsync(() => _native.ClearAndSchedule(time.UtcDateTime, carrier), nameof(time));
    }

    /// <summary>
    /// Unschedule a specific timer at the given time.
    /// </summary>
    /// <param name="time">The time of the timer to unschedule (UTC).</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="time"/> is outside the range that timers support.</exception>
    /// <exception cref="ProsodyException">The timer store failed.</exception>
    public Task UnscheduleAsync(DateTimeOffset time)
    {
        Dictionary<string, string> carrier = StateInterop.CreateCarrier();
        return NativeErrors.RunAsync(() => _native.Unschedule(time.UtcDateTime, carrier), nameof(time));
    }

    /// <summary>
    /// Unschedule all timers for the current key.
    /// </summary>
    /// <exception cref="ProsodyException">The timer store failed.</exception>
    public Task ClearScheduledAsync()
    {
        Dictionary<string, string> carrier = StateInterop.CreateCarrier();
        return NativeErrors.RunAsync(() => _native.ClearScheduled(carrier));
    }

    /// <summary>
    /// List all scheduled timer times for the current key.
    /// </summary>
    /// <returns>An array of scheduled times (UTC).</returns>
    /// <exception cref="ProsodyException">The timer store failed.</exception>
    public async Task<DateTimeOffset[]> ScheduledAsync()
    {
        Dictionary<string, string> carrier = StateInterop.CreateCarrier();
        DateTime[] times = await NativeErrors.RunAsync(() => _native.Scheduled(carrier)).ConfigureAwait(false);
        return Array.ConvertAll(times, t => new DateTimeOffset(t, TimeSpan.Zero));
    }

    /// <summary>
    /// Binds a single-value JSON collection for the current handler invocation.
    /// </summary>
    /// <typeparam name="T">The stored value type.</typeparam>
    /// <param name="definition">The collection definition. Must be registered on the client.</param>
    /// <returns>A typed handle. Repeated calls within one invocation return the same handle.</returns>
    public IValueState<T> State<T>(ValueStateDefinition<T> definition)
        where T : notnull
    {
        ArgumentNullException.ThrowIfNull(definition);
        return GetOrAddHandle(
            definition,
            options => new ValueState<T>(
                NativeErrors.Run(() => _native.ValueState(definition.Name)),
                StateInterop.ResolveTypeInfo<T>(options)
            )
        );
    }

    /// <summary>
    /// Binds a string-keyed ordered-map JSON collection for the current handler invocation.
    /// </summary>
    /// <typeparam name="TValue">The stored value type.</typeparam>
    /// <param name="definition">The collection definition. Must be registered on the client.</param>
    /// <returns>A typed handle. Repeated calls within one invocation return the same handle.</returns>
    public IMapState<TValue> State<TValue>(MapStateDefinition<TValue> definition)
        where TValue : notnull
    {
        ArgumentNullException.ThrowIfNull(definition);
        return GetOrAddHandle(
            definition,
            options => new MapState<TValue>(
                NativeErrors.Run(() => _native.MapState(definition.Name)),
                StateInterop.ResolveTypeInfo<TValue>(options)
            )
        );
    }

    /// <summary>
    /// Binds a deque JSON collection for the current handler invocation.
    /// </summary>
    /// <typeparam name="T">The stored element type.</typeparam>
    /// <param name="definition">The collection definition. Must be registered on the client.</param>
    /// <returns>A typed handle. Repeated calls within one invocation return the same handle.</returns>
    public IDequeState<T> State<T>(DequeStateDefinition<T> definition)
        where T : notnull
    {
        ArgumentNullException.ThrowIfNull(definition);
        return GetOrAddHandle(
            definition,
            options => new DequeState<T>(
                NativeErrors.Run(() => _native.DequeState(definition.Name)),
                StateInterop.ResolveTypeInfo<T>(options)
            )
        );
    }

    /// <summary>
    /// Binds a set collection for the current handler invocation.
    /// </summary>
    /// <param name="definition">The collection definition. Must be registered on the client.</param>
    /// <returns>A handle. Repeated calls within one invocation return the same handle.</returns>
    public ISetState State(SetStateDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        return GetOrAddHandle(definition, _ => new SetState(NativeErrors.Run(() => _native.SetState(definition.Name))));
    }

    /// <summary>
    /// Binds a single-value message collection for the current handler invocation.
    /// </summary>
    /// <typeparam name="TPayload">The message payload type.</typeparam>
    /// <param name="definition">The collection definition. Must be registered on the client.</param>
    /// <returns>A typed handle. Repeated calls within one invocation return the same handle.</returns>
    public IValueState<Message<TPayload>> State<TPayload>(MessageValueDefinition<TPayload> definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        return GetOrAddHandle(
            definition,
            options => new MessageValueState<TPayload>(
                NativeErrors.Run(() => _native.MessageValueState(definition.Name)),
                StateInterop.ResolveTypeInfo<TPayload>(options)
            )
        );
    }

    /// <summary>
    /// Binds a string-keyed ordered-map message collection for the current handler invocation.
    /// </summary>
    /// <typeparam name="TPayload">The message payload type.</typeparam>
    /// <param name="definition">The collection definition. Must be registered on the client.</param>
    /// <returns>A typed handle. Repeated calls within one invocation return the same handle.</returns>
    public IMapState<Message<TPayload>> State<TPayload>(MessageMapDefinition<TPayload> definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        return GetOrAddHandle(
            definition,
            options => new MessageMapState<TPayload>(
                NativeErrors.Run(() => _native.MessageMapState(definition.Name)),
                StateInterop.ResolveTypeInfo<TPayload>(options)
            )
        );
    }

    /// <summary>
    /// Binds a deque message collection for the current handler invocation.
    /// </summary>
    /// <typeparam name="TPayload">The message payload type.</typeparam>
    /// <param name="definition">The collection definition. Must be registered on the client.</param>
    /// <returns>A typed handle. Repeated calls within one invocation return the same handle.</returns>
    public IDequeState<Message<TPayload>> State<TPayload>(MessageDequeDefinition<TPayload> definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        return GetOrAddHandle(
            definition,
            options => new MessageDequeState<TPayload>(
                NativeErrors.Run(() => _native.MessageDequeState(definition.Name)),
                StateInterop.ResolveTypeInfo<TPayload>(options)
            )
        );
    }

    private THandle GetOrAddHandle<THandle>(StateDefinition definition, Func<JsonSerializerOptions, THandle> factory)
        where THandle : class
    {
        if (_native is null || _stateHandles is null || _jsonOptions is null)
        {
            throw new InvalidOperationException("Keyed-state collections are not available on this context.");
        }

        if (_stateDefinitions?.Contains(definition) != true)
        {
            throw new PermanentStateException(
                $"State collection '{definition.Name}' must be bound with a definition equal to one registered on the client."
            );
        }

        if (_stateHandles.TryGetValue(definition, out var cached))
        {
            return (THandle)cached;
        }

        var handle = factory(_jsonOptions);
        _stateHandles[definition] = handle;
        return handle;
    }
}
