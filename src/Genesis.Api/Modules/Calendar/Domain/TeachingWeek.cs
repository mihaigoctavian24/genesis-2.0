using Genesis.Api.Infrastructure.Persistence.Auditing;

namespace Genesis.Api.Modules.Calendar.Domain;

/// <summary>A teaching week of a semester: week <see cref="WeekNo"/> is bit <c>WeekNo - 1</c> of every week mask.</summary>
[Audited("teaching_week")]
internal sealed class TeachingWeek
{
    private TeachingWeek()
    {
    }

    public TeachingWeek(Guid semesterId, short weekNo, DateOnly monday)
    {
        SemesterId = semesterId;
        WeekNo = weekNo;
        Monday = monday;
    }

    public Guid SemesterId { get; private set; }

    public short WeekNo { get; private set; }

    /// <summary>The Monday that starts the week.</summary>
    public DateOnly Monday { get; set; }

    /// <summary><c>odd</c> or <c>even</c>, computed by the database from <see cref="WeekNo"/>; null until the row is read back.</summary>
    public string? Parity { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public Guid? CreatedBy { get; set; }

    /// <summary>PostgreSQL <c>xmin</c>: optimistic concurrency token.</summary>
    public uint Version { get; private set; }
}
