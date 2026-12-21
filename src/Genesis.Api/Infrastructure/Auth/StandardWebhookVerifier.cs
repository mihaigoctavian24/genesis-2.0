using System.Buffers.Text;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;

namespace Genesis.Api.Infrastructure.Auth;

/// <summary>
/// Verifies Standard Webhooks signatures (HMAC-SHA256 over <c>{id}.{timestamp}.{body}</c>) as sent by the identity
/// provider's HTTP hooks. A call is valid only with a matching signature and a timestamp within five minutes of now.
/// </summary>
/// <remarks>
/// There is no replay protection on <c>webhook-id</c>: a captured signed call can be sent again within the five minutes.
/// That is harmless for the only hook today, which decides on the e-mail domain alone and writes nothing, and the
/// provider itself may retry a call with the same id. A future hook that writes state must make its effect idempotent
/// per <c>webhook-id</c> (for example a short-lived Redis <c>SET NX</c> on the id) before it relies on this class.
/// </remarks>
public sealed class StandardWebhookVerifier(IOptions<AuthHookOptions> options, TimeProvider clock)
{
    private const string VersionPrefix = "v1,";
    private const string SecretPrefix = "whsec_";
    private const string SignaturePrefix = VersionPrefix;
    private static readonly TimeSpan Tolerance = TimeSpan.FromSeconds(300);

    /// <summary>Whether a secret is configured; without one the hook endpoint must refuse every call.</summary>
    public bool IsConfigured => !string.IsNullOrWhiteSpace(options.Value.HookSecret);

    /// <summary>Whether the request headers and raw body carry a valid signature made with the configured secret.</summary>
    public bool IsValid(IHeaderDictionary headers, ReadOnlySpan<byte> body) => IsValid(headers, body, clock.GetUtcNow());

    /// <summary>Whether the request headers and raw body carry a valid signature at <paramref name="now"/>.</summary>
    public bool IsValid(IHeaderDictionary headers, ReadOnlySpan<byte> body, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(headers);

        if (!TryReadKey(options.Value.HookSecret, out var key))
        {
            return false;
        }

        var id = headers["webhook-id"].ToString();
        var timestamp = headers["webhook-timestamp"].ToString();
        var signatures = headers["webhook-signature"].ToString();
        if (id.Length == 0 || timestamp.Length == 0 || signatures.Length == 0)
        {
            return false;
        }

        if (!long.TryParse(timestamp, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds)
            || seconds > DateTimeOffset.MaxValue.ToUnixTimeSeconds()
            || (now - DateTimeOffset.FromUnixTimeSeconds(seconds)).Duration() > Tolerance)
        {
            return false;
        }

        var prefix = Encoding.UTF8.GetBytes($"{id}.{timestamp}.");
        var signed = new byte[prefix.Length + body.Length];
        prefix.CopyTo(signed, 0);
        body.CopyTo(signed.AsSpan(prefix.Length));
        var expected = HMACSHA256.HashData(key, signed);

        // Every candidate is compared, so the time taken does not depend on which one matches.
        var valid = false;
        Span<byte> candidate = stackalloc byte[HMACSHA256.HashSizeInBytes];
        foreach (var entry in signatures.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (entry.StartsWith(SignaturePrefix, StringComparison.Ordinal)
                && Convert.TryFromBase64String(entry[SignaturePrefix.Length..], candidate, out var written)
                && written == candidate.Length
                && CryptographicOperations.FixedTimeEquals(candidate, expected))
            {
                valid = true;
            }
        }

        return valid;
    }

    private static bool TryReadKey(string secret, out byte[] key)
    {
        key = [];
        var trimmed = secret.Trim();
        if (trimmed.StartsWith(VersionPrefix, StringComparison.Ordinal))
        {
            trimmed = trimmed[VersionPrefix.Length..];
        }

        if (!trimmed.StartsWith(SecretPrefix, StringComparison.Ordinal))
        {
            return false;
        }

        var encoded = trimmed[SecretPrefix.Length..];
        var buffer = new byte[Base64.GetMaxDecodedFromUtf8Length(encoded.Length)];
        if (!Convert.TryFromBase64String(encoded, buffer, out var written) || written == 0)
        {
            return false;
        }

        key = buffer[..written];
        return true;
    }
}
