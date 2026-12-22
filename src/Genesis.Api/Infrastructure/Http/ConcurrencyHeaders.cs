using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Net.Http.Headers;

namespace Genesis.Api.Infrastructure.Http;

/// <summary>The outcome of checking a request's <c>If-Match</c> against the current entity tag.</summary>
internal enum PreconditionOutcome
{
    /// <summary>The request carries no <c>If-Match</c> (428).</summary>
    Missing,

    /// <summary>The request carries an <c>If-Match</c> that is not a valid entity-tag list, such as an unquoted tag (400).</summary>
    Malformed,

    /// <summary>Every listed tag is weak or names another version (412).</summary>
    Mismatch,

    /// <summary>One of the listed tags equals the current one, or the header is <c>*</c>.</summary>
    Match,
}

/// <summary>Strong entity tags and <c>If-Match</c> evaluation for optimistic concurrency on <c>xmin</c> row versions.</summary>
internal static class ConcurrencyHeaders
{
    /// <summary>
    /// The tag of one row: its identifier and its <c>xmin</c>, in quotes. Rows written in one transaction share the
    /// <c>xmin</c>; the identifier keeps their tags apart, so a tag sent to the wrong resource never matches.
    /// </summary>
    public static string ForRow(Guid id, uint xmin) => $"\"{id:N}.{xmin}\"";

    /// <summary>
    /// The tag of a collection: base64url (unpadded) SHA-256 over the <paramref name="scope"/> (the owning resource, such
    /// as the semester id) followed by the <c>key|version</c> lines sorted ordinally, quoted. Independent of input order;
    /// changes when a member is added, removed or re-versioned, and differs between owners even for equal or empty members.
    /// </summary>
    public static string ForCollection(string scope, IEnumerable<(string Key, uint Version)> members)
    {
        ArgumentNullException.ThrowIfNull(scope);
        var lines = members.Select(member => $"{member.Key}|{member.Version}").ToList();
        lines.Sort(StringComparer.Ordinal);
        lines.Insert(0, scope);
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', lines)));
        return $"\"{Base64Url.EncodeToString(hash)}\"";
    }

    /// <summary>
    /// Compares the request's <c>If-Match</c> with <paramref name="currentTag"/>, the tag of a resource that exists (RFC 9110
    /// §13.1.1): <c>*</c> matches it, a strong tag matches when equal, and a weak tag never matches (the comparison is
    /// strong). A header that is present but does not parse as an entity-tag list is <see cref="PreconditionOutcome.Malformed"/>,
    /// not missing, so a client that sent one learns that its header was wrong.
    /// </summary>
    public static PreconditionOutcome Evaluate(HttpRequest request, string currentTag)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!request.Headers.TryGetValue(HeaderNames.IfMatch, out var values))
        {
            return PreconditionOutcome.Missing;
        }

        if (!EntityTagHeaderValue.TryParseStrictList(values, out var tags) || tags.Count == 0)
        {
            return PreconditionOutcome.Malformed;
        }

        return tags.Any(tag => tag.Equals(EntityTagHeaderValue.Any)
                               || (!tag.IsWeak && string.Equals(tag.Tag.Value, currentTag, StringComparison.Ordinal)))
            ? PreconditionOutcome.Match
            : PreconditionOutcome.Mismatch;
    }

    /// <summary>
    /// Whether the request's <c>If-None-Match</c> names <paramref name="currentTag"/> (RFC 9110 §13.1.2): the comparison is weak,
    /// so a <c>W/</c> prefix is ignored, and <c>*</c> matches. An absent or malformed header never matches (it is ignored,
    /// not refused), so the client simply gets the full response.
    /// </summary>
    public static bool NotModified(HttpRequest request, string currentTag)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!request.Headers.TryGetValue(HeaderNames.IfNoneMatch, out var values)
            || !EntityTagHeaderValue.TryParseStrictList(values, out var tags))
        {
            return false;
        }

        return tags.Any(tag => tag.Equals(EntityTagHeaderValue.Any)
                               || string.Equals(tag.Tag.Value, currentTag, StringComparison.Ordinal));
    }

    /// <summary>The caching of a read that carries an entity tag (P09 §2, ADR-0015): only the caller's own cache, revalidated every time.</summary>
    public const string RevalidateCacheControl = "private, no-cache";

    /// <summary>The <c>304</c> answer to a matching <c>If-None-Match</c>: no body, and the same tag and caching headers as the <c>200</c>.</summary>
    public static IResult NotModifiedResult(HttpResponse response, string tag)
    {
        ArgumentNullException.ThrowIfNull(response);
        response.Headers.ETag = tag;
        response.Headers.CacheControl = RevalidateCacheControl;
        response.Headers.Vary = HeaderNames.Authorization;
        return TypedResults.StatusCode(StatusCodes.Status304NotModified);
    }

    /// <summary>
    /// Sets the <c>ETag</c>. On a read (<c>GET</c>/<c>HEAD</c>) it also sets <c>Cache-Control: private, no-cache</c> and
    /// <c>Vary: Authorization</c>, so the <c>200</c> and the <c>304</c> carry the same caching headers (RFC 9110 §15.4.5); a
    /// write keeps the <c>no-store</c> every other API response carries.
    /// </summary>
    public static void SetETag(HttpResponse response, string tag)
    {
        ArgumentNullException.ThrowIfNull(response);
        response.Headers.ETag = tag;
        if (HttpMethods.IsGet(response.HttpContext.Request.Method) || HttpMethods.IsHead(response.HttpContext.Request.Method))
        {
            response.Headers.CacheControl = RevalidateCacheControl;
            response.Headers.Vary = HeaderNames.Authorization;
        }
    }
}
