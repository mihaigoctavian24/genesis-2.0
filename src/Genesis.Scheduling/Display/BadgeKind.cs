using System.Diagnostics.CodeAnalysis;

namespace Genesis.Scheduling.Display;

/// <summary>Language-independent kind of a recurrence badge.</summary>
public enum BadgeKind
{
    /// <summary>Every week of the delivery period.</summary>
    Weekly = 0,

    /// <summary>Every other week of the delivery period, with a parity.</summary>
    Biweekly = 1,

    /// <summary>A single week (a one-off rescheduling).</summary>
    [SuppressMessage("Naming", "CA1720:Identifier contains type name", Justification = "Shared display contract name (\"single\" in display-vectors.json).")]
    Single = 2,

    /// <summary>Any other set of weeks.</summary>
    Custom = 3,
}
