using Genesis.Api.Infrastructure.Persistence;

namespace Genesis.Api.Infrastructure.Idempotency;

/// <summary>A response that an earlier request with the same key left behind.</summary>
/// <param name="RequestHash">The fingerprint of the request that produced it.</param>
/// <param name="Status">The HTTP status.</param>
/// <param name="Body">The JSON body, or null when the response had none.</param>
/// <param name="Location">The <c>Location</c> header, or null.</param>
public sealed record StoredResponse(byte[] RequestHash, int Status, string? Body, string? Location);

/// <summary>
/// Remembers the response of an idempotent operation in the operation's own transaction: the row commits with the effect
/// and disappears with a rollback, so a key is never bound to an effect that did not happen.
/// </summary>
public interface IIdempotencyStore
{
    /// <summary>The unexpired response stored for the caller's key, or null. Reads in <paramref name="scope"/>.</summary>
    Task<StoredResponse?> FindAsync(IUnitOfWorkScope scope, Guid userId, string key, CancellationToken ct);

    /// <summary>
    /// Inserts the completed response in the caller's <paramref name="scope"/>, before its <c>CommitAsync</c>. When a live row
    /// for the key exists (a concurrent request committed first) the scope is marked failed and
    /// <see cref="IdempotencyReplayException"/> is thrown; the filter then replays the committed row.
    /// </summary>
    Task CompleteAsync(IUnitOfWorkScope scope, IdempotencyContext context, int status, object? body, string? location, CancellationToken ct);
}

/// <summary>A concurrent request with the same key committed first; the request that caught this must be answered with that response.</summary>
public sealed class IdempotencyReplayException() : Exception("A request with the same Idempotency-Key was completed concurrently.");
