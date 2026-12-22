namespace Genesis.Api.Infrastructure.Auth;

/// <summary>Names of the authorization policies endpoints refer to.</summary>
public static class Policies
{
    /// <summary>Writes to the academic calendar: general secretariat or administrator.</summary>
    public const string CalendarWrite = "calendar.write";

    /// <summary>Writes to buildings, rooms and the room-feature catalog: general secretariat or administrator.</summary>
    public const string SpacesWrite = "spaces.write";

    /// <summary>Reading rooms: administrator, general secretariat, faculty secretariat, dean office or teacher.</summary>
    public const string RoomsRead = "rooms.read";

    /// <summary>Asking which rooms are free in an interval: administrator, general secretariat or faculty secretariat.</summary>
    public const string RoomAvailabilityRead = "rooms.availability";

    /// <summary>Identity administration: administrator.</summary>
    public const string IdentityAdmin = "identity.admin";

    /// <summary>Managing accounts and role grants: administrator or general secretariat.</summary>
    public const string UsersManage = "users.manage";

    /// <summary>Inviting users: administrator, general secretariat or faculty secretariat (the faculty scope is checked in the service).</summary>
    public const string UsersInvite = "users.invite";

    /// <summary>Writing the institution record: administrator.</summary>
    public const string InstitutionWrite = "institution.write";

    /// <summary>Reading the students of a group: administrator, general secretariat, faculty secretariat or dean office (scope checked in the service).</summary>
    public const string GroupStudentsRead = "group-students.read";

    /// <summary>Changing the students of a group: administrator or faculty secretariat (scope checked in the service); the general secretariat and the dean office only read (D-12).</summary>
    public const string GroupStudentsWrite = "group-students.write";

    /// <summary>Creating faculties: administrator.</summary>
    public const string AcademicAdmin = "academic.admin";

    /// <summary>Changing faculties and managing departments: administrator or general secretariat.</summary>
    public const string AcademicReference = "academic.reference";

    /// <summary>Writing programs, groups and courses: faculty secretariat (the faculty is checked against the program's faculty in the service).</summary>
    public const string AcademicStructureWrite = "academic.structure.write";

    /// <summary>Reading courses: administrator, general secretariat, faculty secretariat or dean office (faculty scope applied in the service).</summary>
    public const string CoursesRead = "courses.read";

    /// <summary>Reading offerings, their components and series: administrator, general secretariat, faculty secretariat or dean office (faculty scope applied in the service).</summary>
    public const string OfferingsRead = "offerings.read";

    /// <summary>Reading the couplings between faculties: administrator, general secretariat or faculty secretariat (the faculties are applied in the service).</summary>
    public const string CouplingsRead = "couplings.read";

    /// <summary>Listing and adding teachers and changing their affiliations: administrator, general secretariat or faculty secretariat (the faculty scope is applied in the service).</summary>
    public const string TeachersManage = "teachers.manage";

    /// <summary>Reading scheduling rules: administrator, general secretariat, faculty secretariat or teacher (what each sees is decided in the service).</summary>
    public const string RulesRead = "rules.read";

    /// <summary>Adding, changing and deleting scheduling rules: faculty secretariat (the owner faculty is checked in the service).</summary>
    public const string RulesWrite = "rules.write";

    /// <summary>Reading and changing one teacher and their availability: administrator, general secretariat, faculty secretariat or teacher (what each may do is decided in the service).</summary>
    public const string TeacherSelfService = "teachers.item";

    /// <summary>Using the file imports: administrator, general secretariat or faculty secretariat (what each may import is decided per kind in the service).</summary>
    public const string ImportsUse = "imports.use";

    /// <summary>Reading the onboarding checklist of a faculty: administrator, general secretariat or faculty secretariat (the faculty is checked in the service).</summary>
    public const string ChecklistRead = "faculties.checklist";

    /// <summary>Confirming the privacy notice: any authenticated account, also in a first-factor session.</summary>
    public const string PrivacyNoticeConfirm = "privacy-notice.confirm";

    /// <summary>Reading the dashboard of a semester: administrator or general secretariat.</summary>
    public const string SemesterDashboardRead = "semesters.dashboard";

    /// <summary>Reading the occupancy of rooms: administrator, general secretariat or faculty secretariat.</summary>
    public const string OccupancyRead = "occupancy.read";

    /// <summary>Reading room bookings: administrator or general secretariat.</summary>
    public const string BookingsRead = "bookings.read";

    /// <summary>Making and changing room bookings: administrator or general secretariat.</summary>
    public const string BookingsWrite = "bookings.write";
}
