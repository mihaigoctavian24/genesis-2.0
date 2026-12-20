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
        violations.Where(v => v.StartsWith(FixtureModules + ".Spaces.Domain.ReachesSideways", StringComparison.Ordinal))
            .Should().HaveCountGreaterThanOrEqualTo(1);
    }

    [Fact]
    public void ModuleRuleReportsUnknownModule()
    {
        var violations = ModuleBoundaryRule.Check(FixturesAssembly, FixtureModules);
        violations.Should().Contain(v => v.Contains("unknown module 'Timetable'", StringComparison.Ordinal));
    }
}
