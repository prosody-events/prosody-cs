use super::{Arc, Context, EventHandler, HandlerResult, HandlerResultCode, HashMap, Timer};
use crate::error::CsHandlerError;
use opentelemetry::propagation::{TextMapCompositePropagator, TextMapPropagator};
use prosody::batch::erased::ErasedHandle;
use prosody::codec::BinaryPayload;
use prosody::consumer::DemandType;
use prosody::consumer::event_context::EventContext;
use prosody::consumer::message::ConsumerMessage;
use prosody::consumer::middleware::FallibleHandler;
use prosody::high_level::{ClientHandler, JsonBinaryCodecs};
use prosody::timers::{TimerType, Trigger};
use tracing::Instrument;
use tracing_opentelemetry::OpenTelemetrySpanExt;

/// Converts a [`HandlerResult`] from C# into a Rust `Result`.
///
/// Extracts and preserves the error message from the result when mapping
/// to [`CsHandlerError`].
///
/// # Errors
///
/// Returns [`CsHandlerError::Transient`] for retriable failures.
/// Returns [`CsHandlerError::Permanent`] for non-retriable failures.
fn map_handler_result(result: HandlerResult) -> Result<BinaryPayload, CsHandlerError> {
    let error_msg = result.error_message.unwrap_or_default();

    match result.code {
        HandlerResultCode::Success => Ok(BinaryPayload::new(
            result.response,
            None::<String>,
            None::<String>,
        )),
        HandlerResultCode::TransientError => Err(CsHandlerError::Transient(error_msg)),
        HandlerResultCode::PermanentError => Err(CsHandlerError::Permanent(error_msg)),
    }
}
/// Adapter bridging C# [`EventHandler`] to prosody's [`FallibleHandler`] trait.
///
/// This struct wraps a C# event handler and handles:
/// - Distributed tracing context propagation via OpenTelemetry
/// - Conversion between prosody message types and FFI-friendly wrappers
/// - Error classification for retry logic
#[derive(Clone)]
pub(crate) struct CsHandler {
    /// C# event handler implementation receiving messages and timers.
    handler: Arc<dyn EventHandler>,
    /// OpenTelemetry propagator for distributed tracing context injection.
    propagator: Arc<TextMapCompositePropagator>,
    /// The handles of the subscription's batch definitions, in order.
    batches: Arc<[ErasedHandle]>,
}

impl CsHandler {
    pub(crate) fn new(
        handler: Arc<dyn EventHandler>,
        propagator: Arc<TextMapCompositePropagator>,
        batches: Vec<ErasedHandle>,
    ) -> Self {
        Self {
            handler,
            propagator,
            batches: batches.into(),
        }
    }

    /// Wraps the event context of one handler call for C#.
    fn context<C>(&self, context: C, demand: DemandType) -> Arc<Context>
    where
        C: EventContext<Payload = BinaryPayload>,
    {
        Arc::new(Context::new(
            context.boxed(),
            Arc::clone(&self.propagator),
            demand,
            Arc::clone(&self.batches),
        ))
    }

    fn record_args<C, P, M>(
        &self,
        context: C,
        message: ConsumerMessage<P>,
        demand: DemandType,
    ) -> (tracing::Span, Arc<Context>, Arc<M>, HashMap<String, String>)
    where
        C: EventContext<Payload = BinaryPayload>,
        M: From<ConsumerMessage<P>>,
        P: Send + Sync + 'static,
    {
        let span = message.span();
        let mut carrier = HashMap::with_capacity(2);
        self.propagator
            .inject_context(&span.context(), &mut carrier);
        (
            span,
            self.context(context, demand),
            Arc::new(message.into()),
            carrier,
        )
    }
}

/// [`FallibleHandler`] implementation that delegates to the C# handler.
///
/// Handles both message and timer events, injecting OpenTelemetry context
/// for distributed tracing continuity across the FFI boundary.
impl FallibleHandler for CsHandler {
    type Error = CsHandlerError;
    type Output = BinaryPayload;
    type Payload = BinaryPayload;

    /// Processes an incoming Kafka message by delegating to the C# handler.
    ///
    /// Injects the message's tracing span context into a carrier map that
    /// C# can use to continue the distributed trace.
    async fn on_message<C>(
        &self,
        context: C,
        message: ConsumerMessage<Self::Payload>,
        demand: DemandType,
    ) -> Result<Self::Output, Self::Error>
    where
        C: EventContext<Payload = Self::Payload>,
    {
        let (span, context, message, carrier) = self.record_args(context, message, demand);
        let _scope = context.call_scope();
        let result = self
            .handler
            .on_message(context, message, carrier)
            .instrument(span)
            .await?;

        // Map result to our error type, preserving error messages
        map_handler_result(result)
    }

    async fn on_excise<C>(
        &self,
        context: C,
        message: ConsumerMessage<()>,
        demand: DemandType,
    ) -> Result<Self::Output, Self::Error>
    where
        C: EventContext<Payload = Self::Payload>,
    {
        let (span, context, message, carrier) = self.record_args(context, message, demand);
        let _scope = context.call_scope();
        let result = self
            .handler
            .on_excise(context, message, carrier)
            .instrument(span)
            .await?;
        map_handler_result(result)
    }

    /// Processes a timer event by delegating to the C# handler.
    ///
    /// Only application timers are forwarded to C#; internal prosody timers
    /// (e.g., heartbeat, rebalance) are silently acknowledged.
    async fn on_timer<C>(
        &self,
        context: C,
        trigger: Trigger,
        demand: DemandType,
    ) -> Result<Self::Output, Self::Error>
    where
        C: EventContext<Payload = Self::Payload>,
    {
        // Only process Application timers - other types are internal to prosody
        if trigger.timer_type != TimerType::Application {
            return Ok(BinaryPayload::new(
                b"null".to_vec(),
                None::<String>,
                None::<String>,
            ));
        }

        // Get the span from the trigger for distributed tracing
        let span = trigger.span();

        // Inject span context into carrier for C#
        let mut carrier = HashMap::with_capacity(2);
        self.propagator
            .inject_context(&span.context(), &mut carrier);

        // Wrap the context and timer for C#
        let ctx = self.context(context, demand);
        let _scope = ctx.call_scope();
        let tmr = Arc::new(Timer::new(trigger));

        // Call the C# handler - it returns a result with code and optional
        // error message
        let result = self
            .handler
            .on_timer(ctx, tmr, carrier)
            .instrument(span)
            .await?;

        // Map result to our error type, preserving error messages
        map_handler_result(result)
    }

    /// Called when the handler is being shut down.
    ///
    /// No cleanup is needed. The C# handler lives as long as this value.
    async fn shutdown(self) {}
}

impl ClientHandler for CsHandler {
    type Codecs = JsonBinaryCodecs;
}
