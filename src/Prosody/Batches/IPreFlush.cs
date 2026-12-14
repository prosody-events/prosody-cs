namespace Prosody.Batches;

/// <summary>
/// A batch object with a two-phase flush. <see cref="PreFlushAsync"/> is phase 1, and
/// <see cref="IBatch.FlushAsync"/> is phase 2. Without this interface, the flush runs in phase 1.
/// </summary>
/// <remarks>
/// Use a pre-flush only for a first step that expires by itself, such as a payment authorization or a
/// hold with a time limit. A crash can leave a pre-flush that never flushes.
/// </remarks>
public interface IPreFlush
{
    /// <summary>Makes the work ready for phase 2. A repeat must change nothing and succeed.</summary>
    /// <param name="cancellationToken">Fires when Prosody stops the pre-flush.</param>
    Task PreFlushAsync(CancellationToken cancellationToken);
}
