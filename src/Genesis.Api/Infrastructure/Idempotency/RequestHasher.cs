using System.Security.Cryptography;
using System.Text;

namespace Genesis.Api.Infrastructure.Idempotency;

/// <summary>
/// The fingerprint of a request for <c>Idempotency-Key</c>: the same key with the same fingerprint is a retry, with another
/// one a different request. The method and the path with its query string are part of it, so one key used on two operations is a
/// reuse.
/// </summary>
internal static class RequestHasher
{
    /// <summary>SHA-256 over the method, the path and the raw JSON body.</summary>
    public static byte[] HashJson(string method, string path, ReadOnlySpan<byte> body)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        Append(hash, "json", method, path);
        hash.AppendData(body);
        return hash.GetHashAndReset();
    }

    /// <summary>
    /// SHA-256 over the method, the path, the SHA-256 of the uploaded file and the form fields ordered by name (ordinal), never
    /// over the raw multipart body: its boundary and the order of its parts differ between two sends of the same upload.
    /// </summary>
    public static byte[] HashMultipart(string method, string path, ReadOnlySpan<byte> fileSha256, IEnumerable<KeyValuePair<string, string>> fields)
    {
        ArgumentNullException.ThrowIfNull(fields);

        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        Append(hash, "multipart", method, path);
        hash.AppendData(fileSha256);
        foreach (var field in fields.OrderBy(f => f.Key, StringComparer.Ordinal).ThenBy(f => f.Value, StringComparer.Ordinal))
        {
            hash.AppendData(Encoding.UTF8.GetBytes($"\n{field.Key}={field.Value}"));
        }

        return hash.GetHashAndReset();
    }

    private static void Append(IncrementalHash hash, string kind, string method, string path) =>
        hash.AppendData(Encoding.UTF8.GetBytes($"{kind}\n{method.ToUpperInvariant()}\n{path}\n"));
}
