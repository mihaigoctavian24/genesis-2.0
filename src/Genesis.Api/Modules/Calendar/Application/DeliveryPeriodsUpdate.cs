using System.Globalization;
using System.Text.RegularExpressions;
using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.Caching;
using Genesis.Api.Infrastructure.Http;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Infrastructure.ProblemDetails;
using Genesis.Api.Modules.Calendar.Domain;
using Genesis.Api.Modules.Calendar.Persistence;
using Genesis.Contracts.Calendar;
using Genesis.Scheduling.Calendar;
using Genesis.Scheduling.Model;
using Microsoft.EntityFrameworkCore;

namespace Genesis.Api.Modules.Calendar.Application;

/// <summary>The delivery periods of a semester with the entity tag of the collection.</summary>
/// <param name="Periods">The periods: FULL, M1, M2, then the others by code.</param>
/// <param name="ETag">The collection entity tag over the semester and (period id, row version).</param>
internal sealed record PeriodsView(IReadOnlyList<DeliveryPeriodDto> Periods, string ETag);

/// <summary>
/// <c>GET</c> and <c>PUT /semesters/{id}/delivery-periods</c>. The body of the PUT is the whole set of periods except
/// <c>FULL</c>, which the system owns; the server computes the masks and the first and last week. A structural write:
/// it is refused once any faculty has published.
/// </summary>
internal sealed partial class DeliveryPeriodsUpdate(IUnitOfWork unitOfWork, ICallerContext caller, CalendarAccess access, ReferenceDataCache cache, CalendarRowsCache rows)
{
    /// <summary>Most periods one request may carry.</summary>
    public const int MaxPeriods = 32;

    private const int MaxLabelLength = 100;

    /// <summary>The periods of a semester with their collection entity tag, or 404 when the semester is invisible.</summary>
    public async Task<CalendarResult<PeriodsView>> ListAsync(Guid id, CancellationToken ct)
    {
        var visible = await access.VisibleRowsAsync(rows, id, ct);
        return visible.IsSuccess ? CalendarResult<PeriodsView>.Success(visible.Value.Periods) : visible.FailureAs<PeriodsView>();
    }

    /// <summary>
    /// Replaces the periods under the semester lock. Order of refusals: lock wait (409 busy), published timetable (409),
    /// unknown or invisible (404), archived (409), missing or stale <c>If-Match</c> (428, 412), then the body (422) and the
    /// periods in use that would be deleted or lose weeks (409).
    /// </summary>
    public async Task<CalendarResult<PeriodsView>> ReplaceAsync(Guid id, IReadOnlyList<DeliveryPeriodInput>? body, HttpRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);

        var context = await caller.GetRlsContextAsync(ct);
        await using var scope = await unitOfWork.BeginAsync(context, ct);

        var locked = await StructuralGuard.LockAndCheckAsync(scope, id, structural: true, ct);
        if (!locked.IsSuccess)
        {
            return locked.FailureAs<PeriodsView>();
        }

        await using var db = scope.CreateDbContext<CalendarDbContext>();
        try
        {
            var loaded = await access.LoadVisibleSemesterAsync(db, id, forWrite: true, ct);
            if (!loaded.IsSuccess)
            {
                return loaded.FailureAs<PeriodsView>();
            }

            var periods = await db.DeliveryPeriods.Where(p => p.SemesterId == id).ToListAsync(ct);
            if (Preconditions.Check(request, CollectionTag(id, periods)) is { } refused)
            {
                return CalendarResult<PeriodsView>.Failed(refused);
            }

            var weekCount = await db.TeachingWeeks.CountAsync(w => w.SemesterId == id, ct);
            var wanted = Validate(body, weekCount);
            if (!wanted.IsSuccess)
            {
                return wanted.FailureAs<PeriodsView>();
            }

            var plan = Plan(periods, wanted.Value);
            var inUse = await RefuseUsedPeriodsAsync(scope, plan, ct);
            if (inUse is not null)
            {
                return CalendarResult<PeriodsView>.Failed(inUse);
            }

            Apply(db, id, plan, context.UserId);
            await db.SaveChangesAsync(ct);

            db.ChangeTracker.Clear();
            var view = await ReadAsync(db, id, ct);
            cache.InvalidateAfterCommit(scope, ReferenceTags.Calendar(id));
            await scope.CommitAsync(ct);
            return CalendarResult<PeriodsView>.Success(view);
        }
        catch (Exception exception) when (exception is not OperationCanceledException && CalendarErrors.Translate<PeriodsView>(exception) is { } failure)
        {
            return failure;
        }
    }

    /// <summary>The entity tag of the periods of a semester: the semester, then the period identifiers and row versions.</summary>
    public static string CollectionTag(Guid semesterId, IEnumerable<DeliveryPeriod> periods) =>
        ConcurrencyHeaders.ForCollection(semesterId.ToString("N"), periods.Select(p => (p.Id.ToString("N"), p.Version)));

    public static DeliveryPeriodDto ToDto(DeliveryPeriod period) =>
        new(period.Id, period.Code, period.Label, period.FirstWeek, period.LastWeek, period.WeekMask.ToInt64(), [.. period.WeekMask.Weeks()], period.IsDefault, period.LabelEn);

    private static CalendarResult<List<WantedPeriod>> Validate(IReadOnlyList<DeliveryPeriodInput>? body, int weekCount)
    {
        if (body is null)
        {
            return Invalid("The body is the list of delivery periods.", new Dictionary<string, string[]> { ["periods"] = ["A list of periods is required."] });
        }

        if (body.Count > MaxPeriods)
        {
            return Invalid(
                string.Create(CultureInfo.InvariantCulture, $"A semester has at most {MaxPeriods} delivery periods besides FULL."),
                new Dictionary<string, string[]> { ["periods"] = [string.Create(CultureInfo.InvariantCulture, $"{body.Count} periods given, at most {MaxPeriods}.")] });
        }

        var invalid = new Dictionary<string, string[]>();
        var outside = new Dictionary<string, string[]>();
        var wanted = new List<WantedPeriod>(body.Count);
        var seen = new HashSet<string>(StringComparer.Ordinal);

        for (var i = 0; i < body.Count; i++)
        {
            var path = string.Create(CultureInfo.InvariantCulture, $"periods[{i}]");
            var item = body[i];
            if (item is null)
            {
                invalid[path] = ["A period entry is empty."];
                continue;
            }

            var code = item.Code ?? string.Empty;
            if (code == DefaultPeriods.Full)
            {
                invalid[path + ".code"] = ["FULL belongs to the system and cannot be sent, renamed or deleted."];
            }
            else if (!CodePattern().IsMatch(code))
            {
                invalid[path + ".code"] = ["A code is an upper-case letter followed by up to 15 upper-case letters, digits or underscores."];
            }
            else if (!seen.Add(code))
            {
                invalid[path + ".code"] = ["Two periods cannot share a code."];
            }

            var label = item.Label?.Trim() ?? string.Empty;
            if (label.Length is 0 or > MaxLabelLength)
            {
                invalid[path + ".label"] = [string.Create(CultureInfo.InvariantCulture, $"A label has 1 to {MaxLabelLength} characters.")];
            }

            var labelEn = string.IsNullOrWhiteSpace(item.LabelEn) ? null : item.LabelEn.Trim();
            if (labelEn is { Length: > MaxLabelLength })
            {
                invalid[path + ".labelEn"] = [string.Create(CultureInfo.InvariantCulture, $"An English label has at most {MaxLabelLength} characters.")];
            }

            var weeks = item.Weeks ?? [];
            if (weeks.Count == 0)
            {
                invalid[path + ".weeks"] = ["Check at least one week."];
            }
            else if (weeks.Count > WeekMask.MaxWeeks)
            {
                invalid[path + ".weeks"] = [string.Create(CultureInfo.InvariantCulture, $"A period has at most {WeekMask.MaxWeeks} weeks; {weeks.Count} given.")];
            }
            else if (weeks.Distinct().Count() != weeks.Count)
            {
                invalid[path + ".weeks"] = ["Weeks must be distinct."];
            }
            else if (weeks.Any(w => w < 1 || w > weekCount))
            {
                outside[path + ".weeks"] = [string.Create(CultureInfo.InvariantCulture, $"Weeks must be between 1 and {weekCount}, the weeks of the semester.")];
            }
            else
            {
                wanted.Add(new WantedPeriod(code, label, labelEn, WeekMask.FromWeeks(weeks)));
            }
        }

        if (invalid.Count > 0)
        {
            return Invalid("The delivery periods are not valid.", invalid);
        }

        return outside.Count > 0
            ? CalendarResult<List<WantedPeriod>>.Failed(
                StatusCodes.Status422UnprocessableEntity,
                ErrorCodes.CalendarWeekOutsideSemester,
                "A delivery period has weeks outside the semester.",
                outside)
            : CalendarResult<List<WantedPeriod>>.Success(wanted);
    }

    private static CalendarResult<List<WantedPeriod>> Invalid(string detail, Dictionary<string, string[]> errors) =>
        CalendarResult<List<WantedPeriod>>.Failed(StatusCodes.Status422UnprocessableEntity, ErrorCodes.ValidationFailed, detail, errors);

    private static PeriodPlan Plan(List<DeliveryPeriod> existing, List<WantedPeriod> wanted)
    {
        var plan = new PeriodPlan();
        var byCode = existing.Where(p => p.Code != DefaultPeriods.Full).ToDictionary(p => p.Code, StringComparer.Ordinal);
        foreach (var item in wanted)
        {
            if (byCode.Remove(item.Code, out var period))
            {
                plan.Changes.Add((period, item));
            }
            else
            {
                plan.Additions.Add(item);
            }
        }

        plan.Removals.AddRange(byCode.Values);
        return plan;
    }

    private static async Task<CalendarFailure?> RefuseUsedPeriodsAsync(IUnitOfWorkScope scope, PeriodPlan plan, CancellationToken ct)
    {
        var losing = plan.Changes
            .Where(c => !c.Period.WeekMask.Except(c.Wanted.Mask).IsEmpty)
            .Select(c => c.Period)
            .Concat(plan.Removals);
        foreach (var period in losing)
        {
            if (await PeriodUsage.IsInUseAsync(scope, period.Id, ct))
            {
                return new CalendarFailure(
                    StatusCodes.Status409Conflict,
                    ErrorCodes.CalendarDeliveryPeriodInUse,
                    $"The delivery period {period.Code} is used by course offerings and can be neither deleted nor lose weeks.");
            }
        }

        return null;
    }

    private static void Apply(CalendarDbContext db, Guid semesterId, PeriodPlan plan, Guid? actor)
    {
        foreach (var (period, wanted) in plan.Changes)
        {
            period.Label = wanted.Label;
            period.LabelEn = wanted.LabelEn;
            if (period.WeekMask != wanted.Mask)
            {
                period.SetWeeks(wanted.Mask);
            }
        }

        db.DeliveryPeriods.RemoveRange(plan.Removals);
        foreach (var added in plan.Additions)
        {
            db.DeliveryPeriods.Add(new DeliveryPeriod(semesterId, added.Code, added.Label, added.Mask) { LabelEn = added.LabelEn, CreatedBy = actor });
        }
    }

    internal static async Task<PeriodsView> ReadAsync(CalendarDbContext db, Guid semesterId, CancellationToken ct)
    {
        var rows = await db.DeliveryPeriods.AsNoTracking().Where(p => p.SemesterId == semesterId).ToListAsync(ct);
        var ordered = rows.OrderBy(p => Rank(p.Code)).ThenBy(p => p.Code, StringComparer.Ordinal);
        return new PeriodsView([.. ordered.Select(ToDto)], CollectionTag(semesterId, rows));
    }

    private static int Rank(string code) => code switch
    {
        DefaultPeriods.Full => 0,
        DefaultPeriods.FirstModule => 1,
        DefaultPeriods.SecondModule => 2,
        _ => 3,
    };

    [GeneratedRegex("^[A-Z][A-Z0-9_]{0,15}$")]
    private static partial Regex CodePattern();

    private sealed record WantedPeriod(string Code, string Label, string? LabelEn, WeekMask Mask);

    private sealed class PeriodPlan
    {
        public List<(DeliveryPeriod Period, WantedPeriod Wanted)> Changes { get; } = [];

        public List<DeliveryPeriod> Removals { get; } = [];

        public List<WantedPeriod> Additions { get; } = [];
    }
}
