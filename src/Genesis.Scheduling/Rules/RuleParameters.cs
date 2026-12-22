namespace Genesis.Scheduling.Rules;

/// <summary>Typed parameters of a rule. Days are ISO 1..7 (Monday = 1); times are minutes since midnight.</summary>
public abstract record RuleParameters
{
    private protected RuleParameters()
    {
    }

    /// <summary>Upper limit of teaching hours per day.</summary>
    public sealed record MaxHoursPerDay(int Hours) : RuleParameters;

    /// <summary>Upper limit of teaching days.</summary>
    public sealed record MaxDays(int Days) : RuleParameters;

    /// <summary>Longest tolerated gap between two activities of a day, in minutes.</summary>
    public sealed record NoGapsOver(int Minutes) : RuleParameters;

    /// <summary>A day without activities.</summary>
    public sealed record DayOff(int Day) : RuleParameters;

    /// <summary>A day kept free of activities (groups).</summary>
    public sealed record FreeDay(int Day) : RuleParameters;

    /// <summary>Days on which the target must be held.</summary>
    public sealed record FixedDays(IReadOnlyList<int> Days) : RuleParameters;

    /// <summary>An interval in which nothing may happen; <c>Day</c> is null for every day.</summary>
    public sealed record BlockedWindow(int? Day, int FromMinute, int ToMinute) : RuleParameters;

    /// <summary>An interval in which activities are allowed; an empty day list means every day.</summary>
    public sealed record AllowedWindow(IReadOnlyList<int> Days, int FromMinute, int ToMinute) : RuleParameters;

    /// <summary>Earliest start of the day.</summary>
    public sealed record NotBefore(int Minute) : RuleParameters;

    /// <summary>A rule type without a combination rule (room pins, preferred buildings, ordering, ...).</summary>
    public sealed record Other(string Type) : RuleParameters;
}
