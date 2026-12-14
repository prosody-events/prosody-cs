using Prosody.State;

namespace Prosody.Configuration;

// This file owns the keyed-state options.

public sealed partial class ClientOptions
{
    /// <summary>
    /// The keyed-state collections to register, declared with <see cref="StateDefinition"/> factories.
    /// </summary>
    /// <remarks>
    /// Set programmatically only — not bindable from
    /// <see cref="Microsoft.Extensions.Configuration.IConfiguration"/>. Prefer
    /// <see cref="ProsodyClientBuilder.WithStateCollections"/>. Prosody validates collection names,
    /// identities, and semantic limits when the client is built.
    /// </remarks>
    public StateDefinition[]? StateCollections { get; set; }

    /// <summary>
    /// Directory that holds the local keyed-state caches. Each consumer opens its cache in a new
    /// subdirectory and deletes it when the consumer is released, so clients can share the directory.
    /// Falls back to <c>PROSODY_STATE_CACHE_DIR</c>, then <c>&lt;temp&gt;/prosody/keyed-state</c>.
    /// Must not be an empty string when set.
    /// </summary>
    public string? StateCacheDir { get; set; }

    /// <summary>
    /// Capacity of the owning keyed-state cache, such as <c>64 MiB</c>.
    /// Uses <c>PROSODY_STATE_OWNED_CACHE_SIZE</c> when omitted.
    /// Otherwise, the storage engine selects its default.
    /// </summary>
    public string? StateOwnedCacheSize { get; set; }

    /// <summary>
    /// Memory budget, such as <c>256 MiB</c>, for the in-memory writes of all assigned partitions together.
    /// Each new partition gets an equal share of the budget, at most 64 MiB, and flushes to disk at its share.
    /// It must be at least 8 MiB.
    /// Uses <c>PROSODY_STATE_MEMTABLE_SIZE</c> when omitted.
    /// Default: 192 MiB.
    /// </summary>
    public string? StateMemtableSize { get; set; }

    /// <summary>
    /// Capacity of the published-state read cache, such as <c>1 MiB</c>.
    /// Uses <c>PROSODY_STATE_READ_CACHE_SIZE</c> when omitted.
    /// It then uses the owned cache size when set, or 1 MiB when both sizes are unset.
    /// </summary>
    public string? StateReadCacheSize { get; set; }

    /// <summary>
    /// Default cache policy for published-state reads.
    /// Uses <c>PROSODY_STATE_READ_CACHE_TTL</c> when omitted, then 5 seconds.
    /// </summary>
    public StateReadCache? StateReadCache { get; set; }

    /// <summary>
    /// Subsystem under which published JSON and set collections are advertised.
    /// Uses <c>PROSODY_SUBSYSTEM</c> when omitted. Published collections require it.
    /// </summary>
    public string? Subsystem { get; set; }
}
