using Genesis.Api.Infrastructure.Persistence.Auditing;

namespace Genesis.Api.Modules.Calendar.Domain;

/// <summary>A time grid: the tick, the daily window and the allowed start times of a kind of programme.</summary>
[Audited("time_grid")]
internal sealed class TimeGrid
{
    private TimeGrid()
    {
    }

    /// <summary>The session length a grid has until a secretariat sets another (D-54).</summary>
    public const short DefaultSessionMinutes = 80;

    public TimeGrid(string name, short tickMinutes, string dayWindowJson, string startTimesJson, short sessionMinutes = DefaultSessionMinutes)
    {
        Id = Guid.CreateVersion7();
        Name = name;
        TickMinutes = tickMinutes;
        DayWindowJson = dayWindowJson;
        StartTimesJson = startTimesJson;
        SessionMinutes = sessionMinutes;
    }

    public Guid Id { get; private set; }

    public string Name { get; set; } = string.Empty;

    /// <summary>5, 10 or 15.</summary>
    public short TickMinutes { get; set; }

    /// <summary>A JSON object, stored as <c>jsonb</c>.</summary>
    public string DayWindowJson { get; set; } = "{}";

    /// <summary>A JSON array, stored as <c>jsonb</c>.</summary>
    public string StartTimesJson { get; set; } = "[]";

    /// <summary>Minutes of one teaching session on the grid: a positive multiple of 5, at most 720.</summary>
    public short SessionMinutes { get; set; } = DefaultSessionMinutes;

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public Guid? CreatedBy { get; set; }

    /// <summary>PostgreSQL <c>xmin</c>: optimistic concurrency token.</summary>
    public uint Version { get; private set; }
}
