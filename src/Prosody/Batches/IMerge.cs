namespace Prosody.Batches;

/// <summary>
/// A batch object that can flush together with the objects of other keys. A definition with
/// <see cref="BatchOptions.MaxWait"/> needs it. Without <see cref="BatchOptions.MaxWait"/>, Prosody never calls
/// <see cref="Merge"/>. A group flushes a new object from the factory, so <see cref="IBatch.FlushAsync"/> must get
/// all its work through <see cref="Merge"/>.
/// </summary>
/// <typeparam name="TSelf">The type that implements the interface.</typeparam>
/// <remarks>
/// The interface has no <c>TSelf : IMerge&lt;TSelf&gt;</c> constraint. With it, the library cannot name
/// <c>IMerge&lt;T&gt;</c> for a batch type <c>T</c> without reflection.
/// </remarks>
public interface IMerge<in TSelf>
{
    /// <summary>
    /// Adds the work of <paramref name="other"/> to this object, as <see cref="List{T}.AddRange"/> does.
    /// Copy the work of <paramref name="other"/>, and do not change it. The merged object must flush the
    /// same work, under the same ids, as the objects that it merged do alone.
    /// </summary>
    /// <param name="other">An object of the same definition.</param>
    void Merge(TSelf other);
}
