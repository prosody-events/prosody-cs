//! Event context for Prosody message handlers.
//!
//! This module provides the [`Context`] type, which is passed to message
//! handlers during event processing. It enables handlers to:
//!
//! - Schedule, reschedule, and cancel timers for the current message key
//! - Hold sends and excises until the next commit or the end of the attempt
//! - Lease the attempt's batch objects
//! - Check for and respond to cancellation requests
//! - Propagate OpenTelemetry tracing context across service boundaries

use std::collections::HashMap;
use std::sync::{Arc, Weak};
use std::time::SystemTime;

use opentelemetry::propagation::TextMapCompositePropagator;
use parking_lot::Mutex;
use smallvec::SmallVec;
use tracing::{Instrument, info_span};

use prosody::batch::erased::ErasedHandle;
use prosody::codec::BinaryPayload;
use prosody::consumer::DemandType as CoreDemandType;
use prosody::consumer::event_context::BoxEventContext;
use prosody::timers::TimerType;
use prosody::timers::datetime::CompactDateTime;

use crate::batch::BatchLease;
use crate::error::FfiError;
use crate::json_deque::JsonDequeStateHandle;
use crate::map::{JsonMapStateHandle, MessageMapStateHandle};
use crate::message_deque::MessageDequeStateHandle;
use crate::runtime::run;
use crate::set::SetStateHandle;
use crate::state::with_parent;
use crate::types::EventMetadata;
use crate::value::{JsonValueStateHandle, MessageValueStateHandle};

/// The leases that a handler call holds at once without a heap allocation.
/// A subscription has at most 8 batch definitions, and each definition has
/// one live lease at a time.
const INLINE_LEASES: usize = 8;

/// The demand that one handler call serves.
#[derive(Debug, Clone, Copy, PartialEq, Eq, uniffi::Enum)]
pub enum DemandType {
    /// The first attempt at an event.
    Normal,
    /// An attempt after one or more failures.
    Failure {
        /// The retry count. It is 1 on the first retry. It is an estimate.
        retry_attempt: u32,
    },
}

impl From<CoreDemandType> for DemandType {
    fn from(demand: CoreDemandType) -> Self {
        match demand {
            CoreDemandType::Normal => Self::Normal,
            CoreDemandType::Failure { retry } => Self::Failure {
                retry_attempt: retry,
            },
        }
    }
}

/// The event context that a message or timer handler receives.
#[derive(uniffi::Object)]
pub struct Context {
    inner: BoxEventContext<BinaryPayload>,
    propagator: Arc<TextMapCompositePropagator>,
    demand: DemandType,
    /// The handles of the subscription's batch definitions, in order.
    batches: Arc<[ErasedHandle]>,
    /// The leases of this handler call. Each new lease prunes the leases
    /// that C# freed. The end of the call releases the rest and sets `None`,
    /// so a lease that Prosody grants after the end does not outlive it.
    leases: Mutex<Option<SmallVec<[Weak<BatchLease>; INLINE_LEASES]>>>,
}

/// Ends the leases of a handler call when the call ends. A C# body that
/// outlives its handler call otherwise blocks the commit of its attempt.
pub(crate) struct CallScope(Arc<Context>);

#[expect(
    clippy::multiple_inherent_impl,
    reason = "UniFFI requires separate impl blocks for exported vs internal methods"
)]
impl Context {
    /// Creates a context for one handler call with the demand it serves and
    /// the batch handles of its subscription.
    #[must_use]
    pub fn new(
        inner: BoxEventContext<BinaryPayload>,
        propagator: Arc<TextMapCompositePropagator>,
        demand: CoreDemandType,
        batches: Arc<[ErasedHandle]>,
    ) -> Self {
        Self {
            inner,
            propagator,
            demand: demand.into(),
            batches,
            leases: Mutex::new(Some(SmallVec::new())),
        }
    }

    /// Returns the scope of one handler call with this context.
    pub(crate) fn call_scope(self: &Arc<Self>) -> CallScope {
        CallScope(Arc::clone(self))
    }
}

#[uniffi::export]
impl Context {
    /// Returns true when the handler should stop.
    #[must_use]
    pub fn should_cancel(&self) -> bool {
        self.inner.should_cancel()
    }

    /// Returns the demand that this handler call serves.
    #[must_use]
    pub fn demand(&self) -> DemandType {
        self.demand
    }

    /// Completes when cancellation is requested.
    pub async fn on_cancel(self: Arc<Self>) {
        run(async move { self.inner.on_cancel().await }).await;
    }

    /// Schedules a timer for the current key.
    ///
    /// # Errors
    ///
    /// Returns an error if the time is not valid or the store operation fails.
    pub async fn schedule(
        self: Arc<Self>,
        time: SystemTime,
        carrier: HashMap<String, String>,
    ) -> Result<(), FfiError> {
        run(async move {
            let compact_time = CompactDateTime::try_from(time)?;
            let span = info_span!("Schedule", time = %compact_time);
            let span = with_parent(span, &self.propagator, &carrier);

            self.inner
                .schedule(compact_time, TimerType::Application)
                .instrument(span)
                .await?;

            Ok(())
        })
        .await
    }

    /// Replaces all timers for the current key with one timer.
    ///
    /// # Errors
    ///
    /// Returns an error if the time is not valid or the store operation fails.
    pub async fn clear_and_schedule(
        self: Arc<Self>,
        time: SystemTime,
        carrier: HashMap<String, String>,
    ) -> Result<(), FfiError> {
        run(async move {
            let compact_time = CompactDateTime::try_from(time)?;
            let span = info_span!("ClearAndSchedule", time = %compact_time);
            let span = with_parent(span, &self.propagator, &carrier);

            self.inner
                .clear_and_schedule(compact_time, TimerType::Application)
                .instrument(span)
                .await?;

            Ok(())
        })
        .await
    }

    /// Cancels the timer at the given time for the current key.
    ///
    /// # Errors
    ///
    /// Returns an error if the time is not valid or the store operation fails.
    pub async fn unschedule(
        self: Arc<Self>,
        time: SystemTime,
        carrier: HashMap<String, String>,
    ) -> Result<(), FfiError> {
        run(async move {
            let compact_time = CompactDateTime::try_from(time)?;
            let span = info_span!("Unschedule", time = %compact_time);
            let span = with_parent(span, &self.propagator, &carrier);

            self.inner
                .unschedule(compact_time, TimerType::Application)
                .instrument(span)
                .await?;

            Ok(())
        })
        .await
    }

    /// Cancels all timers for the current key.
    ///
    /// # Errors
    ///
    /// Returns an error if the store operation fails.
    pub async fn clear_scheduled(
        self: Arc<Self>,
        carrier: HashMap<String, String>,
    ) -> Result<(), FfiError> {
        run(async move {
            let span = with_parent(info_span!("ClearScheduled"), &self.propagator, &carrier);

            self.inner
                .clear_scheduled(TimerType::Application)
                .instrument(span)
                .await?;

            Ok(())
        })
        .await
    }

    /// Returns the scheduled timer times for the current key, in no order.
    ///
    /// # Errors
    ///
    /// Returns an error if the store operation fails.
    pub async fn scheduled(
        self: Arc<Self>,
        carrier: HashMap<String, String>,
    ) -> Result<Vec<SystemTime>, FfiError> {
        run(async move {
            let span = with_parent(info_span!("Scheduled"), &self.propagator, &carrier);

            Ok(self
                .inner
                .scheduled(TimerType::Application)
                .instrument(span)
                .await?
                .into_iter()
                .map(Into::<SystemTime>::into)
                .collect())
        })
        .await
    }

    /// Holds a record until the next commit or the end of the attempt.
    ///
    /// # Errors
    ///
    /// Returns a state error with the category that Prosody gives the failure.
    pub fn send(
        &self,
        topic: &str,
        key: &str,
        metadata: EventMetadata,
        payload: Vec<u8>,
        carrier: &HashMap<String, String>,
    ) -> Result<(), FfiError> {
        let span = info_span!("Send", %topic, %key);
        let span = with_parent(span, &self.propagator, carrier);
        let payload = BinaryPayload::new(payload, metadata.event_id, metadata.event_type);

        span.in_scope(|| self.inner.send(topic.into(), key, payload))?;
        Ok(())
    }

    /// Holds an excise record until the next commit or the end of the attempt.
    ///
    /// # Errors
    ///
    /// Returns a state error with the category that Prosody gives the failure.
    pub fn excise(
        &self,
        topic: &str,
        key: &str,
        carrier: &HashMap<String, String>,
    ) -> Result<(), FfiError> {
        let span = info_span!("Excise", %topic, %key);
        let span = with_parent(span, &self.propagator, carrier);

        span.in_scope(|| self.inner.excise(topic.into(), key))?;
        Ok(())
    }

    /// Sends the held records, flushes the batch objects, and saves the keyed
    /// state of the attempt so far.
    ///
    /// # Errors
    ///
    /// Returns a state error with the category that Prosody gives the failure.
    pub async fn commit(self: Arc<Self>, carrier: HashMap<String, String>) -> Result<(), FfiError> {
        run(async move {
            let span = with_parent(info_span!("Commit"), &self.propagator, &carrier);
            self.inner.commit().instrument(span).await?;
            Ok(())
        })
        .await
    }

    /// Leases the attempt's object of the batch definition at `index` in the
    /// subscription.
    ///
    /// # Errors
    ///
    /// Returns [`FfiError::InvalidArgument`] for an index outside the
    /// subscription, [`FfiError::TransientState`] after the handler call
    /// ends, and a state error with the category that Prosody gives any
    /// other failure.
    pub async fn batch(self: Arc<Self>, index: u32) -> Result<Arc<BatchLease>, FfiError> {
        run(async move {
            let handle = self.batches.get(index as usize).ok_or_else(|| {
                FfiError::InvalidArgument(format!("no batch definition at index {index}"))
            })?;
            let lease = BatchLease::new(self.inner.batch(handle).await?)?;

            let mut leases = self.leases.lock();
            let leases = leases.as_mut().ok_or_else(|| {
                FfiError::TransientState("the handler call ended before the batch lease".to_owned())
            })?;
            leases.retain(|held| held.strong_count() > 0);
            leases.push(Arc::downgrade(&lease));
            Ok(lease)
        })
        .await
    }

    // Vending checks the registration in core and opens no span, because each
    // handle operation opens its own.

    /// Vends the state handle for the named JSON value collection.
    ///
    /// # Errors
    ///
    /// Returns a permanent state error if no collection has this name and kind.
    pub fn value_state(&self, name: &str) -> Result<Arc<JsonValueStateHandle>, FfiError> {
        let handle = self.inner.value_state(name)?;
        Ok(Arc::new(JsonValueStateHandle {
            state: handle,
            propagator: Arc::clone(&self.propagator),
        }))
    }

    /// Vends the state handle for the named JSON map collection.
    ///
    /// # Errors
    ///
    /// Returns a permanent state error if no collection has this name and kind.
    pub fn map_state(&self, name: &str) -> Result<Arc<JsonMapStateHandle>, FfiError> {
        let handle = self.inner.map_state(name)?;
        Ok(Arc::new(JsonMapStateHandle {
            state: handle,
            propagator: Arc::clone(&self.propagator),
        }))
    }

    /// Vends the state handle for the named set collection.
    ///
    /// # Errors
    ///
    /// Returns a permanent state error if no collection has this name and kind.
    pub fn set_state(&self, name: &str) -> Result<Arc<SetStateHandle>, FfiError> {
        let handle = self.inner.set_state(name)?;
        Ok(Arc::new(SetStateHandle {
            state: handle,
            propagator: Arc::clone(&self.propagator),
        }))
    }

    /// Vends the state handle for the named JSON deque collection.
    ///
    /// # Errors
    ///
    /// Returns a permanent state error if no collection has this name and kind.
    pub fn deque_state(&self, name: &str) -> Result<Arc<JsonDequeStateHandle>, FfiError> {
        let handle = self.inner.deque_state(name)?;
        Ok(Arc::new(JsonDequeStateHandle {
            state: handle,
            propagator: Arc::clone(&self.propagator),
        }))
    }

    /// Vends the state handle for the named Kafka-message value collection.
    ///
    /// # Errors
    ///
    /// Returns a permanent state error if no collection has this name and kind.
    pub fn message_value_state(
        &self,
        name: &str,
    ) -> Result<Arc<MessageValueStateHandle>, FfiError> {
        let handle = self.inner.message_value_state(name)?;
        Ok(Arc::new(MessageValueStateHandle {
            state: handle,
            propagator: Arc::clone(&self.propagator),
        }))
    }

    /// Vends the state handle for the named Kafka-message map collection.
    ///
    /// # Errors
    ///
    /// Returns a permanent state error if no collection has this name and kind.
    pub fn message_map_state(&self, name: &str) -> Result<Arc<MessageMapStateHandle>, FfiError> {
        let handle = self.inner.message_map_state(name)?;
        Ok(Arc::new(MessageMapStateHandle {
            state: handle,
            propagator: Arc::clone(&self.propagator),
        }))
    }

    /// Vends the state handle for the named Kafka-message deque collection.
    ///
    /// # Errors
    ///
    /// Returns a permanent state error if no collection has this name and kind.
    pub fn message_deque_state(
        &self,
        name: &str,
    ) -> Result<Arc<MessageDequeStateHandle>, FfiError> {
        let handle = self.inner.message_deque_state(name)?;
        Ok(Arc::new(MessageDequeStateHandle {
            state: handle,
            propagator: Arc::clone(&self.propagator),
        }))
    }
}

impl Drop for CallScope {
    fn drop(&mut self) {
        let leases = self.0.leases.lock().take();
        leases
            .iter()
            .flatten()
            .filter_map(Weak::upgrade)
            .for_each(|lease| lease.release());
    }
}
