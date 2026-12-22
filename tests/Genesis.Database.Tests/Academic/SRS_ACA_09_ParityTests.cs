using System.Net;
using Genesis.Contracts.Academic;
using Genesis.Database.Tests.Infrastructure;
using Genesis.Scheduling.Model;

namespace Genesis.Database.Tests.Academic;

/// <summary>
/// SRS-ACA-09 (D-20, BR-09): the parity of a biweekly component is free, odd or even; a fixed parity narrows the series to the
/// weeks of the delivery period with that parity, a period of odd length gets the derivation's own proposal, and a parity that
/// would give another number of sessions than the component has is refused.
/// </summary>
public sealed class SRS_ACA_09_ParityTests(PostgresFixture fixture) : IAsyncLifetime
{
    private static readonly WeekMask Full = WeekMask.Range(1, 14);

    private AcademicTestData _academic = null!;
    private OfferingTestData _offerings = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _academic = await AcademicTestData.CreateAsync(fixture, nameof(SRS_ACA_09_ParityTests));
        _offerings = new OfferingTestData(_academic);
        await _offerings.AddFullPeriodAsync();
    }

    public async ValueTask DisposeAsync() => await _academic.DisposeAsync();

    private HttpClient Sf1 => _academic.Sf(_academic.F1);

    // The weeks a biweekly series with a fixed parity meets: the weeks of the period with that parity.
    private static IEnumerable<int> BiweeklyWeeks(string parity, WeekMask period) =>
        (parity == "odd" ? WeekMask.Odd(WeekMask.MaxWeeks) : WeekMask.Even(WeekMask.MaxWeeks)).Within(period).Weeks();

    [Theory]
    [InlineData("odd")]
    [InlineData("even")]
    public async Task SRS_ACA_09_a_fixed_parity_on_a_biweekly_component_gives_the_series_that_parity_and_seven_weeks(string parity)
    {
        // 1 weekly hour on 14 weeks is 7 sessions: either parity has exactly 7 weeks
        var offered = await _offerings.OfferLectureAsync("PAR" + parity, 1);

        var result = await OfferingTestData.UpdateAsync(
            Sf1,
            offered.Offering,
            offered.Lecture.Id,
            new ComponentUpdate(RecurrencePolicy: "biweekly", Parity: parity),
            offered.ETag);

        result.Component.Should().Match<ComponentDto>(c => c.RecurrencePolicy == "biweekly" && c.Parity == parity);
        var series = result.Component.Sections.Single().Series.Should().ContainSingle().Subject;
        series.Should().Match<SeriesDto>(s => s.Pattern == "biweekly" && s.Parity == parity);
        BiweeklyWeeks(parity, Full).Should().HaveCount(result.Component.TotalSessions);
    }

    [Fact]
    public async Task SRS_ACA_09_a_derived_component_takes_a_fixed_parity_for_its_biweekly_remainder()
    {
        var offered = await _offerings.OfferLectureAsync("PARD", 1);

        var result = await OfferingTestData.UpdateAsync(Sf1, offered.Offering, offered.Lecture.Id, new ComponentUpdate(Parity: "even"), offered.ETag);

        result.Component.Sections.Single().Series.Should().ContainSingle().Which.Should().Match<SeriesDto>(s => s.Pattern == "biweekly" && s.Parity == "even");
        result.Component.RecurrencePolicy.Should().Be("derived");
    }

    [Fact]
    public async Task SRS_ACA_09_a_parity_on_a_weekly_component_is_422()
    {
        var offered = await _offerings.OfferLectureAsync("PARW", 2);

        using var response = await OfferingTestData.PutComponentAsync(
            Sf1,
            offered.Offering,
            offered.Lecture.Id,
            new ComponentUpdate(RecurrencePolicy: "weekly", Parity: "odd"),
            offered.ETag);

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await response.Content.ReadAsStringAsync(Ct)).Should().Contain("parity");
    }

    [Fact]
    public async Task SRS_ACA_09_leaving_the_biweekly_policy_drops_the_parity_the_component_had()
    {
        var offered = await _offerings.OfferLectureAsync("PARX", 1);
        var odd = await OfferingTestData.UpdateAsync(Sf1, offered.Offering, offered.Lecture.Id, new ComponentUpdate(RecurrencePolicy: "biweekly", Parity: "odd"), offered.ETag);
        var tag = (await OfferingTestData.ComponentsAsync(Sf1, offered.Offering)).ETag;

        var weekly = await OfferingTestData.UpdateAsync(Sf1, offered.Offering, offered.Lecture.Id, new ComponentUpdate(RecurrencePolicy: "weekly"), tag);

        odd.Component.Parity.Should().Be("odd");
        weekly.Component.Should().Match<ComponentDto>(c => c.RecurrencePolicy == "weekly" && c.Parity == "free");
        weekly.Component.Sections.Single().Series.Should().ContainSingle().Which.Should().Match<SeriesDto>(s => s.Pattern == "weekly" && s.Parity == "free");
    }

    [Fact]
    public async Task SRS_ACA_09_a_period_of_odd_length_gets_the_parity_the_derivation_proposes()
    {
        // M1 has the 7 weeks 1..7; 1 weekly hour is 4 sessions: only the odd weeks 1, 3, 5, 7 are four
        var offered = await _offerings.OfferLectureAsync("PARM", 1, "modular");

        var proposed = offered.Lecture.Sections.Single().Series.Should().ContainSingle().Subject;
        proposed.Should().Match<SeriesDto>(s => s.Pattern == "biweekly" && s.Parity == "odd");
        BiweeklyWeeks("odd", WeekMask.Range(1, 7)).Should().HaveCount(offered.Lecture.TotalSessions);

        // asking for it again, with the parity free, keeps the proposal
        var again = await OfferingTestData.UpdateAsync(Sf1, offered.Offering, offered.Lecture.Id, new ComponentUpdate(Parity: "free"), offered.ETag);
        again.Component.Sections.Single().Series.Single().Parity.Should().Be("odd");
        again.SeriesDiff.Kept.Should().ContainSingle();
    }

    [Fact]
    public async Task SRS_ACA_09_a_parity_that_gives_another_number_of_sessions_is_422_and_writes_nothing()
    {
        var offered = await _offerings.OfferLectureAsync("PARE", 1, "modular");

        using var response = await OfferingTestData.PutComponentAsync(Sf1, offered.Offering, offered.Lecture.Id, new ComponentUpdate(Parity: "even"), offered.ETag);

        // the even weeks 2, 4, 6 are three, not four
        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await response.Content.ReadAsStringAsync(Ct)).Should().Contain("derivation.parity_count_mismatch");
        var (components, tag) = await OfferingTestData.ComponentsAsync(Sf1, offered.Offering);
        tag.Should().Be(offered.ETag);
        components.Single().Parity.Should().Be("free");
    }
}
