//! The lease of the attempt's batch object for one C# body.

use std::any::Any;
use std::sync::Arc;

use parking_lot::Mutex;
use prosody::batch::erased::ErasedLease;

use super::{BatchObject, CsBatch};
use crate::error::FfiError;

/// The lease of the attempt's object of one batch definition. C# holds it while
/// one `BatchAsync` body runs.
///
/// While the lease lives, a commit, the end of the attempt, and a second lease
/// of the same definition wait for it. The lease ends when C# disposes it, or
/// when its handler call ends.
#[derive(uniffi::Object)]
pub struct BatchLease {
    object: Arc<dyn BatchObject>,
    lease: Mutex<Option<ErasedLease>>,
}

#[expect(
    clippy::multiple_inherent_impl,
    reason = "UniFFI requires separate impl blocks for exported vs internal methods"
)]
impl BatchLease {
    /// Wraps a lease on an object that a C# factory made.
    ///
    /// # Errors
    ///
    /// Returns [`FfiError::TransientState`] if the object is not a C# object.
    pub(crate) fn new(lease: ErasedLease) -> Result<Arc<Self>, FfiError> {
        let object: &dyn Any = lease.object();
        let object = object
            .downcast_ref::<CsBatch>()
            .map(|batch| Arc::clone(&batch.object))
            .ok_or_else(|| {
                FfiError::TransientState("the leased batch object is not a C# object".to_owned())
            })?;

        Ok(Arc::new(Self {
            object,
            lease: Mutex::new(Some(lease)),
        }))
    }

    /// Ends the lease. A repeated call does nothing.
    pub(crate) fn release(&self) {
        let lease = self.lease.lock().take();
        drop(lease);
    }
}

#[uniffi::export]
impl BatchLease {
    /// Returns the C# object of the lease, or `None` after the lease ends.
    #[must_use]
    pub fn object(&self) -> Option<Arc<dyn BatchObject>> {
        self.lease.lock().as_ref().map(|_| Arc::clone(&self.object))
    }
}
