using System.Net;
using Genesis.Contracts.Academic;
using Genesis.Database.Tests.Calendar.Infrastructure;
using Genesis.Database.Tests.Infrastructure;
using Genesis.Scheduling.Model;

namespace Genesis.Database.Tests.Academic;

/// <summary>
/// SRS-ACA-05 and SRS-ACA-06 after the code review of phase 5: an offering moves only along the transitions of P07 (draft to ready,
/// draft or ready to cancelled), a new delivery period is refused while a placement of the offering has weeks outside it (D-21), and
/// completing a joint offering covers every accepted group of its audience, not only the owner programme's year.
/// </summary>
public sealed class SRS_ACA_05_OfferingLifecycleTests(PostgresFixture fixture) : IAsyncLifetime
{
    private static readonly long FullPeriod = WeekMask.Range(1, 14).ToInt64();

    private AcademicTestData _academic = null!;
    private OfferingTestData _offerings = null!;
    private SectionTestData _sections = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _academic = await AcademicTestData.CreateAsync(fixture, nameof(SRS_ACA_05_OfferingLifecycleTests));
        _offerings = new OfferingTestData(_academic);
        _sections = new SectionTestData(_offerings);
        await _offerings.AddFullPeriodAsync();
    }

    public async ValueTask DisposeAsync() => await _academic.DisposeAsync();

    private HttpClient Sf1 => _academic.Sf(_academic.F1);

    private async Task<HttpResponseMessage> PatchAsync(Guid offering, OfferingPatch patch)
    {
        using var read = await AcademicTestData.SendAsync(Sf1, HttpMethod.Get, $"/api/v1/offerings/{offering}");
        return await AcademicTestData.SendAsync(Sf1, HttpMethod.Patch, $"/api/v1/offerings/{offering}", patch, AcademicTestData.TagOf(read));
    }

    private async Task<string> StatusAsync(Guid offering)
    {
        await using var s = await Session.BeginAsync(_academic.Data.Database, DatabaseRoles.Migrator);
        return await s.ScalarAsync<string>("SELECT status FROM course_offering WHERE id = $1", offering);
    }

    [Fact]
    public async Task SRS_ACA_05_an_offering_moves_only_from_draft_to_ready_and_from_draft_or_ready_to_cancelled()
    {
        var ready = (await _offerings.OfferLectureAsync("ST1", 2)).Offering;
        var draft = (await _offerings.OfferLectureAsync("ST2", 2)).Offering;

        using (var toReady = await PatchAsync(ready, new OfferingPatch(Status: "ready")))
        {
            toReady.StatusCode.Should().Be(HttpStatusCode.OK);
        }

        var back = await CalendarApiCalls.ExpectProblemAsync(await PatchAsync(ready, new OfferingPatch(Status: "draft")), HttpStatusCode.Conflict, "academic.offering.invalid_transition", Ct);
        back.Errors!.Keys.Should().Contain("status");
        (await StatusAsync(ready)).Should().Be("ready");

        using (var same = await PatchAsync(ready, new OfferingPatch(Status: "ready")))
        {
            same.StatusCode.Should().Be(HttpStatusCode.OK, because: "staying in the same status is not a transition");
        }

        using (var cancelled = await PatchAsync(ready, new OfferingPatch(Status: "cancelled")))
        {
            cancelled.StatusCode.Should().Be(HttpStatusCode.OK);
        }

        using (var cancelledDraft = await PatchAsync(draft, new OfferingPatch(Status: "cancelled")))
        {
            cancelledDraft.StatusCode.Should().Be(HttpStatusCode.OK);
        }

        foreach (var status in new[] { "draft", "ready" })
        {
            await CalendarApiCalls.ExpectProblemAsync(await PatchAsync(ready, new OfferingPatch(Status: status)), HttpStatusCode.Conflict, "academic.offering.invalid_transition", Ct);
        }

        (await StatusAsync(ready)).Should().Be("cancelled");
        (await StatusAsync(draft)).Should().Be("cancelled");
    }

    [Fact]
    public async Task SRS_ACA_05_a_new_delivery_period_is_refused_while_a_placement_has_weeks_outside_it_and_nothing_is_written()
    {
        var offered = await _offerings.OfferLectureAsync("PER1", 2);
        var series = (await _offerings.StoredSeriesAsync(offered.Lecture.Id)).Single();
        await _offerings.PlaceAsync(series.Id, FullPeriod);

        // M1 has the weeks 1-7; the placement holds the weeks 1-14.
        var problem = await CalendarApiCalls.ExpectProblemAsync(
            await PatchAsync(offered.Offering, new OfferingPatch(DeliveryPeriodId: _academic.Scenario.DeliveryM1)),
            HttpStatusCode.Conflict,
            "academic.series.regeneration_conflict",
            Ct);
        problem.Errors!.Keys.Should().Contain("deliveryPeriodId");

        await using var s = await Session.BeginAsync(_academic.Data.Database, DatabaseRoles.Migrator);
        (await s.ScalarAsync<Guid>("SELECT delivery_period_id FROM course_offering WHERE id = $1", offered.Offering)).Should().NotBe(_academic.Scenario.DeliveryM1);
        (await _offerings.StoredSeriesAsync(offered.Lecture.Id)).Should().Equal(series);
        (await s.ScalarAsync<long>("SELECT week_mask FROM placement WHERE meeting_series_id = $1", series.Id)).Should().Be(FullPeriod);
    }

    [Fact]
    public async Task SRS_ACA_05_a_placement_inside_the_new_period_lets_the_offering_move()
    {
        var offered = await _offerings.OfferLectureAsync("PER2", 2);
        var series = (await _offerings.StoredSeriesAsync(offered.Lecture.Id)).Single();
        await _offerings.PlaceAsync(series.Id, WeekMask.Range(1, 7).ToInt64());

        using var moved = await PatchAsync(offered.Offering, new OfferingPatch(DeliveryPeriodId: _academic.Scenario.DeliveryM1));

        moved.StatusCode.Should().Be(HttpStatusCode.OK, because: await moved.Content.ReadAsStringAsync(Ct));
        (await _offerings.PlacementCountAsync(series.Id)).Should().Be(1);
    }

    [Fact]
    public async Task SRS_ACA_05_completing_a_joint_offering_gives_the_new_activity_sections_for_the_accepted_groups_of_other_faculties()
    {
        var (program, _) = await _academic.CreateProgramAsync();
        await _offerings.NewTreeAsync(program.Id);
        var course = await _offerings.NewCourseAsync(program.Id, "JNT1", OfferingTestData.Hours(lecture: 2, seminar: 1));
        var request = OfferingTestData.Request(_offerings.Semester, [program.Id], 1);
        await OfferingTestData.GenerateAsync(Sf1, request);
        var offering = await _offerings.OfferingOfAsync(course.Id);
        await using (var s = await Session.BeginAsync(_academic.Data.Database, DatabaseRoles.Migrator))
        {
            const string OfSeminar = "SELECT s.id FROM component_section s JOIN offering_component c ON c.id = s.component_id WHERE c.offering_id = $1 AND c.activity_type = 'seminar'";
            await s.ExecAsync($"DELETE FROM meeting_series WHERE section_id IN ({OfSeminar})", offering);
            await s.ExecAsync($"DELETE FROM section_group WHERE section_id IN ({OfSeminar})", offering);
            await s.ExecAsync("DELETE FROM component_section WHERE component_id IN (SELECT id FROM offering_component WHERE offering_id = $1 AND activity_type = 'seminar')", offering);
            await s.ExecAsync("DELETE FROM offering_component WHERE offering_id = $1 AND activity_type = 'seminar'", offering);
            await s.CommitAsync();
        }

        var accepted = await _sections.AddAudienceOfFacultyAsync(offering, _academic.F2);
        var proposed = await _sections.AddAudienceOfFacultyAsync(offering, _academic.F2, "proposed");

        var result = await OfferingTestData.GenerateAsync(Sf1, request);

        result.Completed.Should().Be(1, because: string.Join(',', result.Skipped.Select(x => x.Reason)));
        var (sections, _) = await SectionTestData.ReadAsync(Sf1, offering);
        var (components, _) = await OfferingTestData.ComponentsAsync(Sf1, offering);
        var seminar = components.Single(c => c.ActivityType == "seminar");
        var seminarGroups = sections.Where(x => x.ComponentId == seminar.Id).SelectMany(x => x.GroupIds).ToList();
        seminarGroups.Should().Contain(accepted, "an accepted group of another faculty is part of the audience the new activity is given to");
        seminarGroups.Should().NotContain(proposed, "a group that is only proposed is not in the audience yet");
        sections.Where(x => x.ComponentId == seminar.Id).Should().OnlyContain(x => x.Series.Count > 0);
    }
}
