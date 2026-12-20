using Genesis.ArchitectureTests.Rules;

namespace Genesis.ArchitectureTests;

public class ModuleBoundaryTests
{
    [Fact]
    public void ApiModulesRespectLevelsAndPublicNamespaces()
    {
        var violations = ModuleBoundaryRule.Check(typeof(Genesis.Api.Modules.Identity.Public.IdentityModule).Assembly, "Genesis.Api.Modules");
        violations.Should().BeEmpty("modules call down through Public namespaces only; violations: {0}", string.Join("; ", violations));
    }

    [Fact]
    public void ModuleTableListsFourteenModulesOnSixLevels()
    {
        ModuleLevels.Levels.Should().HaveCount(14);
        ModuleLevels.Levels.Values.Distinct().Should().BeEquivalentTo([0, 1, 2, 3, 4, 5]);
    }

    [Theory]
    [InlineData("Bookings", "Spaces", "A.Modules.Spaces.Public", true)]
    [InlineData("Bookings", "Spaces", "A.Modules.Spaces.Public.Contracts", true)]
    [InlineData("Bookings", "Spaces", "A.Modules.Spaces.Domain", false)]
    [InlineData("Spaces", "Bookings", "A.Modules.Bookings.Public", false)]
    [InlineData("Identity", "Timetabling", "A.Modules.Timetabling.Public", false)]
    [InlineData("Timetabling", "Identity", "A.Modules.Identity.Public", true)]
    [InlineData("Publishing", "Timetabling", "A.Modules.Timetabling.Public", true)]
    [InlineData("Timetabling", "Publishing", "A.Modules.Publishing.Public", false)]
    [InlineData("Conflicts", "Timetable", "A.Modules.Timetable.Public", false)]
    [InlineData("Bookings", "Spaces", "A.Modules.Spaces.Domain.Spaces.Public", false)]
    [InlineData("Bookings", "Spaces", "A.Modules.Spaces.PublicExtra", false)]
    public void IsAllowedFollowsLevelsEdgesAndPublicNamespaces(string from, string to, string targetNamespace, bool expected) =>
        ModuleLevels.IsAllowed("A.Modules", from, to, targetNamespace).Should().Be(expected);
}
