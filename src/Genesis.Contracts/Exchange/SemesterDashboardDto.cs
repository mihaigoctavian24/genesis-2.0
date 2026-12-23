namespace Genesis.Contracts.Exchange;

/// <summary>The semester a dashboard describes.</summary>
/// <param name="Id">Identifier.</param>
/// <param name="AcademicYearId">The academic year it belongs to; the label comes from the academic years.</param>
/// <param name="Number">Semester number within its academic year.</param>
/// <param name="StartDate">First day.</param>
/// <param name="EndDate">Last day.</param>
/// <param name="Status">One of <c>setup</c>, <c>planning</c>, <c>teaching</c>, <c>archived</c>.</param>
/// <param name="WeekCount">Number of teaching weeks.</param>
/// <param name="CurrentWeek">The teaching week that contains today in the institution's time zone; null outside the teaching weeks.</param>
/// <param name="CurrentPhase">The planning phase (0 to 5) whose window contains today; null when none does.</param>
public sealed record SemesterSummaryDto(
    Guid Id,
    Guid AcademicYearId,
    int Number,
    DateOnly StartDate,
    DateOnly EndDate,
    string Status,
    int WeekCount,
    int? CurrentWeek,
    int? CurrentPhase);

/// <summary>Where one faculty stands in the planning of the semester.</summary>
/// <param name="FacultyId">The faculty.</param>
/// <param name="ShortCode">Its short code.</param>
/// <param name="ChecklistStatus">One of <c>done</c> (every onboarding step done), <c>missing</c> (every step missing) or <c>incomplete</c>.</param>
/// <param name="Steps">The six onboarding steps, as in the checklist of the faculty.</param>
/// <param name="TimetableStatus">The state of the faculty's timetable. Always <c>none</c> until timetables are generated and published.</param>
public sealed record FacultyStageDto(Guid FacultyId, string ShortCode, string ChecklistStatus, IReadOnlyList<OnboardingStepDto> Steps, string TimetableStatus);

/// <summary>The rooms at a glance.</summary>
/// <param name="ActiveRooms">Active physical rooms.</param>
/// <param name="SgBookingsThisWeek">Bookings of the general secretariat that have a live commitment during the current calendar week.</param>
public sealed record RoomsSummaryDto(int ActiveRooms, int SgBookingsThisWeek);

/// <summary>A force-majeure request waiting for a decision. Always listed empty until force majeure exists.</summary>
/// <param name="Id">The request.</param>
/// <param name="FacultyId">The faculty that asked.</param>
/// <param name="RequestedAt">When it was made.</param>
public sealed record ForceMajeureItemDto(Guid Id, Guid FacultyId, DateTimeOffset RequestedAt);

/// <summary>A cross-faculty thread that was escalated. Always listed empty until conflict threads exist.</summary>
/// <param name="ThreadId">The thread.</param>
/// <param name="OwnerFacultyId">The faculty that owns it, when there is one.</param>
/// <param name="Title">What it is about.</param>
/// <param name="DueAt">When an answer is due.</param>
public sealed record EscalationItemDto(Guid ThreadId, Guid? OwnerFacultyId, string Title, DateTimeOffset DueAt);

/// <summary>A generation run. Always listed empty until timetables are generated.</summary>
/// <param name="RunId">The run.</param>
/// <param name="FacultyId">The faculty it generates for.</param>
/// <param name="Status">The state of the run.</param>
/// <param name="StartedAt">When it started.</param>
public sealed record GenerationItemDto(Guid RunId, Guid FacultyId, string Status, DateTimeOffset StartedAt);

/// <summary>
/// What the command centre shows, in one response: the semester and its phase, each faculty's stage, the rooms, and the items
/// that need the general secretariat. The sections whose source does not exist yet are present and empty (or null).
/// </summary>
/// <param name="Semester">The semester.</param>
/// <param name="Faculties">The active faculties by short code.</param>
/// <param name="Rooms">The rooms at a glance.</param>
/// <param name="ForceMajeure">Pending force-majeure requests; empty until force majeure exists.</param>
/// <param name="Escalations">Escalated threads; empty until conflict threads exist.</param>
/// <param name="Generations">Generation runs; empty until timetables are generated.</param>
/// <param name="UnresolvedCouplings">Couplings without a resolution; null until couplings exist.</param>
public sealed record SemesterDashboardDto(
    SemesterSummaryDto Semester,
    IReadOnlyList<FacultyStageDto> Faculties,
    RoomsSummaryDto Rooms,
    IReadOnlyList<ForceMajeureItemDto> ForceMajeure,
    IReadOnlyList<EscalationItemDto> Escalations,
    IReadOnlyList<GenerationItemDto> Generations,
    int? UnresolvedCouplings);
