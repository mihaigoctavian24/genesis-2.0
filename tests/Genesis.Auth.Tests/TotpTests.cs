using Genesis.Auth.Tests.Infrastructure;

namespace Genesis.Auth.Tests;

/// <summary>The authenticator-app code generator the local suite relies on, against the RFC 6238 SHA-1 test vectors. Needs no stack.</summary>
public sealed class TotpTests
{
    // ASCII "12345678901234567890" in Base32, the RFC 6238 appendix B seed for SHA-1.
    private const string RfcSecret = "GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ";

    [Theory]
    [InlineData(59L, "287082")]
    [InlineData(1111111109L, "081804")]
    [InlineData(1111111111L, "050471")]
    [InlineData(1234567890L, "005924")]
    [InlineData(2000000000L, "279037")]
    [InlineData(20000000000L, "353130")]
    public void The_code_matches_the_RFC_6238_vector_truncated_to_six_digits(long unixSeconds, string expected)
    {
        Totp.Generate(RfcSecret, DateTimeOffset.FromUnixTimeSeconds(unixSeconds)).Should().Be(expected);
    }

    [Fact]
    public void A_step_boundary_changes_the_code_and_the_step_number_matches()
    {
        var before = DateTimeOffset.FromUnixTimeSeconds(59);
        var after = DateTimeOffset.FromUnixTimeSeconds(60);

        Totp.StepOf(before).Should().Be(1);
        Totp.StepOf(after).Should().Be(2);
        Totp.Generate(RfcSecret, before).Should().NotBe(Totp.Generate(RfcSecret, after));
        Totp.GenerateForStep(RfcSecret, 1).Should().Be(Totp.Generate(RfcSecret, before));
    }

    [Fact]
    public void Base32_decoding_ignores_case_padding_and_spaces()
    {
        Totp.DecodeBase32("mfrgg===").Should().Equal("abc"u8.ToArray());
        Totp.DecodeBase32("MFRGG").Should().Equal("abc"u8.ToArray());
        Totp.DecodeBase32("MFR GG").Should().Equal("abc"u8.ToArray());
    }

    [Fact]
    public void A_character_outside_the_Base32_alphabet_is_refused()
    {
        var decode = () => Totp.DecodeBase32("MFR1G");

        decode.Should().Throw<FormatException>();
    }
}
