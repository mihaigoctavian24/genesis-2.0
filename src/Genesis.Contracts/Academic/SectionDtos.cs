namespace Genesis.Contracts.Academic;

/// <summary>A teacher of a section.</summary>
/// <param name="TeacherId">The teacher; teachers are unique across the university.</param>
/// <param name="FullName">The teacher's name for display; ignored in a request. The e-mail address is never part of a section.</param>
/// <param name="Role">The part in the section: <c>main</c> or <c>assistant</c>.</param>
public sealed record SectionTeacherDto(Guid TeacherId, string FullName, string Role);

/// <summary>A section of a component: the group of students that attends the sessions together, with its teachers and series.</summary>
/// <param name="Id">Identifier.</param>
/// <param name="ComponentId">The component the section belongs to.</param>
/// <param name="Label">Label, unique within the component; the code of the group the section is made of.</param>
/// <param name="ExpectedSize">Expected number of students.</param>
/// <param name="SchedulingFacultyId">The faculty that schedules the section.</param>
/// <param name="GroupIds">The student groups the section is made of.</param>
/// <param name="Teachers">The teachers of the section; empty for a draft section.</param>
/// <param name="Series">The meeting series of the section, by ordinal.</param>
/// <param name="Warnings">What a secretariat should check about the section, such as a size no room can hold; empty when there is none.</param>
public sealed record SectionDto(
    Guid Id,
    Guid ComponentId,
    string Label,
    int ExpectedSize,
    Guid SchedulingFacultyId,
    IReadOnlyList<Guid> GroupIds,
    IReadOnlyList<SectionTeacherDto> Teachers,
    IReadOnlyList<SeriesDto> Series,
    IReadOnlyList<WarningDto> Warnings);

/// <summary>A teacher in a section a request describes.</summary>
/// <param name="TeacherId">An existing, active teacher affiliated with the section's scheduling faculty.</param>
/// <param name="Role">The part in the section: <c>main</c> or <c>assistant</c>.</param>
public sealed record SectionTeacherInput(Guid TeacherId, string Role);

/// <summary>A section of a component as a replacement request describes it; the meeting series follow from the component.</summary>
/// <param name="ComponentId">A component of the offering.</param>
/// <param name="Label">Label, unique within the component; a section that has this label is changed in place.</param>
/// <param name="ExpectedSize">Expected number of students, 0 or more.</param>
/// <param name="SchedulingFacultyId">The faculty that schedules the section: the initiating faculty, or a faculty present in the offering's audience; the initiating faculty when left out.</param>
/// <param name="GroupIds">The student groups the section is made of, at least one.</param>
/// <param name="Teachers">The teachers of the section; may be empty.</param>
public sealed record SectionInput(
    Guid ComponentId,
    string Label,
    int ExpectedSize,
    Guid? SchedulingFacultyId,
    IReadOnlyList<Guid> GroupIds,
    IReadOnlyList<SectionTeacherInput> Teachers);
