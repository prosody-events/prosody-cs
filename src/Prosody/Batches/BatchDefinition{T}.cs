namespace Prosody.Batches;

/// <summary>A batch definition whose objects have the type <typeparamref name="T"/>.</summary>
/// <typeparam name="T">The type of the batch objects.</typeparam>
public sealed class BatchDefinition<T> : BatchDefinition
    where T : class, IBatch
{
    private readonly Func<CancellationToken, Task<T>> _make;
    private readonly Native.BatchMethod[]? _methods;

    internal BatchDefinition(
        Func<CancellationToken, Task<T>> make,
        Native.BatchMethod[]? methods,
        BatchOptions? options
    )
        : base(typeof(T).Name, options)
    {
        _make = make;
        _methods = methods;
    }

    /// <inheritdoc/>
    internal override Native.NativeBatchDefinition ToNative() =>
        Options.ToNative(Name, new BatchFactoryBridge<T>(_make), _methods);
}
