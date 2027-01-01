using System.Text.Json;
using Prosody;
using Prosody.Configuration;
using Prosody.Messaging;

using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(40));
var ct = deadline.Token;
var topic = "trial-" + Guid.NewGuid().ToString("N");
var client = await ProsodyClient.CreateAsync(new ClientOptions {
    Mock = true, BootstrapServers = ["localhost:9094"],
    GroupId = topic, SourceSystem = "trial", SubscribedTopics = [topic]
});
var handler = new Gate();
await client.SubscribeAsync(handler);
await client.SendAsync(topic, "key", "first", ct);
await handler.Entered.Task.WaitAsync(ct);
var go = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
async Task Send(int i)
{
    await go.Task;
    await client.SendAsync(topic, "key", "next-" + i, ct);
}
var sends = Enumerable.Range(0, 8).Select(Send).ToArray();
go.SetResult();
await Task.WhenAll(sends).WaitAsync(ct);
var shutdown = client.ShutdownAsync();
var close = Task.WhenAll(shutdown, client.ShutdownAsync(), client.DisposeAsync().AsTask(), client.DisposeAsync().AsTask());
await Task.WhenAny(handler.Exited.Task, Task.Delay(500, ct));
handler.Release.TrySetResult();
await Task.WhenAll(close, handler.Exited.Task).WaitAsync(ct);
if (handler.Active != 0 || handler.Overlap != 0 || !ReferenceEquals(shutdown,client.ShutdownAsync()))
    throw new InvalidOperationException("lifecycle check failed");
Console.WriteLine($"PASS sends=9 entered={handler.Calls} active={handler.Active} overlap={handler.Overlap} cancelled={handler.Cancelled}");
Console.WriteLine(typeof(ProsodyClient).Assembly.Location);
foreach (var map in File.ReadLines("/proc/self/maps").Where(s=>s.Contains("librace.so"))) Console.WriteLine(map);
foreach (var line in File.ReadLines("/proc/self/maps").Where(s=>s.Contains("libprosody_ffi.so")).Take(1))
    Console.WriteLine(line);

sealed class Gate : IProsodyHandler<JsonElement>
{
    public readonly TaskCompletionSource Entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public readonly TaskCompletionSource Release = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public readonly TaskCompletionSource Exited = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public int Calls, Active, Overlap, Cancelled;
    public async Task OnMessageAsync(ProsodyContext context, Message<JsonElement> message, CancellationToken token)
    {
        Interlocked.Increment(ref Calls);
        if (Interlocked.Increment(ref Active) > 1) Interlocked.Increment(ref Overlap);
        using var registration = token.Register(() => {
            Interlocked.Increment(ref Cancelled);
            Release.TrySetResult();
        });
        Entered.TrySetResult();
        try { await Release.Task.WaitAsync(TimeSpan.FromSeconds(30)); }
        finally { Interlocked.Decrement(ref Active); Exited.TrySetResult(); }
    }
    public Task OnExciseAsync(ProsodyContext context, ExciseMessage message, CancellationToken token) => Task.CompletedTask;
    public Task OnTimerAsync(ProsodyContext context, ProsodyTimer timer, CancellationToken token) => Task.CompletedTask;
}
