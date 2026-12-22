namespace Genesis.Api.Modules.Exchange.Templates;

/// <summary>
/// The single source of the columns of every import kind. The template writer builds the data and instruction sheets from it and the
/// readers match the header of an uploaded file against it, so a template always reads back.
/// </summary>
/// <remarks>
/// <c>curricula</c> and <c>courses</c> share one column list: the design table lists the same columns for both, with the optional
/// English name as the only difference, and that column is part of the shared list. The two kinds differ in how many disciplines a file
/// may carry (a whole curriculum against a single discipline), which is a row-level rule of the import, not a column difference.
/// </remarks>
internal static class TemplateDefinitions
{
    private static readonly string[] RoomTypes =
        ["amphitheatre", "lecture_room", "seminar", "lab", "computer_lab", "studio", "sport", "virtual"];

    private static readonly string[] BookingPolicies = ["open", "priority", "restricted"];

    private static readonly string[] Employments = ["tenured", "associate", "external"];

    private static readonly string[] Affiliations = ["tenured", "associate"];

    private static readonly string[] GroupKinds = ["year", "series", "group", "subgroup"];

    private static readonly string[] Roles =
        ["admin", "general_secretariat", "faculty_secretariat", "dean_office", "teacher", "student"];

    private static readonly string[] YesNo = ["da", "nu"];

    private static readonly ColumnDefinition[] CourseColumns =
    [
        Text("program", "Program", "Program", required: true, maxLength: 50,
            noteRo: "Codul programului de studii, existent în aplicație.", noteEn: "Code of an existing study programme."),
        Text("course_code", "Cod disciplină", "Course code", required: true, maxLength: 50,
            noteRo: "Unic în program.", noteEn: "Unique within the programme."),
        Text("name", "Denumire", "Name", required: true, maxLength: 200),
        Text("name_en", "Denumire în engleză", "English name", required: false, maxLength: 200),
        Whole("study_year", "An de studiu", "Study year", required: true, min: 1, max: 6),
        Whole("semester", "Semestru", "Semester", required: true, min: 1, max: 2),
        Whole("hours_lecture", "Ore curs pe săptămână", "Lecture hours per week", required: true, min: 0),
        Whole("hours_seminar", "Ore seminar pe săptămână", "Seminar hours per week", required: true, min: 0),
        Whole("hours_lab", "Ore laborator pe săptămână", "Lab hours per week", required: true, min: 0),
        Whole("hours_project", "Ore proiect pe săptămână", "Project hours per week", required: true, min: 0),
        Whole("ects", "Credite ECTS", "ECTS credits", required: true, min: 0, max: 30),
        new("optional", "Opțională", "Optional", ColumnType.Flag, Required: false) { AllowedValues = YesNo },
        Text("department", "Departament (cod)", "Department (code)", required: false, maxLength: 50),
    ];

    private static readonly TemplateDefinition[] Definitions =
    [
        new(ImportKinds.Rooms, "Șablon import săli", "Rooms import template",
        [
            Text("building_code", "Clădire (cod)", "Building (code)", required: true, maxLength: 50,
                noteRo: "O clădire nouă se creează doar dacă o confirmi la aplicare.", noteEn: "A new building is created only when you confirm it at commit."),
            Text("number", "Număr", "Number", required: true, maxLength: 50,
                noteRo: "Împreună cu clădirea identifică sala.", noteEn: "Together with the building it identifies the room."),
            Text("name", "Nume", "Name", required: false, maxLength: 200),
            Whole("floor", "Etaj", "Floor", required: true, min: -10, max: 100),
            Whole("capacity", "Capacitate", "Capacity", required: false, min: 0,
                noteRo: "Lipsește doar la sălile virtuale.", noteEn: "Left empty only for virtual rooms."),
            Choice("room_type", "Tip", "Type", required: true, RoomTypes),
            Text("features", "Dotări", "Features", required: false, maxLength: 1000,
                noteRo: "Perechi cheie=valoare separate prin virgulă, de exemplu pcs=24,projector=true.",
                noteEn: "Key=value pairs separated by commas, for example pcs=24,projector=true."),
            Text("priority_faculty", "Facultate cu prioritate", "Priority faculty", required: false, maxLength: 50,
                noteRo: "Codul facultății; obligatoriu la politicile priority și restricted.",
                noteEn: "Faculty code; required for the priority and restricted policies."),
            Choice("booking_policy", "Politică", "Policy", required: false, BookingPolicies),
        ]),
        new(ImportKinds.Teachers, "Șablon import profesori", "Teachers import template",
        [
            Text("full_name", "Nume", "Name", required: true, maxLength: 200),
            Text("academic_title", "Titlu", "Title", required: false, maxLength: 100),
            new("email", "Email", "Email", ColumnType.Email, Required: true)
            {
                MaxLength = 254,
                NoteRo = "Unic; un profesor existent la altă facultate primește o afiliere, nu un rând nou.",
                NoteEn = "Unique; a teacher who already exists at another faculty gets an affiliation, not a new row.",
            },
            Text("primary_faculty", "Facultate principală", "Primary faculty", required: true, maxLength: 50,
                noteRo: "Codul facultății.", noteEn: "Faculty code."),
            Text("department", "Departament (cod)", "Department (code)", required: false, maxLength: 50),
            Choice("employment", "Angajare", "Employment", required: true, Employments),
            Choice("affiliation", "Afiliere", "Affiliation", required: false, Affiliations),
        ]),
        new(ImportKinds.Curricula, "Șablon import planuri de învățământ", "Curricula import template", CourseColumns),
        new(ImportKinds.Courses, "Șablon import discipline", "Courses import template", CourseColumns),
        new(ImportKinds.Groups, "Șablon import grupe", "Groups import template",
        [
            Text("program", "Program", "Program", required: true, maxLength: 50,
                noteRo: "Codul programului de studii, existent în aplicație.", noteEn: "Code of an existing study programme."),
            Whole("study_year", "An de studiu", "Study year", required: true, min: 1, max: 6),
            Text("code", "Cod", "Code", required: true, maxLength: 50,
                noteRo: "De exemplu 2, 2.A, 621 sau 1CSB.", noteEn: "For example 2, 2.A, 621 or 1CSB."),
            Choice("kind", "Tip nivel", "Level type", required: true, GroupKinds),
            Text("parent_code", "Cod părinte", "Parent code", required: false, maxLength: 50,
                noteRo: "Lipsește doar la nivelul year.", noteEn: "Left empty only at the year level."),
            Whole("student_count", "Număr de studenți", "Student count", required: false, min: 0,
                noteRo: "Obligatoriu la un nod nou, care nu are încă copii; pe un nod interior înlocuiește suma frunzelor.",
                noteEn: "Required for a new node, which has no children yet; on an inner node it replaces the sum of its leaves."),
        ]),
        new(ImportKinds.Users, "Șablon import utilizatori", "Users import template",
        [
            new("email", "Email", "Email", ColumnType.Email, Required: true) { MaxLength = 254, NoteRo = "Unic.", NoteEn = "Unique." },
            Text("full_name", "Nume", "Name", required: true, maxLength: 200),
            Choice("role", "Rol", "Role", required: true, Roles),
            Text("faculty", "Facultate", "Faculty", required: false, maxLength: 50,
                noteRo: "Codul facultății; obligatoriu la faculty_secretariat și dean_office.",
                noteEn: "Faculty code; required for faculty_secretariat and dean_office."),
            Text("program", "Program", "Program", required: false, maxLength: 50),
            Text("group", "Grupă", "Group", required: false, maxLength: 50,
                noteRo: "Opțională, doar la studenți.", noteEn: "Optional, students only."),
        ]),
    ];

    /// <summary>Every template, in the order of <see cref="ImportKinds.All"/>.</summary>
    public static IReadOnlyList<TemplateDefinition> All => Definitions;

    /// <summary>The definition of <paramref name="kind"/>, or null when the kind is unknown.</summary>
    public static TemplateDefinition? Find(string kind) =>
        Definitions.FirstOrDefault(d => string.Equals(d.Kind, kind, StringComparison.Ordinal));

    /// <summary>The definition of <paramref name="kind"/>; throws when the kind is unknown.</summary>
    public static TemplateDefinition Get(string kind) =>
        Find(kind) ?? throw new ArgumentException($"Unknown import kind '{kind}'.", nameof(kind));

    private static ColumnDefinition Text(string key, string ro, string en, bool required, int maxLength, string? noteRo = null, string? noteEn = null) =>
        new(key, ro, en, ColumnType.Text, required) { MaxLength = maxLength, NoteRo = noteRo, NoteEn = noteEn };

    private static ColumnDefinition Whole(string key, string ro, string en, bool required, int? min = null, int? max = null, string? noteRo = null, string? noteEn = null) =>
        new(key, ro, en, ColumnType.Integer, required) { Min = min, Max = max, NoteRo = noteRo, NoteEn = noteEn };

    private static ColumnDefinition Choice(string key, string ro, string en, bool required, IReadOnlyList<string> values) =>
        new(key, ro, en, ColumnType.Choice, required) { AllowedValues = values };
}
