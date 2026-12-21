namespace Genesis.Scheduling.Calendar;

/// <summary>A teaching week of a semester: its 1-based number and the Monday it starts on.</summary>
public readonly record struct ProposedWeek(int WeekNo, DateOnly Monday);
