using Genesis.Api.Modules.Calendar.Application;
using Genesis.Api.Modules.Calendar.Public;
using Genesis.Database.Tests.Calendar.Infrastructure;
using Genesis.Database.Tests.Infrastructure;
using Genesis.Scheduling.Model;

namespace Genesis.Database.Tests.Calendar;

/// <summary>The read surface other modules use: weeks, week of a date, period masks and phases of one semester (P05 §6.1, D-29).</summary>
public sealed class SemesterCalendarTests(PostgresFixture fixture) : IAsyncLifetime
{
    private CalendarServiceHarness _harness = null!;
    private Guid _semesterId;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _harness = await CalendarServiceHarness.CreateAsync(fixture, nameof(SemesterCalendarTests));
        var year = await _harness.Years.CreateAsync(SRS_CAL_02_SemesterCreationTests.Year202627(), Ct);
        year.IsSuccess.Should().BeTrue();
        var semesters = await _harness.Queries.ListAsync(year.Value.Id, null, Ct);
        _semesterId = semesters.Value.Semesters[0].Id;
    }

    public async ValueTask DisposeAsync() => await _harness.DisposeAsync();

    private SemesterCalendar CalendarFor(params string[] roles)
    {
        var caller = new FixedCaller(_harness.Actor, roles);
        return new SemesterCalendar(new CalendarReadScope(_harness.UnitOfWork, caller), new SemesterCalendarReader(new CalendarAccess(caller)));
    }

    [Fact]
    public async Task GetAsync_returns_the_weeks_with_their_Monday_and_parity()
    {
        var view = await CalendarFor("general_secretariat").GetAsync(_semesterId, Ct);

        view.Should().NotBeNull();
        view!.SemesterId.Should().Be(_semesterId);
        view.Weeks.Should().HaveCount(14);
        view.Weeks[0].Should().Be(new SemesterWeekView(1, new DateOnly(2026, 9, 28), "odd"));
        view.Weeks[6].Should().Be(new SemesterWeekView(7, new DateOnly(2026, 11, 9), "odd"));
        view.Weeks[13].Parity.Should().Be("even");
    }

    [Fact]
    public async Task WeekOf_finds_the_week_of_a_date_and_is_null_outside_the_teaching_weeks()
    {
        var view = (await CalendarFor("general_secretariat").GetAsync(_semesterId, Ct))!;

        view.WeekOf(new DateOnly(2026, 11, 12)).Should().Be(7);
        view.WeekOf(new DateOnly(2026, 9, 28)).Should().Be(1);
        view.WeekOf(new DateOnly(2026, 10, 4)).Should().Be(1, because: "Sunday belongs to the week that started on Monday");
        view.WeekOf(new DateOnly(2026, 12, 23)).Should().BeNull(because: "the vacation weeks are not teaching weeks");
        view.WeekOf(new DateOnly(2026, 9, 27)).Should().BeNull();
    }

    [Fact]
    public async Task PeriodMask_answers_by_code_and_by_identifier()
    {
        var view = (await CalendarFor("general_secretariat").GetAsync(_semesterId, Ct))!;

        view.PeriodMask("M1").Should().Be(new WeekMask(0x007F));
        view.PeriodMask("M2").Should().Be(new WeekMask(0x3F80));
        view.PeriodMask("FULL").Should().Be(new WeekMask(0x3FFF));
        view.PeriodMask("NOPE").Should().Be(WeekMask.Empty);

        await using var s = await Session.BeginAsync(_harness.Database, DatabaseRoles.Migrator);
        var rows = await s.RowsAsync("SELECT id, week_mask FROM delivery_period WHERE semester_id = $1", _semesterId);
        rows.Should().HaveCount(3);
        foreach (var row in rows)
        {
            view.PeriodMask((Guid)row[0]!).ToInt64().Should().Be((long)row[1]!);
        }

        view.PeriodMask(Guid.NewGuid()).Should().Be(WeekMask.Empty);
    }

    [Fact]
    public async Task GetAsync_on_an_unknown_semester_is_null()
    {
        (await CalendarFor("general_secretariat").GetAsync(Guid.NewGuid(), Ct)).Should().BeNull();
    }

    [Fact]
    public async Task A_semester_in_setup_is_null_for_a_caller_without_roles()
    {
        (await CalendarFor().GetAsync(_semesterId, Ct)).Should().BeNull();
    }

    [Fact]
    public async Task CurrentPhase_is_null_without_phases_and_follows_the_phase_windows_once_they_exist()
    {
        var calendar = CalendarFor("general_secretariat");
        (await calendar.GetAsync(_semesterId, Ct))!.CurrentPhase(new DateOnly(2026, 9, 15)).Should().BeNull();

        await using (var s = await Session.BeginAsync(_harness.Database, DatabaseRoles.Migrator))
        {
            await s.ExecAsync(
                "INSERT INTO planning_phase (semester_id, phase_no, name, starts_on, ends_on) VALUES ($1, 1, 'Faza 1', '2026-09-01', '2026-09-30'), ($1, 2, 'Faza 2', '2026-10-01', '2026-10-31')",
                _semesterId);
            await s.CommitAsync();
        }

        var view = (await calendar.GetAsync(_semesterId, Ct))!;
        view.CurrentPhase(new DateOnly(2026, 9, 15)).Should().Be(1);
        view.CurrentPhase(new DateOnly(2026, 9, 30)).Should().Be(1, because: "the window includes its last day");
        view.CurrentPhase(new DateOnly(2026, 10, 1)).Should().Be(2);
        view.CurrentPhase(new DateOnly(2026, 11, 1)).Should().BeNull();
    }
}
