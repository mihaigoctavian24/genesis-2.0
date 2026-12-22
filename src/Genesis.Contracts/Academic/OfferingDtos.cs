using System.Text.Json.Serialization;

namespace Genesis.Contracts.Academic;

/// <summary>A course offered in a semester: the course, the faculty that initiates the offering and the delivery period it is taught in.</summary>
/// <param name="Id">Identifier.</param>
/// <param name="CourseId">The course.</param>
/// <param name="CourseCode">Code of the course.</param>
/// <param name="CourseName">Name of the course.</param>
/// <param name="ProgramId">The programme whose curriculum holds the course.</param>
/// <param name="SemesterId">The semester.</param>
/// <param name="InitiatingFacultyId">The faculty that owns the offering; its secretariat edits it.</param>
/// <param name="DeliveryPeriodId">The delivery period of the semester the offering is taught in.</param>
/// <param name="Status">One of <c>draft</c>, <c>ready</c>, <c>cancelled</c>.</param>
/// <param name="IsJoint">True when some audience of the offering is taught jointly with another group or faculty.</param>
public sealed record OfferingDto(
    Guid Id,
    Guid CourseId,
    string CourseCode,
    string CourseName,
    Guid ProgramId,
    Guid SemesterId,
    Guid InitiatingFacultyId,
    Guid DeliveryPeriodId,
    string Status,
    bool IsJoint);

/// <summary>Body of <c>POST /offerings</c>: offers one course in a semester with the same defaults as the generation.</summary>
/// <param name="CourseId">The course, of a programme whose faculty the caller manages.</param>
/// <param name="SemesterId">The semester.</param>
/// <param name="DeliveryPeriodId">The delivery period; absent means <c>FULL</c> for a standard programme and <c>M1</c> for a modular one.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record OfferingCreate(Guid CourseId, Guid SemesterId, Guid? DeliveryPeriodId = null);

/// <summary>
/// Body of <c>PATCH /offerings/{id}</c>; a null member is absent (F-15). A new delivery period derives the series of every
/// component again.
/// </summary>
/// <param name="DeliveryPeriodId">The new delivery period of the offering's semester, or null.</param>
/// <param name="Status">The new status: <c>draft</c>, <c>ready</c> or <c>cancelled</c>, or null.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record OfferingPatch(Guid? DeliveryPeriodId = null, string? Status = null);

/// <summary>Body of <c>POST /offerings/generate</c>: creates or completes the offerings of a semester from the curricula.</summary>
/// <param name="SemesterId">The semester to offer the courses in.</param>
/// <param name="ProgramIds">The programmes whose courses are offered, at most 50, all of faculties the caller manages.</param>
/// <param name="StudyYears">The years of study, 1 to 6, at most 6; only courses of the semester's number in these years are offered.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record OfferingGenerationRequest(Guid SemesterId, IReadOnlyList<Guid> ProgramIds, IReadOnlyList<int> StudyYears);

/// <summary>A course the generation did not offer, and why.</summary>
/// <param name="CourseId">The course.</param>
/// <param name="CourseCode">Code of the course.</param>
/// <param name="Reason">
/// One of <c>no_hours</c> (no activity has weekly hours), <c>sessions_out_of_range</c> (an activity would need fewer than 1 or more
/// than 126 sessions), <c>period_missing</c> (the semester has no period for the programme's calendar), <c>no_groups</c> (the
/// programme has no student groups in that year of study), <c>joint_audience</c> (an existing joint offering whose audience groups
/// of several programmes would give two sections the same label; its new activity is added by hand).
/// </param>
public sealed record OfferingSkippedDto(Guid CourseId, string CourseCode, string Reason);

/// <summary>What a generation did; a second run with the same input creates and completes nothing.</summary>
/// <param name="Created">Offerings created.</param>
/// <param name="Completed">Existing offerings that gained the components they were missing.</param>
/// <param name="Existing">Existing offerings that already had every component.</param>
/// <param name="Skipped">Courses that were not offered, with the reason.</param>
public sealed record OfferingGenerationResultDto(int Created, int Completed, int Existing, IReadOnlyList<OfferingSkippedDto> Skipped);
