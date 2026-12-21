using System.Globalization;
using Genesis.Api.Infrastructure.ProblemDetails;
using Genesis.Api.Modules.Calendar.Domain;
using Genesis.Api.Modules.Calendar.Persistence;
using Genesis.Contracts.Calendar;
using Genesis.Scheduling.Calendar;
using Microsoft.EntityFrameworkCore;

namespace Genesis.Api.Modules.Calendar.Application;

/// <summary>A validated semester request with the weeks and no-teaching days proposed for it.</summary>
/// <param name="Number">Semester number within the year (1 or 2).</param>
/// <param name="StartDate">First day.</param>
/// <param name="EndDate">Last day.</param>
/// <param name="Proposal">The proposed teaching weeks; always <see cref="WeekProposalStatus.Ok"/>.</param>
internal sealed record SemesterPlan(int Number, DateOnly StartDate, DateOnly EndDate, WeekProposalResult Proposal);

/// <summary>
/// Creates a semester from its dates and vacations: validates the request, proposes the teaching weeks with the pure
/// calendar library and adds the semester, its weeks, its no-teaching days and its default periods as tracked entities.
/// </summary>
internal static class SemesterSetup
{
    /// <summary>Most semesters one academic-year request may carry.</summary>
    public const int MaxSemestersPerYear = 2;

    /// <summary>Earliest day an academic year or semester may start; keeps week arithmetic away from the calendar's limits.</summary>
    public static readonly DateOnly EarliestDate = new(1900, 1, 1);

    /// <summary>Latest day an academic year or semester may end.</summary>
    public static readonly DateOnly LatestDate = new(2200, 12, 31);

    /// <summary>
    /// Validates the request and proposes its weeks. The order is deliberate: structure, then the span guard, then the
    /// bounds, then the year, then the proposal, so an absurdly long span is refused as too many weeks and never walked.
    /// </summary>
    /// <param name="number">Semester number within the year.</param>
    /// <param name="start">First day.</param>
    /// <param name="end">Last day.</param>
    /// <param name="vacations">Date ranges without teaching, or null.</param>
    /// <param name="yearStart">First day of the academic year.</param>
    /// <param name="yearEnd">Last day of the academic year.</param>
    /// <param name="path">Prefix of the field names in error messages, empty or <c>semesters[0].</c>.</param>
    public static CalendarResult<SemesterPlan> Plan(
        int number,
        DateOnly start,
        DateOnly end,
        IReadOnlyList<DateRangeDto>? vacations,
        DateOnly yearStart,
        DateOnly yearEnd,
        string path)
    {
        var vacationList = vacations ?? [];
        var errors = new Dictionary<string, string[]>();
        if (number is not (1 or 2))
        {
            errors[path + "number"] = ["The semester number is 1 or 2."];
        }

        if (end <= start)
        {
            errors[path + "endDate"] = ["The semester must end after it starts."];
        }

        if (vacationList.Count > WeekProposal.MaxVacationRanges)
        {
            errors[path + "vacations"] = [string.Create(CultureInfo.InvariantCulture, $"At most {WeekProposal.MaxVacationRanges} vacation ranges are allowed.")];
        }
        else
        {
            for (var i = 0; i < vacationList.Count; i++)
            {
                if (vacationList[i] is null || vacationList[i].Last < vacationList[i].First)
                {
                    errors[string.Create(CultureInfo.InvariantCulture, $"{path}vacations[{i}]")] = ["A vacation range must not end before it starts."];
                }
            }
        }

        if (errors.Count > 0)
        {
            return Invalid(errors);
        }

        if ((long)end.DayNumber - start.DayNumber + 1 > WeekProposal.MaxSpanDays)
        {
            return TooManyWeeks(string.Create(CultureInfo.InvariantCulture, $"The semester spans more than {WeekProposal.MaxSpanDays} days."));
        }

        if (start < EarliestDate || end > LatestDate)
        {
            return Invalid(new Dictionary<string, string[]>
            {
                [path + "startDate"] = [string.Create(CultureInfo.InvariantCulture, $"Semester dates must lie between {EarliestDate:yyyy-MM-dd} and {LatestDate:yyyy-MM-dd}.")],
            });
        }

        if (start < yearStart || end > yearEnd)
        {
            return Invalid(new Dictionary<string, string[]>
            {
                [path + "startDate"] = ["The semester must lie inside its academic year."],
            });
        }

        var proposal = WeekProposal.Propose(start, end, [.. vacationList.Select(range => new DateRange(range.First, range.Last))]);
        return proposal.Status switch
        {
            WeekProposalStatus.Ok => CalendarResult<SemesterPlan>.Success(new SemesterPlan(number, start, end, proposal)),
            WeekProposalStatus.TooManyWeeks => TooManyWeeks(proposal.Message ?? "The semester has too many teaching weeks."),
            _ => Invalid(new Dictionary<string, string[]> { [path + "vacations"] = [proposal.Message ?? "The vacations leave no teaching week."] }),
        };
    }

    /// <summary>Whether two semesters share a day; both first and last days belong to a semester.</summary>
    public static bool Overlaps(DateOnly start, DateOnly end, DateOnly otherStart, DateOnly otherEnd) =>
        start <= otherEnd && otherStart <= end;

    /// <summary>
    /// The number of a semester of the year, other than <paramref name="exceptId"/>, whose dates overlap
    /// <paramref name="start"/>..<paramref name="end"/>, or null. Semesters with the same number are skipped: that clash is
    /// <c>calendar.semester.already_exists</c>, reported by the database's unique key. The exclusion constraint
    /// <c>semester_no_overlap</c> enforces the same rule against concurrent writers.
    /// </summary>
    public static async Task<short?> FindOverlapAsync(
        CalendarDbContext db, Guid academicYearId, Guid? exceptId, short number, DateOnly start, DateOnly end, CancellationToken ct) =>
        await db.Semesters.AsNoTracking()
            .Where(s => s.AcademicYearId == academicYearId && s.Id != exceptId && s.Number != number && s.StartDate <= end && start <= s.EndDate)
            .OrderBy(s => s.Number)
            .Select(s => (short?)s.Number)
            .FirstOrDefaultAsync(ct);

    /// <summary>The refusal of a semester whose dates overlap semester <paramref name="otherNumber"/> of its year (409).</summary>
    public static CalendarResult<T> Overlap<T>(int otherNumber) =>
        CalendarResult<T>.Failed(
            StatusCodes.Status409Conflict,
            ErrorCodes.CalendarSemesterOverlaps,
            string.Create(CultureInfo.InvariantCulture, $"The semester overlaps semester {otherNumber} of the same academic year; semesters of a year cannot share a day."));

    /// <summary>Adds the semester row, in <c>setup</c>; the caller saves before adding its children.</summary>
    public static Semester AddSemester(CalendarDbContext db, Guid academicYearId, SemesterPlan plan, Guid? actor)
    {
        var semester = new Semester(academicYearId, (short)plan.Number, plan.StartDate, plan.EndDate) { CreatedBy = actor };
        db.Semesters.Add(semester);
        return semester;
    }

    /// <summary>Adds the teaching weeks, the no-teaching days and the default periods of a saved semester.</summary>
    /// <returns>The number of teaching weeks.</returns>
    public static int AddChildren(CalendarDbContext db, Semester semester, SemesterPlan plan, Guid? actor)
    {
        foreach (var week in plan.Proposal.Weeks)
        {
            db.TeachingWeeks.Add(new TeachingWeek(semester.Id, (short)week.WeekNo, week.Monday) { CreatedBy = actor });
        }

        foreach (var day in plan.Proposal.NoTeachingDays)
        {
            db.CalendarExceptions.Add(new CalendarException(semester.Id, day, CalendarException.NoTeaching) { CreatedBy = actor });
        }

        var weekCount = plan.Proposal.Weeks.Length;
        foreach (var period in DefaultPeriods.For(weekCount))
        {
            db.DeliveryPeriods.Add(new DeliveryPeriod(semester.Id, period.Code, CanonicalLabels.Period(period.Code), period.Mask, isDefault: true) { CreatedBy = actor });
        }

        return weekCount;
    }

    private static CalendarResult<SemesterPlan> Invalid(Dictionary<string, string[]> errors) =>
        CalendarResult<SemesterPlan>.Failed(StatusCodes.Status422UnprocessableEntity, ErrorCodes.ValidationFailed, "The semester is not valid.", errors);

    private static CalendarResult<SemesterPlan> TooManyWeeks(string detail) =>
        CalendarResult<SemesterPlan>.Failed(StatusCodes.Status422UnprocessableEntity, ErrorCodes.CalendarSemesterTooManyWeeks, detail);
}
