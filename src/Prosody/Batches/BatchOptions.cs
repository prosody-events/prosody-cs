namespace Prosody.Batches;

/// <summary>The limits of a <see cref="BatchDefinition{T}"/>. Prosody checks each value.</summary>
public sealed record BatchOptions
{
    /// <summary>
    /// Gets the longest time that an object waits to flush together with the objects of other keys.
    /// The objects need <see cref="IMerge{TSelf}"/>. <see langword="null"/> flushes each object alone.
    /// With <c>Batch.Define&lt;T&gt;(Func&lt;T&gt;)</c>, a <c>T</c> without <see cref="IMerge{TSelf}"/> makes
    /// <c>SubscribeAsync</c> fail. With <c>Batch.Define&lt;T&gt;(Func&lt;Task&lt;T&gt;&gt;)</c>, an object without
    /// it fails its event as transient, and Prosody retries the event until you fix the factory.
    /// </summary>
    public TimeSpan? MaxWait { get; init; }

    /// <summary>
    /// Gets the largest size of one object, as <see cref="ISized.Count"/> reports it. A run ends after the call
    /// that brings the object to this size or above, and the object flushes alone at the end of the attempt.
    /// The objects need <see cref="ISized"/>. <see langword="null"/> sets no limit.
    /// </summary>
    public uint? MaxSize { get; init; }

    /// <summary>
    /// Gets the most messages in one object. A run ends after the call that brings the object to this count.
    /// <see langword="null"/> sets no limit.
    /// </summary>
    public uint? MaxMessages { get; init; }
}
