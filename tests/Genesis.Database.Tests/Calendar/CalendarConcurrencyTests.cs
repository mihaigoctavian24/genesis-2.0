using System.Net;
using Genesis.Contracts.Calendar;
using Genesis.Database.Tests.Calendar.Infrastructure;
using Genesis.Database.Tests.Infrastructure;

namespace Genesis.Database.Tests.Calendar;

/// <summary>D-27, Pitfall 6: two writers holding the same entity tag cannot both win; the loser gets 412 after the winner committed.</summary>
public sealed class CalendarConcurrencyTests(PostgresFixture fixture) : IAsyncLifetime
{
    private CalendarTestData _data = null!;
    private SemesterDto _semester = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _data = await CalendarTestData.CreateAsync(fixture, nameof(CalendarConcurrencyTests));
        var year = SRS_CAL_02_SemesterCreationTests.Year202627();
        var created = await CalendarApiCalls.CreateYearAsync(_data.AsSg(), "2026-2027", year.StartDate, year.EndDate, year.Semesters, Ct);
        _semester = (await _data.AsSg().GetFromJsonAsync<SemesterDto[]>($"/api/v1/semesters?academicYear={created.Id}", Ct))![0];
    }

    public async ValueTask DisposeAsync() => await _data.DisposeAsync();

    [Fact]
    public async Task Two_concurrent_puts_with_the_same_etag_yield_one_200_and_one_412()
    {
        var mondays = (await _data.AsSg().GetFromJsonAsync<TeachingWeekDto[]>($"/api/v1/semesters/{_semester.Id}/weeks", Ct))!.Select(w => w.Monday).ToList();
        var etag = await CalendarApiCalls.WeeksETagAsync(_data.AsSg(), _semester.Id, Ct);

        // Different bodies, so a lost update would show; both start together with the same tag.
        var results = await Task.WhenAll(
            CalendarApiCalls.PutWeeksAsync(_data.AsSg(), _semester.Id, mondays.Take(13), etag, Ct),
            CalendarApiCalls.PutWeeksAsync(_data.AsSg(), _semester.Id, mondays.Take(12), etag, Ct));

        results.Select(r => r.StatusCode).Order().Should().Equal(HttpStatusCode.OK, HttpStatusCode.PreconditionFailed);
        var winner = (await results.Single(r => r.StatusCode == HttpStatusCode.OK).Content.ReadFromJsonAsync<TeachingWeekDto[]>(Ct))!;
        var stored = await _data.AsSg().GetFromJsonAsync<TeachingWeekDto[]>($"/api/v1/semesters/{_semester.Id}/weeks", Ct);
        stored!.Should().Equal(winner, because: "the stored weeks are exactly the winner's");
        foreach (var result in results)
        {
            result.Dispose();
        }
    }

    [Fact]
    public async Task Two_concurrent_patches_with_the_same_etag_yield_one_200_and_one_412()
    {
        var etag = await CalendarApiCalls.SemesterETagAsync(_data.AsSg(), _semester.Id, Ct);

        var results = await Task.WhenAll(
            CalendarApiCalls.PatchSemesterAsync(_data.AsSg(), _semester.Id, new { status = "planning" }, etag, Ct),
            CalendarApiCalls.PatchSemesterAsync(_data.AsSg(), _semester.Id, new { endDate = "2027-01-24" }, etag, Ct));

        results.Select(r => r.StatusCode).Order().Should().Equal(HttpStatusCode.OK, HttpStatusCode.PreconditionFailed);
        foreach (var result in results)
        {
            result.Dispose();
        }
    }

    [Fact]
    public async Task A_put_does_not_change_the_etag_of_the_semester_row()
    {
        var before = await CalendarApiCalls.SemesterETagAsync(_data.AsSg(), _semester.Id, Ct);
        var mondays = (await _data.AsSg().GetFromJsonAsync<TeachingWeekDto[]>($"/api/v1/semesters/{_semester.Id}/weeks", Ct))!.Select(w => w.Monday).ToList();

        using var response = await CalendarApiCalls.PutWeeksAsync(_data.AsSg(), _semester.Id, mondays.Take(13), await CalendarApiCalls.WeeksETagAsync(_data.AsSg(), _semester.Id, Ct), Ct);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await CalendarApiCalls.SemesterETagAsync(_data.AsSg(), _semester.Id, Ct)).Should().Be(before);
    }
}
