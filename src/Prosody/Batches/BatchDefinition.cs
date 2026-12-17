namespace Prosody.Batches;

/// <summary>
/// A batch definition: the factory of one batch type and its limits. Make one with
/// <see cref="Batch"/>, and register it with <c>ProsodyClient.SubscribeAsync</c>.
/// </summary>
/// <remarks>
/// A handler uses the definition as the key of its objects. The definition must be the same instance
/// that the subscription registered.
/// </remarks>
public abstract class BatchDefinition
{
    private protected BatchDefinition(string name, BatchOptions? options)
    {
        Name = name;
        Options = options ?? new BatchOptions();
    }

    /// <summary>Gets the name of the batch in errors, logs, and spans: the name of its type.</summary>
    public string Name { get; }

    /// <summary>Gets the limits of the batch.</summary>
    public BatchOptions Options { get; }

    /// <summary>Converts the definition to its native form.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="BatchOptions.MaxWait"/> is negative.</exception>
    internal abstract Native.NativeBatchDefinition ToNative();
}
