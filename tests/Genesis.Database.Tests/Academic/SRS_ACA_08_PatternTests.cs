using System.Net;
using Genesis.Contracts.Academic;
using Genesis.Database.Tests.Infrastructure;
using Genesis.Scheduling.Model;

namespace Genesis.Database.Tests.Academic;

/// <summary>
/// SRS-ACA-06 and SRS-ACA-08 (D-20): a component is edited through the API; a pattern that could not be derived regularly is
/// proposed as a uniform mask and flagged until the secretariat confirms or chooses the weeks; a mask is checked against the
/// delivery period (BR-10) and a mask whose weeks differ in number from the sessions is a warning, not an error.
/// </summary>
public sealed class SRS_ACA_08_PatternTests(PostgresFixture fixture) : IAsyncLifetime
{
    private const string MismatchCode = "academic.component.mask_session_mismatch";

    private AcademicTestData _academic = null!;
    private OfferingTestData _offerings = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _academic = await AcademicTestData.CreateAsync(fixture, nameof(SRS_ACA_08_PatternTests));
        _offerings = new OfferingTestData(_academic);
        await _offerings.AddFullPeriodAsync();
    }

    public async ValueTask DisposeAsync() => await _academic.DisposeAsync();

    private HttpClient Sf1 => _academic.Sf(_academic.F1);

    // 14 weeks: 1 weekly hour is 7 sessions; asking for 10 leaves no regular pattern, so the series is spread and flagged.
    private async Task<(OfferedLecture Offered, ComponentUpdateResultDto Ambiguous)> OfferAmbiguousAsync(string code)
    {
        var offered = await _offerings.OfferLectureAsync(code, 1);
        offered.Lecture.NeedsPattern.Should().BeFalse();
        var ambiguous = await OfferingTestData.UpdateAsync(Sf1, offered.Offering, offered.Lecture.Id, new ComponentUpdate(TotalSessions: 10), offered.ETag);
        return (offered, ambiguous);
    }

    private async Task<string> TagAsync(Guid offering) => (await OfferingTestData.ComponentsAsync(Sf1, offering)).ETag;

    [Fact]
    public async Task SRS_ACA_08_an_ambiguous_count_is_persisted_with_the_uniform_mask_and_needs_a_pattern()
    {
        var (_, ambiguous) = await OfferAmbiguousAsync("AMB1");

        ambiguous.Component.Should().Match<ComponentDto>(c => c.TotalSessions == 10 && c.RecurrencePolicy == "derived" && c.NeedsPattern);
        var series = ambiguous.Component.Sections.Single().Series.Should().ContainSingle().Subject;
        series.Pattern.Should().Be("custom");
        series.Weeks.Should().HaveCount(10);
        WeekMask.FromInt64(series.WeekMask!.Value).IsSubsetOf(WeekMask.Range(1, 14)).Should().BeTrue();
        ambiguous.Warnings.Should().BeEmpty();
        ambiguous.SeriesDiff.Updated.Should().ContainSingle().Which.Ordinal.Should().Be(1);
    }

    [Fact]
    public async Task SRS_ACA_08_confirming_a_custom_mask_inside_the_period_clears_the_flag()
    {
        var (offered, _) = await OfferAmbiguousAsync("AMB2");
        var mask = WeekMask.Range(1, 10).ToInt64();

        var confirmed = await OfferingTestData.UpdateAsync(
            Sf1,
            offered.Offering,
            offered.Lecture.Id,
            new ComponentUpdate(RecurrencePolicy: "custom", CustomWeekMask: mask),
            await TagAsync(offered.Offering));

        confirmed.Component.Should().Match<ComponentDto>(c => c.RecurrencePolicy == "custom" && c.CustomWeekMask == mask && !c.NeedsPattern);
        var series = confirmed.Component.Sections.Single().Series.Should().ContainSingle().Subject;
        series.Should().Match<SeriesDto>(s => s.Pattern == "custom" && s.WeekMask == mask);
        series.Weeks.Should().Equal(Enumerable.Range(1, 10));
        confirmed.Warnings.Should().BeEmpty();
    }

    [Fact]
    public async Task SRS_ACA_08_a_mask_with_a_week_outside_the_period_is_422_and_writes_nothing()
    {
        var (offered, _) = await OfferAmbiguousAsync("AMB3");
        var tag = await TagAsync(offered.Offering);

        using var response = await OfferingTestData.PutComponentAsync(
            Sf1,
            offered.Offering,
            offered.Lecture.Id,
            new ComponentUpdate(RecurrencePolicy: "custom", CustomWeekMask: WeekMask.FromWeeks([1, 2, 3, 4, 5, 6, 7, 8, 9, 15]).ToInt64()),
            tag);

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await response.Content.ReadAsStringAsync(Ct)).Should().Contain("customWeekMask");
        (await TagAsync(offered.Offering)).Should().Be(tag);
    }

    [Fact]
    public async Task SRS_ACA_08_a_custom_policy_without_a_mask_is_422()
    {
        var offered = await _offerings.OfferLectureAsync("NOMASK", 1);

        using var response = await OfferingTestData.PutComponentAsync(Sf1, offered.Offering, offered.Lecture.Id, new ComponentUpdate(RecurrencePolicy: "custom"), offered.ETag);

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await response.Content.ReadAsStringAsync(Ct)).Should().Contain("customWeekMask");
    }

    [Fact]
    public async Task SRS_ACA_08_a_mask_of_nine_weeks_for_ten_sessions_is_accepted_with_a_warning()
    {
        var (offered, _) = await OfferAmbiguousAsync("MIS9");

        var result = await OfferingTestData.UpdateAsync(
            Sf1,
            offered.Offering,
            offered.Lecture.Id,
            new ComponentUpdate(RecurrencePolicy: "custom", CustomWeekMask: WeekMask.Range(1, 9).ToInt64()),
            await TagAsync(offered.Offering));

        result.Warnings.Should().ContainSingle().Which.Should().Be(new ComponentWarningDto(MismatchCode, 9, 10));
        result.Component.Sections.Single().Series.Single().Weeks.Should().HaveCount(9);
        result.Component.NeedsPattern.Should().BeFalse();
    }

    [Fact]
    public async Task SRS_ACA_08_a_matching_mask_has_no_warning()
    {
        var (offered, _) = await OfferAmbiguousAsync("MIS10");

        var result = await OfferingTestData.UpdateAsync(
            Sf1,
            offered.Offering,
            offered.Lecture.Id,
            new ComponentUpdate(RecurrencePolicy: "custom", CustomWeekMask: WeekMask.Range(3, 12).ToInt64()),
            await TagAsync(offered.Offering));

        result.Warnings.Should().BeEmpty();
    }

    [Fact]
    public async Task SRS_ACA_06_the_editable_fields_are_written_and_the_answer_reads_them_back()
    {
        var offered = await _offerings.OfferLectureAsync("EDIT1", 2);

        var result = await OfferingTestData.UpdateAsync(
            Sf1,
            offered.Offering,
            offered.Lecture.Id,
            new ComponentUpdate(
                TotalSessions: 12,
                SessionMinutes: 100,
                AudienceLevel: "year",
                RoomTypes: ["seminar", "lecture_room", "seminar"],
                RequiredFeatures: AcademicTestData.Json("""{"projector":true,"pcs":20}"""),
                RecurrencePolicy: "derived",
                Parity: "free"),
            offered.ETag);

        result.Component.Should().Match<ComponentDto>(c => c.TotalSessions == 12 && c.SessionMinutes == 100 && c.AudienceLevel == "year");
        result.Component.RoomTypes.Should().BeEquivalentTo("seminar", "lecture_room");
        result.Component.RequiredFeatures.GetProperty("projector").GetBoolean().Should().BeTrue();
        result.Component.RequiredFeatures.GetProperty("pcs").GetInt32().Should().Be(20);
        result.Component.Sections.Single().Series.Should().OnlyContain(s => s.DurationMinutes == 100);

        var (read, _) = await OfferingTestData.ComponentsAsync(Sf1, offered.Offering);
        var stored = read.Single(c => c.Id == offered.Lecture.Id);
        stored.RequiredFeatures.GetRawText().Should().Be(result.Component.RequiredFeatures.GetRawText());
        stored.Should().BeEquivalentTo(result.Component, o => o.Excluding(c => c.RequiredFeatures));
    }

    [Theory]
    [InlineData("""{"totalSessions":0}""", "totalSessions")]
    [InlineData("""{"totalSessions":127}""", "totalSessions")]
    [InlineData("""{"sessionMinutes":7}""", "sessionMinutes")]
    [InlineData("""{"sessionMinutes":725}""", "sessionMinutes")]
    [InlineData("""{"audienceLevel":"campus"}""", "audienceLevel")]
    [InlineData("""{"roomTypes":[]}""", "roomTypes")]
    [InlineData("""{"roomTypes":["ballroom"]}""", "roomTypes")]
    [InlineData("""{"recurrencePolicy":"monthly"}""", "recurrencePolicy")]
    [InlineData("""{"parity":"sometimes"}""", "parity")]
    [InlineData("""{"requiredFeatures":{"hoverboard":true}}""", "requiredFeatures")]
    [InlineData("""{"requiredFeatures":[1]}""", "requiredFeatures")]
    public async Task SRS_ACA_06_an_invalid_field_is_422_naming_it_and_writes_nothing(string json, string field)
    {
        var offered = await _offerings.OfferLectureAsync("BAD" + Math.Abs(json.GetHashCode(StringComparison.Ordinal) % 100000), 1);
        using var content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
        using var request = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/offerings/{offered.Offering}/components/{offered.Lecture.Id}") { Content = content };
        request.Headers.TryAddWithoutValidation("If-Match", offered.ETag);

        using var response = await Sf1.SendAsync(request, Ct);

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity, because: await response.Content.ReadAsStringAsync(Ct));
        (await response.Content.ReadAsStringAsync(Ct)).Should().Contain(field);
        (await TagAsync(offered.Offering)).Should().Be(offered.ETag);
    }

    [Fact]
    public async Task SRS_ACA_06_a_session_longer_than_the_widest_day_window_is_422()
    {
        var offered = await _offerings.OfferLectureAsync("LONG1", 1);
        await using var s = await Session.BeginAsync(_academic.Data.Database, DatabaseRoles.Migrator);
        var widest = await s.ScalarAsync<int>(
            "SELECT max(EXTRACT(EPOCH FROM (w->>1)::time - (w->>0)::time) / 60)::int FROM time_grid g, jsonb_each(g.day_window) d(k, w) WHERE g.id = $1",
            _academic.TimeGrid);

        using var response = await OfferingTestData.PutComponentAsync(Sf1, offered.Offering, offered.Lecture.Id, new ComponentUpdate(SessionMinutes: ((widest / 5) + 1) * 5), offered.ETag);

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await response.Content.ReadAsStringAsync(Ct)).Should().Contain("sessionMinutes");
    }
}
