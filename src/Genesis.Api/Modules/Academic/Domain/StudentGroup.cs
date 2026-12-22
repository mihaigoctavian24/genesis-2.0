using Genesis.Api.Infrastructure.Persistence.Auditing;

namespace Genesis.Api.Modules.Academic.Domain;

/// <summary>The levels of the student-group tree, top to bottom.</summary>
internal static class GroupKinds
{
    public const string Year = "year";
    public const string Series = "series";
    public const string Group = "group";
    public const string Subgroup = "subgroup";

    /// <summary>The levels from the root down.</summary>
    public static readonly IReadOnlyList<string> All = [Year, Series, Group, Subgroup];
}

/// <summary>A node of the student-group tree of a programme in an academic year.</summary>
[Audited("student_group")]
internal sealed class StudentGroup
{
    private StudentGroup()
    {
    }

    public StudentGroup(Guid programId, Guid academicYearId, Guid? parentId, string kind, short studyYear, string code, string label)
    {
        Id = Guid.CreateVersion7();
        ProgramId = programId;
        AcademicYearId = academicYearId;
        ParentId = parentId;
        Kind = kind;
        StudyYear = studyYear;
        Code = code;
        Label = label;
    }

    public Guid Id { get; private set; }

    public Guid ProgramId { get; private set; }

    public Guid AcademicYearId { get; private set; }

    public Guid? ParentId { get; private set; }

    public string Kind { get; private set; } = string.Empty;

    public short StudyYear { get; private set; }

    public string Code { get; set; } = string.Empty;

    public string Label { get; set; } = string.Empty;

    /// <summary>Entered on a leaf; a stored override on an inner node, null when its size is the sum of its leaves.</summary>
    public int? Size { get; set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public Guid? CreatedBy { get; set; }

    /// <summary>PostgreSQL <c>xmin</c>: optimistic concurrency token.</summary>
    public uint Version { get; private set; }
}
