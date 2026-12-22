using System.Globalization;

namespace Genesis.Api.Modules.Spaces.Domain;

/// <summary>
/// One part of a divisible room. A change to the parts of a room is written to the audit trail by the room service as one
/// event under the whole room, not as a row event per part.
/// </summary>
internal sealed class RoomComposition
{
    private RoomComposition()
    {
    }

    public RoomComposition(Guid wholeRoomId, Guid partRoomId)
    {
        WholeRoomId = wholeRoomId;
        PartRoomId = partRoomId;
    }

    public Guid WholeRoomId { get; private set; }

    public Guid PartRoomId { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public Guid? CreatedBy { get; set; }
}

/// <summary>What the composition rules need to know about a room.</summary>
/// <param name="Id">The room.</param>
/// <param name="BuildingId">Its building.</param>
/// <param name="IsActive">Whether it is active.</param>
/// <param name="IsVirtual">Whether it is virtual.</param>
/// <param name="Capacity">Its seats; null for a virtual room.</param>
/// <param name="IsWhole">Whether it already has parts.</param>
/// <param name="IsPart">Whether it already is a part of any room.</param>
/// <param name="IsPartElsewhere">Whether it is a part of a room other than the whole being composed.</param>
internal sealed record RoomShape(Guid Id, Guid BuildingId, bool IsActive, bool IsVirtual, int? Capacity, bool IsWhole, bool IsPart, bool IsPartElsewhere = false);

/// <summary>
/// The rules of a divisible room (SRS-SPA-09): the parts are in the same building as the whole, active, not virtual, different
/// from the whole, listed once, neither wholes themselves nor parts of another room, and each seats no more than the whole. A
/// room with parts cannot itself be a part, so there is one level only and no cycle. The parts' seats are not summed.
/// </summary>
internal static class CompositionRules
{
    /// <summary>The first rule the parts break, as a sentence naming the rule; null when the composition is valid.</summary>
    public static string? FirstViolation(RoomShape whole, IReadOnlyList<RoomShape> parts, IReadOnlyList<Guid> requested)
    {
        ArgumentNullException.ThrowIfNull(whole);
        ArgumentNullException.ThrowIfNull(parts);
        ArgumentNullException.ThrowIfNull(requested);

        if (requested.Count == 0)
        {
            return null;
        }

        if (requested.Distinct().Count() != requested.Count)
        {
            return "A part is listed more than once.";
        }

        if (parts.Count != requested.Count)
        {
            return "A part does not exist.";
        }

        if (whole.IsVirtual)
        {
            return "A virtual room cannot be divided.";
        }

        if (!whole.IsActive)
        {
            return "An inactive room cannot be divided.";
        }

        if (whole.IsPart)
        {
            return "A room that is a part of another room cannot itself be divided.";
        }

        foreach (var part in parts)
        {
            if (part.Id == whole.Id)
            {
                return "A room cannot be a part of itself.";
            }

            if (part.BuildingId != whole.BuildingId)
            {
                return "A part must be in the same building as the whole.";
            }

            if (part.IsVirtual)
            {
                return "A virtual room cannot be a part.";
            }

            if (!part.IsActive)
            {
                return "A part must be active.";
            }

            if (part.IsWhole)
            {
                return "A part cannot itself be divided.";
            }

            if (part.IsPartElsewhere)
            {
                return "A part already belongs to another divisible room.";
            }

            if (part.Capacity > whole.Capacity)
            {
                return string.Create(CultureInfo.InvariantCulture, $"A part cannot seat more than the whole ({whole.Capacity}).");
            }
        }

        return null;
    }
}
