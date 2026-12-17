# Configuration

Configure via `ClientOptions` properties or environment variables. Properties take precedence; unset options (`null`) fall back to environment variables.

The .NET client reports values it cannot convert to Prosody types. Prosody validates configuration semantics when the client is built.

Common options have dedicated builder methods (e.g., `WithBootstrapServers()`). Set all other options via `Configure()` or directly on `ClientOptions`. See the [API reference](README.md#api-reference) for the full builder API.

## Dependency Injection

For ASP.NET Core or Generic Host applications, you can bind configuration using the options pipeline:

```csharp
var builder = WebApplication.CreateBuilder(args);

// Binds from the "Prosody" configuration section.
builder.Services.AddProsodyClient();

// Or bind from a custom section path:
builder.Services.AddProsodyClient("MySection:ProsodyConfig");

// Or apply programmatic overrides after binding:
builder.Services.AddProsodyClient(options => options.Mock = true);
```

The client is validated at startup via `ValidateOnStart()`. Invalid configuration throws `OptionsValidationException`.

`AddProsodyClient` registers `ProsodyClientProvider`, not `ProsodyClient`. Inject the provider and call `GetAsync` to get the shared client. To inject `ProsodyClient` directly, see [Dependency Injection](README.md#dependency-injection) in the README. Do not combine the two.

## JSON Serialization

Prosody serializes and deserializes payloads with these defaults:

- `PropertyNamingPolicy`: `CamelCase`
- `DefaultIgnoreCondition`: `WhenWritingNull`
- Converters: `JsonStringEnumConverter`

Override any option via `ConfigureJsonOptions`:

```csharp
await ProsodyClientBuilder.Create()
    .ConfigureJsonOptions(opts =>
        opts.PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower)
    .BuildAsync();
```

## AOT / Trim-safe Usage

By default, `ProsodyClient.CreateAsync(options)` and `ProsodyClientBuilder.BuildAsync()` install a `DefaultJsonTypeInfoResolver`,
which uses reflection. Both are annotated with `[RequiresUnreferencedCode]`/`[RequiresDynamicCode]`.

To eliminate trim/AOT warnings, supply a source-generated context and use the trim-clean overloads:

```csharp
[JsonSerializable(typeof(OrderCreated))]
[JsonSerializable(typeof(PaymentReceived))]
internal partial class AppJsonContext : JsonSerializerContext { }

// Register the source-gen context (replaces DefaultJsonTypeInfoResolver)
await ProsodyClientBuilder.Create()
    .ConfigureJsonOptions(opts => opts.TypeInfoResolverChain.Add(AppJsonContext.Default))
    .BuildAsync();

// Trim-clean send: pass the JsonTypeInfo directly
var typeInfo = AppJsonContext.Default.OrderCreated;
await client.SendAsync(topic, key, order, typeInfo, cancellationToken);
```

| Path | AOT story |
|---|---|
| `SendAsync<T>(..., JsonTypeInfo<T>, ...)` | Fully trim-clean. |
| `SendAsync<T>(..., JsonTypeInfo<T>, SendOptions, ...)` | Fully trim-clean; explicit metadata bypasses naming-policy assumptions. |
| `SendAsync<T>(...)` (convenience) | Annotated; suppress `IL2026`/`IL3050` at call site if source-gen resolver is configured. |
| `ProsodyClient.CreateAsync(options)` / `BuildAsync()` | Annotated — installs `DefaultJsonTypeInfoResolver`. Suppress once at startup when using source-gen. |
| `SubscribeAsync<TPayload>(handler, classifier)` | Zero reflection for error classification — opt-in when you want full explicit control. Full AOT safety also requires the client's `JsonSerializerOptions` to use a source-gen resolver (via `ConfigureJsonOptions`) for payload deserialization. |
| `SubscribeAsync<TPayload>(handler)` | Annotated — reads `PermanentErrorAttribute` via `Type.GetInterfaceMap`. The BCL call is AOT-compatible, but the trimmer can't propagate DAM through an interface-typed parameter, so the method carries `[RequiresUnreferencedCode]`/`[RequiresDynamicCode]`. |

## Core

| Property / Environment Variable | Description | Default |
|---|---|---|
| `BootstrapServers` / `PROSODY_BOOTSTRAP_SERVERS` | Kafka servers to connect to | - |
| `GroupId` / `PROSODY_GROUP_ID` | Consumer group name | - |
| `SubscribedTopics` / `PROSODY_SUBSCRIBED_TOPICS` | Topics to read from. A client that only reads published state needs no topics. | - |
| `AllowedEvents` / `PROSODY_ALLOWED_EVENTS` | Only process events matching these prefixes | (all) |
| `SourceSystem` / `PROSODY_SOURCE_SYSTEM` | Tag for outgoing messages (prevents reprocessing) | `<GroupId>` |
| `KafkaConnectionsMaxIdle` / `PROSODY_KAFKA_CONNECTIONS_MAX_IDLE` | Close a broker connection after this long without traffic. The consumer, the producer, and the loader use it. Set it only when the network drops idle connections and you cannot tune the TCP keep-alive interval of the host, for example `230s` for a 350-second limit. Use 62s to about 24 days. | - |
| `KafkaRack` / `PROSODY_KAFKA_RACK` | Availability zone of this process, sent to Kafka as `client.rack` so the consumer and loader fetch from a replica in the same zone. Or `PROSODY_KAFKA_RACK_FILE` to name a file that holds the value; the plain variable has priority; a blank file counts as unset. | - |
| `Mock` / `PROSODY_MOCK` | Use in-memory Kafka for testing | false |
| `Mode` / - | Processing mode: `Pipeline`, `LowLatency`, or `BestEffort` | `Pipeline` |
| - / `PROSODY_LOG` | Rust log filter, such as `info` or `prosody=debug` | `info`, with `warn` for `scylla` and `opentelemetry` |

A `PROSODY_LOG` directive replaces the default for its target. A value that names only targets,
such as `prosody=debug`, keeps other targets at `info`. Set `PROSODY_LOG=opentelemetry=info` to
restore the OpenTelemetry info events.

## Requests

Requests work with the defaults on one network. Without a network name, peers always use the direct listener address.
With a network name, peers with the same name use the direct address. Other peers use the advertised connect URI.
Use a different bind address for each client that shares a host.

| Property / Environment Variable | Description | Default |
|---------------------------------|-------------|---------|
| `PeerBindAddress` / `PROSODY_PEER_BIND_ADDRESS` | `IPEndPoint` for the peer gRPC listener | Default network interface address on port 9099 |
| `PeerAdvertisedConnect` / `PROSODY_PEER_ADVERTISED_CONNECT` | `Uri` that peers on another network use | (none) |
| `PeerNetworkName` / `PROSODY_PEER_NETWORK_NAME` | Nonempty network name for direct peer routes | (none) |
| `PeerCacheCapacity` / `PROSODY_PEER_CACHE_CAPACITY` | Maximum channels and peer records in each peer cache | 256 |
| `PeerRegistrationTtl` / `PROSODY_PEER_REGISTRATION_TTL` | Directory lease duration; use 5 seconds through 20 years | 30s |

Set `Subsystem` to make this client answer requests. Without it, the client consumes messages but does not answer requests.

## Consumer

| Property / Environment Variable | Description | Default |
|---|---|---|
| `MaxConcurrency` / `PROSODY_MAX_CONCURRENCY` | Max messages being processed simultaneously | 32 |
| `MaxUncommitted` / `PROSODY_MAX_UNCOMMITTED` | Max in-flight messages; at the limit, partitions stop reading, and their fetched records wait. At most 1,024, and at least two times a `MaxRunLength` that you set. | Largest of 64, 2 × `MaxConcurrency`, and 2 × `MaxRunLength`, at most 1,024 |
| `MaxRunLength` / `PROSODY_MAX_RUN_LENGTH` | Most queued messages of one key that Prosody processes as one run (1 to 512). Prosody saves keyed state and marks the messages done once for the run. The value 1 turns runs off. See [Key runs](README.md#key-runs). | Half of `MaxUncommitted` (32 with the defaults) |
| `Timeout` / `PROSODY_TIMEOUT` | Cancel handler if it runs longer than this; must be below `StallThreshold` | 80% of stall threshold |
| `CommitInterval` / `PROSODY_COMMIT_INTERVAL` | How often to save progress to Kafka | 1s |
| `PollInterval` / `PROSODY_POLL_INTERVAL` | How often to serve Kafka events, such as rebalances, and store the offsets of finished messages | 100ms |
| `ShutdownTimeout` / `PROSODY_SHUTDOWN_TIMEOUT` | Shutdown budget; handlers complete freely before cancellation fires near the deadline | 30s |
| `StallThreshold` / `PROSODY_STALL_THRESHOLD` | Report unhealthy if no progress for this long (1ms to 24h) | 5m |
| `ProbePort` / `PROSODY_PROBE_PORT` | HTTP port for health checks; use `0` or the environment value `none` to disable | 8000 |
| `StatisticsInterval` / `PROSODY_STATISTICS_INTERVAL` | How often librdkafka reports client statistics | 5s |
| `PartitionPrefetch` / `PROSODY_PARTITION_PREFETCH` | Bytes of fetched records that wait for each assigned partition; accepts sizes such as `128 KiB`. Fetched memory grows with the number of assigned partitions: about two times this value, plus one batch, for each partition. | 128 KiB |
| `FetchMaxBytes` / `PROSODY_FETCH_MAX_BYTES` | Maximum bytes in one fetch response from one broker; accepts sizes such as `50 MiB`. | 50 MiB |
| `FetchWait` / `PROSODY_FETCH_WAIT` | How long a broker can hold a fetch request when no new records are available. A shorter wait lowers the delay for a partition that is behind, but an idle consumer sends more fetch requests. | 500ms |
| `FailureTopic` / `PROSODY_FAILURE_TOPIC` | Send unprocessable messages here (dead letter queue) | - |
| `IdempotenceCacheSize` / `PROSODY_IDEMPOTENCE_CACHE_SIZE` | Capacity of the consumer deduplication cache, which all partitions share. Must be at least 1. | 8192 |
| `IdempotenceVersion` / `PROSODY_IDEMPOTENCE_VERSION` | Version string for cache-busting dedup hashes | 1 |
| `IdempotenceTtl` / `PROSODY_IDEMPOTENCE_TTL` | TTL for dedup records in Cassandra (minimum 1 minute) | 7 days |
| `SlabSize` / `PROSODY_SLAB_SIZE` | Timer storage granularity (rarely needs changing) | 1h |
| `MessageSpans` / `PROSODY_MESSAGE_SPANS` | Span linking for message execution: `child` (child-of) or `follows_from` | `child` |
| `TimerSpans` / `PROSODY_TIMER_SPANS` | Span linking for timer execution: `child` (child-of) or `follows_from` | `follows_from` |

## Producer

| Property / Environment Variable | Description | Default |
|---|---|---|
| `SendTimeout` / `PROSODY_SEND_TIMEOUT` | Give up sending after this long | 1s |

## Retry

Retry backoff applies in pipeline and low-latency modes. `MaxRetries` controls how many retries low-latency mode performs before routing the failure to `FailureTopic`. Pipeline mode uses deferral and does not use this limit.

| Property / Environment Variable | Description | Default |
|---|---|---|
| `MaxRetries` / `PROSODY_MAX_RETRIES` | Low-latency retries before routing to the failure topic | 3 |
| `RetryBase` / `PROSODY_RETRY_BASE` | Wait this long before first retry | 20ms |
| `MaxRetryDelay` / `PROSODY_RETRY_MAX_DELAY` | Never wait longer than this | 5m |

## Deferral (Pipeline Mode)

| Property / Environment Variable | Description | Default |
|---|---|---|
| `DeferEnabled` / `PROSODY_DEFER_ENABLED` | Enable deferral for new messages | true |
| `DeferBase` / `PROSODY_DEFER_BASE` | Wait this long before first deferred retry | 1s |
| `DeferMaxDelay` / `PROSODY_DEFER_MAX_DELAY` | Never wait longer than this | 24h |
| `DeferFailureThreshold` / `PROSODY_DEFER_FAILURE_THRESHOLD` | Disable deferral when failure rate exceeds this | 0.9 |
| `DeferFailureWindow` / `PROSODY_DEFER_FAILURE_WINDOW` | Measure failure rate over this time window | 5m |
| `DeferStoreCacheSize` / `PROSODY_DEFER_STORE_CACHE_SIZE` | Capacity of each of the two defer caches of a consumer (deferred messages and deferred timers), which all partitions share. Raise it for many partitions. | 8192 |

## Kafka Message Loader (All Modes)

The shared loader resolves Kafka messages for deferral and keyed state:

| Property / Environment Variable | Description | Default |
|---|---|---|
| `LoaderCacheSize` / `PROSODY_LOADER_CACHE_SIZE` | Maximum messages retained by the shared Kafka loader | 1024 |
| `LoaderCassandraTtl` / `PROSODY_LOADER_CASSANDRA_TTL` | How long the Cassandra cache of the loader keeps a message (1 minute to 20 years) | 7d |
| `LoaderSeekTimeout` / `PROSODY_LOADER_SEEK_TIMEOUT` | Timeout for Kafka loader seek operations | 30s |
| `LoaderDiscardThreshold` / `PROSODY_LOADER_DISCARD_THRESHOLD` | Sequential-read distance before the loader seeks | 100 |

## Monopolization Detection (Pipeline Mode)

| Property / Environment Variable | Description | Default |
|---|---|---|
| `MonopolizationEnabled` / `PROSODY_MONOPOLIZATION_ENABLED` | Enable hot key protection. Detection defers a key with a steady backlog, which runs process fastest. | false |
| `MonopolizationThreshold` / `PROSODY_MONOPOLIZATION_THRESHOLD` | Max handler time as fraction of window | 0.9 |
| `MonopolizationWindow` / `PROSODY_MONOPOLIZATION_WINDOW` | Measurement window | 5m |
| `MonopolizationCacheSize` / `PROSODY_MONOPOLIZATION_CACHE_SIZE` | Max distinct keys to track | 8192 |

## Fair Scheduling (All Modes)

| Property / Environment Variable | Description | Default |
|---|---|---|
| `SchedulerFailureWeight` / `PROSODY_SCHEDULER_FAILURE_WEIGHT` | Fraction of processing time reserved for retries | 0.3 |
| `SchedulerMaxWait` / `PROSODY_SCHEDULER_MAX_WAIT` | Messages waiting this long get maximum priority | 2m |
| `SchedulerWaitWeight` / `PROSODY_SCHEDULER_WAIT_WEIGHT` | Priority boost for waiting messages (higher = more aggressive) | 200.0 |
| `SchedulerCacheSize` / `PROSODY_SCHEDULER_CACHE_SIZE` | Max distinct keys to track | 8192 |

## Telemetry

Prosody emits message, timer, and producer lifecycle events to a Kafka topic for observability:

| Property / Environment Variable | Description | Default |
|---|---|---|
| `TelemetryTopic` / `PROSODY_TELEMETRY_TOPIC` | Kafka topic for telemetry events | prosody.telemetry-events |
| `TelemetryEnabled` / `PROSODY_TELEMETRY_ENABLED` | Enable telemetry event emission | true |

Mock mode disables telemetry automatically, regardless of `TelemetryEnabled`.

## Cassandra

Persistent storage for timers, deferral, deduplication, and keyed state. It is not needed when `Mock = true`.

| Property / Environment Variable | Description | Default |
|---|---|---|
| `CassandraNodes` / `PROSODY_CASSANDRA_NODES` | Servers to connect to (host:port) | - |
| `CassandraKeyspace` / `PROSODY_CASSANDRA_KEYSPACE` | Keyspace name | prosody |
| `CassandraUser` / `PROSODY_CASSANDRA_USER` | Username | - |
| `CassandraPassword` / `PROSODY_CASSANDRA_PASSWORD` | Password | - |
| `CassandraDatacenter` / `PROSODY_CASSANDRA_DATACENTER` | Prefer this datacenter for queries | - |
| `CassandraRack` / `PROSODY_CASSANDRA_RACK` | Prefer this rack for queries. Or `PROSODY_CASSANDRA_RACK_FILE` to name a file that holds the value; the plain variable has priority; a blank file counts as unset. | - |
| `CassandraRetention` / `PROSODY_CASSANDRA_RETENTION` | Delete data older than this; at least 1 minute | 1y |

## Keyed State

Register keyed-state collections before you subscribe, via `ProsodyClientBuilder.WithStateCollections(...)` or
`ClientOptions.StateCollections`. Persistence is backed by Cassandra and is not needed when `Mock = true`. See the
[Keyed State](README.md#keyed-state) for handler usage; the client-level knobs and per-collection fields are
below. Where an option and an environment variable are paired, an explicitly set option wins; otherwise the environment
variable applies, then the default.

| Property / Environment Variable | Description | Default |
|---|---|---|
| `StateCollections` / - | Collections to register before subscribe; duplicate names are rejected. Programmatic only (not IConfiguration-bindable). | (none) |
| `StateCacheDir` / `PROSODY_STATE_CACHE_DIR` | Directory that holds the local keyed-state caches. Each consumer opens its cache in a new subdirectory and deletes it when the consumer is released, so clients can share the directory. Set a mounted path in production. | `<temp>/prosody/keyed-state` |
| `StateOwnedCacheSize` / `PROSODY_STATE_OWNED_CACHE_SIZE` | Capacity of the owning keyed-state cache; accepts sizes such as `64 MiB` or `500 MB`. | storage-engine default |
| `StateMemtableSize` / `PROSODY_STATE_MEMTABLE_SIZE` | Memory budget for the in-memory writes of all assigned partitions together. Each new partition gets an equal share, at most 64 MiB, and flushes to disk at its share. Memory use can exceed the budget after the number of assigned partitions grows. Must be at least 8 MiB. Accepts sizes such as `256 MiB`. | 192 MiB |
| `StateReadCacheSize` / `PROSODY_STATE_READ_CACHE_SIZE` | Capacity of the published-state read cache; accepts sizes such as `1 MiB`. | `StateOwnedCacheSize` or `PROSODY_STATE_OWNED_CACHE_SIZE` when set; otherwise 1 MiB |
| `StateReadCache` / `PROSODY_STATE_READ_CACHE_TTL` | Default published-read cache policy. Use `StateReadCache.For(ttl)`, `StateReadCache.Disabled`, or the environment value `none`. | 5s |
| `Subsystem` / `PROSODY_SUBSYSTEM` | Subsystem name used to advertise JSON and set collections whose definitions set `published: true`. | (none) |

Declare each collection with a `StateDefinition` factory (`Value` / `Map` / `Deque` / `Set` and the `Message*` variants).
The [API reference](README.md#api-reference) documents these factories. Their parameters map to these fields:

Published collections require `Subsystem`. Keep it configured for one deployment after removing `published: true` so readers can observe the collection's retirement.

| Option | Applies to | Description | Default |
|---|---|---|---|
| `name` | all | Collection name; non-empty and unique within the client. | (required) |
| `ttl` | all | Per-write TTL as a `TimeSpan`; whole seconds, `1..=630720000`. | (none) |
| `published` | JSON and set | Advertises the owned collection for cross-group read-only access. | `false` |
| `readCache` | JSON and set | Per-reader cache override: `StateReadCache.For(ttl)` or `StateReadCache.Disabled`. | inherit |
| `readUncommitted` | all | Opt out of transactional staging (read-uncommitted). | false |
| `keysetLimit` | map and set | Ordered-scan bound `0..=4096` (`0` disables ordered-scan tracking). | 128 |
| `capacity` | deque only | Maximum slot count (at least 1), enforced lazily on push. Runtime-only and may change across deploys. | unbounded |
