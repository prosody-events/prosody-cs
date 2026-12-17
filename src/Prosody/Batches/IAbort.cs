namespace Prosody.Batches;

/// <summary>A batch object that can release the work of a failed attempt.</summary>
public interface IAbort
{
    /// <summary>
    /// Releases the work that no successful flush covers, such as an open transaction. Prosody calls it at
    /// most once for each object, and never after a successful flush. It is best-effort: Prosody logs a
    /// failure and changes nothing else. A failed flush can succeed in part, so do not undo committed work.
    /// </summary>
    Task AbortAsync();
}
