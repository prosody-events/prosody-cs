using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Prosody.Batches;
using Prosody.Infrastructure;
using Prosody.State;

namespace Prosody.Messaging;

// This file owns the members that hold sends and excises, commit the attempt, and lease batch objects.

public sealed partial class ProsodyContext
{
    /// <summary>The send options for a send without metadata overrides.</summary>
    private static readonly SendOptions NoOverrides = new();

    /// <summary>
    /// Holds a message until the next <see cref="CommitAsync"/> or the end of the attempt, and serializes
    /// <paramref name="payload"/> with the client's <see cref="JsonSerializerOptions"/>. A failed attempt
    /// sends nothing.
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
    /// of the attempt. A failed attempt sends nothing.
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
    /// Saves the attempt so far: flushes the held sends and the batch objects, and saves the keyed state.
    /// A later failure of the attempt does not undo this work.
    /// </summary>
    /// <exception cref="TransientStateException">
    /// The call runs inside the scope of a <see cref="BatchLease{T}"/>. Dispose the lease first.
    /// </exception>
    /// <exception cref="StateException">The commit failed. The subclass gives the category.</exception>
    public Task CommitAsync()
    {
        LeaseMark.CheckCommit();
        var carrier = StateInterop.CreateCarrier();
        return NativeErrors.RunAsync(() => _native.Commit(carrier));
    }

    /// <summary>
    /// Leases the attempt's object of <paramref name="definition"/>. The first lease in an attempt makes
    /// the object, and later leases get the same object until a commit flushes it.
    /// </summary>
    /// <typeparam name="T">The type of the batch object.</typeparam>
    /// <param name="definition">A definition that the subscription registered.</param>
    /// <returns>The lease. Dispose it when the scope ends.</returns>
    /// <remarks>
    /// Call this method in the method that disposes the lease, not in an async helper method. The context
    /// cannot see a lease that an async helper returns, so a commit in its scope waits until the handler
    /// times out.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="definition"/> is <see langword="null"/>.</exception>
    /// <exception cref="TransientStateException">
    /// The subscription did not register <paramref name="definition"/>, or the call runs inside a lease of
    /// the same definition.
    /// </exception>
    /// <exception cref="StateException">The factory or the lease failed. The subclass gives the category.</exception>
    public Task<BatchLease<T>> BatchAsync<T>(BatchDefinition<T> definition)
        where T : class, IBatch
    {
        ArgumentNullException.ThrowIfNull(definition);
        var index = Array.IndexOf(_batches, definition);
        if (index < 0)
        {
            throw new TransientStateException(
                $"The subscription did not register batch {definition.Name}. Pass the definition to SubscribeAsync."
            );
        }

        // Enter the mark here, outside an async method, so that it reaches the caller's flow.
        var mark = LeaseMark.Enter(definition);
        return LeaseAsync<T>((uint)index, mark);
    }

    private async Task<BatchLease<T>> LeaseAsync<T>(uint index, LeaseMark mark)
        where T : class, IBatch
    {
        try
        {
            var native = await NativeErrors.RunAsync(() => _native.Batch(index)).ConfigureAwait(false);
            return new BatchLease<T>(native, mark);
        }
        catch
        {
            mark.Release();
            throw;
        }
    }

    private JsonSerializerOptions JsonOptions =>
        _jsonOptions ?? throw new InvalidOperationException("Sends are not available on this context.");
}
