using System.Text.Json;
using System.Text.Json.Serialization;

namespace Genesis.Contracts.Spaces;

/// <summary>A room.</summary>
/// <param name="Id">Identifier.</param>
/// <param name="BuildingId">The building the room is in.</param>
/// <param name="BuildingCode">The code of that building.</param>
/// <param name="Number">The room number, unique inside its building.</param>
/// <param name="Name">Display name, when the room has one.</param>
/// <param name="Floor">Floor, negative below ground.</param>
/// <param name="Capacity">Seats; null exactly for a <c>virtual</c> room.</param>
/// <param name="RoomType">One of <c>amphitheatre</c>, <c>lecture_room</c>, <c>seminar</c>, <c>lab</c>, <c>computer_lab</c>, <c>studio</c>, <c>sport</c>, <c>virtual</c>.</param>
/// <param name="Features">The room's features: a JSON object keyed by the room-feature catalog.</param>
/// <param name="PriorityFacultyId">The faculty a priority or restricted room belongs to.</param>
/// <param name="BookingPolicy">One of <c>open</c>, <c>priority</c>, <c>restricted</c>.</param>
/// <param name="IsActive">False once the room is deactivated; rooms are never deleted.</param>
/// <param name="EventsOnly">True for a room used only for events: left out of planning and never offered to the engine.</param>
/// <param name="PartRoomIds">The parts of a divisible room; empty when the room is not divisible.</param>
/// <param name="WholeRoomIds">The divisible rooms this room is a part of.</param>
public sealed record RoomDto(
    Guid Id,
    Guid BuildingId,
    string BuildingCode,
    string Number,
    string? Name,
    int Floor,
    int? Capacity,
    string RoomType,
    JsonElement Features,
    Guid? PriorityFacultyId,
    string BookingPolicy,
    bool IsActive,
    bool EventsOnly,
    IReadOnlyList<Guid> PartRoomIds,
    IReadOnlyList<Guid> WholeRoomIds);

/// <summary>Body of <c>POST /rooms</c>.</summary>
/// <param name="BuildingId">The building of the room.</param>
/// <param name="Number">The room number, unique inside the building.</param>
/// <param name="RoomType">The type of the room.</param>
/// <param name="Floor">Floor, negative below ground.</param>
/// <param name="Capacity">Seats; required for a physical room, absent for a <c>virtual</c> one.</param>
/// <param name="Name">Display name.</param>
/// <param name="Features">A JSON object keyed by the room-feature catalog; absent means none.</param>
/// <param name="PriorityFacultyId">Required when the booking policy is not <c>open</c>.</param>
/// <param name="BookingPolicy">One of <c>open</c>, <c>priority</c>, <c>restricted</c>; <c>open</c> when absent.</param>
/// <param name="EventsOnly">Whether the room is used only for events.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RoomCreate(
    Guid BuildingId,
    string Number,
    string RoomType,
    int Floor,
    int? Capacity = null,
    string? Name = null,
    JsonElement? Features = null,
    Guid? PriorityFacultyId = null,
    string BookingPolicy = "open",
    bool EventsOnly = false);

/// <summary>
/// Body of <c>PATCH /rooms/{id}</c>; a null member is absent (F-15). Deactivating a room, lowering its capacity or changing
/// its type is refused while a published timetable still uses the room.
/// </summary>
/// <param name="Number">New number.</param>
/// <param name="Name">New name; an empty string clears it.</param>
/// <param name="Floor">New floor.</param>
/// <param name="Capacity">New capacity; a room that becomes <c>virtual</c> loses it, one that stops being virtual needs it.</param>
/// <param name="RoomType">New type.</param>
/// <param name="Features">The new features object, replacing the old one.</param>
/// <param name="PriorityFacultyId">New priority faculty.</param>
/// <param name="BookingPolicy">New booking policy.</param>
/// <param name="IsActive">False deactivates the room, true reactivates it.</param>
/// <param name="EventsOnly">Whether the room is used only for events.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RoomPatch(
    string? Number = null,
    string? Name = null,
    int? Floor = null,
    int? Capacity = null,
    string? RoomType = null,
    JsonElement? Features = null,
    Guid? PriorityFacultyId = null,
    string? BookingPolicy = null,
    bool? IsActive = null,
    bool? EventsOnly = null);

/// <summary>Body of <c>PUT /rooms/{id}/composition</c>: the complete set of parts of a divisible room.</summary>
/// <param name="PartRoomIds">The parts; an empty list makes the room indivisible.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RoomCompositionUpdate(IReadOnlyList<Guid> PartRoomIds);
