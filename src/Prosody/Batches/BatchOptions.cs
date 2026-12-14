using Prosody.Infrastructure;

namespace Prosody.Batches;

/// <summary>The limits of a <see cref="BatchDefinition{T}"/>. Prosody checks each value.</summary>
public sealed record BatchOptions
{
    /// <summary>
    /// Gets the longest time that an object waits to flush together with the objects of other keys.
    /// The objects need <see cref="IMerge{TSelf}"/>. <see langword="null"/> flushes each object alone.
    /// </summary>
    public TimeSpan? MaxWait { get; init; }

    /// <summary>
    /// Gets the size, as <see cref="ISized.Count"/> reports it, at which an object flushes and its run ends.
    /// The objects need <see cref="ISized"/>. <see langword="null"/> sets no limit.
    /// </summary>
    public uint? MaxSize { get; init; }

    /// <summary>
    /// Gets the number of messages at which a run ends. <see langword="null"/> sets no limit.
    /// </summary>
    public uint? MaxMessages { get; init; }

    /// <summary>Converts the options for the definition named <paramref name="name"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="MaxWait"/> is negative.</exception>
    internal Native.NativeBatchDefinition ToNative(
        string name,
        Native.BatchFactory factory,
        Native.BatchMethod[]? methods
    ) =>
        new(
            Name: name,
            Factory: factory,
            Class: methods,
            Keys: Keys(),
            MaxWait: Durations.ToNative(MaxWait),
            MaxSize: MaxSize,
            MaxMessages: MaxMessages
        );

    /// <summary>Returns the names of the options that are set, as Prosody spells them.</summary>
    internal string[] Keys()
    {
        List<string> keys = new(3);
        if (MaxWait is not null)
        {
            keys.Add("max_wait");
        }

        if (MaxSize is not null)
        {
            keys.Add("max_size");
        }

        if (MaxMessages is not null)
        {
            keys.Add("max_messages");
        }

        return [.. keys];
    }
}
