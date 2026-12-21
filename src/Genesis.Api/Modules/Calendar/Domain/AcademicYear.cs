using Genesis.Api.Infrastructure.Persistence.Auditing;

namespace Genesis.Api.Modules.Calendar.Domain;

/// <summary>An academic year, labelled <c>2026-2027</c>, that holds its two semesters.</summary>
[Audited("academic_year")]
internal sealed class AcademicYear
{
    private AcademicYear()
    {
    }

    public AcademicYear(string label, DateOnly startDate, DateOnly endDate)
    {
        Id = Guid.CreateVersion7();
        Label = label;
        StartDate = startDate;
        EndDate = endDate;
    }

    public Guid Id { get; private set; }

    public string Label { get; set; } = string.Empty;

    public DateOnly StartDate { get; set; }

    public DateOnly EndDate { get; set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public Guid? CreatedBy { get; set; }

    /// <summary>PostgreSQL <c>xmin</c>: optimistic concurrency token.</summary>
    public uint Version { get; private set; }
}
