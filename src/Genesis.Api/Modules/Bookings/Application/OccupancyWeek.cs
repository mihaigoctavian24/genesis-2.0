using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Infrastructure.ProblemDetails;
using Genesis.Api.Modules.Calendar.Public;
using Genesis.Api.Modules.Spaces.Public;

namespace Genesis.Api.Modules.Bookings.Application;

/// <summary>A teaching week of a semester as the instants it spans in the institution's time zone.</summary>
/// <param name="Semester">The semester.</param>
/// <param name="Week">The teaching week, from 1.</param>
/// <param name="Monday">Monday of the week.</param>
/// <param name="From">Monday 00:00 local time.</param>
/// <param name="To">The next Monday 00:00 local time, exclusive.</param>
/// <param name="Zone">The institution's time zone.</param>
internal sealed record WeekWindow(SemesterSummary Semester, int Week, DateOnly Monday, DateTimeOffset From, DateTimeOffset To, TimeZoneInfo Zone);

/// <summary>Resolves the <c>semester</c> and <c>week</c> of an occupancy request into the instants of the week.</summary>
internal sealed class OccupancyWeek(ISemesterService semesters, ISemesterCalendar calendar, IInstitutionTimeZone institutionTimeZone, TimeProvider time)
{
    /// <summary>
    /// The window of the week. Without a week the one that contains today, or the first when today is outside the teaching weeks
    /// (only when <paramref name="weekRequired"/> is false). An unknown semester is 404, a malformed reference or a week the
    /// semester does not have is 422.
    /// </summary>
    public async Task<SpacesResult<WeekWindow>> ResolveAsync(IUnitOfWorkScope scope, string? semesterReference, int? week, bool weekRequired, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(semesterReference))
        {
            return Invalid("semester", "The semester is required.");
        }

        if (weekRequired && week is null)
        {
            return Invalid("week", "The week is a teaching week number, from 1.");
        }

        var resolved = await semesters.ResolveAsync(scope, semesterReference, ct);
        switch (resolved.Outcome)
        {
            case SemesterReferenceOutcome.Malformed:
                return Invalid("semester", "Use a semester identifier or current.");
            case SemesterReferenceOutcome.NotFound:
                return SpacesResult.Failed<WeekWindow>(StatusCodes.Status404NotFound, ErrorCodes.NotFound, "The semester does not exist.");
            case SemesterReferenceOutcome.NoCurrent:
                return SpacesResult.Failed<WeekWindow>(StatusCodes.Status404NotFound, ErrorCodes.SemesterNotCurrent, "No semester is current or upcoming.");
        }

        var semester = resolved.Semester!;
        var view = await calendar.GetAsync(scope, semester.Id, ct);
        if (view is null)
        {
            return SpacesResult.Failed<WeekWindow>(StatusCodes.Status404NotFound, ErrorCodes.NotFound, "The semester does not exist.");
        }

        var zone = await institutionTimeZone.GetAsync(scope, ct);
        var number = week ?? view.WeekOf(DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(time.GetUtcNow(), zone).DateTime)) ?? 1;
        var found = view.Weeks.FirstOrDefault(w => w.WeekNo == number);
        if (found is null)
        {
            return Invalid("week", "The semester has no such teaching week.");
        }

        return SpacesResult.Success(new WeekWindow(semester, number, found.Monday, Midnight(found.Monday, zone), Midnight(found.Monday.AddDays(7), zone), zone));
    }

    private static DateTimeOffset Midnight(DateOnly date, TimeZoneInfo zone)
    {
        var local = date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
        return new DateTimeOffset(local, zone.GetUtcOffset(local));
    }

    private static SpacesResult<WeekWindow> Invalid(string field, string message) =>
        SpacesResult.Failed<WeekWindow>(
            StatusCodes.Status422UnprocessableEntity,
            ErrorCodes.ValidationFailed,
            message,
            new Dictionary<string, string[]> { [field] = [message] });
}
