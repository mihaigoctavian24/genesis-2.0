using Genesis.Api.Infrastructure.Persistence.Auditing;
using Genesis.Scheduling.Model;

namespace Genesis.Api.Modules.Academic.Domain;

/// <summary>The week patterns of a series.</summary>
internal static class SeriesPatterns
{
    public const string Weekly = "weekly";
    public const string Biweekly = "biweekly";
    public const string Custom = "custom";
}

/// <summary>One recurring session pattern of a section, identified inside the section by its ordinal.</summary>
[Audited("meeting_series")]
internal sealed class MeetingSeries
{
    private MeetingSeries()
    {
    }

    public MeetingSeries(Guid sectionId, short ordinal, string weekPattern, string parity, WeekMask? fixedWeekMask, short durationMinutes)
    {
        Id = Guid.CreateVersion7();
        SectionId = sectionId;
        Ordinal = ordinal;
        WeekPattern = weekPattern;
        Parity = parity;
        FixedWeekMask = fixedWeekMask;
        DurationMinutes = durationMinutes;
    }

    public Guid Id { get; private set; }

    public Guid SectionId { get; private set; }

    public short Ordinal { get; private set; }

    public string WeekPattern { get; set; } = SeriesPatterns.Weekly;

    public string Parity { get; set; } = Parities.Free;

    /// <summary>The weeks of a custom series; null for a weekly or biweekly one, which follow the delivery period.</summary>
    public WeekMask? FixedWeekMask { get; set; }

    public short DurationMinutes { get; set; }

    public string AnchorStatus { get; private set; } = "none";

    public DateTimeOffset? RetiredAt { get; set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public Guid? CreatedBy { get; set; }

    /// <summary>PostgreSQL <c>xmin</c>: optimistic concurrency token.</summary>
    public uint Version { get; private set; }
}
