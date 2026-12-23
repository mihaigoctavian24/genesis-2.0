using System.Net;
using Genesis.Contracts.Calendar;
using Genesis.Contracts.Errors;
using Genesis.Database.Tests.Calendar.Infrastructure;
using Genesis.Database.Tests.Infrastructure;

namespace Genesis.Database.Tests.Calendar;

/// <summary>
/// D-38: a delivery period the general secretariat defines carries an optional English label next to its Romanian one;
/// the default periods have none (the interface translates them from their code).
/// </summary>
public sealed class D38_DeliveryPeriodLabelEnTests(PostgresFixture fixture) : IAsyncLifetime
{
    private CalendarTestData _data = null!;
    private SemesterDto _semester = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _data = await CalendarTestData.CreateAsync(fixture, nameof(D38_DeliveryPeriodLabelEnTests));
        var year = SRS_CAL_02_SemesterCreationTests.Year202627();
        var created = await CalendarApiCalls.CreateYearAsync(_data.AsSg(), "2026-2027", year.StartDate, year.EndDate, year.Semesters, Ct);
        _semester = (await _data.AsSg().GetFromJsonAsync<SemesterDto[]>($"/api/v1/semesters?academicYear={created.Id}", Ct))![0];
    }

    public async ValueTask DisposeAsync() => await _data.DisposeAsync();

    private static DeliveryPeriodInput M1 => new("M1", "Modulul 1", [1, 2, 3, 4, 5, 6, 7]);

    private static DeliveryPeriodInput M2 => new("M2", "Modulul 2", [8, 9, 10, 11, 12, 13, 14]);

    private async Task<HttpResponseMessage> PutAsync(IEnumerable<DeliveryPeriodInput> periods)
    {
        var client = _data.AsSg();
        return await CalendarApiCalls.PutPeriodsAsync(client, _semester.Id, periods, await CalendarApiCalls.PeriodsETagAsync(client, _semester.Id, Ct), Ct);
    }

    private async Task<DeliveryPeriodDto[]> ReadAsync() =>
        (await _data.AsSg().GetFromJsonAsync<DeliveryPeriodDto[]>($"/api/v1/semesters/{_semester.Id}/delivery-periods", Ct))!;

    [Fact]
    public async Task The_default_periods_have_no_English_label()
    {
        (await ReadAsync()).Should().OnlyContain(p => p.LabelEn == null);
    }

    [Fact]
    public async Task A_period_with_an_English_label_returns_it_on_the_put_and_on_the_get()
    {
        var response = await PutAsync([M1, M2, new("INT", "Bloc intensiv", [1, 2, 3], "Intensive block")]);

        response.StatusCode.Should().Be(HttpStatusCode.OK, because: await response.Content.ReadAsStringAsync(Ct));
        (await response.Content.ReadFromJsonAsync<DeliveryPeriodDto[]>(Ct))!.Single(p => p.Code == "INT").LabelEn.Should().Be("Intensive block");
        (await ReadAsync()).Single(p => p.Code == "INT").LabelEn.Should().Be("Intensive block");
    }

    [Fact]
    public async Task A_period_without_an_English_label_has_null()
    {
        var response = await PutAsync([M1, M2, new("INT", "Bloc intensiv", [1, 2, 3])]);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadAsync()).Single(p => p.Code == "INT").LabelEn.Should().BeNull();
    }

    [Fact]
    public async Task Replacing_the_period_changes_or_clears_the_English_label()
    {
        (await PutAsync([M1, M2, new("INT", "Bloc intensiv", [1, 2, 3], "Intensive block")])).StatusCode.Should().Be(HttpStatusCode.OK);
        (await PutAsync([M1, M2, new("INT", "Bloc intensiv", [1, 2, 3], "Crash block")])).StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadAsync()).Single(p => p.Code == "INT").LabelEn.Should().Be("Crash block");

        (await PutAsync([M1, M2, new("INT", "Bloc intensiv", [1, 2, 3], "  ")])).StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadAsync()).Single(p => p.Code == "INT").LabelEn.Should().BeNull();
    }

    [Fact]
    public async Task An_English_label_longer_than_the_Romanian_limit_is_422_on_that_field()
    {
        var response = await PutAsync([M1, M2, new("INT", "Bloc intensiv", [1, 2, 3], new string('x', 101))]);

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        var problem = (await response.Content.ReadFromJsonAsync<GenesisProblem>(Ct))!;
        problem.Code.Should().Be("validation.failed");
        problem.Errors.Should().ContainKey("periods[2].labelEn");
    }
}
