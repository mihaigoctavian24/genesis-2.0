using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Genesis.Api.Tests.Infrastructure;

/// <summary>An in-process OIDC issuer: generates signing keys, publishes their public JWKS and mints tokens.</summary>
public sealed class TestIssuer : IDisposable
{
    public const string DefaultIssuer = "https://test-issuer.local/auth/v1";
    public const string DefaultAudience = "authenticated";

    private readonly List<(SecurityKey Key, string Kid, string Alg, JsonElement Jwk)> _keys = [];

    public TestIssuer(string issuer = DefaultIssuer)
    {
        Issuer = issuer;
        EcKid = AddEcKey();
        RsaKid = AddRsaKey();
    }

    public string Issuer { get; }

    public string JwksUrl => $"{Issuer}/.well-known/jwks.json";

    public string EcKid { get; }

    public string RsaKid { get; }

    /// <summary>The public key set, as an identity provider serves it.</summary>
    public string Jwks
    {
        get
        {
            lock (_keys)
            {
                return JsonSerializer.Serialize(new { keys = _keys.Select(k => k.Jwk).ToArray() });
            }
        }
    }

    /// <summary>Adds a new signing key and returns its kid, as after a key rotation at the provider.</summary>
    public string RotateKey(string algorithm = SecurityAlgorithms.EcdsaSha256) =>
        algorithm == SecurityAlgorithms.RsaSha256 ? AddRsaKey() : AddEcKey();

    public string CreateToken(
        string? subject = null,
        string? issuer = null,
        string? audience = DefaultAudience,
        TimeSpan? expiresIn = null,
        TimeSpan? notBeforeIn = null,
        string algorithm = SecurityAlgorithms.EcdsaSha256,
        string? kid = null,
        bool omitKid = false,
        IReadOnlyDictionary<string, object>? extraClaims = null)
    {
        var now = DateTime.UtcNow;
        var notBefore = now + (notBeforeIn ?? TimeSpan.FromMinutes(-5));
        var expires = now + (expiresIn ?? TimeSpan.FromHours(1));
        if (expires <= notBefore)
        {
            notBefore = expires - TimeSpan.FromHours(1);
        }

        var entry = _keys.Last(k => k.Alg == algorithm);
        var key = entry.Key;
        if (omitKid)
        {
            key = algorithm == SecurityAlgorithms.EcdsaSha256
                ? new ECDsaSecurityKey(((ECDsaSecurityKey)entry.Key).ECDsa)
                : new RsaSecurityKey(((RsaSecurityKey)entry.Key).Rsa);
        }
        else if (kid is not null)
        {
            key = algorithm == SecurityAlgorithms.EcdsaSha256
                ? new ECDsaSecurityKey(((ECDsaSecurityKey)entry.Key).ECDsa) { KeyId = kid }
                : new RsaSecurityKey(((RsaSecurityKey)entry.Key).Rsa) { KeyId = kid };
        }

        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = issuer ?? Issuer,
            Audience = audience,
            NotBefore = notBefore,
            Expires = expires,
            Claims = new Dictionary<string, object>(extraClaims ?? new Dictionary<string, object>())
            {
                ["sub"] = subject ?? Guid.NewGuid().ToString(),
            },
            SigningCredentials = new SigningCredentials(key, algorithm),
        };

        return new JsonWebTokenHandler().CreateToken(descriptor);
    }

    /// <summary>
    /// Swaps the subject for another valid UUID and keeps the original signature: the token stays well formed
    /// in every other respect, so only signature verification can reject it.
    /// </summary>
    public static string Tamper(string token)
    {
        var parts = token.Split('.');
        var payload = Encoding.UTF8.GetString(Base64UrlEncoder.DecodeBytes(parts[1]));
        var subject = new JsonWebToken(token).Subject;
        var tampered = payload.Replace(subject, Guid.NewGuid().ToString(), StringComparison.Ordinal);
        if (tampered == payload)
        {
            throw new InvalidOperationException("The token has no subject to tamper with.");
        }

        parts[1] = Base64UrlEncoder.Encode(tampered);
        return string.Join('.', parts);
    }

    /// <summary>An HS256 token signed with the public RSA modulus as the secret (algorithm confusion attempt).</summary>
    public string CreateHs256ConfusionToken()
    {
        var rsa = _keys.Last(k => k.Alg == SecurityAlgorithms.RsaSha256);
        var secret = Base64UrlEncoder.DecodeBytes(rsa.Jwk.GetProperty("n").GetString());
        var signingInput = HandBuilt("HS256", rsa.Kid);
        using var hmac = new HMACSHA256(secret);
        var signature = Base64UrlEncoder.Encode(hmac.ComputeHash(Encoding.UTF8.GetBytes(signingInput)));
        return $"{signingInput}.{signature}";
    }

    /// <summary>An unsigned token with <c>alg: none</c>.</summary>
    public string CreateNoneToken() => $"{HandBuilt("none", EcKid)}.";

    public void Dispose()
    {
        foreach (var entry in _keys)
        {
            (entry.Key as ECDsaSecurityKey)?.ECDsa.Dispose();
            (entry.Key as RsaSecurityKey)?.Rsa.Dispose();
        }
    }

    private string HandBuilt(string algorithm, string kid)
    {
        var now = DateTimeOffset.UtcNow;
        var header = JsonSerializer.Serialize(new { alg = algorithm, typ = "JWT", kid });
        var payload = JsonSerializer.Serialize(new
        {
            iss = Issuer,
            aud = DefaultAudience,
            sub = Guid.NewGuid().ToString(),
            nbf = now.AddMinutes(-5).ToUnixTimeSeconds(),
            exp = now.AddHours(1).ToUnixTimeSeconds(),
        });
        return $"{Base64UrlEncoder.Encode(header)}.{Base64UrlEncoder.Encode(payload)}";
    }

    private string AddEcKey()
    {
        var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var kid = Guid.NewGuid().ToString("N");
        var p = ecdsa.ExportParameters(false);
        var jwk = JsonSerializer.SerializeToElement(new
        {
            kty = "EC",
            crv = "P-256",
            use = "sig",
            alg = SecurityAlgorithms.EcdsaSha256,
            kid,
            x = Base64UrlEncoder.Encode(p.Q.X),
            y = Base64UrlEncoder.Encode(p.Q.Y),
        });
        lock (_keys)
        {
            _keys.Add((new ECDsaSecurityKey(ecdsa) { KeyId = kid }, kid, SecurityAlgorithms.EcdsaSha256, jwk));
        }

        return kid;
    }

    private string AddRsaKey()
    {
        var rsa = RSA.Create(2048);
        var kid = Guid.NewGuid().ToString("N");
        var p = rsa.ExportParameters(false);
        var jwk = JsonSerializer.SerializeToElement(new
        {
            kty = "RSA",
            use = "sig",
            alg = SecurityAlgorithms.RsaSha256,
            kid,
            n = Base64UrlEncoder.Encode(p.Modulus),
            e = Base64UrlEncoder.Encode(p.Exponent),
        });
        lock (_keys)
        {
            _keys.Add((new RsaSecurityKey(rsa) { KeyId = kid }, kid, SecurityAlgorithms.RsaSha256, jwk));
        }

        return kid;
    }
}
