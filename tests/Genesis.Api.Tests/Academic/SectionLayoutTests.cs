using Genesis.Api.Modules.Academic.Domain;

namespace Genesis.Api.Tests.Academic;

/// <summary>SRS-ACA-05: which nodes of the group tree the sections of each activity are made of.</summary>
public sealed class SectionLayoutTests
{
    private static readonly Guid Year = Guid.CreateVersion7();
    private static readonly Guid SeriesA = Guid.CreateVersion7();
    private static readonly Guid GroupA1 = Guid.CreateVersion7();
    private static readonly Guid GroupA2 = Guid.CreateVersion7();
    private static readonly Guid SubA11 = Guid.CreateVersion7();
    private static readonly Guid SubA12 = Guid.CreateVersion7();

    // Y1 -> SA -> (GA1 -> (S11 15, S12 15), GA2 24)
    private static List<TreeNode> Tree() =>
    [
        new(Year, null, "year", 1, "Y1", null),
        new(SeriesA, Year, "series", 1, "SA", null),
        new(GroupA1, SeriesA, "group", 1, "GA1", null),
        new(GroupA2, SeriesA, "group", 1, "GA2", 24),
        new(SubA11, GroupA1, "subgroup", 1, "S11", 15),
        new(SubA12, GroupA1, "subgroup", 1, "S12", 15),
    ];

    [Fact]
    public void ALectureIsMadeOfTheSeries()
    {
        var layout = SectionLayout.Plan(Tree(), 1, "lecture");

        layout.Level.Should().Be("series");
        layout.Sections.Should().ContainSingle().Which.Should().Be(new SectionSpec(SeriesA, "series", "SA", 54));
    }

    [Fact]
    public void ASeminarAndAProjectAreMadeOfTheGroups()
    {
        foreach (var activity in new[] { "seminar", "project" })
        {
            var layout = SectionLayout.Plan(Tree(), 1, activity);

            layout.Level.Should().Be("group");
            layout.Sections.Select(s => (s.Label, s.ExpectedSize)).Should().Equal(("GA1", 30), ("GA2", 24));
        }
    }

    [Fact]
    public void ALabIsMadeOfTheSubgroupsAndOfTheGroupsThatAreNotSplit()
    {
        var layout = SectionLayout.Plan(Tree(), 1, "lab");

        layout.Level.Should().Be("subgroup");
        layout.Sections.Select(s => (s.Label, s.Kind, s.ExpectedSize)).Should().Equal(("GA2", "group", 24), ("S11", "subgroup", 15), ("S12", "subgroup", 15));
    }

    [Fact]
    public void WithoutSeriesALectureFallsBackToTheYear()
    {
        var tree = new List<TreeNode> { new(Year, null, "year", 1, "Y1", 60) };

        var layout = SectionLayout.Plan(tree, 1, "lecture");

        layout.Level.Should().Be("year");
        layout.Sections.Should().ContainSingle().Which.Should().Be(new SectionSpec(Year, "year", "Y1", 60));
    }

    [Fact]
    public void EveryStudentIsInExactlyOneSectionOfAnActivity()
    {
        foreach (var activity in new[] { "lecture", "seminar", "lab", "project" })
        {
            SectionLayout.Plan(Tree(), 1, activity).Sections.Sum(s => s.ExpectedSize).Should().Be(54, because: activity);
        }
    }

    [Fact]
    public void OnlyTheNodesOfTheYearOfStudyAreUsed()
    {
        var tree = Tree();
        var other = Guid.CreateVersion7();
        tree.Add(new TreeNode(other, null, "year", 2, "Y2", 99));

        SectionLayout.Plan(tree, 2, "lecture").Sections.Should().ContainSingle().Which.GroupId.Should().Be(other);
        SectionLayout.Plan(tree, 3, "lecture").Sections.Should().BeEmpty();
        SectionLayout.YearNodes(tree, 1).Select(n => n.Id).Should().Equal(Year);
    }

    [Fact]
    public void ASectionIsLabelledByTheCodeOfItsNode()
    {
        SectionLayout.Plan(Tree(), 1, "seminar").Sections.Select(s => s.Label).Should().Equal("GA1", "GA2");
        SectionLayout.TargetLevel("lecture").Should().Be("series");
        SectionLayout.TargetLevel("lab").Should().Be("subgroup");
    }

    [Fact]
    public void TheAudienceOfAJointOfferingCoversTheGroupsOfEveryProgramme()
    {
        // WR-A-07: the owner's year and a year group of another faculty's programme, both accepted in the audience.
        var other = Guid.CreateVersion7();
        var tree = Tree();
        tree.Add(new TreeNode(other, null, "year", 2, "B1", 30));

        var lecture = SectionLayout.PlanFrom(tree, [tree[0], tree[^1]], "lecture");
        var seminar = SectionLayout.PlanFrom(tree, [tree[0], tree[^1]], "seminar");

        lecture.Sections.Select(s => (s.Label, s.ExpectedSize)).Should().Equal(("B1", 30), ("SA", 54));
        seminar.Sections.Select(s => (s.Label, s.ExpectedSize)).Should().Equal(("B1", 30), ("GA1", 30), ("GA2", 24));
    }

    [Fact]
    public void AnAudienceGroupBelowAnotherIsCoveredByItAndOneBelowTheLevelIsASectionAsItIs()
    {
        var tree = Tree();

        // GA1 sits below Y1, so it is not covered twice; a lecture given to GA1 alone is GA1 itself, not its subgroups.
        SectionLayout.PlanFrom(tree, [tree[0], tree[2]], "lecture").Sections.Select(s => s.Label).Should().Equal("SA");
        SectionLayout.PlanFrom(tree, [tree[2]], "lecture").Sections.Should().ContainSingle().Which.Should().Be(new SectionSpec(GroupA1, "group", "GA1", 30));
        SectionLayout.PlanFrom(tree, [tree[2]], "lab").Sections.Select(s => s.Label).Should().Equal("S11", "S12");
    }
}
