using Genesis.Api.Infrastructure.Persistence.Auditing;

namespace Genesis.Api.Modules.Calendar.Domain;

/// <summary>
/// One semester of an academic year. Its audit events carry its own id as the event's semester (D-28), since the
/// semester is the unit every other calendar row hangs from.
/// </summary>
[Audited("semester", SemesterKey = "Id")]
internal sealed class Semester
{
    private Semester()
    {
    }

    public Semester(Guid academicYearId, short number, DateOnly startDate, DateOnly endDate)
    {
        Id = Guid.CreateVersion7();
        AcademicYearId = academicYearId;
        Number = number;
        StartDate = startDate;
        EndDate = endDate;
    }

    public Guid Id { get; private set; }

    public Guid AcademicYearId { get; private set; }

    /// <summary>1 or 2.</summary>
    public short Number { get; private set; }

    public DateOnly StartDate { get; set; }

    public DateOnly EndDate { get; set; }

    /// <summary>One of the <see cref="SemesterStatus"/> values.</summary>
    public string Status { get; set; } = SemesterStatus.Setup;

    public DateTimeOffset? ArchivedAt { get; set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public Guid? CreatedBy { get; set; }

    /// <summary>PostgreSQL <c>xmin</c>: optimistic concurrency token.</summary>
    public uint Version { get; private set; }
}
