namespace Genesis.Scheduling.Calendar;

/// <summary>An inclusive range of calendar days, First &lt;= Last.</summary>
public readonly record struct DateRange
{
    /// <summary>Creates the range, validating its order.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="first"/> is after <paramref name="last"/>.</exception>
    public DateRange(DateOnly first, DateOnly last)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(first, last);
        First = first;
        Last = last;
    }

    /// <summary>First day, inclusive.</summary>
    public DateOnly First { get; }

    /// <summary>Last day, inclusive.</summary>
    public DateOnly Last { get; }
}
