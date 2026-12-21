using Genesis.ArchitectureTests.Rules;

namespace Genesis.ArchitectureTests;

public class NestedUnitOfWorkTests
{
    private static System.Reflection.Assembly Api => typeof(Genesis.Api.Modules.Identity.Public.IdentityModule).Assembly;

    /// <summary>
    /// Types allowed to implement a scope-taking port while holding a unit of work. <c>SemesterCalendar</c> is the one
    /// known case: its scope-taking overloads arrive with the data registry (see the open to-do on the calendar in the
    /// caller's transaction), and it is listed so the rule starts failing on it the day those overloads exist and the
    /// exemption must be removed together with the unit-of-work dependency.
    /// </summary>
    private static readonly HashSet<string> Exempt = new(StringComparer.Ordinal) { "SemesterCalendar" };

    [Fact]
    public void NoModuleTypeThatReceivesTheCallersScopeOpensAUnitOfWorkOfItsOwn()
    {
        var violations = NestedUnitOfWorkRule.Check(Api, "Genesis.Api.Modules", Exempt);
        violations.Should().BeEmpty("a port that takes the caller's scope works in the caller's transaction; violations: {0}", string.Join("; ", violations));
    }

    [Fact]
    public void TheRuleSeesTheScopeTakingPortsAndTheTeacherParticipantAmongThem()
    {
        // Guards the rule's own premise: it would pass vacuously if it found no implementer.
        var implementers = NestedUnitOfWorkRule.Implementers(Api, "Genesis.Api.Modules", out var ports);
        implementers.Should().Contain(["AuditWriter", "TeacherProvisioningParticipant"]);
        ports.Should().BeGreaterThanOrEqualTo(2);
    }

    [Fact]
    public void TheExemptionNamesATypeThatExists()
    {
        Api.GetTypes().Select(t => t.Name).Should().Contain(Exempt);
    }
}
