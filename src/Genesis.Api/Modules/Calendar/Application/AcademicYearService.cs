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
using Microsoft.EntityFrameworkCore;

namespace Genesis.Api.Modules.Calendar.Application;

/// <summary>The academic years the caller may see with the entity tag of the collection.</summary>
/// <param name="Years">The years, newest first.</param>
/// <param name="ETag">The collection entity tag over the visibility class and the years.</param>
internal sealed record AcademicYearsView(IReadOnlyList<AcademicYearDto> Years, string ETag);

/// <summary>Academic years: listing and creation with their semesters in one transaction (UC-SG-01, D-17).</summary>
internal sealed partial class AcademicYearService(IUnitOfWork unitOfWork, ICallerContext caller, CalendarAccess access, ReferenceDataCache cache, CalendarRowsCache rows)
{
    /// <summary>Longest label or name accepted from a request.</summary>
    public const int MaxTextLength = 100;

    /// <summary>
    /// The academic years, newest first. A year whose semesters are all still in setup exists only for the callers who may
    /// see setup semesters, so it is omitted for everyone else.
    /// </summary>
    public async Task<CalendarResult<AcademicYearsView>> ListAsync(CancellationToken ct)
    {
        var canSeeSetup = await access.CanSeeSetupAsync(ct);
        var selected = (await rows.YearsAsync(ct)).Where(row => canSeeSetup || row.HasOpenSemester).ToList();

        // The two visibility classes see different sets, so the class is part of the tag's scope.
        return CalendarResult<AcademicYearsView>.Success(new AcademicYearsView(
            [.. selected.Select(row => row.Year)],
            ConcurrencyHeaders.ForCollection(
                canSeeSetup ? "academic-years:setup" : "academic-years:open",
                selected.Select(row => ($"{row.Year.Id:N}:{row.Year.Label}:{row.Year.StartDate:O}:{row.Year.EndDate:O}", 0u)))));
    }

    /// <summary>
    /// Creates the year and, when the request lists them, its semesters with their weeks and default periods; with
    /// <c>copyFrom</c>, each new semester also receives the extra delivery periods of the same-numbered semester of that
    /// year that fit its weeks. Nothing is written when any part is refused.
    /// </summary>
    public async Task<CalendarResult<AcademicYearDto>> CreateAsync(AcademicYearCreate request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);

        var errors = new Dictionary<string, string[]>();
        var label = NormalizeLabel(request.Label);
        if (label is null)
        {
            errors["label"] = ["Use the form YYYY-YYYY, for example 2026-2027."];
        }

        if (request.EndDate <= request.StartDate)
        {
            errors["endDate"] = ["The academic year must end after it starts."];
        }
        else if (request.StartDate < SemesterSetup.EarliestDate || request.EndDate > SemesterSetup.LatestDate)
        {
            errors["startDate"] = [string.Create(CultureInfo.InvariantCulture, $"Dates must lie between {SemesterSetup.EarliestDate:yyyy-MM-dd} and {SemesterSetup.LatestDate:yyyy-MM-dd}.")];
        }

        var items = request.Semesters ?? [];
        if (items.Count > SemesterSetup.MaxSemestersPerYear)
        {
            errors["semesters"] = [string.Create(CultureInfo.InvariantCulture, $"At most {SemesterSetup.MaxSemestersPerYear} semesters can be created with a year.")];
        }

        if (request.CopyFrom is not null && items.Count == 0)
        {
            errors["copyFrom"] = ["Copying a structure needs the semesters to create."];
        }

        if (errors.Count > 0)
        {
            return Invalid(errors);
        }

        var plans = new List<SemesterPlan>(items.Count);
        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            var planned = SemesterSetup.Plan(
                item.Number,
                item.StartDate,
                item.EndDate,
                item.Vacations,
                request.StartDate,
                request.EndDate,
                string.Create(CultureInfo.InvariantCulture, $"semesters[{i}]."));
            if (!planned.IsSuccess)
            {
                return planned.FailureAs<AcademicYearDto>();
            }

            plans.Add(planned.Value);
        }

        // Semesters with the same number are left to the database's unique key (calendar.semester.already_exists).
        for (var i = 0; i < plans.Count; i++)
        {
            for (var j = i + 1; j < plans.Count; j++)
            {
                if (plans[i].Number != plans[j].Number && SemesterSetup.Overlaps(plans[i].StartDate, plans[i].EndDate, plans[j].StartDate, plans[j].EndDate))
                {
                    return SemesterSetup.Overlap<AcademicYearDto>(plans[i].Number);
                }
            }
        }

        var context = await caller.GetRlsContextAsync(ct);
        await using var scope = await unitOfWork.BeginAsync(context, ct);
        await using var db = scope.CreateDbContext<CalendarDbContext>();

        var extras = new Dictionary<int, List<DeliveryPeriod>>();
        if (request.CopyFrom is { } source)
        {
            if (!await db.AcademicYears.AnyAsync(y => y.Id == source, ct))
            {
                return Invalid(new Dictionary<string, string[]> { ["copyFrom"] = ["No academic year has this identifier."] });
            }

            var copied = await db.DeliveryPeriods.AsNoTracking()
                .Where(p => !p.IsDefault)
                .Join(db.Semesters.Where(s => s.AcademicYearId == source), p => p.SemesterId, s => s.Id, (p, s) => new { s.Number, Period = p })
                .ToListAsync(ct);
            foreach (var group in copied.GroupBy(c => (int)c.Number))
            {
                extras[group.Key] = [.. group.Select(c => c.Period)];
            }
        }

        try
        {
            var year = new AcademicYear(label!, request.StartDate, request.EndDate) { CreatedBy = context.UserId };
            db.AcademicYears.Add(year);
            await db.SaveChangesAsync(ct);

            var semesters = plans.Select(plan => SemesterSetup.AddSemester(db, year.Id, plan, context.UserId)).ToList();
            await db.SaveChangesAsync(ct);

            for (var i = 0; i < plans.Count; i++)
            {
                var weekCount = SemesterSetup.AddChildren(db, semesters[i], plans[i], context.UserId);
                var defaultCodes = DefaultPeriods.For(weekCount).Select(d => d.Code).ToList();
                foreach (var period in extras.GetValueOrDefault(plans[i].Number, []).Where(p => p.LastWeek <= weekCount && !defaultCodes.Contains(p.Code)))
                {
                    db.DeliveryPeriods.Add(new DeliveryPeriod(semesters[i].Id, period.Code, period.Label, period.WeekMask) { CreatedBy = context.UserId });
                }
            }

            await db.SaveChangesAsync(ct);
            cache.InvalidateAfterCommit(scope, ReferenceTags.CalendarYears);
            await scope.CommitAsync(ct);
            return CalendarResult<AcademicYearDto>.Success(ToDto(year));
        }
        catch (Exception exception) when (exception is not OperationCanceledException && CalendarErrors.Translate<AcademicYearDto>(exception) is { } failure)
        {
            return failure;
        }
    }

    /// <summary>
    /// The canonical label: dashes of every common kind become the ASCII hyphen (F-10), the text is trimmed and must then be
    /// <c>YYYY-YYYY</c>; null when it is not.
    /// </summary>
    public static string? NormalizeLabel(string? label)
    {
        if (label is null || label.Length > MaxTextLength)
        {
            return null;
        }

        var normalized = label.Replace('–', '-').Replace('—', '-').Replace('‒', '-').Trim();
        return LabelPattern().IsMatch(normalized) ? normalized : null;
    }

    internal static AcademicYearDto ToDto(AcademicYear year) => new(year.Id, year.Label, year.StartDate, year.EndDate);

    private static CalendarResult<AcademicYearDto> Invalid(Dictionary<string, string[]> errors) =>
        CalendarResult<AcademicYearDto>.Failed(StatusCodes.Status422UnprocessableEntity, ErrorCodes.ValidationFailed, "The academic year is not valid.", errors);

    [GeneratedRegex(@"^[0-9]{4}-[0-9]{4}\z")]
    private static partial Regex LabelPattern();
}
