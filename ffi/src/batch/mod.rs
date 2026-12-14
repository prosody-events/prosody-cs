//! Batch objects of the C# library.
//!
//! C# implements [`BatchFactory`] for each batch definition and
//! [`BatchObject`] for each object. The objects stay in the .NET runtime, and
//! Rust holds only a foreign handle to each one. `CsFactory` and `CsBatch`
//! put these handles behind the erased batch interface of Prosody.
//!
//! - This module: the foreign traits, the records, and the erased adapters.
//! - `lease`: the lease of the attempt's object for one C# scope.

mod lease;

use std::any::Any;
use std::future::Future;
use std::pin::pin;
use std::sync::Arc;
use std::time::Duration;

use futures::future::BoxFuture;
use prosody::batch::CancelSignal;
use prosody::batch::erased::{
    BatchMethods, DynBatch, DynFactory, ErasedBatchError, ErasedDefinition,
};
use prosody::consumer::event_context::ErasedCategory;
use tokio::select;

use crate::cancellation::CancellationSignal;
use crate::error::FfiError;

pub use lease::BatchLease;

/// The option keys of a batch definition that Prosody knows.
const OPTION_KEYS: [&str; 3] = ["max_wait", "max_size", "max_messages"];

/// One batch object of the C# library.
///
/// Prosody calls an optional method only when the methods of the object list
/// it. `flush` is always present. Each method returns its failure with the
/// category of the C# exception.
#[uniffi::export(with_foreign)]
#[async_trait::async_trait]
pub trait BatchObject: Send + Sync {
    /// Makes the work durable. `cancel` fires when Prosody stops the flush.
    ///
    /// # Errors
    ///
    /// Returns the failure of the C# method.
    async fn flush(&self, cancel: Arc<CancellationSignal>) -> Result<(), BatchError>;

    /// Makes the work ready for the second phase of the flush.
    ///
    /// # Errors
    ///
    /// Returns the failure of the C# method.
    async fn pre_flush(&self, cancel: Arc<CancellationSignal>) -> Result<(), BatchError>;

    /// Returns the size of the work, in the unit of `max_size`.
    ///
    /// # Errors
    ///
    /// Returns the failure of the C# property.
    async fn size(&self) -> Result<u64, BatchError>;

    /// Adds the work of `other`, an object of the same definition.
    ///
    /// # Errors
    ///
    /// Returns the failure of the C# method.
    async fn merge(&self, other: Arc<dyn BatchObject>) -> Result<(), BatchError>;

    /// Runs after the source commits.
    ///
    /// # Errors
    ///
    /// Returns the failure of the C# method.
    async fn post_flush(&self) -> Result<(), BatchError>;

    /// Releases the work that no successful flush covers.
    ///
    /// # Errors
    ///
    /// Returns the failure of the C# method.
    async fn abort(&self) -> Result<(), BatchError>;
}

/// The factory of one batch definition of the C# library.
#[uniffi::export(with_foreign)]
#[async_trait::async_trait]
pub trait BatchFactory: Send + Sync {
    /// Makes one object. `cancel` fires when Prosody stops the wait for it.
    ///
    /// # Errors
    ///
    /// Returns the failure of the C# factory.
    async fn make(&self, cancel: Arc<CancellationSignal>) -> Result<NativeBatch, BatchError>;
}

/// An optional method of a batch object. Every object has `flush`.
#[derive(Debug, Clone, Copy, PartialEq, Eq, uniffi::Enum)]
pub enum BatchMethod {
    /// The first phase of a two-phase flush.
    PreFlush,
    /// The step after the source commits.
    PostFlush,
    /// The release of a failed attempt's work.
    Abort,
    /// The size of the work.
    Size,
    /// The merge of another object of the same definition.
    Merge,
}

/// One object that a [`BatchFactory`] made, with the methods that it has.
#[derive(uniffi::Record)]
pub struct NativeBatch {
    /// The C# object.
    pub object: Arc<dyn BatchObject>,
    /// The optional methods of the object.
    pub methods: Vec<BatchMethod>,
}

/// One batch definition of the C# library.
#[derive(uniffi::Record)]
pub struct NativeBatchDefinition {
    /// The name of the batch in errors, logs, and spans.
    pub name: String,
    /// The factory of the objects.
    pub factory: Arc<dyn BatchFactory>,
    /// The optional methods of every object, when the definition knows them.
    pub class: Option<Vec<BatchMethod>>,
    /// The names of the options that the user set.
    pub keys: Vec<String>,
    /// The longest wait for a group flush.
    pub max_wait: Option<Duration>,
    /// The size at which an object flushes.
    pub max_size: Option<u64>,
    /// The message count at which a run ends.
    pub max_messages: Option<u64>,
}

/// The failure of a method of a C# batch object, with its category.
#[derive(Debug, thiserror::Error, uniffi::Error)]
pub enum BatchError {
    /// A failure that a retry does not fix.
    #[error("{message}")]
    Permanent {
        /// The C# exception text.
        message: String,
    },
    /// A failure that a retry can fix.
    #[error("{message}")]
    Transient {
        /// The C# exception text.
        message: String,
    },
}

/// A C# batch object as an erased batch. It records the methods of the object
/// when the factory makes it, so [`DynBatch::methods`] runs no C# code.
struct CsBatch {
    object: Arc<dyn BatchObject>,
    methods: BatchMethods,
}

/// A C# factory as an erased factory.
struct CsFactory(Arc<dyn BatchFactory>);

impl From<BatchMethod> for BatchMethods {
    fn from(method: BatchMethod) -> Self {
        match method {
            BatchMethod::PreFlush => Self::PRE_FLUSH,
            BatchMethod::PostFlush => Self::POST_FLUSH,
            BatchMethod::Abort => Self::ABORT,
            BatchMethod::Size => Self::SIZE,
            BatchMethod::Merge => Self::MERGE,
        }
    }
}

impl From<NativeBatch> for CsBatch {
    fn from(made: NativeBatch) -> Self {
        Self {
            object: made.object,
            methods: method_set(made.methods),
        }
    }
}

/// Converts the host values. Prosody checks every rule of the definition.
impl TryFrom<NativeBatchDefinition> for ErasedDefinition {
    type Error = FfiError;

    fn try_from(definition: NativeBatchDefinition) -> Result<Self, FfiError> {
        let limit = |value: Option<u64>, option: &str| {
            value
                .map(usize::try_from)
                .transpose()
                .map_err(|error| FfiError::InvalidArgument(format!("{option}: {error}")))
        };
        let max_size = limit(definition.max_size, OPTION_KEYS[1])?;
        let max_messages = limit(definition.max_messages, OPTION_KEYS[2])?;

        Self::new(
            &definition.name,
            Box::new(CsFactory(definition.factory)),
            definition.class.map(method_set),
            definition.keys,
            definition.max_wait,
            max_size,
            max_messages,
        )
        .map_err(|error| FfiError::InvalidArgument(format!("batch {}: {error}", definition.name)))
    }
}

impl From<uniffi::UnexpectedUniFFICallbackError> for BatchError {
    fn from(error: uniffi::UnexpectedUniFFICallbackError) -> Self {
        Self::Transient {
            message: error.reason,
        }
    }
}

impl From<BatchError> for ErasedBatchError {
    fn from(error: BatchError) -> Self {
        let category = match error {
            BatchError::Permanent { .. } => ErasedCategory::Permanent,
            BatchError::Transient { .. } => ErasedCategory::Transient,
        };
        Self::Method {
            category,
            source: Box::new(error),
        }
    }
}

impl DynBatch for CsBatch {
    fn methods(&self) -> BatchMethods {
        self.methods
    }

    fn flush<'a>(
        &'a self,
        cancel: CancelSignal<'a>,
    ) -> BoxFuture<'a, Result<(), ErasedBatchError>> {
        Box::pin(relay_cancel(cancel, |signal| self.object.flush(signal)))
    }

    fn pre_flush<'a>(
        &'a self,
        cancel: CancelSignal<'a>,
    ) -> BoxFuture<'a, Result<(), ErasedBatchError>> {
        Box::pin(relay_cancel(cancel, |signal| self.object.pre_flush(signal)))
    }

    fn size(&self) -> BoxFuture<'static, Result<usize, ErasedBatchError>> {
        let object = Arc::clone(&self.object);
        Box::pin(async move {
            let size = object.size().await?;
            usize::try_from(size).map_err(|error| {
                BatchError::Transient {
                    message: format!("the batch size does not fit in memory: {error}"),
                }
                .into()
            })
        })
    }

    fn merge<'a>(&'a self, other: &'a dyn DynBatch) -> BoxFuture<'a, Result<(), ErasedBatchError>> {
        let other: &dyn Any = other;
        let other = other
            .downcast_ref::<Self>()
            .map(|other| Arc::clone(&other.object));
        Box::pin(async move {
            let other = other.ok_or_else(|| BatchError::Transient {
                message: "the merged batch object is not a C# object".to_owned(),
            })?;
            Ok(self.object.merge(other).await?)
        })
    }

    fn post_flush(&self) -> BoxFuture<'static, Result<(), ErasedBatchError>> {
        let object = Arc::clone(&self.object);
        Box::pin(async move { Ok(object.post_flush().await?) })
    }

    fn abort(&self) -> BoxFuture<'static, Result<(), ErasedBatchError>> {
        let object = Arc::clone(&self.object);
        Box::pin(async move { Ok(object.abort().await?) })
    }
}

impl DynFactory for CsFactory {
    fn make(&self) -> BoxFuture<'static, Result<Box<dyn DynBatch>, ErasedBatchError>> {
        let factory = Arc::clone(&self.0);
        Box::pin(async move {
            let signal = Arc::new(CancellationSignal::new());
            let _release = signal.drop_guard();
            let made = factory.make(Arc::clone(&signal)).await?;
            Ok(Box::new(CsBatch::from(made)) as Box<dyn DynBatch>)
        })
    }
}

/// Returns `flush` and the optional `methods`.
fn method_set(methods: Vec<BatchMethod>) -> BatchMethods {
    methods
        .into_iter()
        .fold(BatchMethods::FLUSH, |set, method| set | method.into())
}

/// Runs a C# method with a signal of its own, and fires that signal when
/// `cancel` fires. The signal also fires when the call ends, so the C# wait
/// for it always ends.
async fn relay_cancel<F, C>(cancel: CancelSignal<'_>, method: F) -> Result<(), ErasedBatchError>
where
    F: FnOnce(Arc<CancellationSignal>) -> C,
    C: Future<Output = Result<(), BatchError>>,
{
    let signal = Arc::new(CancellationSignal::new());
    let _release = signal.drop_guard();
    let mut call = pin!(method(Arc::clone(&signal)));

    select! {
        biased;
        result = &mut call => return Ok(result?),
        () = cancel.on_cancel() => signal.cancel(),
    }
    Ok(call.await?)
}
