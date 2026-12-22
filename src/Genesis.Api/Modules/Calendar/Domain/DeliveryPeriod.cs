using System.Text.RegularExpressions;
using Genesis.Api.Infrastructure.Persistence.Auditing;
using Genesis.Scheduling.Model;

namespace Genesis.Api.Modules.Calendar.Domain;

/// <summary>A teaching period of a semester, expressed as a mask of its weeks (ADR-0003).</summary>
[Audited("delivery_period")]
internal sealed partial class DeliveryPeriod
{
    private DeliveryPeriod()
    {
    }

    public DeliveryPeriod(Guid semesterId, string code, string label, WeekMask weeks, bool isDefault = false)
    {
        if (!CodePattern().IsMatch(code))
        {
            throw new ArgumentException("A period code is an upper-case letter followed by up to 15 upper-case letters, digits or underscores.", nameof(code));
        }

        Id = Guid.CreateVersion7();
        SemesterId = semesterId;
        Code = code;
        Label = label;
        IsDefault = isDefault;
        SetWeeks(weeks);
    }

    public Guid Id { get; private set; }

    public Guid SemesterId { get; private set; }

    public string Code { get; private set; } = string.Empty;

    public string Label { get; set; } = string.Empty;

    /// <summary>The English label of a period the general secretariat defined, or null.</summary>
    public string? LabelEn { get; set; }

    public short FirstWeek { get; private set; }

    public short LastWeek { get; private set; }

    public WeekMask WeekMask { get; private set; }

    /// <summary>True for the three periods generated with the semester (<c>FULL</c>, <c>M1</c>, <c>M2</c>).</summary>
    public bool IsDefault { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public Guid? CreatedBy { get; set; }

    /// <summary>PostgreSQL <c>xmin</c>: optimistic concurrency token.</summary>
    public uint Version { get; private set; }

    /// <summary>Sets the mask together with its first and last week, so the three never disagree.</summary>
    /// <exception cref="ArgumentException">The mask has no week.</exception>
    public void SetWeeks(WeekMask weeks)
    {
        if (weeks.FirstWeek is not { } first || weeks.LastWeek is not { } last)
        {
            throw new ArgumentException("A delivery period needs at least one week.", nameof(weeks));
        }

        WeekMask = weeks;
        FirstWeek = (short)first;
        LastWeek = (short)last;
    }

    [GeneratedRegex("^[A-Z][A-Z0-9_]{0,15}$")]
    private static partial Regex CodePattern();
}
