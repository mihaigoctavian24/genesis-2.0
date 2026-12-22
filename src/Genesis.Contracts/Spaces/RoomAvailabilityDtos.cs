using System.Text.Json;

namespace Genesis.Contracts.Spaces;

/// <summary>A room that is free in the interval asked for.</summary>
/// <param name="Id">Identifier.</param>
/// <param name="BuildingId">The building the room is in.</param>
/// <param name="BuildingCode">The code of that building.</param>
/// <param name="Number">The room number, unique inside its building.</param>
/// <param name="Name">Display name, when the room has one.</param>
/// <param name="Floor">Floor, negative below ground.</param>
/// <param name="Capacity">Seats; null exactly for a <c>virtual</c> room.</param>
/// <param name="RoomType">The type of the room.</param>
/// <param name="Features">The room's features: a JSON object keyed by the room-feature catalog.</param>
/// <param name="EventsOnly">True for a room used only for events.</param>
/// <param name="CapacityFit">Position of the room among the free ones in the order asked for, from 1; with a minimum capacity, 1 is the smallest sufficient room.</param>
public sealed record RoomAvailabilityDto(
    Guid Id,
    Guid BuildingId,
    string BuildingCode,
    string Number,
    string? Name,
    int Floor,
    int? Capacity,
    string RoomType,
    JsonElement Features,
    bool EventsOnly,
    int CapacityFit);
