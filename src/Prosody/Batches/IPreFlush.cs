namespace Prosody.Batches;

/// <summary>
/// A batch object with a two-phase flush. <see cref="PreFlushAsync"/> runs in the first phase, and
/// <see cref="IBatch.FlushAsync"/> runs in the second phase. Without this interface, the flush runs in the
/// first phase.
/// </summary>
/// <remarks>
/// The first phase runs each pre-flush, each other flush, the held sends, and the keyed-state step at the same
/// time. The second phase runs only when every first-phase step succeeded. This is not an atomic commit: one
/// second-phase flush can fail after another succeeded. Use a pre-flush only for a first step that expires by
/// itself, such as a payment authorization or a hold with a time limit. A crash can leave a pre-flush that
/// never flushes.
/// </remarks>
public interface IPreFlush
{
    /// <summary>Makes the work ready for the second phase. A repeat must change nothing and succeed.</summary>
    /// <param name="cancellationToken">Fires when Prosody stops the pre-flush.</param>
    Task PreFlushAsync(CancellationToken cancellationToken);
}
