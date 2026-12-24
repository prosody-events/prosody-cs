namespace Prosody.Batches;

/// <summary>Maps the optional batch interfaces of a type to the native batch methods.</summary>
internal static class BatchInterfaces
{
    /// <summary>The interface of each optional method that does not depend on the batch type.</summary>
    private static readonly (Type Interface, Native.BatchMethod Method)[] Shared =
    [
        (typeof(IPreFlush), Native.BatchMethod.PreFlush),
        (typeof(IPostFlush), Native.BatchMethod.PostFlush),
        (typeof(IAbort), Native.BatchMethod.Abort),
        (typeof(ISized), Native.BatchMethod.Size),
    ];

    /// <summary>Returns the optional methods of the objects of <paramref name="type"/>.</summary>
    /// <typeparam name="T">The batch type of the definition, which <c>IMerge&lt;T&gt;</c> names.</typeparam>
    internal static Native.BatchMethod[] Of<T>(Type type)
        where T : class, IBatch
    {
        List<Native.BatchMethod> methods = new(Shared.Length + 1);
        foreach (var (contract, method) in Shared)
        {
            if (contract.IsAssignableFrom(type))
            {
                methods.Add(method);
            }
        }

        if (typeof(IMerge<T>).IsAssignableFrom(type))
        {
            methods.Add(Native.BatchMethod.Merge);
        }

        return [.. methods];
    }
}
