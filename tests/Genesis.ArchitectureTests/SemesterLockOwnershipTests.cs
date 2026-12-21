using Genesis.ArchitectureTests.Rules;

namespace Genesis.ArchitectureTests;

public class SemesterLockOwnershipTests
{
    private const string CalendarApplication = "Genesis.Api.Modules.Calendar.Application";

    /// <summary>
    /// The Calendar writes that do not target an existing semester, so there is no semester lock to take: a new year and
    /// its semesters, a new semester (its id is not known to any other transaction before the commit), and the time grids,
    /// which belong to no semester.
    /// </summary>
    private static readonly HashSet<string> NotSemesterScoped = new(StringComparer.Ordinal)
    {
        "AcademicYearService.CreateAsync",
        "SemesterService.CreateAsync",
        "TimeGrids.CreateAsync",
        "TimeGrids.PatchAsync",
    };

    private static System.Reflection.Assembly Api => typeof(Genesis.Api.Modules.Identity.Public.IdentityModule).Assembly;

    [Theory]
    [InlineData("Genesis.Api")]
    [InlineData("Genesis.AppHost")]
    [InlineData("Genesis.Contracts")]
    [InlineData("Genesis.Engine")]
    [InlineData("Genesis.Migrator")]
    [InlineData("Genesis.Scheduling")]
    [InlineData("Genesis.ServiceDefaults")]
    [InlineData("Genesis.Worker")]
    public void NoSourceOutsideThePersistenceInfrastructureWritesTheSemesterLockSql(string project)
    {
        var violations = SemesterLockRule.CheckSql(SolutionPaths.Src(project));
        violations.Should().BeEmpty("the semester lock is taken through SemesterLock only; violations: {0}", string.Join("; ", violations));
    }

    [Fact]
    public void EverySourceProjectIsScanned()
    {
        var projects = Directory.GetDirectories(Path.Combine(SolutionPaths.Root, "src")).Select(Path.GetFileName).Order(StringComparer.Ordinal);
        projects.Should().Equal(
            "Genesis.Api", "Genesis.AppHost", "Genesis.Contracts", "Genesis.Engine", "Genesis.Migrator", "Genesis.Scheduling", "Genesis.ServiceDefaults", "Genesis.Worker");
    }

    [Fact]
    public void TheSemesterLockHelperDoesNameTheFunction()
    {
        // Guards the scan's own premise: the SQL it forbids elsewhere really lives in the persistence infrastructure.
        var helper = Path.Combine(SolutionPaths.Src("Genesis.Api"), "Infrastructure", "Persistence", "SemesterLock.cs");
        File.ReadAllText(helper).Should().Contain("pg_advisory_xact_lock");
        SemesterLockRule.CheckSql(SolutionPaths.Src("Genesis.Api")).Should().BeEmpty("the helper spells the exclusive transaction-level lock");
    }

    [Fact]
    public void EveryCalendarWriteToAnExistingSemesterTakesTheSemesterLock()
    {
        var violations = SemesterLockCoverageRule.Check(Api, CalendarApplication, NotSemesterScoped);
        violations.Should().BeEmpty("a Calendar write to an existing semester goes through StructuralGuard or SemesterLock; violations: {0}", string.Join("; ", violations));
    }

    [Fact]
    public void TheCoverageRuleSeesTheCalendarWritersAndItsExemptionsAreCurrent()
    {
        // Guards the rule's premise: it finds the known writers, and every exemption still names a write method.
        var writers = SemesterLockCoverageRule.Writers(Api, CalendarApplication);
        writers.Should().Contain(
        [
            "CalendarExceptions.CreateAsync",
            "CalendarExceptions.DeleteAsync",
            "DeliveryPeriodsUpdate.ReplaceAsync",
            "PlanningPhases.ReplaceAsync",
            "SemesterLifecycle.AdvanceDueSemesters",
            "SemesterUpdate.PatchAsync",
            "TeachingWeeksUpdate.ReplaceAsync",
        ]);
        writers.Should().Contain(NotSemesterScoped);
        writers.Should().NotContain(w => w.Contains("ListAsync", StringComparison.Ordinal), "a read is not a write");
    }
}
