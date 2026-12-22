using System.Net;
using Genesis.Contracts.Academic;
using Genesis.Database.Tests.Calendar.Infrastructure;
using Genesis.Database.Tests.Infrastructure;

namespace Genesis.Database.Tests.Academic;

/// <summary>
/// SRS-ACA-11, SRS-ACA-15 and TC-54 after the code review of phase 5: a section holds only groups of the offering's accepted
/// audience, or groups below them (INV-06), so a group of another faculty enters a section only once its faculty accepts it; the
/// groups and the teachers of a section are audited whenever they change, a new section included (D-16); and two replacements
/// that read the same entity tag are serialised, so the second one is refused with 412 instead of overwriting the first.
/// </summary>
public sealed class SRS_ACA_11_SectionIntegrityTests(PostgresFixture fixture) : IAsyncLifetime
{
    private AcademicTestData _academic = null!;
    private OfferingTestData _offerings = null!;
    private SectionTestData _sections = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _academic = await AcademicTestData.CreateAsync(fixture, nameof(SRS_ACA_11_SectionIntegrityTests));
        _offerings = new OfferingTestData(_academic);
        _sections = new SectionTestData(_offerings);
        await _offerings.AddFullPeriodAsync();
    }

    public async ValueTask DisposeAsync() => await _academic.DisposeAsync();

    private HttpClient Sf1 => _academic.Sf(_academic.F1);

    private static SectionInput WithGroup(SectionDto section, Guid group) =>
        SectionTestData.Input(section) with { GroupIds = [.. section.GroupIds, group] };

    [Theory]
    [InlineData("proposed")]
    [InlineData("rejected")]
    [InlineData(null)]
    public async Task TC54_a_group_of_another_faculty_enters_a_section_only_once_its_faculty_accepted_it(string? status)
    {
        var offered = await _offerings.OfferLectureAsync("INT" + (status ?? "none").ToUpperInvariant()[..3], 2);
        Guid foreign;
        if (status is null)
        {
            var program = (await _academic.CreateProgramAsync(_academic.F2)).Program;
            foreign = (await _academic.CreateGroupAsync(program.Id, "year", size: 20)).Group.Id;
        }
        else
        {
            foreign = await _sections.AddAudienceOfFacultyAsync(offered.Offering, _academic.F2, status);
        }

        var (sections, tag) = await SectionTestData.ReadAsync(Sf1, offered.Offering);

        var problem = await CalendarApiCalls.ExpectProblemAsync(
            await SectionTestData.PutAsync(Sf1, offered.Offering, [WithGroup(sections.Single(), foreign)], tag),
            HttpStatusCode.UnprocessableEntity,
            "academic.section.group_not_in_audience",
            Ct);
        problem.Errors!.Keys.Should().Contain("sections[0].groupIds");
        (await SectionTestData.ReadAsync(Sf1, offered.Offering)).ETag.Should().Be(tag);
    }

    [Fact]
    public async Task TC54_an_accepted_group_of_another_faculty_enters_a_section()
    {
        var offered = await _offerings.OfferLectureAsync("INTACC", 2);
        var foreign = await _sections.AddAudienceOfFacultyAsync(offered.Offering, _academic.F2);
        var (sections, tag) = await SectionTestData.ReadAsync(Sf1, offered.Offering);

        var (replaced, _) = await SectionTestData.ReplaceAsync(Sf1, offered.Offering, [WithGroup(sections.Single(), foreign)], tag);

        replaced.Single().GroupIds.Should().Contain(foreign);
    }

    [Fact]
    public async Task SRS_ACA_11_a_change_of_the_groups_alone_is_audited_and_so_are_the_teachers_of_a_new_section()
    {
        var offered = await _offerings.OfferLectureAsync("AUDT1", 2);
        var foreign = await _sections.AddAudienceOfFacultyAsync(offered.Offering, _academic.F2);
        var teacher = await _sections.AddTeacherAsync(_academic.F1);
        var (sections, tag) = await SectionTestData.ReadAsync(Sf1, offered.Offering);
        var section = sections.Single();

        var (afterGroups, groupsTag) = await SectionTestData.ReplaceAsync(Sf1, offered.Offering, [WithGroup(section, foreign)], tag);
        (await _sections.AuditCountAsync("section_group", section.Id)).Should().Be(1);

        var added = new SectionInput(section.ComponentId, "NEW1", 10, null, section.GroupIds, [SectionTestData.AsMain(teacher)]);
        var (afterNew, _) = await SectionTestData.ReplaceAsync(Sf1, offered.Offering, [SectionTestData.Input(afterGroups.Single()), added], groupsTag);

        var created = afterNew.Single(x => x.Label == "NEW1");
        (await _sections.AuditCountAsync("section_teacher", created.Id)).Should().Be(1);
        (await _sections.AuditCountAsync("section_group", created.Id)).Should().Be(1);
        (await _sections.AuditCountAsync("section_group", section.Id)).Should().Be(1, because: "the first section's groups did not change again");
    }

    [Fact]
    public async Task SRS_ACA_11_two_replacements_with_the_same_tag_do_not_both_write()
    {
        var offered = await _offerings.OfferLectureAsync("RACE1", 2);
        var (sections, tag) = await SectionTestData.ReadAsync(Sf1, offered.Offering);
        var section = sections.Single();
        var one = new SectionInput(section.ComponentId, "R1", 10, null, section.GroupIds, []);
        var two = new SectionInput(section.ComponentId, "R2", 10, null, section.GroupIds, []);

        var responses = await Task.WhenAll(
            SectionTestData.PutAsync(Sf1, offered.Offering, [SectionTestData.Input(section), one], tag),
            SectionTestData.PutAsync(Sf1, offered.Offering, [SectionTestData.Input(section), two], tag));

        responses.Select(r => r.StatusCode).Should().BeEquivalentTo([HttpStatusCode.OK, HttpStatusCode.PreconditionFailed]);
        var (after, _) = await SectionTestData.ReadAsync(Sf1, offered.Offering);
        after.Should().HaveCount(2, because: "one replacement won and the other wrote nothing");
        foreach (var response in responses)
        {
            response.Dispose();
        }
    }
}
