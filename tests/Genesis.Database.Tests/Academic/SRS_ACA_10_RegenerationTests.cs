using System.Net;
using Genesis.Contracts.Academic;
using Genesis.Database.Tests.Calendar.Infrastructure;
using Genesis.Database.Tests.Infrastructure;
using Genesis.Scheduling.Model;

namespace Genesis.Database.Tests.Academic;

/// <summary>
/// SRS-ACA-10 (D-21): changing a component derives its series again by ordinal. A series that stays keeps its id, so what is
/// placed on it stays; a new ordinal is inserted; an ordinal that vanishes is deleted only when nothing refers to it, otherwise
/// the whole change is refused with 409 and nothing is written. The component endpoint needs the entity tag and the initiating
/// faculty's secretariat, and its collection tag changes with every regeneration (D-45).
/// </summary>
public sealed class SRS_ACA_10_RegenerationTests(PostgresFixture fixture) : IAsyncLifetime
{
    private static readonly long FullPeriod = WeekMask.Range(1, 14).ToInt64();
    private static readonly long OddWeeks = WeekMask.Odd(WeekMask.MaxWeeks).Within(WeekMask.Range(1, 14)).ToInt64();

    private AcademicTestData _academic = null!;
    private OfferingTestData _offerings = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _academic = await AcademicTestData.CreateAsync(fixture, nameof(SRS_ACA_10_RegenerationTests));
        _offerings = new OfferingTestData(_academic);
        await _offerings.AddFullPeriodAsync();
    }

    public async ValueTask DisposeAsync() => await _academic.DisposeAsync();

    private HttpClient Sf1 => _academic.Sf(_academic.F1);

    [Fact]
    public async Task SRS_ACA_10_a_placement_survives_a_change_that_leaves_its_series_as_it_is()
    {
        var offered = await _offerings.OfferLectureAsync("REG1", 2);
        var before = await _offerings.StoredSeriesAsync(offered.Lecture.Id);
        await _offerings.PlaceAsync(before.Single().Id, FullPeriod);

        var result = await OfferingTestData.UpdateAsync(
            Sf1,
            offered.Offering,
            offered.Lecture.Id,
            new ComponentUpdate(RoomTypes: ["seminar", "lab"], AudienceLevel: "series"),
            offered.ETag);

        var after = await _offerings.StoredSeriesAsync(offered.Lecture.Id);
        after.Should().Equal(before);
        (await _offerings.PlacementCountAsync(before.Single().Id)).Should().Be(1);
        result.SeriesDiff.Kept.Should().ContainSingle().Which.Ordinal.Should().Be(1);
        result.SeriesDiff.Updated.Should().BeEmpty();
        result.SeriesDiff.Added.Should().BeEmpty();
        result.SeriesDiff.Removed.Should().BeEmpty();

        await using var s = await Session.BeginAsync(_academic.Data.Database, DatabaseRoles.Migrator);
        var placement = await s.RowsAsync("SELECT day_of_week, to_char(start_time, 'HH24:MI'), room_id, week_mask FROM placement WHERE meeting_series_id = $1", before.Single().Id);
        placement.Should().ContainSingle().Which.Should().Equal((short)1, "08:00", _academic.Scenario.Room1, FullPeriod);
    }

    [Fact]
    public async Task SRS_ACA_10_a_series_whose_values_change_is_updated_in_place_and_keeps_its_placement()
    {
        var offered = await _offerings.OfferLectureAsync("REG2", 2);
        var before = (await _offerings.StoredSeriesAsync(offered.Lecture.Id)).Single();

        // The placement holds the odd weeks only, so it still fits the series once that becomes biweekly on the odd weeks.
        await _offerings.PlaceAsync(before.Id, OddWeeks);

        // 14 sessions as a biweekly series: the weekly series of ordinal 1 becomes biweekly, same row
        var result = await OfferingTestData.UpdateAsync(
            Sf1,
            offered.Offering,
            offered.Lecture.Id,
            new ComponentUpdate(RecurrencePolicy: "biweekly", Parity: "odd"),
            offered.ETag);

        (await _offerings.StoredSeriesAsync(offered.Lecture.Id)).Should().Equal(before);
        (await _offerings.PlacementCountAsync(before.Id)).Should().Be(1);
        result.SeriesDiff.Updated.Should().ContainSingle().Which.Ordinal.Should().Be(1);
        result.Component.Sections.Single().Series.Single().Should().Match<SeriesDto>(s => s.Id == before.Id && s.Pattern == "biweekly" && s.Parity == "odd");
    }

    [Fact]
    public async Task SRS_ACA_10_a_new_ordinal_is_added_and_the_series_that_stays_keeps_its_id()
    {
        var offered = await _offerings.OfferLectureAsync("REG3", 2);
        var before = (await _offerings.StoredSeriesAsync(offered.Lecture.Id)).Single();
        await _offerings.PlaceAsync(before.Id, FullPeriod);

        // 28 sessions are two full periods: two weekly series
        var result = await OfferingTestData.UpdateAsync(Sf1, offered.Offering, offered.Lecture.Id, new ComponentUpdate(TotalSessions: 28), offered.ETag);

        var after = await _offerings.StoredSeriesAsync(offered.Lecture.Id);
        after.Select(a => a.Ordinal).Should().Equal(1, 2);
        after[0].Id.Should().Be(before.Id);
        result.SeriesDiff.Kept.Should().ContainSingle().Which.Ordinal.Should().Be(1);
        result.SeriesDiff.Added.Should().ContainSingle().Which.Ordinal.Should().Be(2);
        (await _offerings.PlacementCountAsync(before.Id)).Should().Be(1);
    }

    [Fact]
    public async Task SRS_ACA_10_a_vanished_ordinal_without_placements_is_deleted()
    {
        var offered = await _offerings.OfferLectureAsync("REG4", 4);
        var before = await _offerings.StoredSeriesAsync(offered.Lecture.Id);
        before.Select(b => b.Ordinal).Should().Equal(1, 2);
        await _offerings.PlaceAsync(before[0].Id, FullPeriod);

        var result = await OfferingTestData.UpdateAsync(Sf1, offered.Offering, offered.Lecture.Id, new ComponentUpdate(TotalSessions: 14), offered.ETag);

        (await _offerings.StoredSeriesAsync(offered.Lecture.Id)).Should().Equal(before[0]);
        result.SeriesDiff.Removed.Should().ContainSingle().Which.Ordinal.Should().Be(2);
        result.SeriesDiff.Kept.Should().ContainSingle().Which.Ordinal.Should().Be(1);
    }

    [Fact]
    public async Task SRS_ACA_10_a_vanished_ordinal_with_a_placement_is_409_and_nothing_is_written()
    {
        var offered = await _offerings.OfferLectureAsync("REG5", 4);
        var before = await _offerings.StoredSeriesAsync(offered.Lecture.Id);
        await _offerings.PlaceAsync(before[1].Id, FullPeriod);

        using var response = await OfferingTestData.PutComponentAsync(
            Sf1,
            offered.Offering,
            offered.Lecture.Id,
            new ComponentUpdate(TotalSessions: 14, SessionMinutes: 100),
            offered.ETag);

        var problem = await CalendarApiCalls.ExpectProblemAsync(response, HttpStatusCode.Conflict, "academic.series.regeneration_conflict", Ct);

        // Only the series that something is placed on is named; series 1 changes its length too, but nothing is placed on it.
        problem.Errors!["series"].Should().ContainSingle().Which.Should().Contain("#2").And.Contain("removed");
        (await _offerings.StoredSeriesAsync(offered.Lecture.Id)).Should().Equal(before);
        (await _offerings.PlacementCountAsync(before[1].Id)).Should().Be(1);

        // the component row was rolled back with the series: same sessions, same length, same tag
        var (components, tag) = await OfferingTestData.ComponentsAsync(Sf1, offered.Offering);
        components.Single().Should().Match<ComponentDto>(c => c.TotalSessions == 28 && c.SessionMinutes == 80);
        tag.Should().Be(offered.ETag);
    }

    [Fact]
    public async Task SRS_ACA_10_the_collection_tag_changes_after_regeneration_and_the_new_tag_answers_304()
    {
        var offered = await _offerings.OfferLectureAsync("REG6", 2);
        using var unchanged = await AcademicTestData.SendAsync(Sf1, HttpMethod.Get, $"/api/v1/offerings/{offered.Offering}/components", ifNoneMatch: offered.ETag);
        unchanged.StatusCode.Should().Be(HttpStatusCode.NotModified);

        using var put = await OfferingTestData.PutComponentAsync(Sf1, offered.Offering, offered.Lecture.Id, new ComponentUpdate(TotalSessions: 28), offered.ETag);
        put.StatusCode.Should().Be(HttpStatusCode.OK);
        var newTag = AcademicTestData.TagOf(put);

        newTag.Should().NotBe(offered.ETag);
        using var changed = await AcademicTestData.SendAsync(Sf1, HttpMethod.Get, $"/api/v1/offerings/{offered.Offering}/components", ifNoneMatch: offered.ETag);
        changed.StatusCode.Should().Be(HttpStatusCode.OK);
        AcademicTestData.TagOf(changed).Should().Be(newTag);
        (await AcademicTestData.ReadAsync<ComponentDto[]>(changed)).Single().Sections.Single().Series.Should().HaveCount(2);

        using var again = await AcademicTestData.SendAsync(Sf1, HttpMethod.Get, $"/api/v1/offerings/{offered.Offering}/components", ifNoneMatch: newTag);
        again.StatusCode.Should().Be(HttpStatusCode.NotModified);
    }

    [Fact]
    public async Task SRS_ACA_10_the_tag_of_an_answer_is_the_tag_the_next_change_needs()
    {
        var offered = await _offerings.OfferLectureAsync("REG7", 2);
        using var first = await OfferingTestData.PutComponentAsync(Sf1, offered.Offering, offered.Lecture.Id, new ComponentUpdate(AudienceLevel: "year"), offered.ETag);
        var tag = AcademicTestData.TagOf(first);

        using var second = await OfferingTestData.PutComponentAsync(Sf1, offered.Offering, offered.Lecture.Id, new ComponentUpdate(AudienceLevel: "group"), tag);
        using var star = await OfferingTestData.PutComponentAsync(Sf1, offered.Offering, offered.Lecture.Id, new ComponentUpdate(AudienceLevel: "series"), "*");

        second.StatusCode.Should().Be(HttpStatusCode.OK);
        star.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task SRS_ACA_10_a_change_without_if_match_is_428_and_a_stale_tag_is_412_with_the_current_tag()
    {
        var offered = await _offerings.OfferLectureAsync("REG8", 2);

        using var missing = await OfferingTestData.PutComponentAsync(Sf1, offered.Offering, offered.Lecture.Id, new ComponentUpdate(AudienceLevel: "year"), null);
        using var first = await OfferingTestData.PutComponentAsync(Sf1, offered.Offering, offered.Lecture.Id, new ComponentUpdate(AudienceLevel: "year"), offered.ETag);
        using var stale = await OfferingTestData.PutComponentAsync(Sf1, offered.Offering, offered.Lecture.Id, new ComponentUpdate(AudienceLevel: "group"), offered.ETag);

        missing.StatusCode.Should().Be(HttpStatusCode.PreconditionRequired);
        first.StatusCode.Should().Be(HttpStatusCode.OK);
        stale.StatusCode.Should().Be(HttpStatusCode.PreconditionFailed);
        AcademicTestData.TagOf(stale).Should().NotBe(offered.ETag);
    }

    [Fact]
    public async Task SRS_ACA_10_the_secretariat_of_another_faculty_cannot_change_the_component()
    {
        var offered = await _offerings.OfferLectureAsync("REG9", 2);

        using var response = await OfferingTestData.PutComponentAsync(
            _academic.Sf(_academic.F2),
            offered.Offering,
            offered.Lecture.Id,
            new ComponentUpdate(AudienceLevel: "series"),
            offered.ETag);

        response.StatusCode.Should().BeOneOf(HttpStatusCode.Forbidden, HttpStatusCode.NotFound);
        (await OfferingTestData.ComponentsAsync(Sf1, offered.Offering)).ETag.Should().Be(offered.ETag);
    }

    [Fact]
    public async Task SRS_ACA_10_a_component_that_is_not_of_the_offering_is_404()
    {
        var offered = await _offerings.OfferLectureAsync("REG10", 2);

        using var response = await OfferingTestData.PutComponentAsync(Sf1, offered.Offering, Guid.CreateVersion7(), new ComponentUpdate(AudienceLevel: "series"), "*");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task SRS_ACA_10_a_series_whose_new_weeks_its_placement_would_not_fit_is_409_and_nothing_is_written()
    {
        var offered = await _offerings.OfferLectureAsync("REG10", 2);
        var before = (await _offerings.StoredSeriesAsync(offered.Lecture.Id)).Single();
        await _offerings.PlaceAsync(before.Id, FullPeriod);

        // Biweekly on the odd weeks: the placement on all 14 weeks would hold even weeks the series no longer has.
        using var response = await OfferingTestData.PutComponentAsync(
            Sf1,
            offered.Offering,
            offered.Lecture.Id,
            new ComponentUpdate(RecurrencePolicy: "biweekly", Parity: "odd"),
            offered.ETag);

        var problem = await CalendarApiCalls.ExpectProblemAsync(response, HttpStatusCode.Conflict, "academic.series.regeneration_conflict", Ct);
        problem.Errors!["series"].Should().ContainSingle().Which.Should().Contain("#1").And.Contain("no longer fit");
        var (components, tag) = await OfferingTestData.ComponentsAsync(Sf1, offered.Offering);
        tag.Should().Be(offered.ETag);
        components.Single().Sections.Single().Series.Single().Pattern.Should().Be("weekly");
    }

    [Fact]
    public async Task SRS_ACA_10_a_new_session_length_is_refused_while_a_placement_holds_the_old_one()
    {
        var offered = await _offerings.OfferLectureAsync("REG11", 2);
        var before = (await _offerings.StoredSeriesAsync(offered.Lecture.Id)).Single();
        await _offerings.PlaceAsync(before.Id, FullPeriod);

        using var response = await OfferingTestData.PutComponentAsync(Sf1, offered.Offering, offered.Lecture.Id, new ComponentUpdate(SessionMinutes: 100), offered.ETag);

        await CalendarApiCalls.ExpectProblemAsync(response, HttpStatusCode.Conflict, "academic.series.regeneration_conflict", Ct);
        (await OfferingTestData.ComponentsAsync(Sf1, offered.Offering)).Components.Single().SessionMinutes.Should().Be(80);
    }

    [Fact]
    public async Task SRS_ACA_10_the_database_refuses_a_series_change_its_placement_would_not_fit_whoever_writes_it()
    {
        var offered = await _offerings.OfferLectureAsync("REG12", 2);
        var before = (await _offerings.StoredSeriesAsync(offered.Lecture.Id)).Single();
        await _offerings.PlaceAsync(before.Id, FullPeriod);

        await using var s = await Session.BeginAsync(_academic.Data.Database, DatabaseRoles.Migrator);
        await s.ExpectErrorAsync("23514", "placement_fits_series", "UPDATE meeting_series SET week_pattern = 'biweekly', parity = 'even' WHERE id = $1", before.Id);
    }
}
