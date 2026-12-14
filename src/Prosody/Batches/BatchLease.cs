namespace Prosody.Batches;

/// <summary>
/// The use of the attempt's batch object for one scope. Get it from
/// <c>ProsodyContext.BatchAsync</c> and dispose it when the scope ends.
/// </summary>
/// <typeparam name="T">The type of the batch object.</typeparam>
/// <remarks>
/// While the lease lives, a commit, the end of the attempt, and a second lease of the same batch wait
/// for it. Hold it only for the work that adds to the object, and dispose it with <c>await using</c>.
/// Prosody ends a lease that the handler does not dispose when the handler call ends.
/// <see cref="Value"/> throws <see cref="ObjectDisposedException"/> after the lease ends, because a commit
/// can flush the object after the scope.
/// </remarks>
/// <example>
/// <code>
/// await using (var lease = await context.BatchAsync(Rows))
/// {
///     lease.Value.Add(message.Payload);
/// }
/// </code>
/// </example>
public sealed class BatchLease<T> : IAsyncDisposable
    where T : class, IBatch
{
    private readonly Native.BatchLease _native;
    private readonly LeaseMark _mark;
    private T? _value;

    internal BatchLease(Native.BatchLease native, T value, LeaseMark mark)
    {
        _native = native;
        _value = value;
        _mark = mark;
    }

    /// <summary>Gets the batch object of the attempt.</summary>
    /// <exception cref="ObjectDisposedException">The lease has ended.</exception>
    public T Value => Volatile.Read(ref _value) ?? throw new ObjectDisposedException(GetType().Name);

    /// <summary>Ends the lease. A repeated call does nothing.</summary>
    /// <remarks>The method completes at once. It does not await, so the end of the lease reaches the caller.</remarks>
    public ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _value, null) is not null)
        {
            _mark.Release();
            _native.Release();
            _native.Dispose();
        }

        return ValueTask.CompletedTask;
    }
}
