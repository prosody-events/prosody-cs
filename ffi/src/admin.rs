//! FFI bindings for Kafka administrative operations.
//!
//! This module exposes [`AdminClient`], which provides async methods for
//! managing Kafka topics (create, delete). All operations are asynchronous
//! and run on the Tokio runtime.

use std::sync::Arc;
use std::time::Duration;

use crate::error::FfiError;
use crate::runtime::run;
use prosody::admin::{AdminConfiguration, ProsodyAdminClient, TopicConfiguration};

/// Async client for Kafka topic administration.
///
/// Wraps the Prosody admin client for FFI exposure. Primarily used in
/// integration tests to set up and tear down test topics.
#[derive(uniffi::Object)]
pub struct AdminClient {
    client: Arc<ProsodyAdminClient>,
}

#[uniffi::export]
impl AdminClient {
    /// Creates a new admin client connected to the given brokers. A
    /// `connections_max_idle` closes a broker connection after that long
    /// without traffic.
    ///
    /// # Errors
    ///
    /// Returns [`FfiError`] if configuration is invalid or the underlying
    /// client fails to initialize.
    #[uniffi::constructor]
    pub fn new(
        bootstrap_servers: Vec<String>,
        connections_max_idle: Option<Duration>,
    ) -> Result<Self, FfiError> {
        let mut config = AdminConfiguration::new(bootstrap_servers)?;
        config.connections_max_idle = connections_max_idle;
        let client = ProsodyAdminClient::new(&config)?;

        Ok(Self {
            client: Arc::new(client),
        })
    }

    /// Creates a Kafka topic with the specified configuration.
    ///
    /// A `None` cleanup policy or retention keeps the cluster default.
    ///
    /// # Errors
    ///
    /// Returns [`FfiError`] if the topic configuration is invalid or
    /// the broker rejects the creation request (e.g., topic already exists,
    /// insufficient replication factor).
    pub async fn create_topic(
        self: Arc<Self>,
        name: String,
        partition_count: u16,
        replication_factor: u16,
        cleanup_policy: Option<String>,
        retention: Option<Duration>,
    ) -> Result<(), FfiError> {
        run(async move {
            let mut builder = TopicConfiguration::builder();
            builder
                .name(name)
                .partition_count(partition_count)
                .replication_factor(replication_factor);
            if let Some(policy) = cleanup_policy {
                builder.cleanup_policy(policy);
            }
            if let Some(retention) = retention {
                builder.retention(retention);
            }
            let config = builder.build()?;

            self.client.create_topic(&config).await?;

            Ok(())
        })
        .await
    }

    /// Deletes a Kafka topic by name.
    ///
    /// # Errors
    ///
    /// Returns [`FfiError`] if the topic does not exist or the broker
    /// rejects the deletion request.
    pub async fn delete_topic(self: Arc<Self>, name: String) -> Result<(), FfiError> {
        run(async move {
            self.client.delete_topic(&name).await?;

            Ok(())
        })
        .await
    }
}
