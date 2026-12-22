using System.Globalization;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Infrastructure.ProblemDetails;
using Genesis.Api.Modules.Academic.Public;
using Genesis.Api.Modules.Exchange.Readers;
using Genesis.Api.Modules.Exchange.Templates;
using Genesis.Contracts.Academic;

namespace Genesis.Api.Modules.Exchange.Application.Handlers;

/// <summary>
/// The <c>curricula</c> and <c>courses</c> imports: a row is a course of a programme's curriculum, identified by the programme code
/// (within the faculty of the import) and the course code. Both kinds read the same columns. A row creates or changes the course
/// through <see cref="ICurriculumService"/>, the same commands and validators as <c>POST /courses</c> and <c>PATCH /courses/{id}</c>;
/// the programme and the department must exist, an import creates neither. A column left empty keeps the current value. A
/// <c>courses</c> file carries one discipline: a row with another course code than the first row is an error.
/// </summary>
internal abstract class CourseRowHandler(ICurriculumService curriculum) : IRowHandler
{
    private static readonly string[] Activities = ["lecture", "seminar", "lab", "project"];

    public abstract string Kind { get; }

    /// <summary>True when the file may hold one discipline only.</summary>
    protected abstract bool SingleDiscipline { get; }

    public string NaturalKey(ImportRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return row["program"] is { } program && row["course_code"] is { } code ? $"{program}/{code}" : string.Empty;
    }

    public IEnumerable<string> DependsOn(ImportRow row) => [];

    public async Task<RowOutcome> ApplyAsync(IUnitOfWorkScope scope, ImportRow row, ImportContext context, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(context);

        var issues = new List<RowIssue>();
        var programCode = CellParsing.Required(row, "program", issues);
        var code = CellParsing.Required(row, "course_code", issues);
        var name = CellParsing.Required(row, "name", issues);
        var studyYear = CellParsing.RequiredInteger(row, "study_year", issues);
        var semester = CellParsing.RequiredInteger(row, "semester", issues);
        var ects = CellParsing.RequiredInteger(row, "ects", issues);
        var hours = new Dictionary<string, decimal>(StringComparer.Ordinal);
        foreach (var activity in Activities)
        {
            if (CellParsing.RequiredInteger(row, "hours_" + activity, issues) is { } value)
            {
                hours[activity] = value;
            }
        }

        bool? optional = null;
        if (row["optional"] is { } flag)
        {
            optional = flag.ToLowerInvariant() switch
            {
                "da" => true,
                "nu" => false,
                _ => null,
            };
            if (optional is null)
            {
                issues.Add(new RowIssue("optional", ImportSeverity.Error, ErrorCodes.ValidationFailed, "Use da or nu.", Value: flag));
            }
        }

        if (issues.Count > 0)
        {
            return RowOutcome.Error(issues);
        }

        if (context.FacultyId is not { } facultyId)
        {
            return RowOutcome.Error(new RowIssue(null, ImportSeverity.Error, ErrorCodes.ValidationFailed, "The faculty of the import is required."));
        }

        var state = context.State<RunState>();
        if (SingleDiscipline)
        {
            state.FirstCode ??= code;
            if (!string.Equals(state.FirstCode, code, StringComparison.Ordinal))
            {
                return RowOutcome.Error(new RowIssue(
                    "course_code",
                    ImportSeverity.Error,
                    ErrorCodes.ValidationFailed,
                    $"A courses file holds one discipline, '{state.FirstCode}'; use the curricula import for several.",
                    Value: code));
            }
        }

        if (!state.Programs.TryGetValue(programCode!, out var program))
        {
            program = await curriculum.FindProgramByCodeAsync(scope, facultyId, programCode!, ct);
            state.Programs[programCode!] = program;
        }

        if (program is null)
        {
            return RowOutcome.Error(new RowIssue(
                "program", ImportSeverity.Error, ErrorCodes.ExchangeImportReferenceNotFound, $"The programme '{programCode}' does not exist in this faculty.", Value: programCode));
        }

        Guid? departmentId = null;
        var departmentCode = row["department"]?.ToUpperInvariant();
        if (departmentCode is not null)
        {
            var department = await curriculum.FindDepartmentByCodeAsync(scope, departmentCode, ct);
            if (department is null)
            {
                return RowOutcome.Error(new RowIssue(
                    "department", ImportSeverity.Error, ErrorCodes.ExchangeImportReferenceNotFound, $"The department '{departmentCode}' does not exist.", Value: departmentCode));
            }

            departmentId = department.Department.Id;
        }

        var wanted = new Wanted(program.Program.Id, code!, name!, row["name_en"], studyYear!.Value, semester!.Value, ects!.Value, hours, optional, departmentId, departmentCode);
        return await curriculum.FindCourseAsync(scope, wanted.ProgramId, wanted.Code, ct) is { } existing
            ? await UpdateAsync(scope, existing.Course, wanted, ct)
            : await CreateAsync(scope, wanted, ct);
    }

    private async Task<RowOutcome> CreateAsync(IUnitOfWorkScope scope, Wanted wanted, CancellationToken ct)
    {
        var result = await curriculum.CreateCourseAsync(
            scope,
            new CourseCreate(
                wanted.ProgramId,
                wanted.Code,
                wanted.Name,
                wanted.StudyYear,
                wanted.Semester,
                wanted.Ects,
                wanted.Hours,
                wanted.NameEn,
                wanted.Optional ?? false,
                wanted.DepartmentId),
            ct);
        return result.IsSuccess
            ? RowOutcome.Created(result.Value.Course.Id, NewColumns(wanted))
            : RowOutcome.Error(Refused(result.Failure));
    }

    private async Task<RowOutcome> UpdateAsync(IUnitOfWorkScope scope, CourseDto current, Wanted wanted, CancellationToken ct)
    {
        var changes = new List<ColumnChange>();
        string? name = null;
        string? nameEn = null;
        int? studyYear = null;
        int? semester = null;
        int? ects = null;
        bool? optional = null;
        Guid? department = null;

        if (wanted.Name != current.Name)
        {
            name = wanted.Name;
            changes.Add(new("name", current.Name, wanted.Name));
        }

        if (wanted.NameEn is { } wantedNameEn && wantedNameEn != current.NameEn)
        {
            nameEn = wantedNameEn;
            changes.Add(new("name_en", current.NameEn, wantedNameEn));
        }

        if (wanted.StudyYear != current.StudyYear)
        {
            studyYear = wanted.StudyYear;
            changes.Add(new("study_year", Text(current.StudyYear), Text(wanted.StudyYear)));
        }

        if (wanted.Semester != current.SemesterNo)
        {
            semester = wanted.Semester;
            changes.Add(new("semester", Text(current.SemesterNo), Text(wanted.Semester)));
        }

        if (wanted.Ects != current.Ects)
        {
            ects = wanted.Ects;
            changes.Add(new("ects", Text(current.Ects), Text(wanted.Ects)));
        }

        var hoursChanged = false;
        foreach (var activity in Activities)
        {
            var before = current.NominalWeeklyHours.GetValueOrDefault(activity);
            var after = (int)wanted.Hours[activity];
            if (before != after)
            {
                hoursChanged = true;
                changes.Add(new("hours_" + activity, Text(before), Text(after)));
            }
        }

        if (wanted.Optional is { } wantedOptional && wantedOptional != current.IsOptional)
        {
            optional = wantedOptional;
            changes.Add(new("optional", Flag(current.IsOptional), Flag(wantedOptional)));
        }

        if (wanted.DepartmentId is { } wantedDepartment && wantedDepartment != current.DepartmentId)
        {
            department = wantedDepartment;
            changes.Add(new("department", current.DepartmentId is null ? null : "(another department)", wanted.DepartmentCode));
        }

        if (changes.Count == 0)
        {
            return RowOutcome.Unchanged(current.Id);
        }

        var result = await curriculum.UpdateCourseAsync(
            scope,
            current.Id,
            new CoursePatch(name, nameEn, studyYear, semester, ects, hoursChanged ? wanted.Hours : null, optional, department),
            ct);
        return result.IsSuccess
            ? RowOutcome.Updated(current.Id, changes)
            : RowOutcome.Error(Refused(result.Failure));
    }

    private static List<ColumnChange> NewColumns(Wanted wanted)
    {
        var columns = new List<ColumnChange>
        {
            new("course_code", null, wanted.Code),
            new("name", null, wanted.Name),
        };
        if (wanted.NameEn is not null)
        {
            columns.Add(new("name_en", null, wanted.NameEn));
        }

        columns.Add(new("study_year", null, Text(wanted.StudyYear)));
        columns.Add(new("semester", null, Text(wanted.Semester)));
        columns.Add(new("ects", null, Text(wanted.Ects)));
        columns.AddRange(Activities.Select(a => new ColumnChange("hours_" + a, null, Text((int)wanted.Hours[a]))));
        if (wanted.Optional is { } optional)
        {
            columns.Add(new("optional", null, Flag(optional)));
        }

        if (wanted.DepartmentCode is not null)
        {
            columns.Add(new("department", null, wanted.DepartmentCode));
        }

        return columns;
    }

    private static string Text(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static string Flag(bool value) => value ? "da" : "nu";

    // The template column a field of the course commands belongs to.
    // The validator reports the weekly hours as one field; its message names the activity, which gives the template column.
    private static IReadOnlyList<RowIssue> Refused(AcademicFailure failure) =>
        [.. CellParsing.FromAcademic(failure, ColumnOf).Select(issue => issue.Column is null && HoursColumnOf(issue.Message) is { } column ? issue with { Column = column } : issue)];

    private static string? HoursColumnOf(string message) =>
        Activities.FirstOrDefault(a => message.StartsWith($"The hours of {a} ", StringComparison.Ordinal)) is { } activity ? "hours_" + activity : null;

    private static string? ColumnOf(string field) => field.Split('.')[0] switch
    {
        "ownerProgramId" => "program",
        "code" => "course_code",
        "name" => "name",
        "nameEn" => "name_en",
        "studyYear" => "study_year",
        "semesterNo" => "semester",
        "ects" => "ects",
        "departmentId" => "department",
        _ => null,
    };

    private sealed record Wanted(
        Guid ProgramId,
        string Code,
        string Name,
        string? NameEn,
        int StudyYear,
        int Semester,
        int Ects,
        IReadOnlyDictionary<string, decimal> Hours,
        bool? Optional,
        Guid? DepartmentId,
        string? DepartmentCode);

    /// <summary>What the handler remembers across the rows of one run.</summary>
    internal sealed class RunState
    {
        public string? FirstCode { get; set; }

        public Dictionary<string, ProgramInfo?> Programs { get; } = new(StringComparer.Ordinal);
    }
}

/// <summary>The <c>curricula</c> import: the courses of a programme's curriculum, any number of disciplines.</summary>
internal sealed class CurriculaRowHandler(ICurriculumService curriculum) : CourseRowHandler(curriculum)
{
    public override string Kind => ImportKinds.Curricula;

    protected override bool SingleDiscipline => false;
}

/// <summary>The <c>courses</c> import: one discipline, in the programmes that hold it.</summary>
internal sealed class CoursesRowHandler(ICurriculumService curriculum) : CourseRowHandler(curriculum)
{
    public override string Kind => ImportKinds.Courses;

    protected override bool SingleDiscipline => true;
}
