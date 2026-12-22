using System.Text;
using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.Http;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Infrastructure.ProblemDetails;

namespace Genesis.Api.Infrastructure.Idempotency;

/// <summary>
/// Makes an endpoint idempotent for callers that send <c>Idempotency-Key</c>; without the header the endpoint runs as usual.
/// With the header: a retry of a completed request is answered with the stored status, body and <c>Location</c> and the header
/// <c>Idempotent-Replayed: true</c>; the same key with another request is <c>422 idempotency.key_reused</c>; otherwise the endpoint
/// runs and its service stores the response through <see cref="IIdempotencyStore.CompleteAsync"/> in its own transaction.
/// </summary>
/// <remarks>
/// Two modes decide how the request is fingerprinted. A JSON endpoint is hashed here from the buffered raw body (the buffering
/// is switched on by <see cref="IdempotencySetup.UseGenesisIdempotency"/>, because a minimal API binds the body before any
/// filter runs). A multipart endpoint is hashed by the endpoint itself, which calls <see cref="ApplyMultipartAsync"/> once it has
/// the SHA-256 of the file and the form fields, because the raw multipart body differs between two sends of the same upload.
/// </remarks>
internal sealed class IdempotencyFilter : IEndpointFilter
{
    public const string HeaderName = "Idempotency-Key";

    public const string ReplayedHeaderName = "Idempotent-Replayed";

    private const int MinimumKeyLength = 8;

    private const int MaximumKeyLength = 128;

    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(next);

        var http = context.HttpContext;
        if (!http.Request.Headers.TryGetValue(HeaderName, out var values) || values.Count == 0)
        {
            return await next(context);
        }

        if (values.Count != 1 || !IsValidKey(values[0], out var key))
        {
            return ProblemResults.Problem(
                StatusCodes.Status400BadRequest,
                ErrorCodes.MalformedRequest,
                $"The {HeaderName} header must be one value of {MinimumKeyLength} to {MaximumKeyLength} printable ASCII characters.");
        }

        var caller = http.RequestServices.GetRequiredService<ICallerContext>();
        // The query string is part of the operation: the same key on the same path with another query is another request.
        var target = (http.Request.Path.Value ?? string.Empty) + http.Request.QueryString.Value;
        var pending = new IdempotencyContext(caller.UserId, key, http.Request.Method, target, null);
        if (IsMultipart(http.Request))
        {
            http.Items[IdempotencyContext.ItemKey] = pending;
        }
        else
        {
            var body = await ReadBufferedBodyAsync(http.Request, http.RequestAborted);
            var hashed = pending with { RequestHash = RequestHasher.HashJson(pending.Method, pending.Path, body) };
            http.Items[IdempotencyContext.ItemKey] = hashed;
            if (await ResolveAsync(http, hashed, http.RequestAborted) is { } early)
            {
                return early;
            }
        }

        try
        {
            return await next(context);
        }
        catch (IdempotencyReplayException)
        {
            // A concurrent request with the same key committed between our lookup and our insert; its response is the answer.
            if (IdempotencyContext.From(http) is { RequestHash: not null } current && await ResolveAsync(http, current, http.RequestAborted) is { } replay)
            {
                return replay;
            }

            throw;
        }
    }

    /// <summary>
    /// For a multipart endpoint, once the upload is read: fingerprints the request and returns the stored response (or the
    /// key-reuse problem) when the key was used before, null when the endpoint should run. Null as well when the caller sent no key.
    /// </summary>
    public static async Task<IResult?> ApplyMultipartAsync(
        HttpContext http,
        ReadOnlyMemory<byte> fileSha256,
        IEnumerable<KeyValuePair<string, string>> fields,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(http);

        if (IdempotencyContext.From(http) is not { } pending)
        {
            return null;
        }

        var hashed = pending.ForMultipart(fileSha256.Span, fields);
        http.Items[IdempotencyContext.ItemKey] = hashed;
        return await ResolveAsync(http, hashed, ct);
    }

    /// <summary>
    /// The stored response of the current request's key, when a request with the same key completed in the meantime; null when the
    /// caller sent no key, the request is not fingerprinted yet, or nothing is stored. An operation that finds its work already
    /// claimed by a concurrent request with the same key answers with this instead of a conflict.
    /// </summary>
    public static async Task<IResult?> TryReplayAsync(HttpContext http, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(http);
        return IdempotencyContext.From(http) is { RequestHash: not null } current ? await ResolveAsync(http, current, ct) : null;
    }

    internal static bool IsMultipart(HttpRequest request) =>
        request.ContentType?.StartsWith("multipart/", StringComparison.OrdinalIgnoreCase) == true;

    private static bool IsValidKey(string? value, out string key)
    {
        key = value ?? string.Empty;
        return key.Length is >= MinimumKeyLength and <= MaximumKeyLength && key.All(c => c is >= '!' and <= '~');
    }

    private static async Task<byte[]> ReadBufferedBodyAsync(HttpRequest request, CancellationToken ct)
    {
        if (!request.Body.CanSeek)
        {
            throw new InvalidOperationException($"The request body is not buffered; call {nameof(IdempotencySetup.UseGenesisIdempotency)} in the pipeline.");
        }

        request.Body.Position = 0;
        using var copy = new MemoryStream();
        await request.Body.CopyToAsync(copy, ct);
        request.Body.Position = 0;
        return copy.ToArray();
    }

    /// <summary>The response to give instead of running the endpoint, or null when the key is unused (or expired).</summary>
    private static async Task<IResult?> ResolveAsync(HttpContext http, IdempotencyContext context, CancellationToken ct)
    {
        var caller = http.RequestServices.GetRequiredService<ICallerContext>();
        var store = http.RequestServices.GetRequiredService<IIdempotencyStore>();
        var unitOfWork = http.RequestServices.GetRequiredService<IUnitOfWork>();

        StoredResponse? stored;
        await using (var scope = await unitOfWork.BeginAsync(await caller.GetRlsContextAsync(ct), ct))
        {
            stored = await store.FindAsync(scope, context.UserId, context.Key, ct);
        }

        if (stored is null)
        {
            return null;
        }

        return stored.RequestHash.AsSpan().SequenceEqual(context.RequestHash)
            ? new StoredResponseResult(stored)
            : ProblemResults.Problem(
                StatusCodes.Status422UnprocessableEntity,
                ErrorCodes.IdempotencyKeyReused,
                $"This {HeaderName} was already used for a different request.");
    }

    private sealed class StoredResponseResult(StoredResponse stored) : IResult
    {
        public async Task ExecuteAsync(HttpContext httpContext)
        {
            var response = httpContext.Response;
            response.StatusCode = stored.Status;
            response.Headers[ReplayedHeaderName] = "true";
            if (stored.Location is not null)
            {
                response.Headers.Location = stored.Location;
            }

            if (stored.Body is not null)
            {
                response.ContentType = "application/json; charset=utf-8";
                await response.WriteAsync(stored.Body, Encoding.UTF8, httpContext.RequestAborted);
            }
        }
    }
}
