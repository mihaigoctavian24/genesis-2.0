using System.Net;
using Genesis.Contracts.Academic;
using Genesis.Database.Tests.Infrastructure;
using Genesis.Scheduling.Model;

namespace Genesis.Database.Tests.Academic;

/// <summary>
/// SRS-ACA-11 and SRS-ACA-12 (D-16, D-45, D-53): the sections of an offering are listed and replaced with their groups and their
/// teachers; the replacement needs the entity tag of the sections and the initiating faculty's secretariat; a teacher is chosen
/// among the existing ones and must be affiliated with the faculty that schedules the section; a section that placements refer to
/// is never removed.
/// </summary>
public sealed class SRS_ACA_11_SectionApiTests(PostgresFixture fixture) : IAsyncLifetime
{
    private static readonly long FullPeriod = WeekMask.Range(1, 14).ToInt64();

    private AcademicTestData _academic = null!;
    private OfferingTestData _offerings = null!;
    private SectionTestData _sections = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _academic = await AcademicTestData.CreateAsync(fixture, nameof(SRS_ACA_11_SectionApiTests));
        _offerings = new OfferingTestData(_academic);
        _sections = new SectionTestData(_offerings);
        await _offerings.AddFullPeriodAsync();
    }

    public async ValueTask DisposeAsync() => await _academic.DisposeAsync();

    private HttpClient Sf1 => _academic.Sf(_academic.F1);

    [Fact]
    public async Task SRS_ACA_11_get_lists_the_sections_with_groups_series_and_a_tag()
    {
        var offered = await _offerings.OfferLectureAsync("SEC1", 2);

        var (sections, tag) = await SectionTestData.ReadAsync(Sf1, offered.Offering);

        var section = sections.Should().ContainSingle().Subject;
        section.ComponentId.Should().Be(offered.Lecture.Id);
        section.GroupIds.Should().HaveCount(1);
        section.Teachers.Should().BeEmpty("the generation writes sections without teachers");
        section.Series.Should().ContainSingle();
        section.Warnings.Should().BeEmpty();
        section.SchedulingFacultyId.Should().Be(_academic.F1);
        tag.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task SRS_ACA_11_put_gives_a_section_a_main_and_an_assistant_teacher_and_get_returns_them()
    {
        var offered = await _offerings.OfferLectureAsync("SEC2", 2);
        var (before, tag) = await SectionTestData.ReadAsync(Sf1, offered.Offering);
        var main = await _sections.AddTeacherAsync(_academic.F1);
        var assistant = await _sections.AddTeacherAsync(_academic.F1);

        var (replaced, _) = await SectionTestData.ReplaceAsync(
            Sf1,
            offered.Offering,
            [SectionTestData.Input(before.Single(), null, SectionTestData.AsMain(main), SectionTestData.AsAssistant(assistant))],
            tag);

        replaced.Single().Teachers.Select(t => (t.TeacherId, t.Role)).Should().BeEquivalentTo([(main, "main"), (assistant, "assistant")]);
        replaced.Single().Teachers.Should().OnlyContain(t => t.FullName.StartsWith("Profesor ", StringComparison.Ordinal));
        replaced.Single().Id.Should().Be(before.Single().Id, "a section with the same label is changed in place");
        replaced.Single().Series.Should().BeEquivalentTo(before.Single().Series, "the series stay as they were");

        var (read, _) = await SectionTestData.ReadAsync(Sf1, offered.Offering);
        read.Single().Teachers.Should().HaveCount(2);

        // the components read carries the same teachers
        var (components, _) = await OfferingTestData.ComponentsAsync(Sf1, offered.Offering);
        components.Single().Sections.Single().Teachers.Should().HaveCount(2);

        // the teachers' e-mail addresses are never part of a section
        using var raw = await SectionTestData.GetAsync(Sf1, offered.Offering);
        (await raw.Content.ReadAsStringAsync(Ct)).Should().NotContain("@");
        (await _sections.AuditCountAsync("section_teacher", before.Single().Id)).Should().Be(1, "the change of the teachers is recorded on the section");
    }

    [Fact]
    public async Task SRS_ACA_11_two_main_teachers_may_co_teach_and_a_role_changes_in_place()
    {
        var offered = await _offerings.OfferLectureAsync("SEC3", 2);
        var (before, tag) = await SectionTestData.ReadAsync(Sf1, offered.Offering);
        var one = await _sections.AddTeacherAsync(_academic.F1);
        var two = await _sections.AddTeacherAsync(_academic.F1);

        var (first, tag2) = await SectionTestData.ReplaceAsync(
            Sf1,
            offered.Offering,
            [SectionTestData.Input(before.Single(), null, SectionTestData.AsMain(one), SectionTestData.AsMain(two))],
            tag);
        first.Single().Teachers.Should().OnlyContain(t => t.Role == "main");

        var (second, _) = await SectionTestData.ReplaceAsync(
            Sf1,
            offered.Offering,
            [SectionTestData.Input(before.Single(), null, SectionTestData.AsMain(one), SectionTestData.AsAssistant(two))],
            tag2);
        second.Single().Teachers.Single(t => t.TeacherId == two).Role.Should().Be("assistant");
    }

    [Fact]
    public async Task SRS_ACA_11_put_needs_the_tag_of_the_sections_and_refuses_a_stale_one()
    {
        var offered = await _offerings.OfferLectureAsync("SEC4", 2);
        var (before, tag) = await SectionTestData.ReadAsync(Sf1, offered.Offering);
        var body = new[] { SectionTestData.Input(before.Single()) };

        using var missing = await SectionTestData.PutAsync(Sf1, offered.Offering, body, null);
        missing.StatusCode.Should().Be(HttpStatusCode.PreconditionRequired);

        var teacher = await _sections.AddTeacherAsync(_academic.F1);
        await SectionTestData.ReplaceAsync(Sf1, offered.Offering, [SectionTestData.Input(before.Single(), null, SectionTestData.AsMain(teacher))], tag);

        using var stale = await SectionTestData.PutAsync(Sf1, offered.Offering, body, tag);
        stale.StatusCode.Should().Be(HttpStatusCode.PreconditionFailed);
        (await _sections.AuditCountAsync("section_teacher", before.Single().Id)).Should().Be(1, "the refused request changed nothing");
    }

    [Fact]
    public async Task SRS_ACA_11_get_answers_304_to_a_matching_if_none_match_and_200_with_a_new_tag_after_a_put()
    {
        var offered = await _offerings.OfferLectureAsync("SEC5", 2);
        var (before, tag) = await SectionTestData.ReadAsync(Sf1, offered.Offering);

        using var unchanged = await SectionTestData.GetAsync(Sf1, offered.Offering, tag);
        unchanged.StatusCode.Should().Be(HttpStatusCode.NotModified);
        (await unchanged.Content.ReadAsStringAsync(Ct)).Should().BeEmpty();

        var teacher = await _sections.AddTeacherAsync(_academic.F1);
        var (_, newTag) = await SectionTestData.ReplaceAsync(Sf1, offered.Offering, [SectionTestData.Input(before.Single(), null, SectionTestData.AsMain(teacher))], tag);
        newTag.Should().NotBe(tag);

        using var changed = await SectionTestData.GetAsync(Sf1, offered.Offering, tag);
        changed.StatusCode.Should().Be(HttpStatusCode.OK);
        AcademicTestData.TagOf(changed).Should().Be(newTag);

        using var again = await SectionTestData.GetAsync(Sf1, offered.Offering, newTag);
        again.StatusCode.Should().Be(HttpStatusCode.NotModified);
    }

    [Fact]
    public async Task SRS_ACA_11_a_new_section_gets_its_series_and_the_old_one_keeps_its_own()
    {
        var offered = await _offerings.OfferLectureAsync("SEC6", 2);
        var (before, tag) = await SectionTestData.ReadAsync(Sf1, offered.Offering);
        var original = before.Single();
        var groupId = await ExtraGroupAsync(original);

        var (after, _) = await SectionTestData.ReplaceAsync(
            Sf1,
            offered.Offering,
            [
                SectionTestData.Input(original),
                new SectionInput(original.ComponentId, "SB", 24, null, [groupId], []),
            ],
            tag);

        after.Select(s => s.Label).Should().BeEquivalentTo([original.Label, "SB"]);
        after.Single(s => s.Label == original.Label).Series.Should().BeEquivalentTo(original.Series);
        var added = after.Single(s => s.Label == "SB");
        added.Series.Should().ContainSingle().Which.Ordinal.Should().Be(1);
        added.ExpectedSize.Should().Be(24);
        added.GroupIds.Should().Equal(groupId);
    }

    [Fact]
    public async Task SRS_ACA_11_a_section_missing_from_the_request_is_removed_with_its_series()
    {
        var offered = await _offerings.OfferLectureAsync("SEC7", 2);
        var (before, tag) = await SectionTestData.ReadAsync(Sf1, offered.Offering);
        var original = before.Single();
        var groupId = await ExtraGroupAsync(original);

        var (after, _) = await SectionTestData.ReplaceAsync(
            Sf1,
            offered.Offering,
            [new SectionInput(original.ComponentId, "SB", 24, null, [groupId], [])],
            tag);

        after.Should().ContainSingle().Which.Label.Should().Be("SB");
        (await _offerings.StoredSeriesAsync(offered.Lecture.Id)).Should().ContainSingle();
        (await _sections.SectionCountAsync(offered.Lecture.Id)).Should().Be(1);
    }

    [Fact]
    public async Task SRS_ACA_11_removing_a_section_whose_series_is_placed_is_409_and_nothing_changes()
    {
        var offered = await _offerings.OfferLectureAsync("SEC8", 2);
        var (before, tag) = await SectionTestData.ReadAsync(Sf1, offered.Offering);
        var original = before.Single();
        var series = (await _offerings.StoredSeriesAsync(offered.Lecture.Id)).Single();
        await _offerings.PlaceAsync(series.Id, FullPeriod);
        var groupId = await ExtraGroupAsync(original);

        using var response = await SectionTestData.PutAsync(
            Sf1,
            offered.Offering,
            [new SectionInput(original.ComponentId, "SB", 24, null, [groupId], [])],
            tag);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await response.Content.ReadAsStringAsync(Ct)).Should().Contain("academic.section.has_placements");
        (await _offerings.PlacementCountAsync(series.Id)).Should().Be(1);
        var (read, newTag) = await SectionTestData.ReadAsync(Sf1, offered.Offering);
        read.Should().ContainSingle().Which.Label.Should().Be(original.Label);
        newTag.Should().Be(tag, "the whole replacement was rolled back");
    }

    [Fact]
    public async Task SRS_ACA_12_a_teacher_not_affiliated_with_the_scheduling_faculty_is_422_until_the_affiliation_is_added()
    {
        var offered = await _offerings.OfferLectureAsync("SEC9", 2);
        var (before, tag) = await SectionTestData.ReadAsync(Sf1, offered.Offering);
        var outsider = await _sections.AddTeacherAsync(_academic.F2);
        var body = new[] { SectionTestData.Input(before.Single(), null, SectionTestData.AsMain(outsider)) };

        using var refused = await SectionTestData.PutAsync(Sf1, offered.Offering, body, tag);

        refused.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        var problem = await refused.Content.ReadAsStringAsync(Ct);
        problem.Should().Contain("availability.teacher.not_affiliated").And.Contain("add the affiliation");
        problem.Should().NotContain("@");
        (await SectionTestData.ReadAsync(Sf1, offered.Offering)).Sections.Single().Teachers.Should().BeEmpty();

        await _sections.AffiliateAsync(outsider, _academic.F1);
        var (accepted, _) = await SectionTestData.ReplaceAsync(Sf1, offered.Offering, body, tag);
        accepted.Single().Teachers.Should().ContainSingle().Which.TeacherId.Should().Be(outsider);
    }

    [Fact]
    public async Task SRS_ACA_12_a_teacher_that_does_not_exist_or_is_inactive_is_422()
    {
        var offered = await _offerings.OfferLectureAsync("SEC10", 2);
        var (before, tag) = await SectionTestData.ReadAsync(Sf1, offered.Offering);
        var inactive = await _sections.AddTeacherAsync(_academic.F1, active: false);

        foreach (var teacher in new[] { Guid.CreateVersion7(), inactive })
        {
            using var response = await SectionTestData.PutAsync(Sf1, offered.Offering, [SectionTestData.Input(before.Single(), null, SectionTestData.AsMain(teacher))], tag);
            response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
            (await response.Content.ReadAsStringAsync(Ct)).Should().Contain("validation.failed").And.Contain("sections[0].teachers[0].teacherId");
        }
    }

    [Fact]
    public async Task SRS_ACA_11_invalid_sections_are_422_with_the_field_that_is_wrong()
    {
        var offered = await _offerings.OfferLectureAsync("SEC11", 2);
        var (before, tag) = await SectionTestData.ReadAsync(Sf1, offered.Offering);
        var original = before.Single();
        var teacher = await _sections.AddTeacherAsync(_academic.F1);
        var other = await _offerings.OfferLectureAsync("SEC11B", 2);

        var valid = SectionTestData.Input(original);
        (string Field, SectionInput[] Body)[] cases =
        [
            ("sections[0].teachers[1].teacherId", [SectionTestData.Input(original, null, SectionTestData.AsMain(teacher), SectionTestData.AsAssistant(teacher))]),
            ("sections[0].teachers[0].role", [SectionTestData.Input(original, null, new SectionTeacherInput(teacher, "boss"))]),
            ("sections[0].groupIds", [valid with { GroupIds = [] }]),
            ("sections[0].groupIds", [valid with { GroupIds = [Guid.CreateVersion7()] }]),
            ("sections[0].label", [valid with { Label = " " }]),
            ("sections[0].expectedSize", [valid with { ExpectedSize = -1 }]),
            ("sections[0].componentId", [valid with { ComponentId = other.Lecture.Id }]),
            ("sections[1].label", [valid, valid]),
        ];
        foreach (var (field, body) in cases)
        {
            using var response = await SectionTestData.PutAsync(Sf1, offered.Offering, body, tag);
            response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity, because: field);
            (await response.Content.ReadAsStringAsync(Ct)).Should().Contain(field);
        }

        (await SectionTestData.ReadAsync(Sf1, offered.Offering)).ETag.Should().Be(tag, "no refused request changed anything");
    }

    [Fact]
    public async Task SRS_ACA_11_only_the_secretariat_of_the_initiating_faculty_replaces_the_sections()
    {
        var offered = await _offerings.OfferLectureAsync("SEC12", 2);
        var (before, tag) = await SectionTestData.ReadAsync(Sf1, offered.Offering);

        using var other = await SectionTestData.PutAsync(_academic.Sf(_academic.F2), offered.Offering, [SectionTestData.Input(before.Single())], tag);
        other.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        using var unknown = await SectionTestData.PutAsync(Sf1, Guid.CreateVersion7(), [], "*");
        unknown.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    // A group of the offering's program that the lecture's only section is not made of: the other group of the tree's series.
    private async Task<Guid> ExtraGroupAsync(SectionDto section)
    {
        await using var s = await Session.BeginAsync(_academic.Data.Database, DatabaseRoles.Migrator);
        return await s.ScalarAsync<Guid>(
            "SELECT g.id FROM student_group g WHERE g.program_id = (SELECT program_id FROM student_group WHERE id = $1) AND g.kind = 'group' ORDER BY g.code LIMIT 1",
            section.GroupIds.Single());
    }
}
