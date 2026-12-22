using System.Globalization;
using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Infrastructure.ProblemDetails;
using Genesis.Api.Modules.Calendar.Public;
using Genesis.Api.Modules.Spaces.Public;
using Genesis.Contracts.Spaces;
using Npgsql;
using NpgsqlTypes;

namespace Genesis.Api.Modules.Bookings.Application;

/// <summary>The interval and the room filters of a request for free rooms, as the client sent them.</summary>
/// <param name="Filters">The room filters of <c>GET /rooms</c>.</param>
/// <param name="From">Start instant (ISO 8601; UTC when it has no offset).</param>
/// <param name="To">End instant, exclusive.</param>
/// <param name="Semester">The semester a week number belongs to.</param>
/// <param name="Week">Teaching week of the semester, from 1.</param>
/// <param name="Day">ISO weekday, 1 = Monday to 7 = Sunday.</param>
/// <param name="Start">Start time of day, <c>HH:mm</c>, in the institution's time zone.</param>
/// <param name="End">End time of day, <c>HH:mm</c>, exclusive.</param>
internal sealed record RoomAvailabilityQuery(
    RoomSearchQuery Filters,
    string? From,
    string? To,
    Guid? Semester,
    int? Week,
    int? Day,
    string? Start,
    string? End);

/// <summary>
/// The rooms free in an interval (SRS-SPA-05, D-10). The candidates come from the Spaces search; a room is busy when it has a
/// live commitment that overlaps the interval on the room, on one of its parts or on its whole (an expired hold is not live).
/// Before timetables are generated and published, "free" only reflects bookings, holds and what is already published.
/// </summary>
internal sealed class RoomAvailability(
    IRoomService rooms,
    ISemesterCalendar calendar,
    IInstitutionTimeZone institutionTimeZone,
    IUnitOfWork unitOfWork,
    ICallerContext caller)
{
    private const int MaxDays = 31;
    private const int MinuteStep = 5;

    // A candidate is busy when a live commitment overlaps the interval on the room itself, on one of its parts or on its whole:
    // the ledger mirrors the use of a divisible room on the whole and on every part (P08 section 3.1), but the answer does not
    // depend on that mirroring. A hold whose expiry has passed no longer counts, although the exclusion constraint keeps it until
    // the cleanup job cancels it; the booking writer cancels expired holds of the room before it inserts.
    private const string BusySql =
        """
        SELECT candidate.id
        FROM unnest(@ids) AS candidate(id)
        WHERE EXISTS (
            SELECT 1
            FROM genesis.commitment c
            WHERE c.resource_kind = 'room'
              AND c.status <> 'cancelled'
              AND NOT (c.status = 'held' AND COALESCE(c.expires_at <= now(), false))
              AND c.during && tstzrange(@from, @to, '[)')
              AND (c.resource_id = candidate.id
                   OR c.resource_id IN (SELECT rc.part_room_id FROM genesis.room_composition rc WHERE rc.whole_room_id = candidate.id)
                   OR c.resource_id IN (SELECT rc.whole_room_id FROM genesis.room_composition rc WHERE rc.part_room_id = candidate.id)))
        """;

    /// <summary>The active rooms matching the filters that are free in the interval, in the order of the filters (smallest sufficient first with a minimum capacity).</summary>
    public async Task<SpacesResult<IReadOnlyList<RoomAvailabilityDto>>> ListAsync(RoomAvailabilityQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);

        var spec = ReadInterval(query);
        if (!spec.IsSuccess)
        {
            return spec.FailureAs<IReadOnlyList<RoomAvailabilityDto>>();
        }

        // Free rooms are always ranked by how well they fit, unless the request names another order.
        var filters = string.IsNullOrEmpty(query.Filters.Sort) ? query.Filters with { Sort = "capacityFit" } : query.Filters;
        var parsed = await rooms.ParseSearchAsync(filters, ct);
        if (!parsed.IsSuccess)
        {
            return parsed.FailureAs<IReadOnlyList<RoomAvailabilityDto>>();
        }

        var context = await caller.GetRlsContextAsync(ct);
        await using var scope = await unitOfWork.BeginAsync(context, ct);
        var window = await ResolveAsync(scope, spec.Value, ct);
        if (!window.IsSuccess)
        {
            return window.FailureAs<IReadOnlyList<RoomAvailabilityDto>>();
        }

        // Only rooms that can be used are offered, and the answer is the whole list, not a page; the candidates and their
        // commitments are read in the same transaction.
        var criteria = parsed.Value with { Active = true, Cursor = null, Limit = null };
        var candidates = await rooms.SearchAsync(scope, criteria, ct);
        if (!candidates.IsSuccess)
        {
            return candidates.FailureAs<IReadOnlyList<RoomAvailabilityDto>>();
        }

        var infos = candidates.Value.Items;
        var busy = infos.Count == 0 ? [] : await BusyAsync(scope, infos.Select(i => i.Room.Id).ToArray(), window.Value, ct);
        var free = infos
            .Where(i => !busy.Contains(i.Room.Id))
            .Select((info, index) => ToDto(info.Room, index + 1))
            .ToList();
        return SpacesResult.Success<IReadOnlyList<RoomAvailabilityDto>>(free);
    }

    private static SpacesResult<Interval> ReadInterval(RoomAvailabilityQuery query)
    {
        var errors = new Dictionary<string, string[]>();
        var byInstants = query.From is not null || query.To is not null;
        var byWeek = query.Semester is not null || query.Week is not null || query.Day is not null || query.Start is not null || query.End is not null;
        if (byInstants == byWeek)
        {
            errors["interval"] = ["Give either from and to, or semester, week, day, start and end."];
            return Malformed<Interval>(errors);
        }

        if (byInstants)
        {
            var from = Instant(query.From, "from", errors);
            var to = Instant(query.To, "to", errors);
            if (from is { } start && to is { } end)
            {
                if (end <= start)
                {
                    errors["to"] = ["The end is after the start."];
                }
                else if (end - start > TimeSpan.FromDays(MaxDays))
                {
                    errors["to"] = [string.Create(CultureInfo.InvariantCulture, $"The interval is at most {MaxDays} days.")];
                }
                else
                {
                    return SpacesResult.Success(new Interval(start, end, null));
                }
            }

            return Malformed<Interval>(errors);
        }

        if (query.Semester is null)
        {
            errors["semester"] = ["The semester is required with week, day, start and end."];
        }

        if (query.Week is not { } week || week < 1)
        {
            errors["week"] = ["The week is a teaching week number, from 1."];
        }

        if (query.Day is not { } day || day is < 1 or > 7)
        {
            errors["day"] = ["The day is 1 (Monday) to 7 (Sunday)."];
        }

        var startTime = TimeOfDay(query.Start, "start", errors);
        var endTime = TimeOfDay(query.End, "end", errors);
        if (startTime is { } s && endTime is { } e && e <= s)
        {
            errors["end"] = ["The end is after the start."];
        }

        if (errors.Count > 0)
        {
            return Malformed<Interval>(errors);
        }

        return SpacesResult.Success(new Interval(default, default, new InWeek(query.Semester!.Value, query.Week!.Value, query.Day!.Value, startTime!.Value, endTime!.Value)));
    }

    private async Task<SpacesResult<Interval>> ResolveAsync(IUnitOfWorkScope scope, Interval interval, CancellationToken ct)
    {
        if (interval.InWeek is not { } spec)
        {
            return SpacesResult.Success(interval);
        }

        var view = await calendar.GetAsync(scope, spec.Semester, ct);
        if (view is null)
        {
            return SpacesResult.Failed<Interval>(StatusCodes.Status404NotFound, ErrorCodes.NotFound, "The semester does not exist.");
        }

        var week = view.Weeks.FirstOrDefault(w => w.WeekNo == spec.Week);
        if (week is null)
        {
            return Malformed<Interval>(new() { ["week"] = ["The semester has no such teaching week."] });
        }

        var zone = await institutionTimeZone.GetAsync(scope, ct);
        var date = week.Monday.AddDays(spec.Day - 1);
        var start = date.ToDateTime(spec.Start, DateTimeKind.Unspecified);
        var end = date.ToDateTime(spec.End, DateTimeKind.Unspecified);
        if (zone.IsInvalidTime(start) || zone.IsInvalidTime(end))
        {
            return Malformed<Interval>(new() { ["start"] = ["That local time does not exist on this day (the clocks change)."] });
        }

        return SpacesResult.Success(new Interval(
            new DateTimeOffset(start, zone.GetUtcOffset(start)),
            new DateTimeOffset(end, zone.GetUtcOffset(end)),
            null));
    }

    private static async Task<HashSet<Guid>> BusyAsync(IUnitOfWorkScope scope, Guid[] roomIds, Interval window, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand(BusySql, scope.Connection, scope.Transaction);
        command.Parameters.Add(new NpgsqlParameter("ids", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = roomIds });
        command.Parameters.Add(new NpgsqlParameter("from", NpgsqlDbType.TimestampTz) { Value = window.From.ToUniversalTime() });
        command.Parameters.Add(new NpgsqlParameter("to", NpgsqlDbType.TimestampTz) { Value = window.To.ToUniversalTime() });

        var busy = new HashSet<Guid>();
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            busy.Add(reader.GetGuid(0));
        }

        return busy;
    }

    private static RoomAvailabilityDto ToDto(RoomDto room, int rank) =>
        new(room.Id, room.BuildingId, room.BuildingCode, room.Number, room.Name, room.Floor, room.Capacity, room.RoomType, room.Features, room.EventsOnly, rank);

    private static DateTimeOffset? Instant(string? value, string field, Dictionary<string, string[]> errors)
    {
        if (!DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var instant))
        {
            errors[field] = ["Use an ISO 8601 instant, such as 2027-03-01T08:00:00Z."];
            return null;
        }

        return instant;
    }

    private static TimeOnly? TimeOfDay(string? value, string field, Dictionary<string, string[]> errors)
    {
        if (!TimeOnly.TryParseExact(value, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time) || time.Minute % MinuteStep != 0)
        {
            errors[field] = [string.Create(CultureInfo.InvariantCulture, $"Use HH:mm on a {MinuteStep}-minute step.")];
            return null;
        }

        return time;
    }

    private static SpacesResult<T> Malformed<T>(Dictionary<string, string[]> errors) =>
        SpacesResult.Failed<T>(StatusCodes.Status400BadRequest, ErrorCodes.MalformedRequest, "The availability request is not valid.", errors);

    private sealed record InWeek(Guid Semester, int Week, int Day, TimeOnly Start, TimeOnly End);

    // Either instants, or a week position that ResolveAsync turns into instants.
    private sealed record Interval(DateTimeOffset From, DateTimeOffset To, InWeek? InWeek);
}
