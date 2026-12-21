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

    [Fact]
    public void OnlyBookingsOpensAScopeThatHoldsTheSemesterLock()
    {
        var violations = CommitmentOwnershipRule.CheckLedgerUnitOfWork(typeof(Genesis.Api.Modules.Identity.Public.IdentityModule).Assembly);
        violations.Should().BeEmpty("only the commitment ledger opens a lock-holding scope; violations: {0}", string.Join("; ", violations));
    }

    [Fact]
    public void TheLedgerUnitOfWorkRuleSeesTheLedgerItself()
    {
        // Guards the rule's premise: without the Bookings exemption the ledger is reported, so the type name resolves.
        var failing = CommitmentOwnershipRule.CheckTypes(
            typeof(Genesis.Api.Modules.Identity.Public.IdentityModule).Assembly,
            @"^Genesis\.Api\.Infrastructure\.Persistence(\.|$)",
            "Genesis.Api.Infrastructure.Persistence.ILedgerUnitOfWork");
        failing.Should().Contain("Genesis.Api.Modules.Bookings.Application.CommitmentLedger");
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
