namespace Prosody.Batches;

/// <summary>
/// A batch object: the writes of one key to another system, such as bulk index lines, rows, or an
/// open database transaction.
/// </summary>
/// <remarks>
/// <para>
/// Prosody makes one object for each key and attempt with the factory of its
/// <see cref="BatchDefinition{T}"/>. The handler calls of a run share the object, and Prosody flushes it
/// once at the end of the attempt. Use the object only inside the body of <c>ProsodyContext.BatchAsync</c>.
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
    /// Makes the work of the object durable. A retry or a redelivery can flush the same work again, so a
    /// repeat must change nothing and succeed.
    /// </summary>
    /// <param name="cancellationToken">
    /// Fires when Prosody stops the flush, such as at shutdown. A failure after it fires is transient.
    /// </param>
    Task FlushAsync(CancellationToken cancellationToken);
}
