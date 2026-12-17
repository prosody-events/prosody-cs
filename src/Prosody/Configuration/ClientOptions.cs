using System.Net;

namespace Prosody.Configuration;

// This file owns the core, consumer, producer, Cassandra, telemetry, and serialization options.
// ClientOptions.Middleware.cs owns the middleware options, ClientOptions.State.cs owns the keyed-state options,
// and ClientOptions.Native.cs owns the conversion to the native options.

/// <summary>
/// Configuration options for the Prosody client.
/// </summary>
/// <remarks>
/// <para>
/// <b>Prefer using <see cref="ProsodyClientBuilder"/> via <see cref="Prosody.CreateClient"/>
/// (or <see cref="ProsodyClientBuilder.Create"/>) for a fluent configuration experience:</b>
/// </para>
/// <example>
/// <code>
/// await using var client = await ProsodyClientBuilder.Create()
///     .WithBootstrapServers("localhost:9092")
///     .WithGroupId("my-app")
///     .WithSubscribedTopics("my-topic")
///     .WithMode(ClientMode.LowLatency)
///     .WithFailureTopic("dead-letters")
///     .BuildAsync();
/// </code>
/// </example>
/// <para>
/// Alternatively, you can use this class directly. All optional fields default to <c>null</c>,
/// which means "use the environment variable or library default". Use an object initializer
/// to set only the fields you need.
/// </para>
/// <example>
/// <code>
/// var options = new ClientOptions
/// {
///     BootstrapServers = ["localhost:9092"],
///     GroupId = "my-app",
///     SubscribedTopics = ["my-topic"],
///     StallThreshold = TimeSpan.FromMinutes(5),
///     Mode = ClientMode.LowLatency,
///     FailureTopic = "dead-letters"
/// };
/// await using var client = await ProsodyClient.CreateAsync(options);
/// </code>
/// </example>
/// </remarks>
public sealed partial class ClientOptions
{
    // ========================================================================
    // Core options
    // ========================================================================

    /// <summary>
    /// Kafka bootstrap servers to connect to.
    /// Falls back to <c>PROSODY_BOOTSTRAP_SERVERS</c> environment variable.
    /// </summary>
    /// <example><c>["localhost:9092"]</c> or <c>["broker1:9092", "broker2:9092"]</c></example>
    public string[]? BootstrapServers { get; set; }

    /// <summary>
    /// Availability zone (rack) of this process, sent to Kafka as <c>client.rack</c>.
    /// The consumer and the deferred-message loader then fetch from a replica in the same zone.
    /// Falls back to <c>PROSODY_KAFKA_RACK</c>, or to the file that <c>PROSODY_KAFKA_RACK_FILE</c> names.
    /// </summary>
    public string? KafkaRack { get; set; }

    /// <summary>
    /// Closes a Kafka broker connection after this long without traffic. Every Kafka client of Prosody uses
    /// it: the consumer, the producer, and the message loader. Set it only when the network drops idle
    /// connections and you cannot tune the TCP keep-alive interval of the host. Use 62 seconds to about 24 days.
    /// Falls back to <c>PROSODY_KAFKA_CONNECTIONS_MAX_IDLE</c>.
    /// Default: no idle close.
    /// </summary>
    public TimeSpan? KafkaConnectionsMaxIdle { get; set; }

    /// <summary>
    /// Consumer group ID. Should be set to your application name.
    /// Falls back to <c>PROSODY_GROUP_ID</c> environment variable.
    /// </summary>
    public string? GroupId { get; set; }

    /// <summary>
    /// Topics to subscribe to.
    /// Falls back to <c>PROSODY_SUBSCRIBED_TOPICS</c> environment variable.
    /// </summary>
    /// <example><c>["my-topic"]</c> or <c>["topic1", "topic2"]</c></example>
    public string[]? SubscribedTopics { get; set; }

    /// <summary>
    /// Client operating mode. Default: <see cref="ClientMode.Pipeline"/>.
    /// </summary>
    public ClientMode? Mode { get; set; }

    /// <summary>
    /// Allowed event type prefixes. <c>null</c> = all events allowed.
    /// </summary>
    /// <example><c>["user.", "account."]</c> to only process events starting with those prefixes.</example>
    public string[]? AllowedEvents { get; set; }

    /// <summary>
    /// Source system identifier for outgoing messages.
    /// <c>null</c> = defaults to <see cref="GroupId"/>.
    /// </summary>
    /// <remarks>
    /// Set this to a different value than <see cref="GroupId"/> if you need to allow
    /// your application to consume its own produced messages (loopback).
    /// </remarks>
    public string? SourceSystem { get; set; }

    /// <summary>
    /// Use in-memory mock client for testing. Default: <c>false</c>.
    /// </summary>
    public bool? Mock { get; set; }

    /// <summary>Address for the peer listener.</summary>
    /// <remarks>
    /// Prosody reads <c>PROSODY_PEER_BIND_ADDRESS</c> when this value is null.
    /// The network router otherwise selects a local address on port 9099.
    /// </remarks>
    public IPEndPoint? PeerBindAddress { get; set; }

    /// <summary>gRPC connect URI that other clients use for this client.</summary>
    /// <remarks>Prosody reads <c>PROSODY_PEER_ADVERTISED_CONNECT</c> when this value is null.</remarks>
    public Uri? PeerAdvertisedConnect { get; set; }

    /// <summary>Network name used to identify direct routes.</summary>
    /// <remarks>Prosody reads <c>PROSODY_PEER_NETWORK_NAME</c> when this value is null.</remarks>
    public string? PeerNetworkName { get; set; }

    /// <summary>Maximum peer channels and registrations in each cache. Default: 256.</summary>
    /// <remarks>Prosody reads <c>PROSODY_PEER_CACHE_CAPACITY</c> when this value is null.</remarks>
    public ulong? PeerCacheCapacity { get; set; }

    /// <summary>Duration of each peer registration lease. Default: 30 seconds.</summary>
    /// <remarks>Prosody reads <c>PROSODY_PEER_REGISTRATION_TTL</c> when this value is null.</remarks>
    public TimeSpan? PeerRegistrationTtl { get; set; }

    // ========================================================================
    // Consumer options
    // ========================================================================

    /// <summary>
    /// Maximum number of messages being processed simultaneously.
    /// Default: 32.
    /// </summary>
    public uint? MaxConcurrency { get; set; }

    /// <summary>
    /// Maximum in-flight messages. At the limit, partitions stop reading, and their fetched records wait.
    /// It must be at most 1,024, and at least two times a <see cref="MaxRunLength"/> that you set.
    /// Default: the largest of 64, two times <see cref="MaxConcurrency"/>, and two times
    /// <see cref="MaxRunLength"/>, at most 1,024.
    /// </summary>
    public uint? MaxUncommitted { get; set; }

    /// <summary>
    /// Most queued messages of one key that Prosody processes as one run. Prosody calls the handler once
    /// for each message of the run, in order, but saves keyed state and marks the messages done once for the run.
    /// Use 1 to 512. The value 1 turns runs off.
    /// Falls back to <c>PROSODY_MAX_RUN_LENGTH</c>.
    /// Default: half of <see cref="MaxUncommitted"/> (32 with the default settings).
    /// </summary>
    public uint? MaxRunLength { get; set; }

    /// <summary>
    /// Capacity of the consumer deduplication cache, which all partitions share. Deduplication is always
    /// active; this value must be greater than 0. A value of 0 is rejected when the client is built.
    /// Falls back to <c>PROSODY_IDEMPOTENCE_CACHE_SIZE</c> environment variable.
    /// Default: 8192.
    /// </summary>
    public uint? IdempotenceCacheSize { get; set; }

    /// <summary>
    /// Version string for cache-busting deduplication hashes. Changing this value invalidates
    /// all previously recorded dedup entries, causing messages to be reprocessed.
    /// Falls back to <c>PROSODY_IDEMPOTENCE_VERSION</c> environment variable.
    /// Default: "1".
    /// </summary>
    public string? IdempotenceVersion { get; set; }

    /// <summary>
    /// TTL for deduplication records in Cassandra. Records expire automatically after this duration.
    /// Falls back to <c>PROSODY_IDEMPOTENCE_TTL</c> environment variable.
    /// Default: 7 days.
    /// </summary>
    public TimeSpan? IdempotenceTtl { get; set; }

    /// <summary>
    /// Handler timeout. Handlers running longer than this are cancelled. It must be below
    /// <see cref="StallThreshold"/>, or the consumer does not start.
    /// Default: 80% of <see cref="StallThreshold"/>.
    /// </summary>
    public TimeSpan? Timeout { get; set; }

    /// <summary>
    /// Report unhealthy if no progress for this long. Use 1 millisecond to 24 hours.
    /// Default: 5 minutes.
    /// </summary>
    public TimeSpan? StallThreshold { get; set; }

    /// <summary>
    /// Shutdown budget; handlers complete freely before cancellation fires near the deadline.
    /// Default: 30 seconds.
    /// </summary>
    public TimeSpan? ShutdownTimeout { get; set; }

    /// <summary>
    /// How often to serve Kafka events, such as rebalances, and store the offsets of finished messages.
    /// Each partition reads its records as soon as they arrive.
    /// Default: 100ms.
    /// </summary>
    public TimeSpan? PollInterval { get; set; }

    /// <summary>
    /// How often to save progress (commit offsets) to Kafka.
    /// Default: 1 second.
    /// </summary>
    public TimeSpan? CommitInterval { get; set; }

    /// <summary>
    /// How often librdkafka reports client statistics.
    /// Default: 5 seconds.
    /// </summary>
    public TimeSpan? StatisticsInterval { get; set; }

    /// <summary>
    /// Bytes of fetched records that wait for each assigned partition, such as <c>128 KiB</c>.
    /// Fetched memory grows with the number of assigned partitions: about two times this value, plus
    /// one batch, for each partition.
    /// Uses <c>PROSODY_PARTITION_PREFETCH</c> when omitted.
    /// Default: 128 KiB.
    /// </summary>
    public string? PartitionPrefetch { get; set; }

    /// <summary>
    /// Maximum bytes in one fetch response from one broker, such as <c>50 MiB</c>.
    /// Uses <c>PROSODY_FETCH_MAX_BYTES</c> when omitted.
    /// Default: 50 MiB.
    /// </summary>
    public string? FetchMaxBytes { get; set; }

    /// <summary>
    /// How long a broker can hold a fetch request when no new records are available. A shorter wait
    /// lowers the delay for a partition that is behind, but an idle consumer sends more fetch requests.
    /// Uses <c>PROSODY_FETCH_WAIT</c> when omitted.
    /// Default: 500 milliseconds.
    /// </summary>
    public TimeSpan? FetchWait { get; set; }

    /// <summary>
    /// HTTP port for health check probes (<c>/livez</c>, <c>/readyz</c>).
    /// </summary>
    /// <remarks>
    /// <list type="bullet">
    /// <item><c>null</c>: use default (8000) or environment variable</item>
    /// <item><c>0</c>: explicitly disable the probe server</item>
    /// <item><c>1-65535</c>: use this port</item>
    /// </list>
    /// </remarks>
    public ushort? ProbePort { get; set; }

    /// <summary>
    /// Timer storage granularity. Rarely needs changing.
    /// Default: 1 hour.
    /// </summary>
    public TimeSpan? SlabSize { get; set; }

    /// <summary>
    /// Span linking for message execution spans.
    /// Controls how the receive span connects to the OTel context propagated from the Kafka message producer.
    /// Default: <see cref="SpanRelation.Child"/>.
    /// </summary>
    public SpanRelation? MessageSpans { get; set; }

    /// <summary>
    /// Span linking for timer execution spans.
    /// Controls how timer spans connect to the OTel context stored when the timer was scheduled.
    /// Default: <see cref="SpanRelation.FollowsFrom"/>.
    /// </summary>
    public SpanRelation? TimerSpans { get; set; }

    // ========================================================================
    // Producer options
    // ========================================================================

    /// <summary>
    /// Give up sending after this long.
    /// Default: 1 second.
    /// </summary>
    public TimeSpan? SendTimeout { get; set; }

    // ========================================================================
    // Cassandra options for persistent features in non-mock mode
    // ========================================================================

    /// <summary>
    /// Cassandra contact nodes.
    /// </summary>
    /// <example><c>["localhost:9042"]</c> or <c>["cass1:9042", "cass2:9042"]</c></example>
    public string[]? CassandraNodes { get; set; }

    /// <summary>
    /// Cassandra keyspace name.
    /// Default: "prosody".
    /// </summary>
    public string? CassandraKeyspace { get; set; }

    /// <summary>
    /// Cassandra datacenter for queries.
    /// </summary>
    public string? CassandraDatacenter { get; set; }

    /// <summary>
    /// Cassandra rack for queries.
    /// </summary>
    public string? CassandraRack { get; set; }

    /// <summary>
    /// Cassandra username.
    /// </summary>
    public string? CassandraUser { get; set; }

    /// <summary>
    /// Cassandra password.
    /// </summary>
    public string? CassandraPassword { get; set; }

    /// <summary>
    /// Retention period for persistent timer and deferral data. It must be at least 1 minute.
    /// Default: 1 year.
    /// </summary>
    public TimeSpan? CassandraRetention { get; set; }

    // ========================================================================
    // Telemetry options
    // ========================================================================

    /// <summary>
    /// Kafka topic to produce telemetry events to.
    /// Falls back to <c>PROSODY_TELEMETRY_TOPIC</c> environment variable.
    /// Default: <c>"prosody.telemetry-events"</c>.
    /// </summary>
    public string? TelemetryTopic { get; set; }

    /// <summary>
    /// Enables or disables the telemetry emitter.
    /// Falls back to <c>PROSODY_TELEMETRY_ENABLED</c> environment variable.
    /// Default: <c>true</c>.
    /// </summary>
    public bool? TelemetryEnabled { get; set; }

    // ========================================================================
    // Serialization options
    // ========================================================================

    /// <summary>
    /// Callback applied after library defaults to configure <see cref="System.Text.Json.JsonSerializerOptions"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Set programmatically only — not bindable from <see cref="Microsoft.Extensions.Configuration.IConfiguration"/>.
    /// Library defaults (<see cref="System.Text.Json.JsonSerializerDefaults.Web"/>, <c>JsonStringEnumConverter</c>,
    /// <c>WhenWritingNull</c>) are applied first; this callback runs after and can override them.
    /// </para>
    /// <para>
    /// To enable AOT/trim-safe serialization, set <c>TypeInfoResolver</c> to a source-generated
    /// <c>JsonSerializerContext</c> here.
    /// </para>
    /// </remarks>
    public Action<System.Text.Json.JsonSerializerOptions>? ConfigureJsonOptions { get; set; }

    /// <summary>
    /// Validates the configuration options and throws if any are invalid.
    /// </summary>
    /// <exception cref="InvalidOperationException">Thrown when the configuration is invalid.</exception>
    internal void Validate()
    {
        var result = Validator.Validate(name: null, this);

        if (result.Failed)
        {
            throw new InvalidOperationException(result.FailureMessage);
        }
    }

    private static ClientOptionsValidator Validator { get; } = new();

    /// <summary>
    /// Creates an independent copy of this <see cref="ClientOptions"/> instance,
    /// deep-copying all array properties so mutations to the original do not affect the clone.
    /// </summary>
    internal ClientOptions Clone()
    {
        var clone = (ClientOptions)MemberwiseClone();
        clone.BootstrapServers = CloneArray(clone.BootstrapServers);
        clone.SubscribedTopics = CloneArray(clone.SubscribedTopics);
        clone.AllowedEvents = CloneArray(clone.AllowedEvents);
        clone.CassandraNodes = CloneArray(clone.CassandraNodes);
        clone.StateCollections = CloneArray(clone.StateCollections);
        return clone;
    }

    private static T[]? CloneArray<T>(T[]? source) => source is not null ? [.. source] : null;
}
