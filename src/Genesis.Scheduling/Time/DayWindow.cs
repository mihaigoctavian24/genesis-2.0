namespace Genesis.Scheduling.Time;

/// <summary>
/// The span of a day in which sessions may be placed; a session may end exactly at <paramref name="End"/>. Both bounds
/// are whole minutes (<see cref="TimeGrid.Create"/> refuses seconds). <see cref="TimeOnly"/> cannot hold 24:00, so the
/// latest end is 23:59.
/// </summary>
public readonly record struct DayWindow(TimeOnly Start, TimeOnly End)
{
    /// <summary>True when the window opens before it closes.</summary>
    public bool IsValid => Start < End;
}
