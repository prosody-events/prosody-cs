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
}
