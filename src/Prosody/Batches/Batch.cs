namespace Prosody.Batches;

/// <summary>Defines batch objects for a subscription.</summary>
/// <example>
/// <code>
/// var rows = Batch.Define(() =&gt; new OrderRows(database), new BatchOptions { MaxSize = 500 });
/// await client.SubscribeAsync(new OrderHandler(rows), rows);
/// </code>
/// </example>
public static class Batch
{
    /// <summary>
    /// Defines a batch whose objects <paramref name="create"/> makes without I/O. Prosody reads the methods
    /// of the batch from the interfaces that <typeparamref name="T"/> implements.
    /// </summary>
    /// <typeparam name="T">The type of the batch objects.</typeparam>
    /// <param name="create">Makes one empty object.</param>
    /// <param name="options">The limits of the batch. <see langword="null"/> sets none.</param>
    /// <exception cref="ArgumentNullException"><paramref name="create"/> is <see langword="null"/>.</exception>
    public static BatchDefinition<T> Define<T>(Func<T> create, BatchOptions? options = null)
        where T : class, IBatch
    {
        ArgumentNullException.ThrowIfNull(create);
        return Define(() => Task.FromResult(create()), options);
    }

    /// <summary>
    /// Defines a batch whose objects <paramref name="factory"/> makes, with I/O if it needs it, such as a
    /// database transaction. Prosody reads the methods of the batch from the interfaces that
    /// <typeparamref name="T"/> implements, and checks each object that the factory makes.
    /// </summary>
    /// <typeparam name="T">The type of the batch objects.</typeparam>
    /// <param name="factory">
    /// Makes one object. Prosody awaits each call to its end, so give it a timeout of its own, such as a
    /// connect timeout.
    /// </param>
    /// <param name="options">The limits of the batch. <see langword="null"/> sets none.</param>
    /// <exception cref="ArgumentNullException"><paramref name="factory"/> is <see langword="null"/>.</exception>
    public static BatchDefinition<T> Define<T>(Func<Task<T>> factory, BatchOptions? options = null)
        where T : class, IBatch
    {
        ArgumentNullException.ThrowIfNull(factory);
        return new(factory, BatchInterfaces.Of<T>(typeof(T)), options);
    }
}
