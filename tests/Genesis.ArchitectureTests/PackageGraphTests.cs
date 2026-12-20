using Genesis.ArchitectureTests.Rules;

namespace Genesis.ArchitectureTests;

public class PackageGraphTests
{
    [Theory]
    [InlineData("Genesis.Scheduling")]
    [InlineData("Genesis.Engine")]
    public void LR1PureCoreProjectsResolveNoInfrastructurePackages(string project)
    {
        var hits = PackageGraphRule.Check(SolutionPaths.Src(project), InfrastructureFreeRule.InfrastructurePrefixes);
        hits.Should().BeEmpty("LR-1/LR-2: {0} must not resolve infrastructure packages; hits: {1}", project, string.Join(", ", hits));
    }
}
