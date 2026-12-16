namespace Prosody.State;

/// <summary>
/// A typed handle over a deque keyed-state collection, bound for the current handler invocation.
/// </summary>
/// <remarks>
/// The handle is directly enumerable: <c>await foreach (var element in deque)</c> iterates the live
/// elements front-to-back — equivalent to <see cref="EnumerateAsync(ScanDirection, CancellationToken)"/> with
/// <see cref="ScanDirection.Forward"/>. Each enumeration opens a fresh cursor.
/// </remarks>
/// <typeparam name="T">
/// The stored element type. Constrained to <c>notnull</c>: JSON <see langword="null"/> is not a
/// storable value.
/// </typeparam>
public interface IDequeState<T> : IAsyncEnumerable<T>
    where T : notnull
{
    /// <summary>
    /// Appends an element at the back. A value that serializes to JSON <see langword="null"/> fails
    /// with a <see cref="PermanentStateException"/>; a deque stores only concrete values.
    /// </summary>
    /// <param name="value">The element to append.</param>
    /// <param name="cancellationToken">A token to observe before dispatching the operation.</param>
    /// <returns>A task that completes when the write is buffered.</returns>
    Task PushBackAsync(T value, CancellationToken cancellationToken = default);

    /// <summary>
    /// Prepends an element at the front. A value that serializes to JSON <see langword="null"/> fails
    /// with a <see cref="PermanentStateException"/>; a deque stores only concrete values.
    /// </summary>
    /// <param name="value">The element to prepend.</param>
    /// <param name="cancellationToken">A token to observe before dispatching the operation.</param>
    /// <returns>A task that completes when the write is buffered.</returns>
    Task PushFrontAsync(T value, CancellationToken cancellationToken = default);

    /// <summary>Removes and returns the front element.</summary>
    /// <param name="cancellationToken">A token to observe before dispatching the operation.</param>
    /// <returns>The removed element, or an absent <see cref="StateValue{T}"/> when the deque is empty.</returns>
    Task<StateValue<T>> PopFrontAsync(CancellationToken cancellationToken = default);

    /// <summary>Removes and returns the back element.</summary>
    /// <param name="cancellationToken">A token to observe before dispatching the operation.</param>
    /// <returns>The removed element, or an absent <see cref="StateValue{T}"/> when the deque is empty.</returns>
    Task<StateValue<T>> PopBackAsync(CancellationToken cancellationToken = default);

    /// <summary>Removes every element.</summary>
    /// <param name="cancellationToken">A token to observe before dispatching the operation.</param>
    /// <returns>A task that completes when the clear is buffered.</returns>
    Task ClearAsync(CancellationToken cancellationToken = default);

    /// <summary>Reads the element at <paramref name="index"/> (front-relative, zero-based).</summary>
    /// <param name="index">The zero-based index from the front.</param>
    /// <param name="cancellationToken">A token to observe before dispatching the operation.</param>
    /// <returns>The element, or an absent <see cref="StateValue{T}"/> when the index is out of range.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative.</exception>
    Task<StateValue<T>> GetAsync(int index, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads the element at <paramref name="index"/>, which can count from the back:
    /// <c>GetAsync(^1)</c> reads the back element.
    /// </summary>
    /// <remarks>A from-end index reads the count, then the element.</remarks>
    /// <param name="index">The index. A from-end index counts back from the end.</param>
    /// <param name="cancellationToken">A token to observe before dispatching the operation.</param>
    /// <returns>
    /// The element, or an absent <see cref="StateValue{T}"/> when the index is out of range. The
    /// index <c>^0</c> is out of range.
    /// </returns>
    Task<StateValue<T>> GetAsync(Index index, CancellationToken cancellationToken = default) =>
        index.IsFromEnd
            ? StateInterop.GetFromEndAsync(
                index.Value,
                () => CountAsync(cancellationToken),
                position => GetAsync(position, cancellationToken)
            )
            : GetAsync(index.Value, cancellationToken);

    /// <summary>
    /// Reads the front element without a length round trip — exactly
    /// <c>GetAsync(0)</c> minus the count read. Absent (<see cref="StateValue{T}.HasValue"/>
    /// <see langword="false"/>) when the deque is empty; under a TTL an expired front slot reads absent
    /// even when later elements are still live (a peek never searches inward).
    /// </summary>
    /// <param name="cancellationToken">A token to observe before dispatching the operation.</param>
    /// <returns>The front element, or an absent <see cref="StateValue{T}"/> when the deque is empty.</returns>
    Task<StateValue<T>> PeekFrontAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads the back element without a length round trip — exactly
    /// <c>GetAsync(Count - 1)</c> minus the count read, and safe on an empty deque (returns absent
    /// rather than the index-underflow a manual two-read incurs). TTL-hole semantics match
    /// <see cref="PeekFrontAsync"/>.
    /// </summary>
    /// <param name="cancellationToken">A token to observe before dispatching the operation.</param>
    /// <returns>The back element, or an absent <see cref="StateValue{T}"/> when the deque is empty.</returns>
    Task<StateValue<T>> PeekBackAsync(CancellationToken cancellationToken = default);

    /// <summary>Counts the elements.</summary>
    /// <param name="cancellationToken">A token to observe before dispatching the operation.</param>
    /// <returns>The number of elements.</returns>
    /// <exception cref="OverflowException">
    /// Thrown in the practically-unreachable case that the deque holds more than
    /// <see cref="int.MaxValue"/> elements.
    /// </exception>
    Task<int> CountAsync(CancellationToken cancellationToken = default);

    /// <summary>Determines whether the deque is empty.</summary>
    /// <param name="cancellationToken">A token to observe before dispatching the operation.</param>
    /// <returns><see langword="true"/> when the deque has no elements.</returns>
    Task<bool> IsEmptyAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Enumerates the live elements in index order. Valid only within the handler invocation that
    /// opened it; early exit closes the underlying cursor.
    /// </summary>
    /// <param name="direction">The scan direction. Defaults to <see cref="ScanDirection.Forward"/>.</param>
    /// <param name="cancellationToken">A token observed at entry and between chunk pulls.</param>
    /// <returns>An async sequence of elements in the requested order.</returns>
    IAsyncEnumerable<T> EnumerateAsync(
        ScanDirection direction = ScanDirection.Forward,
        CancellationToken cancellationToken = default
    ) => EnumerateAsync(new PositionQuery { Direction = direction }, cancellationToken);

    /// <summary>
    /// Enumerates the live elements that <paramref name="query"/> selects. Valid only within the
    /// handler invocation that opened it. Early exit closes the underlying cursor.
    /// </summary>
    /// <param name="query">The positions to select and their order.</param>
    /// <param name="cancellationToken">A token observed at entry and between chunk pulls.</param>
    /// <returns>An async sequence of the selected elements.</returns>
    /// <exception cref="ArgumentException">The query sets both edges of an inclusive and exclusive pair.</exception>
    IAsyncEnumerable<T> EnumerateAsync(PositionQuery query, CancellationToken cancellationToken = default);

    /// <summary>Durably commits the buffered operations mid-handler.</summary>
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
