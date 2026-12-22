using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Infrastructure.ProblemDetails;
using Genesis.Api.Modules.Academic.Public;
using Genesis.Api.Modules.Availability.Public;
using Genesis.Api.Modules.Exchange.Readers;
using Genesis.Api.Modules.Exchange.Templates;
using Genesis.Contracts.Availability;

namespace Genesis.Api.Modules.Exchange.Application.Handlers;

/// <summary>
/// The <c>teachers</c> import: a row is a teacher, identified by the e-mail address without regard to case, and the file belongs to
/// the faculty named in the upload. A new address creates the teacher with that faculty as primary. An address that already exists
/// is never a second teacher: a teacher of another faculty gains an affiliation with the faculty of the import and nothing of
/// their data changes, and a teacher whose primary faculty is the faculty of the import has their name, title, department and
/// employment brought to the row's values through the same checks as <c>PATCH /teachers/{id}</c>. A cell left empty keeps the
/// current value. Every write goes through <see cref="ITeacherDirectory"/>, so the rights and the validators are the API's.
/// </summary>
internal sealed class TeacherRowHandler(ITeacherDirectory teachers, ICurriculumService academic) : IRowHandler
{
    public string Kind => ImportKinds.Teachers;

    public string NaturalKey(ImportRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return row["email"]?.Trim().ToLowerInvariant() ?? string.Empty;
    }

    public IEnumerable<string> DependsOn(ImportRow row) => [];

    public async Task<RowOutcome> ApplyAsync(IUnitOfWorkScope scope, ImportRow row, ImportContext context, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(context);

        var issues = new List<RowIssue>();
        var email = CellParsing.Required(row, "email", issues);
        var fullName = CellParsing.Required(row, "full_name", issues);
        var employment = CellParsing.Required(row, "employment", issues)?.ToLowerInvariant();
        var facultyCode = CellParsing.Required(row, "primary_faculty", issues);
        if (issues.Count > 0)
        {
            return RowOutcome.Error(issues);
        }

        if (context.FacultyId is not { } facultyId)
        {
            return RowOutcome.Error(new RowIssue(null, ImportSeverity.Error, ErrorCodes.ValidationFailed, "The faculty of the import is required."));
        }

        var faculty = await academic.FindFacultyByCodeAsync(scope, facultyCode!.ToUpperInvariant(), ct);
        if (faculty is null)
        {
            return RowOutcome.Error(new RowIssue(
                "primary_faculty", ImportSeverity.Error, ErrorCodes.ExchangeImportReferenceNotFound, $"The faculty '{facultyCode}' does not exist.", Value: facultyCode));
        }

        if (faculty.Faculty.Id != facultyId)
        {
            return RowOutcome.Error(new RowIssue(
                "primary_faculty",
                ImportSeverity.Error,
                ErrorCodes.ValidationFailed,
                $"The file is imported for another faculty than '{facultyCode}'; a teacher is added to the faculty the import is for.",
                Value: facultyCode));
        }

        Guid? departmentId = null;
        var departmentCode = row["department"]?.ToUpperInvariant();
        if (departmentCode is not null)
        {
            var department = await academic.FindDepartmentByCodeAsync(scope, departmentCode, ct);
            if (department is null)
            {
                return RowOutcome.Error(new RowIssue(
                    "department", ImportSeverity.Error, ErrorCodes.ExchangeImportReferenceNotFound, $"The department '{departmentCode}' does not exist.", Value: departmentCode));
            }

            departmentId = department.Department.Id;
        }

        var wanted = new Wanted(email!, fullName!, row["academic_title"], employment!, departmentId, departmentCode, row["affiliation"]?.ToLowerInvariant(), faculty.Faculty.ShortCode);
        return await teachers.FindByEmailAsync(scope, wanted.Email, ct) is { } existing
            ? await ReconcileAsync(scope, existing.Teacher, wanted, facultyId, ct)
            : await CreateAsync(scope, wanted, facultyId, ct);
    }

    private async Task<RowOutcome> CreateAsync(IUnitOfWorkScope scope, Wanted wanted, Guid facultyId, CancellationToken ct)
    {
        var result = await teachers.FindOrCreateAsync(scope, ToCreate(wanted), facultyId, ct);
        if (!result.IsSuccess)
        {
            return RowOutcome.Error(CellParsing.FromAvailability(result.Failure, ColumnOf));
        }

        var upsert = result.Value;
        var id = upsert.Teacher.Teacher.Id;
        if (upsert.Created)
        {
            return RowOutcome.Created(id, NewColumns(wanted));
        }

        // Another request created the address between the lookup and the write; the row then behaves like an existing teacher.
        return upsert.AffiliationAdded ? RowOutcome.Updated(id, [AffiliationChange(wanted)]) : RowOutcome.Unchanged(id);
    }

    private async Task<RowOutcome> ReconcileAsync(IUnitOfWorkScope scope, TeacherDto current, Wanted wanted, Guid facultyId, CancellationToken ct)
    {
        if (!current.Affiliations.Any(a => a.FacultyId == facultyId))
        {
            var affiliated = await teachers.FindOrCreateAsync(scope, ToCreate(wanted), facultyId, ct);
            return affiliated.IsSuccess
                ? RowOutcome.Updated(current.Id, [AffiliationChange(wanted)])
                : RowOutcome.Error(CellParsing.FromAvailability(affiliated.Failure, ColumnOf));
        }

        if (current.PrimaryFacultyId != facultyId)
        {
            return RowOutcome.Unchanged(current.Id);
        }

        var changes = new List<ColumnChange>();
        string? name = null;
        string? title = null;
        string? employment = null;
        Guid? department = null;

        if (wanted.FullName != current.FullName)
        {
            name = wanted.FullName;
            changes.Add(new("full_name", current.FullName, wanted.FullName));
        }

        if (wanted.AcademicTitle is { } wantedTitle && wantedTitle != current.AcademicTitle)
        {
            title = wantedTitle;
            changes.Add(new("academic_title", current.AcademicTitle, wantedTitle));
        }

        if (wanted.Employment != current.Employment)
        {
            employment = wanted.Employment;
            changes.Add(new("employment", current.Employment, wanted.Employment));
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

        var result = await teachers.UpdateAdministrativeAsync(scope, current.Id, new TeacherPatch(name, title, department, employment), ct);
        return result.IsSuccess
            ? RowOutcome.Updated(current.Id, changes)
            : RowOutcome.Error(CellParsing.FromAvailability(result.Failure, ColumnOf));
    }

    private static TeacherCreate ToCreate(Wanted wanted) =>
        new(wanted.Email, wanted.FullName, wanted.Employment, wanted.AcademicTitle, wanted.DepartmentId, AffiliationRole: wanted.Affiliation);

    private static ColumnChange AffiliationChange(Wanted wanted) => new("affiliation", null, "+" + wanted.FacultyCode);

    private static List<ColumnChange> NewColumns(Wanted wanted)
    {
        var columns = new List<ColumnChange>
        {
            new("email", null, wanted.Email.Trim().ToLowerInvariant()),
            new("full_name", null, wanted.FullName),
        };
        if (wanted.AcademicTitle is not null)
        {
            columns.Add(new("academic_title", null, wanted.AcademicTitle));
        }

        columns.Add(new("primary_faculty", null, wanted.FacultyCode));
        if (wanted.DepartmentCode is not null)
        {
            columns.Add(new("department", null, wanted.DepartmentCode));
        }

        columns.Add(new("employment", null, wanted.Employment));
        if (wanted.Affiliation is not null)
        {
            columns.Add(new("affiliation", null, wanted.Affiliation));
        }

        return columns;
    }

    // The template column a field of the teacher commands belongs to.
    private static string? ColumnOf(string field) => field.Split('.')[0] switch
    {
        "email" => "email",
        "fullName" => "full_name",
        "academicTitle" => "academic_title",
        "employment" => "employment",
        "affiliationRole" or "role" => "affiliation",
        "departmentId" => "department",
        "facultyId" => "primary_faculty",
        _ => null,
    };

    private sealed record Wanted(
        string Email,
        string FullName,
        string? AcademicTitle,
        string Employment,
        Guid? DepartmentId,
        string? DepartmentCode,
        string? Affiliation,
        string FacultyCode);
}
