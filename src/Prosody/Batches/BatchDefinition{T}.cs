using Prosody.Infrastructure;

namespace Prosody.Batches;

/// <summary>A batch definition whose objects have the type <typeparamref name="T"/>.</summary>
/// <typeparam name="T">The type of the batch objects.</typeparam>
public sealed class BatchDefinition<T> : BatchDefinition
    where T : class, IBatch
{
    private readonly Func<Task<T>> _make;
    private readonly Native.BatchMethod[]? _methods;

    internal BatchDefinition(Func<Task<T>> make, Native.BatchMethod[]? methods, BatchOptions? options)
        : base(typeof(T).Name, options)
    {
        _make = make;
        _methods = methods;
    }

    /// <inheritdoc/>
    internal override Native.NativeBatchDefinition ToNative() =>
        new(
            Name: Name,
            Factory: new BatchFactoryBridge<T>(_make),
            Class: _methods,
            MaxWait: Durations.ToNative(Options.MaxWait),
            MaxSize: Options.MaxSize,
            MaxMessages: Options.MaxMessages
        );
}
