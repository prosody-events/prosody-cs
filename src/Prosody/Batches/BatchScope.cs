using Prosody.State;

namespace Prosody.Batches;

/// <summary>
/// The batch bodies that the current async flow runs inside, as a chain of scopes in an
/// <see cref="AsyncLocal{T}"/>.
/// </summary>
/// <remarks>
/// <para>
/// A commit inside a batch body waits for that body, and so does a second body of the same definition.
/// Neither wait ends. Prosody cannot detect this for the C# library, so the context checks the scopes first
/// and refuses such a call at once with a <see cref="TransientStateException"/>.
/// </para>
/// <para>
/// Enter a scope inside the async method that runs the body. The body and each flow that it starts then
/// see the scope, and the caller does not. A flow that the body starts can outlive the body, so
/// <see cref="Dispose"/> ends the scope, and every check skips an ended scope.
/// </para>
/// </remarks>
internal sealed class BatchScope : IDisposable
{
    private static readonly AsyncLocal<BatchScope?> Current = new();

    private readonly BatchDefinition _definition;
    private readonly BatchScope? _parent;
    private volatile bool _ended;

    private BatchScope(BatchDefinition definition, BatchScope? parent)
    {
        _definition = definition;
        _parent = parent;
    }

    /// <summary>Enters a body of <paramref name="definition"/> in the current flow.</summary>
    /// <exception cref="TransientStateException">The flow already runs inside a body of the definition.</exception>
    internal static BatchScope Enter(BatchDefinition definition)
    {
        var held = Live(Current.Value);
        for (var scope = held; scope is not null; scope = Live(scope._parent))
        {
            if (ReferenceEquals(scope._definition, definition))
            {
                throw new TransientStateException(
                    $"BatchAsync for batch {definition.Name} ran inside the body of the same batch, so it would wait forever. Call it after the body."
                );
            }
        }

        var entered = new BatchScope(definition, held);
        Current.Value = entered;
        return entered;
    }

    /// <summary>Refuses a commit while the current flow runs inside a batch body.</summary>
    /// <exception cref="TransientStateException">The flow runs inside a batch body.</exception>
    internal static void CheckCommit()
    {
        if (Live(Current.Value) is { } scope)
        {
            throw new TransientStateException(
                $"A commit ran inside the body of batch {scope._definition.Name}, so it would wait forever. Commit after the body."
            );
        }
    }

    /// <summary>Ends the scope. A repeated call does nothing.</summary>
    public void Dispose() => _ended = true;

    private static BatchScope? Live(BatchScope? scope)
    {
        while (scope is { _ended: true })
        {
            scope = scope._parent;
        }

        return scope;
    }
}
