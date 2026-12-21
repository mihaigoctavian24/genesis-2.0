using System.Globalization;
using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.Http;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Infrastructure.ProblemDetails;
using Genesis.Api.Modules.Calendar.Domain;
using Genesis.Api.Modules.Calendar.Persistence;
using Genesis.Contracts.Calendar;
using Genesis.Scheduling.Calendar;
using Genesis.Scheduling.Model;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Genesis.Api.Modules.Calendar.Application;

/// <summary>The teaching weeks of a semester with the entity tag of the collection.</summary>
/// <param name="Weeks">The weeks, by number.</param>
/// <param name="ETag">The collection entity tag over (week number, row version).</param>
internal sealed record WeeksView(IReadOnlyList<TeachingWeekDto> Weeks, string ETag);

/// <summary>
/// <c>PUT /semesters/{id}/weeks</c>: replaces the Mondays of a semester, and makes the delivery periods that were never edited
/// follow the new week count. A structural write: it is refused once any faculty has published.
/// </summary>
internal sealed class TeachingWeeksUpdate(IUnitOfWork unitOfWork, ICallerContext caller, CalendarAccess access)
{
    private const string PeriodInUseSql = "SELECT genesis.delivery_period_in_use($1)";

    /// <summary>
    /// Replaces the weeks under the semester lock. Order of refusals: lock wait (409 busy), published timetable (409), unknown or
    /// invisible (404), archived (409), missing or stale <c>If-Match</c> (428, 412), then the body (422), periods left outside the
    /// weeks (422) and periods in use that would lose weeks (409).
    /// </summary>
    public async Task<CalendarResult<WeeksView>> ReplaceAsync(Guid id, IReadOnlyList<TeachingWeekUpdate> body, HttpRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(request);

        var context = await caller.GetRlsContextAsync(ct);
        await using var scope = await unitOfWork.BeginAsync(context, ct);

        var locked = await StructuralGuard.LockAndCheckAsync(scope, id, structural: true, ct);
        if (!locked.IsSuccess)
        {
            return locked.FailureAs<WeeksView>();
        }

        await using var db = scope.CreateDbContext<CalendarDbContext>();
        try
        {
            var loaded = await access.LoadVisibleSemesterAsync(db, id, forWrite: true, ct);
            if (!loaded.IsSuccess)
            {
                return loaded.FailureAs<WeeksView>();
            }

            var semester = loaded.Value;
            var weeks = await db.TeachingWeeks.Where(w => w.SemesterId == id).OrderBy(w => w.WeekNo).ToListAsync(ct);
            if (Preconditions.Check(request, CollectionTag(weeks)) is { } refused)
            {
                return CalendarResult<WeeksView>.Failed(refused);
            }

            var mondays = ValidateBody(body, semester);
            if (!mondays.IsSuccess)
            {
                return mondays.FailureAs<WeeksView>();
            }

            var periods = await db.DeliveryPeriods.Where(p => p.SemesterId == id).ToListAsync(ct);
            var plan = PlanPeriods(periods, weeks.Count, mondays.Value.Count);
            if (!plan.IsSuccess)
            {
                return plan.FailureAs<WeeksView>();
            }

            var inUse = await RefuseUsedPeriodsAsync(scope, plan.Value, ct);
            if (inUse is not null)
            {
                return CalendarResult<WeeksView>.Failed(inUse);
            }

            await ApplyWeeksAsync(db, id, weeks, mondays.Value, context.UserId, ct);
            ApplyPeriods(db, id, plan.Value, context.UserId);
            await db.SaveChangesAsync(ct);

            db.ChangeTracker.Clear();
            var view = await ReadAsync(db, id, ct);
            await scope.CommitAsync(ct);
            return CalendarResult<WeeksView>.Success(view);
        }
        catch (Exception exception) when (exception is not OperationCanceledException && CalendarErrors.Translate<WeeksView>(exception) is { } failure)
        {
            return failure;
        }
    }

    /// <summary>The entity tag of a set of weeks: their numbers and row versions.</summary>
    public static string CollectionTag(IEnumerable<TeachingWeek> weeks) =>
        ConcurrencyHeaders.ForCollection(weeks.Select(w => (w.WeekNo.ToString(CultureInfo.InvariantCulture), w.Version)));

    private static CalendarResult<IReadOnlyList<DateOnly>> ValidateBody(IReadOnlyList<TeachingWeekUpdate> body, Semester semester)
    {
        if (body.Count > WeekMask.MaxWeeks)
        {
            return CalendarResult<IReadOnlyList<DateOnly>>.Failed(
                StatusCodes.Status422UnprocessableEntity,
                ErrorCodes.CalendarSemesterTooManyWeeks,
                string.Create(CultureInfo.InvariantCulture, $"A semester has at most {WeekMask.MaxWeeks} teaching weeks."));
        }

        if (body.Any(item => item is null))
        {
            return CalendarResult<IReadOnlyList<DateOnly>>.Failed(
                StatusCodes.Status422UnprocessableEntity,
                ErrorCodes.ValidationFailed,
                "Every week needs a Monday.",
                new Dictionary<string, string[]> { ["mondays"] = ["A week entry is empty."] });
        }

        var mondays = body.Select(item => item.Monday).ToList();
        var problems = SemesterWeeks.ValidateMondays(mondays, semester.StartDate, semester.EndDate);
        if (problems.Count == 0)
        {
            return CalendarResult<IReadOnlyList<DateOnly>>.Success(mondays);
        }

        var errors = new Dictionary<string, string[]>();
        foreach (var problem in problems)
        {
            var split = problem.IndexOf(": ", StringComparison.Ordinal);
            var key = split > 0 ? problem[..split] : "mondays";
            var text = split > 0 ? problem[(split + 2)..] : problem;
            errors[key] = [.. errors.GetValueOrDefault(key) ?? [], text];
        }

        return CalendarResult<IReadOnlyList<DateOnly>>.Failed(
            StatusCodes.Status422UnprocessableEntity, ErrorCodes.ValidationFailed, "The teaching weeks are not valid.", errors);
    }

    /// <summary>
    /// Decides what happens to every period. A default period that still has its default definition for the old week count follows the
    /// new count; FULL always spans all weeks. Anything else (edited defaults, extra periods) must stay inside the new weeks.
    /// </summary>
    private static CalendarResult<PeriodPlan> PlanPeriods(List<DeliveryPeriod> periods, int oldCount, int newCount)
    {
        var all = WeekMask.Range(1, newCount);
        var derived = DefaultPeriods.For(newCount).ToDictionary(p => p.Code, p => p.Mask, StringComparer.Ordinal);
        var plan = new PeriodPlan();
        var errors = new Dictionary<string, string[]>();

        foreach (var period in periods)
        {
            var untouchedDefault = period.IsDefault && DefaultPeriods.IsDefaultDefinition(period.Code, period.WeekMask, oldCount);
            if (period.IsDefault && period.Code == DefaultPeriods.Full)
            {
                plan.Changes.Add((period, all));
            }
            else if (untouchedDefault)
            {
                if (derived.TryGetValue(period.Code, out var mask))
                {
                    plan.Changes.Add((period, mask));
                }
                else
                {
                    plan.Removals.Add(period);
                }
            }
            else if (!period.WeekMask.IsSubsetOf(all))
            {
                errors["periods[" + period.Code + "]"] = [string.Create(CultureInfo.InvariantCulture, $"The period reaches beyond week {newCount}, the last week of the semester.")];
            }
        }

        if (errors.Count > 0)
        {
            return CalendarResult<PeriodPlan>.Failed(
                StatusCodes.Status422UnprocessableEntity,
                ErrorCodes.CalendarWeekOutsideSemester,
                "A delivery period would have weeks outside the semester.",
                errors);
        }

        // A semester that grows to eight weeks gains the second module it did not have; one that lost it on purpose is left alone.
        if (oldCount < 8 && newCount >= 8
            && !periods.Any(p => p.Code == DefaultPeriods.SecondModule)
            && derived.TryGetValue(DefaultPeriods.SecondModule, out var secondModule))
        {
            plan.Additions.Add((DefaultPeriods.SecondModule, secondModule));
        }

        return CalendarResult<PeriodPlan>.Success(plan);
    }

    private static async Task<CalendarFailure?> RefuseUsedPeriodsAsync(IUnitOfWorkScope scope, PeriodPlan plan, CancellationToken ct)
    {
        var shrinking = plan.Changes.Where(c => !c.Period.WeekMask.Except(c.Mask).IsEmpty).Select(c => c.Period).Concat(plan.Removals);
        foreach (var period in shrinking)
        {
            await using var command = new NpgsqlCommand(PeriodInUseSql, scope.Connection, scope.Transaction);
            command.Parameters.Add(new NpgsqlParameter { Value = period.Id });
            if (await command.ExecuteScalarAsync(ct) is true)
            {
                return new CalendarFailure(
                    StatusCodes.Status409Conflict,
                    ErrorCodes.CalendarDeliveryPeriodInUse,
                    $"The delivery period {period.Code} is used by course offerings and cannot lose weeks.");
            }
        }

        return null;
    }

    /// <summary>
    /// Writes the weeks so the non-deferrable unique (semester, Monday) is never violated midway, whatever order EF would batch in:
    /// (1) remove the dropped numbers; (2) move the rows whose Monday goes LATER, from the highest number down; (3) move the rows
    /// whose Monday goes EARLIER, from the lowest number up; (4) add the new numbers. Both Monday lists strictly increase, so a row
    /// that moves later onto another row's old Monday is followed by that row moving later too, and likewise earlier; going
    /// highest-first (later) and lowest-first (earlier) frees the target before it is taken, and a target held by a removed row is
    /// free after step 1. Each move is saved on its own so each statement sees the previous one.
    /// </summary>
    private static async Task ApplyWeeksAsync(
        CalendarDbContext db,
        Guid semesterId,
        List<TeachingWeek> weeks,
        IReadOnlyList<DateOnly> mondays,
        Guid? actor,
        CancellationToken ct)
    {
        var dropped = weeks.Where(w => w.WeekNo > mondays.Count).ToList();
        if (dropped.Count > 0)
        {
            db.TeachingWeeks.RemoveRange(dropped);
            await db.SaveChangesAsync(ct);
        }

        var kept = weeks.Where(w => w.WeekNo <= mondays.Count).ToList();
        var later = kept.Where(w => mondays[w.WeekNo - 1] > w.Monday).OrderByDescending(w => w.WeekNo);
        var earlier = kept.Where(w => mondays[w.WeekNo - 1] < w.Monday).OrderBy(w => w.WeekNo);
        foreach (var week in later.Concat(earlier).ToList())
        {
            week.Monday = mondays[week.WeekNo - 1];
            await db.SaveChangesAsync(ct);
        }

        for (var number = weeks.Count + 1; number <= mondays.Count; number++)
        {
            db.TeachingWeeks.Add(new TeachingWeek(semesterId, (short)number, mondays[number - 1]) { CreatedBy = actor });
        }

        await db.SaveChangesAsync(ct);
    }

    private static void ApplyPeriods(CalendarDbContext db, Guid semesterId, PeriodPlan plan, Guid? actor)
    {
        foreach (var (period, mask) in plan.Changes.Where(c => c.Period.WeekMask != c.Mask))
        {
            period.SetWeeks(mask);
        }

        db.DeliveryPeriods.RemoveRange(plan.Removals);
        foreach (var (code, mask) in plan.Additions)
        {
            db.DeliveryPeriods.Add(new DeliveryPeriod(semesterId, code, CanonicalLabels.Period(code), mask, isDefault: true) { CreatedBy = actor });
        }
    }

    private static async Task<WeeksView> ReadAsync(CalendarDbContext db, Guid semesterId, CancellationToken ct)
    {
        var rows = await db.TeachingWeeks.AsNoTracking().Where(w => w.SemesterId == semesterId).OrderBy(w => w.WeekNo).ToListAsync(ct);
        return new WeeksView([.. rows.Select(w => new TeachingWeekDto(w.WeekNo, w.Monday, w.Parity ?? string.Empty))], CollectionTag(rows));
    }

    private sealed class PeriodPlan
    {
        public List<(DeliveryPeriod Period, WeekMask Mask)> Changes { get; } = [];

        public List<DeliveryPeriod> Removals { get; } = [];

        public List<(string Code, WeekMask Mask)> Additions { get; } = [];
    }
}
