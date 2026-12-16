using Prosody.State;

namespace Prosody.Batches;

/// <summary>
/// The leases that the current async flow holds, as a chain of marks in an <see cref="AsyncLocal{T}"/>.
/// </summary>
/// <remarks>
/// <para>
/// A commit inside the scope of a lease waits for that lease, and so does a second lease of the same
/// definition. Neither wait ends. Prosody cannot detect this for the C# library, so the context checks the
/// marks first and refuses such a call at once with a <see cref="TransientStateException"/>.
/// </para>
/// <para>
/// The mark enters the caller's flow only when a synchronous method sets it. Call <see cref="Enter"/> and
/// <see cref="Release"/> outside any <see langword="async"/> method of the library. A released mark stays
/// in the chain until a later <see cref="Enter"/> or <see cref="Release"/> skips it, and every check skips it.
/// </para>
/// <para>
/// An async helper method that calls <c>BatchAsync</c> keeps the mark in its own flow, so the helper's caller
/// has no mark. A check against the live leases of the handler call cannot close this gap: it would also
/// refuse the concurrent leases of a handler that adds items in parallel.
/// </para>
/// </remarks>
internal sealed class LeaseMark
{
    private static readonly AsyncLocal<LeaseMark?> Current = new();

    private readonly BatchDefinition _definition;
    private readonly LeaseMark? _parent;
    private volatile bool _released;

    private LeaseMark(BatchDefinition definition, LeaseMark? parent)
    {
        _definition = definition;
        _parent = parent;
    }

    /// <summary>Marks a lease of <paramref name="definition"/> in the current flow.</summary>
    /// <exception cref="TransientStateException">The flow already holds a lease of the definition.</exception>
    internal static LeaseMark Enter(BatchDefinition definition)
    {
        var held = Live(Current.Value);
        for (var mark = held; mark is not null; mark = Live(mark._parent))
        {
            if (ReferenceEquals(mark._definition, definition))
            {
                throw new TransientStateException(
                    $"A lease of batch {definition.Name} ran inside a lease of the same batch, so it would wait forever. Dispose each lease before the next lease of the same batch."
                );
            }
        }

        var entered = new LeaseMark(definition, held);
        Current.Value = entered;
        return entered;
    }

    /// <summary>Refuses a commit while the current flow holds a lease.</summary>
    /// <exception cref="TransientStateException">The flow holds a lease.</exception>
    internal static void CheckCommit()
    {
        if (Live(Current.Value) is { } mark)
        {
            throw new TransientStateException(
                $"A commit ran inside the lease of batch {mark._definition.Name}, so it would wait forever. Dispose the lease before the commit."
            );
        }
    }

    /// <summary>Ends the mark. A repeated call does nothing.</summary>
    internal void Release()
    {
        _released = true;
        if (ReferenceEquals(Current.Value, this))
        {
            Current.Value = Live(_parent);
        }
    }

    private static LeaseMark? Live(LeaseMark? mark)
    {
        while (mark is { _released: true })
        {
            mark = mark._parent;
        }

        return mark;
    }
}
