using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Modules.Calendar.Application;
using Genesis.Api.Modules.Calendar.Domain;
using Genesis.Api.Modules.Calendar.Persistence;
using Genesis.Database.Tests.Calendar.Infrastructure;
using Genesis.Database.Tests.Infrastructure;
using Genesis.Scheduling.Model;

namespace Genesis.Database.Tests.Calendar;

/// <summary>
/// D-05: the calendar and the semester lookup read inside a transaction the caller already holds, so they see what that
/// transaction has written and not yet committed, and the overloads that take a scope answer what the others answer.
/// </summary>
public sealed class D05_CalendarInCallerTransactionTests(PostgresFixture fixture) : IAsyncLifetime
{
    private CalendarServiceHarness _harness = null!;
    private Guid _semesterId;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _harness = await CalendarServiceHarness.CreateAsync(fixture, nameof(D05_CalendarInCallerTransactionTests));
        var year = await _harness.Years.CreateAsync(SRS_CAL_02_SemesterCreationTests.Year202627(), Ct);
        year.IsSuccess.Should().BeTrue();
        _semesterId = (await _harness.Queries.ListAsync(year.Value.Id, null, Ct)).Value.Semesters[0].Id;
    }

    public async ValueTask DisposeAsync() => await _harness.DisposeAsync();

    private (FixedCaller Caller, SemesterCalendar Calendar, SemesterLookup Lookup) Services()
    {
        var caller = new FixedCaller(_harness.Actor, "general_secretariat");
        var readScope = new CalendarReadScope(_harness.UnitOfWork, caller);
        var access = new CalendarAccess(caller);
        var queries = new SemesterQueries(access, _harness.RowsFor(caller));
        return (caller, new SemesterCalendar(readScope, new SemesterCalendarReader(access)), new SemesterLookup(readScope, queries, new InstitutionTimeZone(), TimeProvider.System));
    }

    [Fact]
    public async Task D05_the_scope_overload_answers_the_same_view_as_the_one_without_a_scope()
    {
        var (caller, calendar, _) = Services();
        var alone = (await calendar.GetAsync(_semesterId, Ct))!;

        await using var scope = await _harness.UnitOfWork.BeginAsync(await caller.GetRlsContextAsync(Ct), Ct);
        var inScope = (await calendar.GetAsync(scope, _semesterId, Ct))!;

        inScope.Weeks.Should().Equal(alone.Weeks);
        inScope.PeriodMask("FULL").Should().Be(alone.PeriodMask("FULL"));
        inScope.PeriodMask("M1").Should().Be(alone.PeriodMask("M1"));
    }

    [Fact]
    public async Task D05_a_delivery_period_written_in_the_scope_is_visible_before_the_commit_and_gone_after_a_rollback()
    {
        var (caller, calendar, _) = Services();

        await using (var scope = await _harness.UnitOfWork.BeginAsync(await caller.GetRlsContextAsync(Ct), Ct))
        {
            await using (var db = scope.CreateDbContext<CalendarDbContext>())
            {
                db.DeliveryPeriods.Add(new DeliveryPeriod(_semesterId, "X1", "Two weeks", new WeekMask(0x0003)));
                await db.SaveChangesAsync(Ct);
            }

            var view = (await calendar.GetAsync(scope, _semesterId, Ct))!;
            view.PeriodMask("X1").Should().Be(new WeekMask(0x0003));
            (await calendar.GetAsync(_semesterId, Ct))!.PeriodMask("X1").Should().Be(WeekMask.Empty, because: "another transaction does not see uncommitted rows");
        }

        (await calendar.GetAsync(_semesterId, Ct))!.PeriodMask("X1").Should().Be(WeekMask.Empty);
    }

    [Fact]
    public async Task D05_the_semester_lookup_reads_in_the_callers_scope_and_answers_null_for_an_unknown_id()
    {
        var (caller, _, lookup) = Services();
        var alone = await lookup.FindAsync(_semesterId, Ct);

        await using var scope = await _harness.UnitOfWork.BeginAsync(await caller.GetRlsContextAsync(Ct), Ct);
        var inScope = await lookup.FindAsync(scope, _semesterId, Ct);

        alone.Should().NotBeNull();
        inScope.Should().Be(alone);
        (await lookup.FindAsync(scope, Guid.NewGuid(), Ct)).Should().BeNull();
    }
}
