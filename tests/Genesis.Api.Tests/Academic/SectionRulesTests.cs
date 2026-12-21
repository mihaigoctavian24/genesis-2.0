using Genesis.Api.Modules.Academic.Application;
using Genesis.Contracts.Academic;

namespace Genesis.Api.Tests.Academic;

public sealed class SectionRulesTests
{
    private static readonly Guid Component = Guid.Parse("0f0f0f0f-0000-7000-8000-000000000001");
    private static readonly Guid Group = Guid.Parse("0f0f0f0f-0000-7000-8000-000000000002");
    private static readonly Guid Teacher = Guid.Parse("0f0f0f0f-0000-7000-8000-000000000003");

    private static SectionInput Section(string label = "SA", int size = 30, IReadOnlyList<Guid>? groups = null, IReadOnlyList<SectionTeacherInput>? teachers = null) =>
        new(Component, label, size, null, groups ?? [Group], teachers ?? []);

    private static Dictionary<string, string[]> Check(params SectionInput[] sections)
    {
        var errors = new Dictionary<string, string[]>();
        SectionRules.Validate(sections, errors);
        return errors;
    }

    [Fact]
    public void ASectionWithoutTeachersIsValid()
    {
        Check(Section()).Should().BeEmpty();
    }

    [Fact]
    public void TwoMainTeachersAndAnAssistantAreValid()
    {
        var other = Guid.CreateVersion7();
        var third = Guid.CreateVersion7();

        Check(Section(teachers: [new(Teacher, "main"), new(other, "main"), new(third, "assistant")])).Should().BeEmpty();
    }

    [Fact]
    public void TheSameTeacherTwiceIsRefused()
    {
        Check(Section(teachers: [new(Teacher, "main"), new(Teacher, "assistant")])).Should().ContainKey("sections[0].teachers[1].teacherId");
    }

    [Fact]
    public void ARoleOutsideMainAndAssistantIsRefused()
    {
        Check(Section(teachers: [new(Teacher, "chair")])).Should().ContainKey("sections[0].teachers[0].role");
    }

    [Fact]
    public void ASectionNeedsAtLeastOneDistinctGroup()
    {
        Check(Section(groups: [])).Should().ContainKey("sections[0].groupIds");
        Check(Section(groups: [Group, Group])).Should().ContainKey("sections[0].groupIds");
    }

    [Fact]
    public void TheLabelIsRequiredAndUniqueWithinItsComponent()
    {
        Check(Section(label: "  ")).Should().ContainKey("sections[0].label");
        Check(Section("SA"), Section(" SA ")).Should().ContainKey("sections[1].label");
        Check(Section("SA"), Section("SB")).Should().BeEmpty();
    }

    [Fact]
    public void ANegativeExpectedSizeIsRefused()
    {
        Check(Section(size: -1)).Should().ContainKey("sections[0].expectedSize");
        Check(Section(size: 0)).Should().BeEmpty();
    }

    [Fact]
    public void TooManySectionsAreRefused()
    {
        var many = Enumerable.Range(0, SectionRules.MaxSections + 1).Select(i => Section("S" + i)).ToArray();

        Check(many).Should().ContainKey("sections");
    }
}
