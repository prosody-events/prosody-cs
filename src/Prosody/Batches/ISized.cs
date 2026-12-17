namespace Prosody.Batches;

/// <summary>
/// A batch object that reports the size of its work. A definition with <see cref="BatchOptions.MaxSize"/>
/// needs it.
/// </summary>
public interface ISized
{
    /// <summary>
    /// Gets the size of the work, in the unit of <see cref="BatchOptions.MaxSize"/>, such as rows or bytes.
    /// Prosody reads it after each handler call of a run. Keep it fast, with no I/O.
    /// </summary>
    int Count { get; }
}
