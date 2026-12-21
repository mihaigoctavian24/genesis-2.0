using Genesis.Api.Infrastructure.Persistence.Auditing;
using Genesis.Scheduling.Model;

namespace Genesis.Api.Modules.Academic.Domain;

/// <summary>The recurrence policies of a component.</summary>
internal static class RecurrencePolicies
{
    public const string Derived = "derived";
    public const string Weekly = "weekly";
    public const string Biweekly = "biweekly";
    public const string Custom = "custom";
}

/// <summary>The week parities a component may fix for its biweekly series.</summary>
internal static class Parities
{
    public const string Free = "free";
    public const string Odd = "odd";
    public const string Even = "even";
}

/// <summary>One activity (lecture, seminar, laboratory or project) of an offering.</summary>
[Audited("offering_component")]
internal sealed class OfferingComponent
{
    private OfferingComponent()
    {
    }

    public OfferingComponent(Guid offeringId, string activityType, short totalSessions, short sessionMinutes, string audienceLevel, string[] roomTypes)
    {
        Id = Guid.CreateVersion7();
        OfferingId = offeringId;
        ActivityType = activityType;
        TotalSessions = totalSessions;
        SessionMinutes = sessionMinutes;
        AudienceLevel = audienceLevel;
        RoomTypes = roomTypes;
    }

    public Guid Id { get; private set; }

    public Guid OfferingId { get; private set; }

    public string ActivityType { get; private set; } = string.Empty;

    public short TotalSessions { get; set; }

    public short SessionMinutes { get; set; }

    public string AudienceLevel { get; set; } = string.Empty;

    public string[] RoomTypes { get; set; } = [];

    /// <summary>A JSON object keyed by the room-feature catalog, stored as <c>jsonb</c>.</summary>
    public string RequiredFeaturesJson { get; set; } = "{}";

    public string RecurrencePolicy { get; set; } = RecurrencePolicies.Derived;

    public WeekMask? CustomWeekMask { get; set; }

    public string Parity { get; set; } = Parities.Free;

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public Guid? CreatedBy { get; set; }

    /// <summary>PostgreSQL <c>xmin</c>: optimistic concurrency token.</summary>
    public uint Version { get; private set; }
}
