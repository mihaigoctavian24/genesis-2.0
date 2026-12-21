using System.Security.Cryptography;
using System.Text;
using Genesis.Api.Infrastructure.Auth;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;

namespace Genesis.Api.Tests.Security;

/// <summary>SRS-IAM-01 and TH-04: the signature check that stands between the internet and the sign-up hook.</summary>
public sealed class StandardWebhookVerifierTests
{
    // The published Standard Webhooks test vector (standardwebhooks.com specification).
    private const string VectorSecret = "whsec_MfKQ9r8GKYqrTwjUPD8ILPZIo2LaLaSw";
    private const string VectorId = "msg_p5jXN8AQM9LWM0D4loKWxJek";
    private const string VectorTimestamp = "1614265330";
    private const string VectorBody = "{\"test\": 2432232314}";
    private const string VectorSignature = "v1,g0hM9SsE+OTPJTGt/tmIKtSyZlE3uFJELVlNIOLJ1OE=";

    private static readonly DateTimeOffset VectorTime = DateTimeOffset.FromUnixTimeSeconds(1614265330);

    private static StandardWebhookVerifier VerifierFor(string secret) =>
        new(Options.Create(new AuthHookOptions { HookSecret = secret }), TimeProvider.System);

    private static HeaderDictionary Headers(string id, string timestamp, string signature) => new()
    {
        ["Webhook-Id"] = id,
        ["WEBHOOK-TIMESTAMP"] = timestamp,
        ["webhook-signature"] = signature,
    };

    private static string Sign(string secret, string id, string timestamp, string body)
    {
        var key = Convert.FromBase64String(secret.Replace("v1,", string.Empty, StringComparison.Ordinal).Replace("whsec_", string.Empty, StringComparison.Ordinal));
        return "v1," + Convert.ToBase64String(HMACSHA256.HashData(key, Encoding.UTF8.GetBytes($"{id}.{timestamp}.{body}")));
    }

    private static string NewSecret() => "v1,whsec_" + Convert.ToBase64String(RandomNumberGenerator.GetBytes(24));

    [Fact]
    public void ThePublishedTestVectorIsValid()
    {
        var valid = VerifierFor(VectorSecret).IsValid(Headers(VectorId, VectorTimestamp, VectorSignature), Encoding.UTF8.GetBytes(VectorBody), VectorTime);

        valid.Should().BeTrue();
    }

    [Fact]
    public void TheProviderSecretFormatWithTheVersionPrefixIsAccepted()
    {
        var secret = NewSecret();
        var body = "{\"user\":{\"email\":\"a@ura.example\"}}";
        var signature = Sign(secret, "msg_1", VectorTimestamp, body);

        VerifierFor(secret).IsValid(Headers("msg_1", VectorTimestamp, signature), Encoding.UTF8.GetBytes(body), VectorTime).Should().BeTrue();
    }

    [Fact]
    public void AChangedBodyByteIsRefused()
    {
        var body = Encoding.UTF8.GetBytes(VectorBody);
        body[3] ^= 1;

        VerifierFor(VectorSecret).IsValid(Headers(VectorId, VectorTimestamp, VectorSignature), body, VectorTime).Should().BeFalse();
    }

    [Fact]
    public void AnotherSecretIsRefused()
    {
        VerifierFor(NewSecret()).IsValid(Headers(VectorId, VectorTimestamp, VectorSignature), Encoding.UTF8.GetBytes(VectorBody), VectorTime).Should().BeFalse();
    }

    [Theory]
    [InlineData(300, true)]
    [InlineData(301, false)]
    [InlineData(-300, true)]
    [InlineData(-301, false)]
    public void TheTimestampMustBeWithinFiveMinutesOfNow(int offsetSeconds, bool expected)
    {
        var valid = VerifierFor(VectorSecret).IsValid(
            Headers(VectorId, VectorTimestamp, VectorSignature),
            Encoding.UTF8.GetBytes(VectorBody),
            VectorTime.AddSeconds(offsetSeconds));

        valid.Should().Be(expected);
    }

    [Fact]
    public void OneMatchingSignatureAmongSeveralIsEnoughAndOtherVersionsAreIgnored()
    {
        var signatures = $"v2,AAAA v1,{Convert.ToBase64String(new byte[32])} {VectorSignature}";

        VerifierFor(VectorSecret).IsValid(Headers(VectorId, VectorTimestamp, signatures), Encoding.UTF8.GetBytes(VectorBody), VectorTime).Should().BeTrue();
    }

    [Theory]
    [InlineData("v2,g0hM9SsE+OTPJTGt/tmIKtSyZlE3uFJELVlNIOLJ1OE=")]
    [InlineData("v1,not base64 !!")]
    [InlineData("v1,")]
    [InlineData("")]
    public void MalformedSignaturesAreRefusedWithoutThrowing(string signature)
    {
        var valid = VerifierFor(VectorSecret).IsValid(Headers(VectorId, VectorTimestamp, signature), Encoding.UTF8.GetBytes(VectorBody), VectorTime);

        valid.Should().BeFalse();
    }

    [Theory]
    [InlineData("")]
    [InlineData("not a secret")]
    [InlineData("whsec_@@@@")]
    public void AMissingOrMalformedSecretRefusesEverything(string secret)
    {
        var verifier = VerifierFor(secret);

        verifier.IsValid(Headers(VectorId, VectorTimestamp, VectorSignature), Encoding.UTF8.GetBytes(VectorBody), VectorTime).Should().BeFalse();
        verifier.IsConfigured.Should().Be(secret.Length > 0);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("-1")]
    [InlineData("99999999999999999999")]
    public void AMalformedTimestampIsRefused(string timestamp)
    {
        VerifierFor(VectorSecret).IsValid(Headers(VectorId, timestamp, VectorSignature), Encoding.UTF8.GetBytes(VectorBody), VectorTime).Should().BeFalse();
    }

    [Fact]
    public void MissingHeadersAreRefused()
    {
        VerifierFor(VectorSecret).IsValid(new HeaderDictionary(), Encoding.UTF8.GetBytes(VectorBody), VectorTime).Should().BeFalse();
    }
}
