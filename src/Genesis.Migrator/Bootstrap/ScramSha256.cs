using System.Security.Cryptography;
using System.Text;

namespace Genesis.Migrator.Bootstrap;

/// <summary>
/// Builds a PostgreSQL SCRAM-SHA-256 password verifier on the client (RFC 5802, RFC 7677), so <c>ALTER ROLE ... PASSWORD</c>
/// carries only the verifier: the plaintext never reaches the server, its statement log or its error log.
/// Format: <c>SCRAM-SHA-256$&lt;iterations&gt;:&lt;salt&gt;$&lt;StoredKey&gt;:&lt;ServerKey&gt;</c>, all parts in base64.
/// </summary>
public static class ScramSha256
{
    /// <summary>PostgreSQL's default iteration count (scram_iterations).</summary>
    public const int DefaultIterations = 4096;

    private const int SaltLength = 16;
    private const int KeyLength = 32;

    /// <summary>A verifier for <paramref name="password"/> with a fresh random 16-byte salt.</summary>
    public static string CreateVerifier(string password, int iterations = DefaultIterations) =>
        CreateVerifier(password, RandomNumberGenerator.GetBytes(SaltLength), iterations);

    /// <summary>A verifier for <paramref name="password"/> with the given salt (deterministic; for tests).</summary>
    public static string CreateVerifier(string password, byte[] salt, int iterations = DefaultIterations)
    {
        ArgumentException.ThrowIfNullOrEmpty(password);
        ArgumentNullException.ThrowIfNull(salt);
        ArgumentOutOfRangeException.ThrowIfLessThan(iterations, 1);

        // PostgreSQL normalises the password with SASLprep before hashing, except for pure ASCII input, which it uses
        // unchanged. Only ASCII passwords are accepted here, so client and server hash the same bytes without a
        // client-side SASLprep implementation.
        if (!Ascii.IsValid(password))
        {
            throw new InvalidOperationException("Role passwords must be ASCII.");
        }

        var salted = Rfc2898DeriveBytes.Pbkdf2(Encoding.ASCII.GetBytes(password), salt, iterations, HashAlgorithmName.SHA256, KeyLength);
        var clientKey = HMACSHA256.HashData(salted, "Client Key"u8);
        var storedKey = SHA256.HashData(clientKey);
        var serverKey = HMACSHA256.HashData(salted, "Server Key"u8);
        CryptographicOperations.ZeroMemory(salted);
        CryptographicOperations.ZeroMemory(clientKey);

        return $"SCRAM-SHA-256${iterations}:{Convert.ToBase64String(salt)}${Convert.ToBase64String(storedKey)}:{Convert.ToBase64String(serverKey)}";
    }
}
