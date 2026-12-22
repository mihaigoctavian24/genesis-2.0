using Genesis.Api.Infrastructure.Persistence.Auditing;

namespace Genesis.Api.Modules.Spaces.Domain;

/// <summary>The values of <c>room.room_type</c>.</summary>
internal static class RoomTypes
{
    public const string Virtual = "virtual";

    public static readonly IReadOnlyList<string> All =
        ["amphitheatre", "lecture_room", "seminar", "lab", "computer_lab", "studio", "sport", Virtual];
}

/// <summary>The values of <c>room.booking_policy</c>.</summary>
internal static class BookingPolicies
{
    public const string Open = "open";

    public static readonly IReadOnlyList<string> All = [Open, "priority", "restricted"];
}

/// <summary>A room. It is deactivated, never deleted. A virtual room has no capacity; every physical room has one.</summary>
[Audited("room")]
internal sealed class Room
{
    private Room()
    {
    }

    public Room(Guid buildingId, string number, string roomType)
    {
        Id = Guid.CreateVersion7();
        BuildingId = buildingId;
        Number = number;
        RoomType = roomType;
    }

    public Guid Id { get; private set; }

    public Guid BuildingId { get; private set; }

    public string Number { get; set; } = string.Empty;

    public string? Name { get; set; }

    public short Floor { get; set; }

    /// <summary>Seats; null exactly when <see cref="RoomType"/> is <c>virtual</c>.</summary>
    public int? Capacity { get; set; }

    public string RoomType { get; set; } = string.Empty;

    /// <summary>A JSON object keyed by the room-feature catalog, stored as <c>jsonb</c>.</summary>
    public string FeaturesJson { get; set; } = "{}";

    public Guid? PriorityFacultyId { get; set; }

    public string BookingPolicy { get; set; } = BookingPolicies.Open;

    public bool IsActive { get; set; } = true;

    /// <summary>True for a room used only for events: left out of planning and never offered to the engine.</summary>
    public bool EventsOnly { get; set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public Guid? CreatedBy { get; set; }

    /// <summary>PostgreSQL <c>xmin</c>: optimistic concurrency token.</summary>
    public uint Version { get; private set; }

    public bool IsVirtual => RoomType == RoomTypes.Virtual;
}
