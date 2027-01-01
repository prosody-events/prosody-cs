using Prosody.Infrastructure;
using Prosody.Native;
namespace Prosody.Tests.Unit;

public sealed class ClassifierTrial
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ClassifierCannotOverridePreCancellation(bool cancelled)
    {
        int calls = 0;
        var pending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var result = await EventHandlerBridge.InvokeHandlerAsync(
            _ => { Interlocked.Increment(ref calls); return Task.FromResult("null"u8.ToArray()); },
            error => error is OperationCanceledException,
            () => cancelled ? Task.CompletedTask : pending.Task,
            new(), "classifier-probe"
        ).WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        pending.TrySetResult();
        Assert.Multiple(
            () => Assert.Equal(cancelled ? 0 : 1, calls),
            () => Assert.Equal(cancelled ? HandlerResultCode.TransientError : HandlerResultCode.Success, result.Code)
        );
    }
}
