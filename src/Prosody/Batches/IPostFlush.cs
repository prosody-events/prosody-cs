namespace Prosody.Batches;

/// <summary>A batch object with a step after Prosody saves the keyed state and marks the message done.</summary>
public interface IPostFlush
{
    /// <summary>
    /// Runs after Prosody saves the keyed state and marks the message done, for each object that flushed in a
    /// successful attempt. In a group flush, it runs on the object of each key, not on the group object. It is
    /// best-effort: Prosody logs a failure and changes nothing else.
    /// </summary>
    Task PostFlushAsync();
}
