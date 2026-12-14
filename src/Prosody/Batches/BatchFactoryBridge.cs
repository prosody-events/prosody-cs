using System.Collections.Concurrent;

namespace Prosody.Batches;

/// <summary>The factory of one batch definition, as the native layer sees it.</summary>
/// <typeparam name="T">The type of the batch objects.</typeparam>
internal sealed class BatchFactoryBridge<T>(Func<Task<T>> make) : Native.BatchFactory
    where T : class, IBatch
{
    /// <summary>The optional methods of each type of object that the factory made.</summary>
    private readonly ConcurrentDictionary<Type, Native.BatchMethod[]> _methods = new();

    /// <inheritdoc/>
    public async Task<Native.NativeBatch> Make()
    {
        var value = await BatchCalls
            .RunAsync(async () =>
                await make().ConfigureAwait(false)
                ?? throw new InvalidOperationException($"The factory of batch {typeof(T).Name} returned null.")
            )
            .ConfigureAwait(false);
        return new Native.NativeBatch(
            new BatchCell<T>(value),
            _methods.GetOrAdd(value.GetType(), BatchInterfaces.Of<T>)
        );
    }
}
