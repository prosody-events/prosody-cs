//! The lease of the attempt's batch object for one C# scope.

use std::any::Any;
use std::sync::{Arc, Mutex, PoisonError};

use prosody::batch::erased::ErasedLease;

use super::{BatchObject, CsBatch};
use crate::error::FfiError;

/// The lease of the attempt's object of one batch definition. C# holds it for
/// one `await using` scope.
///
/// While the lease lives, a commit, the end of the attempt, and a second lease
/// of the same definition wait for it. [`release`](Self::release) ends the
/// lease. The lease also ends when C# disposes it.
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
}

#[uniffi::export]
impl BatchLease {
    /// Returns the C# object of the lease.
    #[must_use]
    pub fn object(&self) -> Arc<dyn BatchObject> {
        Arc::clone(&self.object)
    }

    /// Ends the lease. A repeated call does nothing.
    pub fn release(&self) {
        let lease = self
            .lease
            .lock()
            .unwrap_or_else(PoisonError::into_inner)
            .take();
        drop(lease);
    }
}
