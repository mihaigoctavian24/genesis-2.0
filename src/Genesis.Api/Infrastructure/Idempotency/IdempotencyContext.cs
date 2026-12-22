namespace Genesis.Api.Infrastructure.Idempotency;

/// <summary>
/// The idempotency key of the request being served, kept in <c>HttpContext.Items</c> by the filter. A JSON request carries its
/// hash from the start; a multipart request carries none until the endpoint has read the upload and calls <see cref="ForMultipart"/>
/// (through <see cref="IdempotencyFilter.ApplyMultipartAsync"/>), because the filter must not hash the raw multipart body.
/// </summary>
/// <param name="UserId">The caller; keys are private to a user.</param>
/// <param name="Key">The value of the <c>Idempotency-Key</c> header.</param>
/// <param name="Method">The request method.</param>
/// <param name="Path">The request path with its query string.</param>
/// <param name="RequestHash">The fingerprint of the request; null while a multipart request has not been hashed yet.</param>
public sealed record IdempotencyContext(Guid UserId, string Key, string Method, string Path, byte[]? RequestHash)
{
    internal const string ItemKey = "Genesis.Idempotency";

    /// <summary>The context of the current request, or null when the caller sent no <c>Idempotency-Key</c>.</summary>
    public static IdempotencyContext? From(HttpContext http)
    {
        ArgumentNullException.ThrowIfNull(http);
        return http.Items.TryGetValue(ItemKey, out var value) ? value as IdempotencyContext : null;
    }

    /// <summary>This context with the fingerprint of a multipart request: the SHA-256 of the file and the form fields.</summary>
    public IdempotencyContext ForMultipart(ReadOnlySpan<byte> fileSha256, IEnumerable<KeyValuePair<string, string>> fields) =>
        this with { RequestHash = RequestHasher.HashMultipart(Method, Path, fileSha256, fields) };
}
