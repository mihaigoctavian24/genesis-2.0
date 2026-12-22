using System.Globalization;
using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.Http;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Infrastructure.ProblemDetails;
using Genesis.Api.Modules.Spaces.Public;
using Genesis.Contracts.Bookings;
using Npgsql;
using NpgsqlTypes;

namespace Genesis.Api.Modules.Bookings.Application;

/// <summary>A room's occupancy for a week with the entity tag of the answer.</summary>
/// <param name="Occupancy">The occupancy.</param>
/// <param name="ETag">The entity tag, which depends on who asked because the titles do.</param>
internal sealed record RoomOccupancyView(RoomOccupancyDto Occupancy, string ETag);

/// <summary>
/// What occupies a room during a teaching week (SRS-SPA-07, D-17): the live commitments on the room, on its parts and on its whole,
/// each with its faculty and kind, the general secretariat's own bookings told apart. The registry lets every signed-in faculty
/// read every commitment (<c>commitment_read</c> is open, TH-11), so what a faculty secretariat may know about another faculty's
/// commitments is decided here: it sees that the room is taken, by whom and when, but not what for.
/// </summary>
internal sealed class RoomOccupancy(IRoomService rooms, OccupancyWeek weeks, IUnitOfWork unitOfWork, ICallerContext caller)
{
    /// <summary>
    /// The commitments that count as occupying something: not cancelled, and a hold whose expiry has passed no longer counts,
    /// although the exclusion constraint keeps it until the cleanup job cancels it. The alias of the commitment is <c>c</c>.
    /// </summary>
    internal const string LiveCommitment =
        "c.status <> 'cancelled' AND NOT (c.status = 'held' AND COALESCE(c.expires_at <= now(), false))";

    // The room, one of its parts or its whole: the ledger mirrors the use of a divisible room on the whole and on every part
    // (P08 section 3.1), but the answer does not depend on that mirroring.
    private const string OnRoomSql =
        """
        c.resource_id = @room
        OR c.resource_id IN (SELECT rc.part_room_id FROM genesis.room_composition rc WHERE rc.whole_room_id = @room)
        OR c.resource_id IN (SELECT rc.whole_room_id FROM genesis.room_composition rc WHERE rc.part_room_id = @room)
        """;

    private static readonly string EntriesSql =
        $"""
        SELECT lower(c.during), upper(c.during), c.faculty_id, c.source_kind, c.status, c.title, c.source_id,
               (c.booking_id IS NOT NULL AND c.faculty_id IS NULL) AS is_sg
        FROM genesis.commitment c
        WHERE c.resource_kind = 'room'
          AND {LiveCommitment}
          AND c.during && tstzrange(@from, @to, '[)')
          AND ({OnRoomSql})
        ORDER BY lower(c.during), c.id
        """;

    private static readonly string[] GlobalReaders = [AppRoles.Admin, AppRoles.GeneralSecretariat];

    /// <summary>The occupancy of the room in the week; the room or the semester that does not exist is 404, a malformed semester or week 422.</summary>
    public async Task<SpacesResult<RoomOccupancyView>> GetAsync(Guid roomId, string? semester, int? week, CancellationToken ct)
    {
        var context = await caller.GetRlsContextAsync(ct);
        var seesAllTitles = await caller.IsInAnyRoleAsync(GlobalReaders, ct);
        var ownFaculties = seesAllTitles ? [] : await caller.FacultyIdsForAsync(AppRoles.FacultySecretariat, ct);

        await using var scope = await unitOfWork.BeginAsync(context, ct);
        var window = await weeks.ResolveAsync(scope, semester, week, weekRequired: true, ct);
        if (!window.IsSuccess)
        {
            return window.FailureAs<RoomOccupancyView>();
        }

        if (await rooms.GetAsync(scope, roomId, ct) is null)
        {
            return SpacesResult.Failed<RoomOccupancyView>(StatusCodes.Status404NotFound, ErrorCodes.NotFound, "The room does not exist.");
        }

        var span = window.Value;
        var own = ownFaculties.ToHashSet();
        var entries = new List<OccupancyEntryDto>();
        var seen = new HashSet<(Guid? Source, DateTimeOffset Start, DateTimeOffset End)>();
        await using (var command = new NpgsqlCommand(EntriesSql, scope.Connection, scope.Transaction))
        {
            command.Parameters.Add(new NpgsqlParameter("room", NpgsqlDbType.Uuid) { Value = roomId });
            command.Parameters.Add(new NpgsqlParameter("from", NpgsqlDbType.TimestampTz) { Value = span.From.ToUniversalTime() });
            command.Parameters.Add(new NpgsqlParameter("to", NpgsqlDbType.TimestampTz) { Value = span.To.ToUniversalTime() });
            await using var reader = await command.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                var start = TimeZoneInfo.ConvertTime(reader.GetFieldValue<DateTimeOffset>(0), span.Zone);
                var end = TimeZoneInfo.ConvertTime(reader.GetFieldValue<DateTimeOffset>(1), span.Zone);
                var faculty = reader.IsDBNull(2) ? (Guid?)null : reader.GetGuid(2);
                var source = reader.IsDBNull(6) ? (Guid?)null : reader.GetGuid(6);
                if (!seen.Add((source, start, end)))
                {
                    continue;
                }

                var visible = seesAllTitles || (faculty is { } id && own.Contains(id));
                entries.Add(new OccupancyEntryDto(
                    start,
                    end,
                    faculty,
                    reader.GetString(3),
                    reader.GetBoolean(7),
                    reader.GetString(4),
                    visible && !reader.IsDBNull(5) ? reader.GetString(5) : null));
            }
        }

        var dto = new RoomOccupancyDto(roomId, span.Week, span.Monday, span.Monday.AddDays(6), entries);
        var audience = seesAllTitles ? "all" : string.Join(',', own.Select(f => f.ToString("N")).Order(StringComparer.Ordinal));
        var tag = ConcurrencyHeaders.ForCollection(
            string.Create(CultureInfo.InvariantCulture, $"occupancy:{roomId:N}:{span.Semester.Id:N}:{span.Week}:{audience}"),
            entries.Select(e => (string.Create(CultureInfo.InvariantCulture, $"{e.StartsAt:O}|{e.EndsAt:O}|{e.FacultyId}|{e.SourceKind}|{e.IsSgBooking}|{e.Status}|{e.Title}"), 0u)));
        return SpacesResult.Success(new RoomOccupancyView(dto, tag));
    }
}
