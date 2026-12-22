using Genesis.Api.Infrastructure.Persistence.Auditing;

namespace Genesis.Api.Modules.Academic.Domain;

/// <summary>The values of the study-programme columns that are one of a fixed set.</summary>
internal static class ProgramValues
{
    public static readonly IReadOnlyList<string> Cycles = ["bachelor", "master", "doctorate"];

    public static readonly IReadOnlyList<string> Languages = ["ro", "en", "fr", "de"];

    public static readonly IReadOnlyList<string> StudyForms = ["full_time", "part_time", "distance"];

    public static readonly IReadOnlyList<string> CalendarModes = ["standard", "modular"];

    public const int MinDurationYears = 1;

    public const int MaxDurationYears = 6;
}

/// <summary>A study programme of a faculty. It is deactivated, never deleted.</summary>
[Audited("program")]
internal sealed class StudyProgram
{
    private StudyProgram()
    {
    }

    public StudyProgram(Guid facultyId, string code, string name, string cycle)
    {
        Id = Guid.CreateVersion7();
        FacultyId = facultyId;
        Code = code;
        Name = name;
        Cycle = cycle;
    }

    public Guid Id { get; private set; }

    public Guid FacultyId { get; private set; }

    public string Code { get; private set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string Cycle { get; private set; } = string.Empty;

    public string Language { get; set; } = string.Empty;

    public string StudyForm { get; set; } = string.Empty;

    public string CalendarMode { get; set; } = string.Empty;

    public Guid TimeGridId { get; set; }

    public short DurationYears { get; set; }

    public bool IsActive { get; set; } = true;

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public Guid? CreatedBy { get; set; }

    /// <summary>PostgreSQL <c>xmin</c>: optimistic concurrency token.</summary>
    public uint Version { get; private set; }
}
