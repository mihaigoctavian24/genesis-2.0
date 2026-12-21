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

    /// <summary>The header is weak, <c>*</c> or names another version (412).</summary>
    Mismatch,

    /// <summary>One of the listed tags equals the current one.</summary>
    Match,
}

/// <summary>Strong entity tags and <c>If-Match</c> evaluation for optimistic concurrency on <c>xmin</c> row versions.</summary>
internal static class ConcurrencyHeaders
{
    /// <summary>The tag of one row: its <c>xmin</c> in quotes.</summary>
    public static string ForRow(uint xmin) => $"\"{xmin}\"";

    /// <summary>
    /// The tag of a collection: base64url (unpadded) SHA-256 over the <c>key|version</c> lines sorted ordinally, quoted.
    /// Independent of input order; changes when a member is added, removed or re-versioned.
    /// </summary>
    public static string ForCollection(IEnumerable<(string Key, uint Version)> members)
    {
        var lines = members.Select(member => $"{member.Key}|{member.Version}").ToList();
        lines.Sort(StringComparer.Ordinal);
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', lines)));
        return $"\"{Base64Url.EncodeToString(hash)}\"";
    }

    /// <summary>Compares the request's <c>If-Match</c> with <paramref name="currentTag"/>; weak tags and <c>*</c> never match.</summary>
    public static PreconditionOutcome Evaluate(HttpRequest request, string currentTag)
    {
        if (!request.Headers.ContainsKey(HeaderNames.IfMatch))
        {
            return PreconditionOutcome.Missing;
        }

        var tags = request.GetTypedHeaders().IfMatch;
        if (tags.Count == 0)
        {
            return PreconditionOutcome.Missing;
        }

        return tags.Any(tag => tag.Tag.HasValue && !tag.IsWeak && string.Equals(tag.Tag.Value, currentTag, StringComparison.Ordinal))
            ? PreconditionOutcome.Match
            : PreconditionOutcome.Mismatch;
    }

    public static void SetETag(HttpResponse response, string tag) => response.Headers.ETag = tag;
}
