using Genesis.Api.Infrastructure.Persistence.Auditing;

namespace Genesis.Api.Modules.Academic.Domain;

/// <summary>A course of a programme's curriculum, with the nominal weekly hours of each activity type.</summary>
[Audited("course")]
internal sealed class Course
{
    private Course()
    {
    }

    public Course(Guid ownerProgramId, string code, string name)
    {
        Id = Guid.CreateVersion7();
        OwnerProgramId = ownerProgramId;
        Code = code;
        Name = name;
    }

    public Guid Id { get; private set; }

    public Guid OwnerProgramId { get; private set; }

    public string Code { get; private set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string? NameEn { get; set; }

    public short StudyYear { get; set; }

    public short SemesterNo { get; set; }

    public short Ects { get; set; }

    /// <summary>A JSON object of whole hours keyed by activity type, stored as <c>jsonb</c>.</summary>
    public string NominalWeeklyHoursJson { get; set; } = "{}";

    public bool IsOptional { get; set; }

    public Guid? DepartmentId { get; set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public Guid? CreatedBy { get; set; }

    /// <summary>PostgreSQL <c>xmin</c>: optimistic concurrency token.</summary>
    public uint Version { get; private set; }
}
