using System.Globalization;
using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.Http;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Infrastructure.ProblemDetails;
using Genesis.Api.Modules.Academic.Public;
using Genesis.Api.Modules.Bookings.Public;
using Genesis.Api.Modules.Calendar.Public;
using Genesis.Api.Modules.Spaces.Public;
using Genesis.Contracts.Exchange;

namespace Genesis.Api.Modules.Exchange.Application;

/// <summary>
/// The command-centre aggregate (UC-SG-07, SRS-NFR-PRF-12): everything the general secretariat's first screen shows, from one
/// request. It lives in Exchange, which already reads every lower module through its public ports. The semester is resolved first;
/// then four branches run at the same time, each in a database scope of its own (a scope is one connection and one transaction
/// and is not safe to share) under the request's one row-level-security context: the calendar position, the checklists of the
/// faculties, the rooms and the bookings of the week. The sections that have no source yet are returned empty.
/// </summary>
internal sealed class SemesterDashboard(
    IUnitOfWork unitOfWork,
    ICallerContext caller,
    ISemesterService semesters,
    ISemesterCalendar calendar,
    IInstitutionTimeZone institutionTimeZone,
    TimeProvider time,
    ICurriculumService curriculum,
    FacultyChecklist checklist,
    IRoomService rooms,
    IBookingSummary bookings,
    IDashboardBranchProbe probe)
{
    private const string Done = "done";
    private const string Missing = "missing";
    private const string Incomplete = "incomplete";
    private const string NoTimetable = "none";

    /// <summary>The dashboard of the semester (an identifier or <c>current</c>); 404 when it does not exist or none is current.</summary>
    public async Task<IResult> GetAsync(string reference, HttpRequest request, HttpResponse response, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(response);

        var context = await caller.GetRlsContextAsync(ct);

        SemesterSummary semester;
        TimeZoneInfo zone;
        await using (var first = await unitOfWork.BeginAsync(context, ct))
        {
            var resolved = await semesters.ResolveAsync(first, reference, ct);
            switch (resolved.Outcome)
            {
                case SemesterReferenceOutcome.Malformed:
                case SemesterReferenceOutcome.NotFound:
                    return UndisclosedResource.NotFound();
                case SemesterReferenceOutcome.NoCurrent:
                    return ProblemResults.Problem(StatusCodes.Status404NotFound, ErrorCodes.SemesterNotCurrent, "No semester is current or upcoming.");
            }

            semester = resolved.Semester!;
            zone = await institutionTimeZone.GetAsync(first, ct);
        }

        var now = TimeZoneInfo.ConvertTime(time.GetUtcNow(), zone);
        var today = DateOnly.FromDateTime(now.DateTime);
        var monday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));

        var position = PositionAsync(context, semester, today, ct);
        var stages = FacultiesAsync(context, semester, ct);
        var roomCount = RoomCountAsync(context, ct);
        var weekBookings = BookingsAsync(context, semester, monday, zone, ct);
        await Task.WhenAll(position, stages, roomCount, weekBookings);

        var (currentWeek, phase) = await position;
        var dto = new SemesterDashboardDto(
            new SemesterSummaryDto(semester.Id, semester.AcademicYearId, semester.Number, semester.StartDate, semester.EndDate, semester.Status, semester.WeekCount, currentWeek, phase),
            await stages,
            new RoomsSummaryDto(await roomCount, await weekBookings),
            [],
            [],
            [],
            null);

        var tag = ConcurrencyHeaders.ForCollection(
            $"dashboard:{semester.Id:N}",
            DescribeLines(dto, today).Select(line => (line, 0u)));
        return ConditionalGet.Respond(request, response, tag, dto);
    }

    private async Task<(int? Week, int? Phase)> PositionAsync(RlsContext context, SemesterSummary semester, DateOnly today, CancellationToken ct)
    {
        await using var scope = await unitOfWork.BeginAsync(context, ct);
        await probe.ReachedAsync("calendar", ct);
        var view = await calendar.GetAsync(scope, semester.Id, ct);
        return (view?.WeekOf(today), view?.CurrentPhase(today));
    }

    private async Task<IReadOnlyList<FacultyStageDto>> FacultiesAsync(RlsContext context, SemesterSummary semester, CancellationToken ct)
    {
        await using var scope = await unitOfWork.BeginAsync(context, ct);
        await probe.ReachedAsync("faculties", ct);
        var stages = new List<FacultyStageDto>();
        foreach (var info in await curriculum.ListActiveFacultiesAsync(scope, ct))
        {
            var built = await checklist.BuildAsync(scope, info.Faculty.Id, semester, ct);
            if (built is null)
            {
                continue;
            }

            var status = built.Steps.All(s => s.Status == Done) ? Done : built.Steps.All(s => s.Status == Missing) ? Missing : Incomplete;
            stages.Add(new FacultyStageDto(info.Faculty.Id, info.Faculty.ShortCode, status, built.Steps, NoTimetable));
        }

        return stages;
    }

    private async Task<int> RoomCountAsync(RlsContext context, CancellationToken ct)
    {
        var parsed = await rooms.ParseSearchAsync(new RoomSearchQuery(Active: true, Purpose: "all", IncludeVirtual: false), ct);
        if (!parsed.IsSuccess)
        {
            throw new InvalidOperationException("The fixed room search was refused.");
        }

        await using var scope = await unitOfWork.BeginAsync(context, ct);
        await probe.ReachedAsync("rooms", ct);
        var found = await rooms.SearchAsync(scope, parsed.Value with { Active = true, Cursor = null, Limit = null }, ct);
        return found.IsSuccess ? found.Value.Items.Count : throw new InvalidOperationException("The room count failed.");
    }

    private async Task<int> BookingsAsync(RlsContext context, SemesterSummary semester, DateOnly monday, TimeZoneInfo zone, CancellationToken ct)
    {
        await using var scope = await unitOfWork.BeginAsync(context, ct);
        await probe.ReachedAsync("bookings", ct);
        var from = Midnight(monday, zone);
        var to = Midnight(monday.AddDays(7), zone);
        return await bookings.CountGeneralSecretariatBookingsAsync(scope, semester.Id, from, to, ct);
    }

    private static DateTimeOffset Midnight(DateOnly date, TimeZoneInfo zone)
    {
        var local = date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
        return new DateTimeOffset(local, zone.GetUtcOffset(local));
    }

    // Everything that can change the answer goes into the tag, today included because the week and the phase follow it.
    private static IEnumerable<string> DescribeLines(SemesterDashboardDto dto, DateOnly today)
    {
        yield return string.Create(CultureInfo.InvariantCulture, $"today|{today:yyyy-MM-dd}");
        var s = dto.Semester;
        yield return string.Create(CultureInfo.InvariantCulture, $"semester|{s.Id:N}|{s.Status}|{s.WeekCount}|{s.CurrentWeek}|{s.CurrentPhase}|{s.StartDate:yyyy-MM-dd}|{s.EndDate:yyyy-MM-dd}");
        foreach (var faculty in dto.Faculties)
        {
            yield return string.Create(CultureInfo.InvariantCulture, $"faculty|{faculty.FacultyId:N}|{faculty.ChecklistStatus}|{faculty.TimetableStatus}|{string.Join(',', faculty.Steps.Select(x => $"{x.Key}:{x.Status}:{x.Done}:{x.Total}:{x.Issues}"))}");
        }

        yield return string.Create(CultureInfo.InvariantCulture, $"rooms|{dto.Rooms.ActiveRooms}|{dto.Rooms.SgBookingsThisWeek}");
    }
}
