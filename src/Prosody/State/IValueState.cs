namespace Prosody.State;

/// <summary>
/// A typed handle over a single-value keyed-state collection, bound for the current handler
/// invocation. Operations are buffered against the current attempt and become durable at
/// <see cref="CommitAsync"/> or at the end of a successful handler.
/// </summary>
/// <typeparam name="T">
/// The stored value type. Constrained to <c>notnull</c>: JSON <see langword="null"/> is not a
/// storable value, so the item type must be non-nullable (a nullable value type such as
/// <c>int?</c> is rejected at compile time).
/// </typeparam>
public interface IValueState<T>
    where T : notnull
{
    /// <summary>Reads the current value.</summary>
    /// <param name="cancellationToken">A token to observe before dispatching the operation.</param>
    /// <returns>The stored value, or an absent <see cref="StateValue{T}"/> when none is present.</returns>
    Task<StateValue<T>> GetAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Determines whether a value is present, without decoding it. A message value does not fetch its
    /// Kafka message.
    /// </summary>
    /// <param name="cancellationToken">A token to observe before dispatching the operation.</param>
    /// <returns><see langword="true"/> when <see cref="GetAsync"/> would return a value.</returns>
    Task<bool> HasValueAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Buffers a write of the value. A value that serializes to JSON <see langword="null"/> fails with
    /// a <see cref="PermanentStateException"/>. Use <see cref="ClearAsync"/> to delete.
    /// </summary>
    /// <param name="value">The value to store.</param>
    /// <param name="cancellationToken">A token to observe before dispatching the operation.</param>
    /// <returns>A task that completes when the write is buffered.</returns>
    Task SetAsync(T value, CancellationToken cancellationToken = default);

    /// <summary>Deletes the stored value.</summary>
    /// <param name="cancellationToken">A token to observe before dispatching the operation.</param>
    /// <returns>A task that completes when the clear is buffered.</returns>
    Task ClearAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Durably commits the buffered operations mid-handler (at-least-once; the committed floor
    /// survives a later rollback or a failed event).
    /// </summary>
    /// <param name="cancellationToken">A token to observe before dispatching the operation.</param>
    /// <returns>
    /// <see cref="StoreOutcome.Applied"/> when buffered operations were written, or
    /// <see cref="StoreOutcome.NoOp"/> when nothing was buffered.
    /// </returns>
    /// <exception cref="TransientStateException">
    /// The call runs inside the scope of a <see cref="Batches.BatchLease{T}"/>. Dispose the lease first.
    /// </exception>
    Task<StoreOutcome> CommitAsync(CancellationToken cancellationToken = default);

    /// <summary>Discards buffered uncommitted operations back to the last committed floor.</summary>
    /// <param name="cancellationToken">A token to observe before dispatching the operation.</param>
    /// <returns>
    /// <see cref="StoreOutcome.Applied"/> when buffered operations were discarded, or
    /// <see cref="StoreOutcome.NoOp"/> when nothing was buffered.
    /// </returns>
    Task<StoreOutcome> RollbackAsync(CancellationToken cancellationToken = default);
}
