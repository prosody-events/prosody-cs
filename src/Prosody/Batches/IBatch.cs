namespace Prosody.Batches;

/// <summary>
/// A batch object: the writes of one key to another system, such as bulk index lines, rows, or an
/// open database transaction.
/// </summary>
/// <remarks>
/// <para>
/// The factory of the <see cref="BatchDefinition{T}"/> makes an object at the first access in an attempt,
/// and later accesses in that attempt get the same object. The handler calls of a run share the object.
/// Prosody flushes each object once in an attempt that succeeds: after the handler calls, or earlier at a
/// <c>CommitAsync</c>. The next access after a commit gets a new object. A group flush with
/// <see cref="BatchOptions.MaxWait"/> also makes a group object with the factory. Use the object only inside
/// the body of <c>ProsodyContext.BatchAsync</c>.
/// Do not use the handler context inside a batch method.
/// </para>
/// <para>
/// Implement <see cref="IPreFlush"/>, <see cref="IPostFlush"/>, <see cref="IAbort"/>, <see cref="ISized"/>,
/// and <see cref="IMerge{TSelf}"/> to add their steps. A method that throws an exception that implements
/// <see cref="Errors.IPermanentError"/> fails permanently. Every other exception is transient.
/// </para>
/// </remarks>
public interface IBatch
{
    /// <summary>
    /// Makes the work of the object durable. A retry, a redelivery, or a failed group can flush the same work
    /// again, so a repeat must change nothing and succeed.
    /// </summary>
    /// <param name="cancellationToken">
    /// Fires when Prosody stops the flush, such as at shutdown. A failure after it fires is transient.
    /// </param>
    Task FlushAsync(CancellationToken cancellationToken);
}
