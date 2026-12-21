using Genesis.Api.Modules.Identity.Application;
using Npgsql;

namespace Genesis.Api.Tests.Identity;

/// <summary>The database refusals of Identity writes become problem codes, never a 500.</summary>
public sealed class IdentityErrorsTests
{
    private static Microsoft.EntityFrameworkCore.DbUpdateException Refusal(string sqlState) =>
        new Microsoft.EntityFrameworkCore.DbUpdateException("save failed", new PostgresException("refused", "ERROR", "ERROR", sqlState));

    [Theory]
    [InlineData("23514", 422, "validation.failed")]
    [InlineData("23505", 409, "identity.concurrent_change")]
    [InlineData("23503", 404, "resource.not_found")]
    public void AConstraintViolationIsTranslated(string sqlState, int status, string code)
    {
        var failure = IdentityErrors.Translate<bool>(Refusal(sqlState))!.Value.Failure;

        failure.Status.Should().Be(status);
        failure.Code.Should().Be(code);
    }

    [Fact]
    public void AnyOtherFailureStaysUnexpected() =>
        IdentityErrors.Translate<bool>(Refusal("40P01")).Should().BeNull();

    [Theory]
    [InlineData("ana@ura.example", true)]
    [InlineData("a@b@ura.example", false)]
    [InlineData("@ura.example", false)]
    [InlineData("ana@", false)]
    [InlineData("an a@ura.example", false)]
    [InlineData("an\u0007a@ura.example", false)]
    public void OnlyAnAddressWithOneAtAndNoControlCharactersIsWellFormed(string email, bool expected) =>
        EmailDomains.IsWellFormed(email).Should().Be(expected);
}
