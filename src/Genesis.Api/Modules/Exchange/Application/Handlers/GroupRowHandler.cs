using System.Globalization;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Infrastructure.ProblemDetails;
using Genesis.Api.Modules.Academic.Public;
using Genesis.Api.Modules.Calendar.Public;
using Genesis.Api.Modules.Exchange.Readers;
using Genesis.Api.Modules.Exchange.Templates;
using Genesis.Contracts.Academic;

namespace Genesis.Api.Modules.Exchange.Application.Handlers;

/// <summary>
/// The <c>groups</c> import: a row is a node of the group tree of a programme in the academic year of the upload's semester,
/// identified by the programme code and the node code. The pipeline applies a node after its parent, so the rows may come in any
/// order; a parent is found among the nodes already written in the run or in the registry. A node is created or its student count
/// changed through <see cref="IGroupHierarchy"/>, the same commands and validators as <c>POST /groups</c> and
/// <c>PATCH /groups/{id}</c>. The place of a node never changes: a row that names another level, year or parent than the stored
/// node is an error. A student count left empty keeps the current one.
/// </summary>
internal sealed class GroupRowHandler(IGroupHierarchy groups, ICurriculumService curriculum, ISemesterService semesters) : IRowHandler
{
    public string Kind => ImportKinds.Groups;

    public string NaturalKey(ImportRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return row["program"] is { } program && row["code"] is { } code ? $"{program}/{code}" : string.Empty;
    }

    public IEnumerable<string> DependsOn(ImportRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return row["program"] is { } program && row["parent_code"] is { } parent ? [$"{program}/{parent}"] : [];
    }

    public async Task<RowOutcome> ApplyAsync(IUnitOfWorkScope scope, ImportRow row, ImportContext context, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(context);

        var issues = new List<RowIssue>();
        var programCode = CellParsing.Required(row, "program", issues);
        var studyYear = CellParsing.RequiredInteger(row, "study_year", issues);
        var code = CellParsing.Required(row, "code", issues);
        var kind = CellParsing.Required(row, "kind", issues)?.ToLowerInvariant();
        var size = CellParsing.OptionalInteger(row, "student_count", issues);
        if (issues.Count > 0)
        {
            return RowOutcome.Error(issues);
        }

        if (context.FacultyId is not { } facultyId || context.SemesterId is not { } semesterId)
        {
            return RowOutcome.Error(new RowIssue(null, ImportSeverity.Error, ErrorCodes.ValidationFailed, "The faculty and the semester of the import are required."));
        }

        var state = context.State<RunState>();
        if (state.AcademicYearId is null)
        {
            var semester = await semesters.FindAsync(scope, semesterId, ct);
            if (semester is null)
            {
                return RowOutcome.Error(new RowIssue(
                    null, ImportSeverity.Error, ErrorCodes.ExchangeImportReferenceNotFound, "The semester of the import does not exist.", Value: semesterId.ToString()));
            }

            state.AcademicYearId = semester.AcademicYearId;
        }

        var academicYear = state.AcademicYearId.Value;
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

        var programId = program.Program.Id;
        GroupInfo? parent = null;
        if (row["parent_code"] is { } parentCode)
        {
            parent = await groups.FindAsync(scope, programId, academicYear, parentCode, ct);
            if (parent is null)
            {
                return RowOutcome.Error(new RowIssue(
                    "parent_code",
                    ImportSeverity.Error,
                    ErrorCodes.ExchangeImportReferenceNotFound,
                    $"The parent '{parentCode}' is neither in the file nor in the structure of the academic year.",
                    Value: parentCode));
            }
        }

        return await groups.FindAsync(scope, programId, academicYear, code!, ct) is { } existing
            ? await UpdateAsync(scope, existing.Group, kind!, studyYear!.Value, parent?.Group.Id, size, ct)
            : await CreateAsync(scope, programId, academicYear, kind!, code!, studyYear!.Value, parent?.Group.Id, size, row, ct);
    }

    private async Task<RowOutcome> CreateAsync(
        IUnitOfWorkScope scope, Guid programId, Guid academicYear, string kind, string code, int studyYear, Guid? parentId, int? size, ImportRow row, CancellationToken ct)
    {
        var result = await groups.CreateAsync(
            scope,
            parentId is null
                ? new GroupCreate(kind, code, ProgramId: programId, AcademicYearId: academicYear, StudyYear: studyYear, Size: size)
                : new GroupCreate(kind, code, ParentId: parentId, StudyYear: studyYear, Size: size),
            ct);
        if (!result.IsSuccess)
        {
            return RowOutcome.Error(CellParsing.FromAcademic(result.Failure, ColumnOf));
        }

        var columns = new List<ColumnChange>
        {
            new("program", null, row["program"]),
            new("study_year", null, Text(studyYear)),
            new("code", null, code),
            new("kind", null, kind),
        };
        if (row["parent_code"] is { } parentCode)
        {
            columns.Add(new("parent_code", null, parentCode));
        }

        if (size is { } count)
        {
            columns.Add(new("student_count", null, Text(count)));
        }

        return RowOutcome.Created(result.Value.Group.Id, columns);
    }

    private async Task<RowOutcome> UpdateAsync(IUnitOfWorkScope scope, GroupDto current, string kind, int studyYear, Guid? parentId, int? size, CancellationToken ct)
    {
        if (current.Kind != kind)
        {
            return Misplaced("kind", $"The node exists as a {current.Kind}; the level of a node never changes.", kind);
        }

        if (current.StudyYear != studyYear)
        {
            return Misplaced("study_year", $"The node exists in year {current.StudyYear}; the place of a node never changes.", Text(studyYear));
        }

        if (current.ParentId != parentId)
        {
            return Misplaced("parent_code", "The node exists under another parent; the place of a node never changes.", null);
        }

        if (size is not { } count || count == current.Size)
        {
            return RowOutcome.Unchanged(current.Id);
        }

        var result = await groups.UpdateAsync(scope, current.Id, new GroupPatch(Size: count), ct);
        return result.IsSuccess
            ? RowOutcome.Updated(current.Id, [new ColumnChange("student_count", current.Size is { } old ? Text(old) : null, Text(count))])
            : RowOutcome.Error(CellParsing.FromAcademic(result.Failure, ColumnOf));
    }

    private static RowOutcome Misplaced(string column, string message, string? value) =>
        RowOutcome.Error(new RowIssue(column, ImportSeverity.Error, ErrorCodes.AcademicGroupInvalidLevel, message, Value: value));

    private static string Text(int value) => value.ToString(CultureInfo.InvariantCulture);

    // The template column a field of the group commands belongs to.
    private static string? ColumnOf(string field) => field.Split('.')[0] switch
    {
        "kind" => "kind",
        "code" => "code",
        "parentId" => "parent_code",
        "programId" => "program",
        "studyYear" => "study_year",
        "size" => "student_count",
        _ => null,
    };

    /// <summary>What the handler remembers across the rows of one run.</summary>
    internal sealed class RunState
    {
        public Guid? AcademicYearId { get; set; }

        public Dictionary<string, ProgramInfo?> Programs { get; } = new(StringComparer.Ordinal);
    }
}
