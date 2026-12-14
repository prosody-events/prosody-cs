namespace Prosody.Batches;

/// <summary>
/// One batch object, as the native layer sees it. Rust holds a handle to the cell and calls only the
/// methods that <see cref="BatchInterfaces.Of{T}"/> reports.
/// </summary>
/// <typeparam name="T">The type of the batch object.</typeparam>
internal sealed class BatchCell<T> : Native.BatchObject
    where T : class, IBatch
{
    internal BatchCell(T value) => Value = value;

    /// <summary>Gets the batch object.</summary>
    internal T Value { get; }

    /// <inheritdoc/>
    public Task Flush(Native.CancellationSignal cancel) => BatchCalls.RunAsync(cancel, Value.FlushAsync);

    /// <inheritdoc/>
    public Task PreFlush(Native.CancellationSignal cancel) =>
        BatchCalls.RunAsync(cancel, token => ((IPreFlush)Value).PreFlushAsync(token));

    /// <inheritdoc/>
    public Task<ulong> Size() =>
        BatchCalls.RunAsync(() =>
        {
            var count = ((ISized)Value).Count;
            return count < 0
                ? throw new InvalidOperationException($"The size of batch {typeof(T).Name} is negative: {count}.")
                : Task.FromResult((ulong)count);
        });

    /// <inheritdoc/>
    public Task Merge(Native.BatchObject other) =>
        BatchCalls.RunAsync(() =>
        {
            ((IMerge<T>)Value).Merge(((BatchCell<T>)other).Value);
            return Task.CompletedTask;
        });

    /// <inheritdoc/>
    public Task PostFlush() => BatchCalls.RunAsync(() => ((IPostFlush)Value).PostFlushAsync());

    /// <inheritdoc/>
    public Task Abort() => BatchCalls.RunAsync(() => ((IAbort)Value).AbortAsync());
}
