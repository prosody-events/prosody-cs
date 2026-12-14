namespace Prosody.Batches;

/// <summary>A batch object with a step after the source commits.</summary>
public interface IPostFlush
{
    /// <summary>
    /// Runs after the source commits, for each object that flushed in a successful attempt. It is
    /// best-effort: Prosody logs a failure and changes nothing else.
    /// </summary>
    Task PostFlushAsync();
}
