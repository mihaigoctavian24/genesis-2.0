using Genesis.Api.Modules.Rules.Application;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Genesis.Api.Tests.Rules;

/// <summary>The database refusals of Rules writes become problem codes; a 409 never carries the 412 code (IN-A-02).</summary>
public sealed class RulesErrorsTests
{
    private static DbUpdateException Refusal(string sqlState) =>
        new("save failed", new PostgresException("refused", "ERROR", "ERROR", sqlState));

    [Theory]
    [InlineData("55P03")]
    [InlineData("40P01")]
    public void ABusyLockIsA409WithItsOwnCode(string sqlState)
    {
        var failure = RulesErrors.Translate<bool>(Refusal(sqlState))!.Value.Failure;

        failure.Status.Should().Be(409);
        failure.Code.Should().Be("rules.rule.busy");
    }

    [Fact]
    public void AConcurrentChangeOfTheRowIsA412WithThePreconditionCode()
    {
        var failure = RulesErrors.Translate<bool>(new DbUpdateConcurrencyException("changed"))!.Value.Failure;

        failure.Status.Should().Be(412);
        failure.Code.Should().Be("concurrency.precondition_failed");
    }
}
