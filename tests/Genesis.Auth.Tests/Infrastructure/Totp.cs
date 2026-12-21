using System.Globalization;
using System.Security.Cryptography;

namespace Genesis.Auth.Tests.Infrastructure;

/// <summary>RFC 6238 time-based one-time passwords (HMAC-SHA1, 30-second step, 6 digits) from a Base32 secret, as authenticator apps compute them.</summary>
public static class Totp
{
    public const int StepSeconds = 30;

    /// <summary>The number of the 30-second step <paramref name="at"/> falls in.</summary>
    public static long StepOf(DateTimeOffset at) => at.ToUnixTimeSeconds() / StepSeconds;

    /// <summary>The six-digit code of <paramref name="base32Secret"/> for the step containing <paramref name="at"/>.</summary>
    public static string Generate(string base32Secret, DateTimeOffset at) => GenerateForStep(base32Secret, StepOf(at));

    /// <summary>The six-digit code of <paramref name="base32Secret"/> for the given step number.</summary>
    // RFC 6238 defines the authenticator code with HMAC-SHA1; the identity provider verifies exactly that, so the test must compute it.
#pragma warning disable CA5350
    public static string GenerateForStep(string base32Secret, long step)
    {
        var key = DecodeBase32(base32Secret);
        var counter = BitConverter.GetBytes(step);
        if (BitConverter.IsLittleEndian)
        {
            Array.Reverse(counter);
        }

        var hash = HMACSHA1.HashData(key, counter);
        var offset = hash[^1] & 0x0F;
        var binary = ((hash[offset] & 0x7F) << 24) | (hash[offset + 1] << 16) | (hash[offset + 2] << 8) | hash[offset + 3];
        return (binary % 1_000_000).ToString("D6", CultureInfo.InvariantCulture);
    }
#pragma warning restore CA5350

    /// <summary>Decodes RFC 4648 Base32 (upper case letters and 2-7), ignoring padding, spaces and case.</summary>
    public static byte[] DecodeBase32(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        var bytes = new List<byte>(value.Length * 5 / 8);
        var buffer = 0;
        var bits = 0;
        foreach (var raw in value)
        {
            if (raw is '=' or ' ')
            {
                continue;
            }

            var index = alphabet.IndexOf(char.ToUpperInvariant(raw), StringComparison.Ordinal);
            if (index < 0)
            {
                throw new FormatException($"'{raw}' is not a Base32 character.");
            }

            buffer = (buffer << 5) | index;
            bits += 5;
            if (bits >= 8)
            {
                bits -= 8;
                bytes.Add((byte)((buffer >> bits) & 0xFF));
            }
        }

        return [.. bytes];
    }
}
