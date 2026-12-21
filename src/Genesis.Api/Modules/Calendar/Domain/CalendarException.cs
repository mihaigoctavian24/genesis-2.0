using Genesis.Api.Infrastructure.Persistence.Auditing;

namespace Genesis.Api.Modules.Calendar.Domain;

/// <summary>A day with no teaching, or a make-up day, for the whole university or for one faculty.</summary>
[Audited("calendar_exception")]
internal sealed class CalendarException
{
    public const string Holiday = "holiday";

    public const string NoTeaching = "no_teaching";

    public const string MakeupDay = "makeup_day";

    private CalendarException()
    {
    }

    public CalendarException(Guid semesterId, DateOnly day, string kind, Guid? facultyId = null, string? note = null)
    {
        Id = Guid.CreateVersion7();
        SemesterId = semesterId;
        Day = day;
        Kind = kind;
        FacultyId = facultyId;
        Note = note;
    }

    public Guid Id { get; private set; }

    public Guid SemesterId { get; private set; }

    public DateOnly Day { get; set; }

    /// <summary>One of <see cref="Holiday"/>, <see cref="NoTeaching"/> or <see cref="MakeupDay"/>.</summary>
    public string Kind { get; set; } = string.Empty;

    /// <summary>The faculty the exception applies to; null for the whole university.</summary>
    public Guid? FacultyId { get; set; }

    public string? Note { get; set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public Guid? CreatedBy { get; set; }

    /// <summary>PostgreSQL <c>xmin</c>: optimistic concurrency token.</summary>
    public uint Version { get; private set; }
}
