using Prosody.Errors;
using Prosody.Infrastructure;

namespace Prosody.Batches;

/// <summary>
/// Runs the C# methods of batch objects for Prosody. Each failure crosses the boundary as a native batch
/// error with its category: an <see cref="IPermanentError"/> is permanent, and every other exception is
/// transient.
/// </summary>
internal static class BatchCalls
{
    /// <summary>Runs <paramref name="method"/> with a token that fires when <paramref name="cancel"/> fires.</summary>
    internal static async Task<TResult> RunAsync<TResult>(
        Native.CancellationSignal cancel,
        Func<CancellationToken, Task<TResult>> method
    )
    {
        using var cts = new CancellationTokenSource();
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
#pragma warning disable CA2025 // CTS outlives the monitor: finally awaits the monitor before the using scope disposes the CTS
        Task monitor = EventHandlerBridge.BridgeCancellationAsync(cancel.OnCancel, cts, done.Task);
#pragma warning restore CA2025

        try
        {
            return await RunAsync(() => method(cts.Token)).ConfigureAwait(false);
        }
        finally
        {
            done.TrySetResult();
            await monitor.ConfigureAwait(false);
        }
    }

    /// <summary>Runs <paramref name="method"/> with a token that fires when <paramref name="cancel"/> fires.</summary>
    internal static Task RunAsync(Native.CancellationSignal cancel, Func<CancellationToken, Task> method) =>
        RunAsync(
            cancel,
            async token =>
            {
                await method(token).ConfigureAwait(false);
                return true;
            }
        );

    /// <summary>Runs <paramref name="method"/> and classifies its failure.</summary>
    internal static async Task<TResult> RunAsync<TResult>(Func<Task<TResult>> method)
    {
        try
        {
            return await method().ConfigureAwait(false);
        }
#pragma warning disable CA1031 // FFI boundary: every exception of a batch method crosses to Rust with its category
        catch (Exception error) when (error is not Native.BatchException)
        {
            throw Classify(error);
        }
#pragma warning restore CA1031
    }

    /// <summary>Runs <paramref name="method"/> and classifies its failure.</summary>
    internal static Task RunAsync(Func<Task> method) =>
        RunAsync(async () =>
        {
            await method().ConfigureAwait(false);
            return true;
        });

    /// <summary>Returns the native error of <paramref name="error"/>, with its category.</summary>
    internal static Native.BatchException Classify(Exception error) =>
        error is IPermanentError
            ? new Native.BatchException.Permanent(error.ToString())
            : new Native.BatchException.Transient(error.ToString());
}
