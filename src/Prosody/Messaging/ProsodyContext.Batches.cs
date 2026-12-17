using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Prosody.Batches;
using Prosody.Infrastructure;
using Prosody.State;

namespace Prosody.Messaging;

// This file owns the members that hold sends and excises, commit the attempt, and use batch objects.

public sealed partial class ProsodyContext
{
    /// <summary>The send options for a send without metadata overrides.</summary>
    private static readonly SendOptions NoOverrides = new();

    /// <summary>
    /// Holds a message until the next <see cref="CommitAsync"/> or the end of the attempt, and serializes
    /// <paramref name="payload"/> with the client's <see cref="JsonSerializerOptions"/>. If the handler fails,
    /// Prosody drops the records that it still holds.
    /// </summary>
    /// <typeparam name="T">The type of the payload to serialize as JSON.</typeparam>
    /// <param name="topic">The topic to send to.</param>
    /// <param name="key">The message key.</param>
    /// <param name="payload">The message payload.</param>
    /// <remarks>
    /// The payload's <c>id</c> property becomes the identity of the record, as for
    /// <see cref="ProsodyClient.SendAsync{T}(string, string, T, CancellationToken)"/>. Without it, Prosody
    /// makes an identity, and a retry of the event sends the same record again.
    /// </remarks>
    /// <inheritdoc cref="Send{T}(string, string, T, JsonTypeInfo{T}, SendOptions)" path="/exception"/>
    [RequiresUnreferencedCode(
        "Resolves JsonTypeInfo<T> from the client's options resolver, which may use DefaultJsonTypeInfoResolver (reflection-based). Use the Send overload that accepts JsonTypeInfo<T> for trim-safe sends."
    )]
    [RequiresDynamicCode(
        "Resolves JsonTypeInfo<T> from the client's options resolver, which may use DefaultJsonTypeInfoResolver. Use the Send overload that accepts JsonTypeInfo<T> for trim-safe sends."
    )]
    public void Send<T>(string topic, string key, T payload) =>
        Send(topic, key, payload, StateInterop.ResolveTypeInfo<T>(JsonOptions));

    /// <summary>
    /// Holds a message until the next <see cref="CommitAsync"/> or the end of the attempt, and serializes
    /// <paramref name="payload"/> with <paramref name="typeInfo"/> (trim-safe).
    /// </summary>
    /// <typeparam name="T">The type of the payload to serialize as JSON.</typeparam>
    /// <param name="topic">The topic to send to.</param>
    /// <param name="key">The message key.</param>
    /// <param name="payload">The message payload.</param>
    /// <param name="typeInfo">Source-generated <see cref="JsonTypeInfo{T}"/> for <typeparamref name="T"/>.</param>
    /// <inheritdoc cref="Send{T}(string, string, T, JsonTypeInfo{T}, SendOptions)" path="/exception"/>
    public void Send<T>(string topic, string key, T payload, JsonTypeInfo<T> typeInfo) =>
        Send(topic, key, payload, typeInfo, NoOverrides);

    /// <summary>
    /// Holds a message until the next <see cref="CommitAsync"/> or the end of the attempt, with explicit
    /// metadata overrides (trim-safe).
    /// </summary>
    /// <typeparam name="T">The type of the payload to serialize as JSON.</typeparam>
    /// <param name="topic">The topic to send to.</param>
    /// <param name="key">The message key.</param>
    /// <param name="payload">The message payload.</param>
    /// <param name="typeInfo">Source-generated <see cref="JsonTypeInfo{T}"/> for <typeparamref name="T"/>.</param>
    /// <param name="options">Per-message overrides of the <c>id</c> and <c>type</c> metadata.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="StateException">
    /// Prosody refused the send, such as after the handler returned. The subclass gives the category.
    /// </exception>
    public void Send<T>(string topic, string key, T payload, JsonTypeInfo<T> typeInfo, SendOptions options)
    {
        ArgumentNullException.ThrowIfNull(topic);
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(typeInfo);
        ArgumentNullException.ThrowIfNull(options);

        var metadata = options.Metadata(payload, typeInfo);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(payload, typeInfo);
        var carrier = StateInterop.CreateCarrier();
        NativeErrors.Run(() => _native.Send(topic, key, metadata, bytes, carrier));
    }

    /// <summary>
    /// Holds an excise record for <paramref name="key"/> until the next <see cref="CommitAsync"/> or the end
    /// of the attempt. If the handler fails, Prosody drops the records that it still holds.
    /// </summary>
    /// <param name="topic">The topic to send to.</param>
    /// <param name="key">The key to excise.</param>
    /// <inheritdoc cref="Send{T}(string, string, T, JsonTypeInfo{T}, SendOptions)" path="/exception"/>
    public void Excise(string topic, string key)
    {
        ArgumentNullException.ThrowIfNull(topic);
        ArgumentNullException.ThrowIfNull(key);

        var carrier = StateInterop.CreateCarrier();
        NativeErrors.Run(() => _native.Excise(topic, key, carrier));
    }

    /// <summary>
    /// Sends the held records, flushes the batch objects, and saves the keyed state of the attempt so far.
    /// A later failure does not undo this work. The retry calls the handler again from the start, on the
    /// saved state, so the handler must give the same result when it runs again. Prosody still marks the
    /// message done only at the end of the attempt.
    /// </summary>
    /// <exception cref="TransientStateException">
    /// The call runs inside the body of <see cref="BatchAsync{T}"/>. Commit after the body.
    /// </exception>
    /// <exception cref="StateException">The commit failed. The subclass gives the category.</exception>
    public Task CommitAsync()
    {
        BatchScope.CheckCommit();
        var carrier = StateInterop.CreateCarrier();
        return NativeErrors.RunAsync(() => _native.Commit(carrier));
    }

    /// <summary>
    /// Runs <paramref name="body"/> with the attempt's object of <paramref name="definition"/>. The first call in an
    /// attempt makes the object, and later calls get the same object until a commit flushes it.
    /// </summary>
    /// <typeparam name="T">The type of the batch object.</typeparam>
    /// <param name="definition">A definition that the subscription registered.</param>
    /// <param name="body">
    /// Adds work to the object. Use the object only inside the body: Prosody does not flush work that is added
    /// after the body ends.
    /// </param>
    /// <remarks>
    /// A commit, the end of the attempt, and a second call for the same definition wait for the body. So inside
    /// the body, a commit or a call for the same definition fails at once. Keep the body short.
    /// </remarks>
    /// <example>
    /// <code>
    /// await context.BatchAsync(Rows, rows =&gt;
    /// {
    ///     rows.Add(message.Payload);
    ///     return Task.CompletedTask;
    /// });
    /// </code>
    /// </example>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="TransientStateException">
    /// The subscription did not register <paramref name="definition"/>, or the call runs inside the body of the
    /// same definition.
    /// </exception>
    /// <exception cref="StateException">The factory or the access failed. The subclass gives the category.</exception>
    public Task BatchAsync<T>(BatchDefinition<T> definition, Func<T, Task> body)
        where T : class, IBatch
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(body);
        var index = Array.IndexOf(_batches, definition);
        return index < 0
            ? throw new TransientStateException(
                $"The subscription did not register batch {definition.Name}. Pass the definition to SubscribeAsync."
            )
            : RunBodyAsync(definition, (uint)index, body);
    }

    /// <summary>Holds the lease and the scope of <paramref name="definition"/> while <paramref name="body"/> runs.</summary>
    /// <remarks>
    /// The scope enters the flow of this async method, so the body sees it and the caller does not. The lease
    /// ends in the <see langword="finally"/> of its <see langword="using"/>, so it cannot outlive the body.
    /// </remarks>
    private async Task RunBodyAsync<T>(BatchDefinition<T> definition, uint index, Func<T, Task> body)
        where T : class, IBatch
    {
        using var scope = BatchScope.Enter(definition);
        using var lease = await NativeErrors.RunAsync(() => _native.Batch(index)).ConfigureAwait(false);
        var cell =
            lease.Object()
            ?? throw new TransientStateException(
                $"The handler call ended before the body of batch {definition.Name} ran."
            );
        await body(((BatchCell<T>)cell).Value).ConfigureAwait(false);
    }

    private JsonSerializerOptions JsonOptions =>
        _jsonOptions ?? throw new InvalidOperationException("Sends are not available on this context.");
}
