using Genesis.Scheduling.Model;

namespace Genesis.Api.Modules.Availability.Domain;

/// <summary>
/// One recurrent interval of a teacher's availability in a semester. The collection of a teacher and semester is replaced as a
/// whole and recorded as one audit event, so the rows are not individually audited.
/// </summary>
internal sealed class TeacherAvailabilityInterval
{
    private TeacherAvailabilityInterval()
    {
    }

    public TeacherAvailabilityInterval(Guid teacherId, Guid semesterId, AvailabilityInterval interval)
    {
        ArgumentNullException.ThrowIfNull(interval);
        Id = Guid.CreateVersion7();
        TeacherId = teacherId;
        SemesterId = semesterId;
        DayOfWeek = (short)interval.Day;
        StartTime = interval.Start;
        EndTime = interval.End;
        Kind = interval.Kind;
        WeekMask = interval.WeekMask;
    }

    public Guid Id { get; private set; }

    public Guid TeacherId { get; private set; }

    public Guid SemesterId { get; private set; }

    public short DayOfWeek { get; private set; }

    public TimeOnly StartTime { get; private set; }

    public TimeOnly EndTime { get; private set; }

    public string Kind { get; private set; } = string.Empty;

    /// <summary>The weeks the interval holds in; null for every week of the semester.</summary>
    public WeekMask? WeekMask { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public Guid? CreatedBy { get; set; }

    /// <summary>The interval in its domain form.</summary>
    public AvailabilityInterval ToInterval() => new(DayOfWeek, StartTime, EndTime, Kind, WeekMask);
}

/// <summary>A validated interval of availability.</summary>
/// <param name="Day">ISO weekday, 1 to 7.</param>
/// <param name="Start">Start time, on a five-minute mark.</param>
/// <param name="End">End time, after the start.</param>
/// <param name="Kind"><c>unavailable</c>, <c>avoid</c> or <c>preferred</c>.</param>
/// <param name="WeekMask">The weeks of the semester it holds in, or null for every week.</param>
internal sealed record AvailabilityInterval(int Day, TimeOnly Start, TimeOnly End, string Kind, WeekMask? WeekMask);

/// <summary>
/// One day window of a time grid with the faculty of a programme that uses the grid, read from the grid tables of the
/// Calendar and Academic modules. The faculty is null for a grid no programme uses. Nothing here is ever written.
/// </summary>
/// <param name="GridId">The grid.</param>
/// <param name="FacultyId">A faculty with a programme on the grid, or null.</param>
/// <param name="DayWindowJson">The grid's <c>day_window</c> object.</param>
internal sealed record TimeGridWindowRef(Guid GridId, Guid? FacultyId, string DayWindowJson);
