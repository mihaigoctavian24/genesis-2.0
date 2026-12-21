using Genesis.ArchitectureTests.Rules;

namespace Genesis.ArchitectureTests;

public class CommitmentOwnershipTests
{
    [Fact]
    public void NoTypeOutsideBookingsReferencesTheCommitmentEntityOrItsContext()
    {
        var violations = CommitmentOwnershipRule.CheckTypes(typeof(Genesis.Api.Modules.Identity.Public.IdentityModule).Assembly);
        violations.Should().BeEmpty("only Bookings owns commitment; violations: {0}", string.Join("; ", violations));
    }

    [Theory]
    [InlineData("Genesis.Api")]
    [InlineData("Genesis.Worker")]
    public void NoSourceOutsideBookingsNamesTheCommitmentTableInSql(string project)
    {
        var violations = CommitmentOwnershipRule.CheckSql(SolutionPaths.Src(project));
        violations.Should().BeEmpty("commitment is read and written only through module Bookings; violations: {0}", string.Join("; ", violations));
    }

    [Fact]
    public void TheBookingsLedgerDoesNameTheTable()
    {
        // Guards the scan's own premise: the SQL it forbids elsewhere really lives in Bookings.
        var bookings = Path.Combine(SolutionPaths.Src("Genesis.Api"), "Modules", "Bookings", "Application", "LedgerTransaction.cs");
        File.ReadAllText(bookings).Should().Contain("genesis.commitment");
    }
}
