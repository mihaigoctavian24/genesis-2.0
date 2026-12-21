using Genesis.Contracts.Calendar;
using Genesis.Database.Tests.Calendar.Infrastructure;
using Genesis.Database.Tests.Infrastructure;

namespace Genesis.Database.Tests.Calendar;

/// <summary>TC-03 (SRS-CAL-03, Q-03): parity follows the week number, so a vacation week between S7 and S8 shifts every later parity, and the stored column agrees.</summary>
public sealed class TC03_ParityColumnTests(PostgresFixture fixture) : IAsyncLifetime
{
    private CalendarTestData _data = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _data = await CalendarTestData.CreateAsync(fixture, nameof(TC03_ParityColumnTests));

    public async ValueTask DisposeAsync() => await _data.DisposeAsync();

    [Fact]
    public async Task TC_03_after_a_vacation_week_between_s7_and_s8_week_8_is_even_in_the_api_and_in_the_column()
    {
        var year = await CalendarApiCalls.CreateYearAsync(_data.AsSg(), "2026-2027", new DateOnly(2026, 9, 28), new DateOnly(2027, 9, 30), ct: Ct);
        var semester = await CalendarApiCalls.CreateSemesterAsync(
            _data.AsSg(),
            new SemesterCreate(year.Id, 1, new DateOnly(2026, 9, 28), new DateOnly(2027, 1, 10), [new DateRangeDto(new DateOnly(2026, 11, 16), new DateOnly(2026, 11, 20))]),
            Ct);

        var weeks = await _data.AsSg().GetFromJsonAsync<TeachingWeekDto[]>($"/api/v1/semesters/{semester.Id}/weeks", Ct);

        weeks.Should().HaveCount(14);
        semester.WeekCount.Should().Be(14);
        weeks![7].Should().Be(new TeachingWeekDto(8, new DateOnly(2026, 11, 23), "even"));
        weeks[6].Monday.Should().Be(new DateOnly(2026, 11, 9));
        weeks.Select(w => w.WeekNo).Should().Equal(Enumerable.Range(1, 14));

        var evenMask = weeks.Where(w => w.Parity == "even").Aggregate(0L, (mask, w) => mask | (1L << (w.WeekNo - 1)));
        evenMask.Should().Be(0x2AAAL);

        await using var s = await Session.BeginAsync(_data.Database, DatabaseRoles.Migrator);
        (await s.ScalarAsync<string>("SELECT parity FROM teaching_week WHERE semester_id = $1 AND week_no = 8", semester.Id)).Should().Be("even");
        (await s.ScalarAsync<string>("SELECT parity FROM teaching_week WHERE semester_id = $1 AND week_no = 7", semester.Id)).Should().Be("odd");
    }
}
