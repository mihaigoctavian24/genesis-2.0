using Genesis.ArchitectureTests.Fixtures;
using Genesis.ArchitectureTests.Rules;

namespace Genesis.ArchitectureTests;

/// <summary>Each rule is applied to planted violations to prove it is not vacuous.</summary>
public class NegativeProofTests
{
    private static readonly System.Reflection.Assembly FixturesAssembly = typeof(InfrastructureViolation).Assembly;

    [Fact]
    public void InfrastructureRuleReportsPlantedAspNetCoreDependency()
    {
        var failing = InfrastructureFreeRule.Check(FixturesAssembly, "Genesis.ArchitectureTests.Fixtures");
        failing.Should().Contain(n => n.Contains(nameof(InfrastructureViolation), StringComparison.Ordinal));
    }

    [Fact]
    public void InfrastructureRuleSeesAnAssemblyWhoseTypesUseAForeignNamespace()
    {
        // Genesis.ServiceDefaults declares its types in Microsoft.Extensions.Hosting, invisible to a namespace check.
        var api = typeof(Genesis.Api.Modules.Identity.Public.IdentityModule).Assembly;

        var failing = InfrastructureFreeRule.Check(api, banInfrastructure: false, "Genesis.Api", "Genesis.Contracts", "Genesis.Scheduling");

        failing.Should().Contain("assembly reference Genesis.ServiceDefaults");
    }

    [Fact]
    public void PackageGraphRuleReportsAspNetCoreFrameworkReferenceOfFixtures()
    {
        var hits = PackageGraphRule.Check(SolutionPaths.Tests("Genesis.ArchitectureTests.Fixtures"), InfrastructureFreeRule.InfrastructurePrefixes);
        hits.Should().Contain("framework reference Microsoft.AspNetCore.App");
    }

    [Fact]
    public void ProjectReferenceRuleReportsDisallowedReference()
    {
        var csproj = Path.Combine(SolutionPaths.Tests("Genesis.ArchitectureTests"), "Genesis.ArchitectureTests.csproj");
        ProjectReferenceRule.Check(csproj, "Genesis.Contracts").Should().Contain(["Genesis.Api", "Genesis.Worker"]);
    }

    [Fact]
    public void SignatureRuleReportsPlantedForbiddenParameterType()
    {
        var hits = SignatureRule.Check(FixturesAssembly, "Microsoft.AspNetCore");
        hits.Should().Contain(h => h.Contains(nameof(InfrastructureViolation), StringComparison.Ordinal));
    }

    private const string FixtureModules = "Genesis.ArchitectureTests.Fixtures.Modules";

    [Fact]
    public void ModuleRuleReportsUpwardAccessToNonPublicType()
    {
        var violations = ModuleBoundaryRule.Check(FixturesAssembly, FixtureModules);
        var identity = violations.Where(v => v.StartsWith(FixtureModules + ".Identity.Domain.ReachesUp", StringComparison.Ordinal)).ToList();
        identity.Should().HaveCount(2);
        identity.Should().Contain(v => v.Contains("non-Public", StringComparison.Ordinal));
        identity.Should().Contain(v => v.Contains("may not call", StringComparison.Ordinal));
    }

    [Fact]
    public void ModuleRuleReportsSidewaysAccessWithoutAllowedEdge()
    {
        var violations = ModuleBoundaryRule.Check(FixturesAssembly, FixtureModules);
        var sideways = violations.Where(v => v.StartsWith(FixtureModules + ".Spaces.Domain.ReachesSideways ", StringComparison.Ordinal)).ToList();
        sideways.Should().HaveCount(2);
        sideways.Should().Contain(v => v.Contains("non-Public", StringComparison.Ordinal));
        sideways.Should().Contain(v => v.Contains("may not call", StringComparison.Ordinal));
    }

    [Fact]
    public void ModuleRuleReportsSameLevelEdgeThatIsNotAllowedEvenThroughPublic()
    {
        var violations = ModuleBoundaryRule.Check(FixturesAssembly, FixtureModules);
        violations.Where(v => v.StartsWith(FixtureModules + ".Spaces.Domain.ReachesSidewaysPublic ", StringComparison.Ordinal))
            .Should().ContainSingle().Which.Should().Contain("Spaces (level 1) may not call Bookings (level 1)");
    }

    [Fact]
    public void ModuleRuleDoesNotReportLegalUseOfPublicNextToARootNamespaceType()
    {
        var violations = ModuleBoundaryRule.Check(FixturesAssembly, FixtureModules);
        violations.Should().NotContain(v => v.StartsWith(FixtureModules + ".Bookings.Domain.UsesSpacesPublic ", StringComparison.Ordinal));
    }

    [Fact]
    public void ModuleRuleReportsANamespaceThatOnlyLooksPublic()
    {
        var violations = ModuleBoundaryRule.Check(FixturesAssembly, FixtureModules);
        violations.Where(v => v.StartsWith(FixtureModules + ".Bookings.Domain.UsesNestedLookalike ", StringComparison.Ordinal))
            .Should().ContainSingle().Which.Should().Contain("non-Public");
    }

    [Fact]
    public void ModuleRuleReportsUnknownModule()
    {
        var violations = ModuleBoundaryRule.Check(FixturesAssembly, FixtureModules);
        violations.Should().Contain(v => v.Contains("unknown module 'Timetable'", StringComparison.Ordinal));
    }

    [Fact]
    public void CommitmentRuleReportsPlantedSqlOutsideBookings()
    {
        var hits = CommitmentOwnershipRule.CheckSql(SolutionPaths.Tests("Genesis.ArchitectureTests.Fixtures"));

        // The INSERT, the room_booking view and the ToTable mapping, each on its own line.
        hits.Should().HaveCount(3).And.OnlyContain(h => h.Contains("TouchesCommitmentTable.cs", StringComparison.Ordinal));
    }

    [Fact]
    public void CommitmentRuleReportsPlantedUseOfTheEntityOutsideBookings()
    {
        var failing = CommitmentOwnershipRule.CheckTypes(
            FixturesAssembly,
            @"^Genesis\.ArchitectureTests\.Fixtures\.Modules\.Bookings(\.|$)",
            FixtureModules + ".Bookings.Domain.Commitment");
        failing.Should().ContainSingle().Which.Should().EndWith("Timetabling.Domain.TouchesCommitmentTable");
    }

    [Fact]
    public void SemesterLockRuleReportsPlantedHandWrittenLockSql()
    {
        var hits = SemesterLockRule.CheckSql(SolutionPaths.Tests("Genesis.ArchitectureTests.Fixtures"));
        hits.Should().HaveCount(4);
        hits.Should().Contain(h => h.StartsWith("Modules/Calendar/Application/TakesTheSemesterLockByHand.cs:", StringComparison.Ordinal));
        hits.Should().Contain(h => h.StartsWith("Modules/Calendar/Application/TakesASessionLock.cs:", StringComparison.Ordinal));
        hits.Should().Contain(h => h.StartsWith("Modules/Calendar/Application/TriesTheLock.cs:", StringComparison.Ordinal));
        hits.Should().ContainSingle(h => h.StartsWith("Infrastructure/Persistence/PersistenceLocks.cs:", StringComparison.Ordinal))
            .Which.Should().EndWith(":11", "the exclusive transaction-level lock on line 9 is allowed in the persistence infrastructure");
    }

    [Fact]
    public void SemesterLockCoverageRuleReportsAPlantedWriteWithoutTheLock()
    {
        var hits = SemesterLockCoverageRule.Check(FixturesAssembly, FixtureModules + ".Calendar.Application", new HashSet<string>(StringComparer.Ordinal));
        hits.Should().Equal("ForgetsTheSemesterLock.WriteAsync");
        SemesterLockCoverageRule.Writers(FixturesAssembly, FixtureModules + ".Calendar.Application")
            .Should().Equal("ForgetsTheSemesterLock.WriteAsync", "GuardedWriter.WriteAsync");
    }

    [Fact]
    public void AuditedWriteRuleReportsPlantedSqlWrite()
    {
        var hits = AuditedWriteRule.CheckSql(SolutionPaths.Tests("Genesis.ArchitectureTests.Fixtures"), ["role_assignment"]);
        hits.Should().ContainSingle().Which.Should().Contain("BypassesTheAuditTrail.cs");
    }

    [Fact]
    public void AuditedWriteRuleReportsPlantedBulkDeleteAcrossLines()
    {
        var hits = AuditedWriteRule.CheckBulk(SolutionPaths.Tests("Genesis.ArchitectureTests.Fixtures"), ["RoleAssignments"]);
        hits.Should().ContainSingle().Which.Should().Contain("BypassesTheAuditTrail.cs");
    }

    [Fact]
    public void NestedUnitOfWorkRuleReportsAPlantedPortThatOpensItsOwnUnitOfWork()
    {
        var hits = NestedUnitOfWorkRule.Check(FixturesAssembly, FixtureModules + ".Availability.Application", new HashSet<string>(StringComparer.Ordinal));
        hits.Should().ContainSingle().Which.Should().StartWith("OpensItsOwnUnitOfWork: depends on IUnitOfWork");
        NestedUnitOfWorkRule.Check(FixturesAssembly, FixtureModules + ".Availability.Application", new HashSet<string>(StringComparer.Ordinal) { "OpensItsOwnUnitOfWork" })
            .Should().BeEmpty("an exemption silences exactly the type it names");
    }

    [Fact]
    public void NestedUnitOfWorkRuleReportsAnExemptionThatSilencesNothing()
    {
        var hits = NestedUnitOfWorkRule.Check(
            FixturesAssembly, FixtureModules + ".Availability.Application", new HashSet<string>(StringComparer.Ordinal) { "OpensItsOwnUnitOfWork", "UsesTheCallersScope" });
        hits.Should().ContainSingle().Which.Should().StartWith("UsesTheCallersScope: exempt, but");
    }

    [Fact]
    public void NestedUnitOfWorkRuleSeesAnInheritedUnitOfWorkAndAServiceLocator()
    {
        var hits = NestedUnitOfWorkRule.Check(FixturesAssembly, FixtureModules + ".Availability.Hidden", new HashSet<string>(StringComparer.Ordinal));
        hits.Should().HaveCount(3);
        hits.Should().Contain(h => h.StartsWith("InheritsAUnitOfWork: depends on IUnitOfWork", StringComparison.Ordinal));
        hits.Should().Contain(h => h.StartsWith("ResolvesALaterUnitOfWork: depends on IServiceProvider", StringComparison.Ordinal));
        hits.Should().Contain(h => h.StartsWith("OpensALaterScope: depends on IServiceScopeFactory", StringComparison.Ordinal));
    }
}
