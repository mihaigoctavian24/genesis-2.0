using Genesis.ArchitectureTests.Rules;

namespace Genesis.ArchitectureTests;

public class NestedUnitOfWorkTests
{
    private static System.Reflection.Assembly Api => typeof(Genesis.Api.Modules.Identity.Public.IdentityModule).Assembly;

    // No exemption: a type that implements a scope-taking port and holds a unit of work is a violation the day it does.
    private static readonly HashSet<string> NoExemption = new(StringComparer.Ordinal);

    [Fact]
    public void NoModuleTypeThatReceivesTheCallersScopeOpensAUnitOfWorkOfItsOwn()
    {
        var violations = NestedUnitOfWorkRule.Check(Api, "Genesis.Api.Modules", NoExemption);
        violations.Should().BeEmpty("a port that takes the caller's scope works in the caller's transaction; violations: {0}", string.Join("; ", violations));
    }

    [Fact]
    public void TheRuleSeesTheScopeTakingPortsAndTheTeacherParticipantAmongThem()
    {
        // Guards the rule's own premise: it would pass vacuously if it found no implementer.
        var implementers = NestedUnitOfWorkRule.Implementers(Api, "Genesis.Api.Modules", out var ports);
        implementers.Should().Contain(["AuditWriter", "SemesterCalendar", "SemesterLookup", "TeacherProvisioningParticipant", "TeacherDirectory", "AvailabilityService", "InvitationIssuer"]);
        ports.Should().BeGreaterThanOrEqualTo(2);
    }
}
