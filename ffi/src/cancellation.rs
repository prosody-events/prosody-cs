//! Cooperative cancellation signaling for async operations.
//!
//! This module provides [`CancellationSignal`], a thread-safe mechanism for
//! signaling cancellation between C# and Rust async operations. The pattern
//! follows cooperative cancellation: one side requests cancellation, and the
//! async operation checks for that request at appropriate points.

use std::future::Future;
use std::sync::Arc;

use tokio::select;
use tokio_util::sync::{CancellationToken, DropGuard};

use crate::error::FfiError;

/// A thread-safe signal for cooperative cancellation of async operations.
///
/// C# creates a signal for a Rust async method and can invoke
/// [`cancel`](Self::cancel) at any time. Rust code passes the signal to
/// `cancellable` to stop its work. Rust also creates a signal for each C#
/// batch method, and C# awaits [`on_cancel`](Self::on_cancel).
#[derive(uniffi::Object)]
pub struct CancellationSignal {
    token: CancellationToken,
}

/// Delegates to [`CancellationSignal::new`].
impl Default for CancellationSignal {
    fn default() -> Self {
        Self::new()
    }
}

#[uniffi::export]
impl CancellationSignal {
    /// Creates a new cancellation signal in the unsignalled state.
    #[uniffi::constructor]
    #[must_use]
    pub fn new() -> Self {
        Self {
            token: CancellationToken::new(),
        }
    }

    /// Signals cancellation, which stops every operation that `cancellable`
    /// runs with this signal.
    ///
    /// This method is idempotent: calling it multiple times has no additional
    /// effect after the first call.
    pub fn cancel(&self) {
        self.token.cancel();
    }

    /// Completes when the signal fires.
    pub async fn on_cancel(self: Arc<Self>) {
        self.token.cancelled().await;
    }
}

#[expect(
    clippy::multiple_inherent_impl,
    reason = "UniFFI requires separate impl blocks for exported vs internal methods"
)]
impl CancellationSignal {
    /// Returns a guard that fires the signal when it drops.
    pub(crate) fn drop_guard(&self) -> DropGuard {
        self.token.clone().drop_guard()
    }
}

/// Runs `future` until it completes or `cancel` fires.
///
/// Returns [`FfiError::Cancelled`] only when `cancel` fires first. Without a
/// signal, the future runs to completion.
pub(crate) async fn cancellable<F, T, E>(
    cancel: Option<Arc<CancellationSignal>>,
    future: F,
) -> Result<T, FfiError>
where
    F: Future<Output = Result<T, E>>,
    E: Into<FfiError>,
{
    let Some(signal) = cancel else {
        return future.await.map_err(Into::into);
    };

    select! {
        result = future => result.map_err(Into::into),
        () = signal.token.cancelled() => Err(FfiError::Cancelled),
    }
}
