namespace Prosody.Messaging;

/// <summary>Handles events and returns a JSON response for requests.</summary>
/// <remarks>
/// <para>Implement all three methods before you subscribe.</para>
/// <para>
/// If a delivery is already cancelled before the handler starts, Prosody can skip the handler call
/// and report the delivery as a transient error.
/// </para>
/// </remarks>
public interface IProsodyRequestHandler<TPayload, TResponse>
{
    /// <summary>Handles one message and returns its response.</summary>
    Task<TResponse> OnMessageAsync(
        ProsodyContext prosodyContext,
        Message<TPayload> message,
        CancellationToken cancellationToken
    );

    /// <summary>Handles one excise record and returns its response.</summary>
    Task<TResponse> OnExciseAsync(
        ProsodyContext prosodyContext,
        ExciseMessage message,
        CancellationToken cancellationToken
    );

    /// <summary>Handles one timer.</summary>
    Task OnTimerAsync(ProsodyContext prosodyContext, ProsodyTimer timer, CancellationToken cancellationToken);
}
