namespace Genesis.Scheduling.Calendar;

/// <summary>A day of the calendar that is not an ordinary teaching day, global or for one faculty.</summary>
public readonly record struct CalendarDay(DateOnly Day, string Kind, Guid? FacultyId)
{
    /// <summary>A public or institutional holiday.</summary>
    public const string Holiday = "holiday";

    /// <summary>A day inside a kept week on which no teaching takes place (for example, part of a vacation).</summary>
    public const string NoTeaching = "no_teaching";

    /// <summary>A day that replaces another weekday's schedule.</summary>
    public const string MakeupDay = "makeup_day";
}
