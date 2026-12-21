using Genesis.ArchitectureTests.Rules;

namespace Genesis.ArchitectureTests;

public class SemesterLockOwnershipTests
{
    [Theory]
    [InlineData("Genesis.Api")]
    [InlineData("Genesis.Worker")]
    public void NoSourceOutsideThePersistenceInfrastructureWritesTheSemesterLockSql(string project)
    {
        var violations = SemesterLockRule.CheckSql(SolutionPaths.Src(project));
        violations.Should().BeEmpty("the semester lock is taken through SemesterLock only; violations: {0}", string.Join("; ", violations));
    }

    [Fact]
    public void TheSemesterLockHelperDoesNameTheFunction()
    {
        // Guards the scan's own premise: the SQL it forbids elsewhere really lives in the persistence infrastructure.
        var helper = Path.Combine(SolutionPaths.Src("Genesis.Api"), "Infrastructure", "Persistence", "SemesterLock.cs");
        File.ReadAllText(helper).Should().Contain("pg_advisory_xact_lock");
    }
}
