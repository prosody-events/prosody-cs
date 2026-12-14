namespace Prosody.Batches;

/// <summary>The factory of one batch definition, as the native layer sees it.</summary>
/// <typeparam name="T">The type of the batch objects.</typeparam>
internal sealed class BatchFactoryBridge<T>(Func<CancellationToken, Task<T>> make) : Native.BatchFactory
    where T : class, IBatch
{
    /// <inheritdoc/>
    public async Task<Native.NativeBatch> Make(Native.CancellationSignal cancel)
    {
        var value = await BatchCalls
            .RunAsync(
                cancel,
                async token =>
                    await make(token).ConfigureAwait(false)
                    ?? throw new InvalidOperationException($"The factory of batch {typeof(T).Name} returned null.")
            )
            .ConfigureAwait(false);
        var cell = new BatchCell<T>(value);
        return new Native.NativeBatch(cell, BatchInterfaces.Of<T>(value.GetType()));
    }
}
