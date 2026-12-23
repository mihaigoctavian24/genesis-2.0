using System.Globalization;
using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.Http;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Modules.Calendar.Public;
using Genesis.Api.Modules.Spaces.Public;
using Genesis.Contracts.Bookings;
using Npgsql;
using NpgsqlTypes;

namespace Genesis.Api.Modules.Bookings.Application;

/// <summary>The heatmap of a week with the entity tag of the answer.</summary>
/// <param name="Heatmap">The heatmap.</param>
/// <param name="ETag">The entity tag.</param>
internal sealed record OccupancyHeatmapView(OccupancyHeatmapDto Heatmap, string ETag);

/// <summary>
/// "Where it is crowded" (D-17): for each weekday and teaching slot of the time grids, the share of the active physical rooms
/// that have a live commitment overlapping the slot. A room counts as taken when it, one of its parts or its whole is.
/// </summary>
internal sealed class OccupancyHeatmap(
    IRoomService rooms,
    ITimeGridService timeGrids,
    OccupancyWeek weeks,
    IUnitOfWork unitOfWork,
    ICallerContext caller)
{
    private static readonly string BusySql =
        $"""
        SELECT candidate.id, lower(c.during), upper(c.during)
        FROM unnest(@ids) AS candidate(id)
        JOIN genesis.commitment c
          ON c.resource_kind = 'room'
         AND {RoomOccupancy.LiveCommitment}
         AND c.during && tstzrange(@from, @to, '[)')
         AND (c.resource_id = candidate.id
              OR c.resource_id IN (SELECT rc.part_room_id FROM genesis.room_composition rc WHERE rc.whole_room_id = candidate.id)
              OR c.resource_id IN (SELECT rc.whole_room_id FROM genesis.room_composition rc WHERE rc.part_room_id = candidate.id))
        """;

    /// <summary>The heatmap of the week, over the active physical rooms of the building and type when given.</summary>
    public async Task<SpacesResult<OccupancyHeatmapView>> GetAsync(string? semester, int? week, string? building, string? roomType, CancellationToken ct)
    {
        var query = new RoomSearchQuery(
            Building: string.IsNullOrWhiteSpace(building) ? null : [building],
            Type: string.IsNullOrWhiteSpace(roomType) ? null : [roomType],
            Active: true,
            Purpose: "all",
            IncludeVirtual: false);
        var parsed = await rooms.ParseSearchAsync(query, ct);
        if (!parsed.IsSuccess)
        {
            return parsed.FailureAs<OccupancyHeatmapView>();
        }

        await using var scope = await unitOfWork.BeginAsync(await caller.GetRlsContextAsync(ct), ct);
        var window = await weeks.ResolveAsync(scope, semester, week, weekRequired: false, ct);
        if (!window.IsSuccess)
        {
            return window.FailureAs<OccupancyHeatmapView>();
        }

        var span = window.Value;
        var candidates = await rooms.SearchAsync(scope, parsed.Value with { Active = true, Cursor = null, Limit = null }, ct);
        if (!candidates.IsSuccess)
        {
            return candidates.FailureAs<OccupancyHeatmapView>();
        }

        var roomIds = candidates.Value.Items.Select(i => i.Room.Id).ToArray();
        var slots = await timeGrids.ListSlotsAsync(scope, ct);
        var busy = roomIds.Length == 0 ? [] : await BusyAsync(scope, roomIds, span, ct);

        var cells = new List<HeatmapCellDto>(slots.Count);
        foreach (var slot in slots)
        {
            var date = span.Monday.AddDays(slot.Day - 1);
            var from = Instant(date, slot.Start, span.Zone);
            var to = Instant(date, slot.End, span.Zone);
            var taken = busy.Where(b => b.Start < to && b.End > from).Select(b => b.Room).Distinct().Count();
            var percent = roomIds.Length == 0 ? 0m : Math.Round(100m * taken / roomIds.Length, 1, MidpointRounding.AwayFromZero);
            cells.Add(new HeatmapCellDto(slot.Day, slot.Start, slot.End, percent, taken));
        }

        var dto = new OccupancyHeatmapDto(span.Week, cells, roomIds.Length);
        var tag = ConcurrencyHeaders.ForCollection(
            string.Create(CultureInfo.InvariantCulture, $"heatmap:{span.Semester.Id:N}:{span.Week}:{building}:{roomType}:{roomIds.Length}"),
            cells.Select(c => (string.Create(CultureInfo.InvariantCulture, $"{c.Day}|{c.Start:HH:mm}|{c.End:HH:mm}|{c.BusyRooms}"), 0u)));
        return SpacesResult.Success(new OccupancyHeatmapView(dto, tag));
    }

    private static DateTimeOffset Instant(DateOnly date, TimeOnly time, TimeZoneInfo zone)
    {
        var local = date.ToDateTime(time, DateTimeKind.Unspecified);
        return new DateTimeOffset(local, zone.GetUtcOffset(local));
    }

    private static async Task<List<(Guid Room, DateTimeOffset Start, DateTimeOffset End)>> BusyAsync(IUnitOfWorkScope scope, Guid[] roomIds, WeekWindow window, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand(BusySql, scope.Connection, scope.Transaction);
        command.Parameters.Add(new NpgsqlParameter("ids", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = roomIds });
        command.Parameters.Add(new NpgsqlParameter("from", NpgsqlDbType.TimestampTz) { Value = window.From.ToUniversalTime() });
        command.Parameters.Add(new NpgsqlParameter("to", NpgsqlDbType.TimestampTz) { Value = window.To.ToUniversalTime() });

        var rows = new List<(Guid, DateTimeOffset, DateTimeOffset)>();
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            rows.Add((reader.GetGuid(0), reader.GetFieldValue<DateTimeOffset>(1), reader.GetFieldValue<DateTimeOffset>(2)));
        }

        return rows;
    }
}
