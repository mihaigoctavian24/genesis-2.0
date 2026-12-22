namespace Genesis.Contracts.Bookings;

/// <summary>One live commitment on a room during a teaching week.</summary>
/// <param name="StartsAt">Start instant.</param>
/// <param name="EndsAt">End instant, exclusive.</param>
/// <param name="FacultyId">The faculty the commitment belongs to; null for a commitment of the general secretariat.</param>
/// <param name="SourceKind">One of <c>occurrence</c> (a published timetable session), <c>event</c>, <c>exam</c>, <c>maintenance</c>, <c>hold</c> or <c>proposal</c>.</param>
/// <param name="IsSgBooking">True when the general secretariat made the booking (it comes from a booking and belongs to no faculty), so a view can tell it from the hours of the faculties.</param>
/// <param name="Status">Either <c>confirmed</c> or <c>held</c>.</param>
/// <param name="Title">What the commitment is for. Null when the caller is a faculty secretariat and the commitment belongs to another faculty or to the general secretariat.</param>
public sealed record OccupancyEntryDto(
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    Guid? FacultyId,
    string SourceKind,
    bool IsSgBooking,
    string Status,
    string? Title);

/// <summary>What occupies a room during one teaching week.</summary>
/// <param name="RoomId">The room.</param>
/// <param name="Week">The teaching week, from 1.</param>
/// <param name="From">Monday of the week.</param>
/// <param name="To">Sunday of the week.</param>
/// <param name="Entries">The live commitments of the room, of its parts and of its whole, by start; one entry for a use that the ledger mirrored on the whole and its parts.</param>
public sealed record RoomOccupancyDto(Guid RoomId, int Week, DateOnly From, DateOnly To, IReadOnlyList<OccupancyEntryDto> Entries);

/// <summary>The share of active rooms in use in one slot of one weekday.</summary>
/// <param name="Day">ISO weekday, 1 = Monday to 7 = Sunday.</param>
/// <param name="Start">Start of the slot, in the institution's time zone.</param>
/// <param name="End">End of the slot, exclusive.</param>
/// <param name="Percent">Rooms with a live commitment that overlaps the slot, over the active rooms, from 0 to 100 with one decimal.</param>
/// <param name="BusyRooms">The rooms behind the percentage.</param>
public sealed record HeatmapCellDto(int Day, TimeOnly Start, TimeOnly End, decimal Percent, int BusyRooms);

/// <summary>How crowded the rooms are during one teaching week, by weekday and slot.</summary>
/// <param name="Week">The teaching week, from 1.</param>
/// <param name="Cells">One cell per weekday and teaching slot of the time grids, by day and start.</param>
/// <param name="ActiveRooms">The active physical rooms the percentages are taken over (after the building and room-type filters).</param>
public sealed record OccupancyHeatmapDto(int Week, IReadOnlyList<HeatmapCellDto> Cells, int ActiveRooms);
