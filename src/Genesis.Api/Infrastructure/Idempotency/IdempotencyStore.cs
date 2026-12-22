using System.Text.Json;
using Genesis.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Genesis.Api.Infrastructure.Idempotency;

/// <summary>
/// The store works only inside the scope of the operation it belongs to and opens no unit of work of its own, so the
/// row is part of the operation's transaction.
/// </summary>
internal sealed class IdempotencyStore(IOptions<JsonOptions> json) : IIdempotencyStore
{
    internal const string Completed = "completed";

    public async Task<StoredResponse?> FindAsync(IUnitOfWorkScope scope, Guid userId, string key, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);

        await using var db = scope.CreateDbContext<IdempotencyDbContext>();

        // Expiry is judged by the database clock, the same one CompleteAsync writes it with.
        var row = await db.Requests
            .FromSql($"SELECT * FROM genesis.idempotency_request WHERE user_id = {userId} AND key = {key} AND status = {Completed} AND expires_at > now()")
            .AsNoTracking()
            .SingleOrDefaultAsync(ct);
        return row is { ResponseStatus: { } status }
            ? new StoredResponse(row.RequestHash, status, row.ResponseBody, row.ResponseLocation)
            : null;
    }

    public async Task CompleteAsync(IUnitOfWorkScope scope, IdempotencyContext context, int status, object? body, string? location, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(context);
        if (context.RequestHash is not { } hash)
        {
            throw new InvalidOperationException("The request has not been fingerprinted; a multipart endpoint must apply its hash first.");
        }

        var bodyJson = body is null ? null : JsonSerializer.Serialize(body, body.GetType(), json.Value.SerializerOptions);
        await using var db = scope.CreateDbContext<IdempotencyDbContext>();

        // A live row for the key means a concurrent request committed first; ON CONFLICT waits for that commit and then does
        // nothing, so the transaction stays healthy and the caller can still roll back cleanly. An expired row is replaced.
        var written = await db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO genesis.idempotency_request AS r
                (user_id, key, method, path, request_hash, status, response_status, response_body, response_location)
            VALUES ({context.UserId}, {context.Key}, {context.Method}, {context.Path}, {hash}, {Completed}, {(short)status}, {bodyJson}::jsonb, {location})
            ON CONFLICT (user_id, key) DO UPDATE SET
                method = EXCLUDED.method, path = EXCLUDED.path, request_hash = EXCLUDED.request_hash, status = EXCLUDED.status,
                response_status = EXCLUDED.response_status, response_body = EXCLUDED.response_body,
                response_location = EXCLUDED.response_location, created_at = now(), expires_at = now() + interval '24 hours'
            WHERE r.expires_at <= now()
            """,
            ct);
        if (written == 0)
        {
            scope.MarkFailed();
            throw new IdempotencyReplayException();
        }
    }
}
