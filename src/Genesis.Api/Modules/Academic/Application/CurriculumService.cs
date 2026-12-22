using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Modules.Academic.Domain;
using Genesis.Api.Modules.Academic.Persistence;
using Genesis.Api.Modules.Academic.Public;
using Genesis.Contracts.Academic;
using Microsoft.EntityFrameworkCore;

namespace Genesis.Api.Modules.Academic.Application;

/// <summary>
/// The course rules (<see cref="ICurriculumService"/>), run in the caller's transaction. It holds no unit of work and commits
/// nothing: the endpoints' service and the import open the scope and commit it, so both apply exactly these validators and the
/// same faculty check.
/// </summary>
internal sealed class CurriculumService(AcademicAccess access) : ICurriculumService
{
    /// <summary>Most characters of a course code.</summary>
    public const int MaxCodeLength = 50;

    /// <inheritdoc />
    public async Task<CourseInfo?> FindCourseAsync(IUnitOfWorkScope scope, Guid programId, string code, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(code);

        await using var db = scope.CreateDbContext<AcademicDbContext>();
        var course = await db.Courses.AsNoTracking().FirstOrDefaultAsync(c => c.OwnerProgramId == programId && c.Code == code, ct);
        return course is null ? null : AcademicViews.ToInfo(course);
    }

    /// <inheritdoc />
    public async Task<ProgramInfo?> FindProgramAsync(IUnitOfWorkScope scope, Guid id, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);

        await using var db = scope.CreateDbContext<AcademicDbContext>();
        var program = await db.Programs.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id, ct);
        return program is null ? null : AcademicViews.ToInfo(program);
    }

    /// <inheritdoc />
    public async Task<FacultyInfo?> FindFacultyAsync(IUnitOfWorkScope scope, Guid id, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);

        await using var db = scope.CreateDbContext<AcademicDbContext>();
        var faculty = await db.Faculties.AsNoTracking().FirstOrDefaultAsync(f => f.Id == id, ct);
        return faculty is null ? null : AcademicViews.ToInfo(faculty);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<FacultyInfo>> ListActiveFacultiesAsync(IUnitOfWorkScope scope, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);

        await using var db = scope.CreateDbContext<AcademicDbContext>();
        var faculties = await db.Faculties.AsNoTracking().Where(f => f.IsActive).OrderBy(f => f.ShortCode).ToListAsync(ct);
        return [.. faculties.Select(f => AcademicViews.ToInfo(f))];
    }

    /// <inheritdoc />
    public async Task<FacultyInfo?> FindFacultyByCodeAsync(IUnitOfWorkScope scope, string shortCode, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(shortCode);

        await using var db = scope.CreateDbContext<AcademicDbContext>();
        var faculty = await db.Faculties.AsNoTracking().FirstOrDefaultAsync(f => f.ShortCode == shortCode, ct);
        return faculty is null ? null : AcademicViews.ToInfo(faculty);
    }

    /// <inheritdoc />
    public async Task<ProgramInfo?> FindProgramByCodeAsync(IUnitOfWorkScope scope, Guid facultyId, string code, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(code);

        await using var db = scope.CreateDbContext<AcademicDbContext>();
        var program = await db.Programs.AsNoTracking().FirstOrDefaultAsync(p => p.FacultyId == facultyId && p.Code == code, ct);
        return program is null ? null : AcademicViews.ToInfo(program);
    }

    /// <inheritdoc />
    public async Task<DepartmentInfo?> FindDepartmentByCodeAsync(IUnitOfWorkScope scope, string code, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(code);

        await using var db = scope.CreateDbContext<AcademicDbContext>();
        var department = await db.Departments.AsNoTracking().FirstOrDefaultAsync(d => d.Code == code, ct);
        return department is null ? null : AcademicViews.ToInfo(department);
    }

    /// <inheritdoc />
    public async Task<AcademicResult<CourseInfo>> CreateCourseAsync(IUnitOfWorkScope scope, CourseCreate create, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);
        if (create is null)
        {
            return AcademicValidation.InvalidResult<CourseInfo>(new() { ["body"] = ["A course definition is required."] }, "The course is not valid.");
        }

        var errors = new Dictionary<string, string[]>();
        var code = AcademicValidation.Required(create.Code, "code", MaxCodeLength, errors);
        var name = AcademicValidation.Required(create.Name, "name", AcademicValidation.MaxNameLength, errors);
        var nameEn = AcademicValidation.Optional(create.NameEn, "nameEn", AcademicValidation.MaxNameLength, errors);
        CheckPlace(create.StudyYear, create.SemesterNo, create.Ects, errors);
        var hours = CheckHours(create.NominalWeeklyHours, errors);
        if (errors.Count > 0)
        {
            return AcademicValidation.InvalidResult<CourseInfo>(errors, "The course is not valid.");
        }

        await using var db = scope.CreateDbContext<AcademicDbContext>();
        try
        {
            var program = await db.Programs.AsNoTracking().FirstOrDefaultAsync(p => p.Id == create.OwnerProgramId, ct);
            if (program is null)
            {
                return AcademicValidation.InvalidResult<CourseInfo>(new() { ["ownerProgramId"] = ["The program does not exist."] }, "The course is not valid.");
            }

            if (await access.RequireManageAsync(program.FacultyId, ct) is { } forbidden)
            {
                return AcademicResult.Failed<CourseInfo>(forbidden);
            }

            var course = new Course(program.Id, code!, name!)
            {
                NameEn = nameEn,
                StudyYear = (short)create.StudyYear,
                SemesterNo = (short)create.SemesterNo,
                Ects = (short)create.Ects,
                NominalWeeklyHoursJson = NominalHours.ToJson(hours!),
                IsOptional = create.IsOptional,
                DepartmentId = create.DepartmentId,
                CreatedBy = scope.Context.UserId,
            };
            db.Courses.Add(course);
            await db.SaveChangesAsync(ct);
            return AcademicResult.Success(AcademicViews.ToInfo(course));
        }
        catch (Exception exception) when (exception is not OperationCanceledException && AcademicErrors.Translate<CourseInfo>(exception) is { } failure)
        {
            return failure;
        }
    }

    /// <inheritdoc />
    public async Task<AcademicResult<CourseInfo>> UpdateCourseAsync(
        IUnitOfWorkScope scope,
        Guid id,
        CoursePatch patch,
        CancellationToken ct,
        Func<string, AcademicFailure?>? precondition = null)
    {
        ArgumentNullException.ThrowIfNull(scope);

        await using var db = scope.CreateDbContext<AcademicDbContext>();
        try
        {
            var course = await db.Courses.FirstOrDefaultAsync(c => c.Id == id, ct);
            if (course is null)
            {
                return AcademicValidation.NotFound<CourseInfo>("course");
            }

            var program = await db.Programs.AsNoTracking().FirstAsync(p => p.Id == course.OwnerProgramId, ct);
            if (await access.RequireManageAsync(program.FacultyId, ct) is { } forbidden)
            {
                return AcademicResult.Failed<CourseInfo>(forbidden);
            }

            if (precondition?.Invoke(AcademicViews.ToInfo(course).ETag) is { } refused)
            {
                return AcademicResult.Failed<CourseInfo>(refused);
            }

            if (patch is null)
            {
                return AcademicValidation.InvalidResult<CourseInfo>(new() { ["body"] = ["A change is required."] }, "The course is not valid.");
            }

            var errors = new Dictionary<string, string[]>();
            var name = patch.Name is null ? course.Name : AcademicValidation.Required(patch.Name, "name", AcademicValidation.MaxNameLength, errors);
            var nameEn = patch.NameEn is null ? course.NameEn : AcademicValidation.Optional(patch.NameEn, "nameEn", AcademicValidation.MaxNameLength, errors);
            var studyYear = patch.StudyYear ?? course.StudyYear;
            var semesterNo = patch.SemesterNo ?? course.SemesterNo;
            var ects = patch.Ects ?? course.Ects;
            CheckPlace(studyYear, semesterNo, ects, errors);
            var hours = patch.NominalWeeklyHours is null ? null : CheckHours(patch.NominalWeeklyHours, errors);
            if (patch.ClearDepartment == true && patch.DepartmentId is not null)
            {
                errors["clearDepartment"] = ["Give a department or ask to clear it, not both."];
            }

            if (errors.Count > 0)
            {
                return AcademicValidation.InvalidResult<CourseInfo>(errors, "The course is not valid.");
            }

            course.Name = name!;
            course.NameEn = nameEn;
            course.StudyYear = (short)studyYear;
            course.SemesterNo = (short)semesterNo;
            course.Ects = (short)ects;
            if (hours is not null)
            {
                var json = NominalHours.ToJson(hours);
                if (!JsonEqual(course.NominalWeeklyHoursJson, json))
                {
                    course.NominalWeeklyHoursJson = json;
                }
            }

            course.IsOptional = patch.IsOptional ?? course.IsOptional;
            course.DepartmentId = patch.ClearDepartment == true ? null : patch.DepartmentId ?? course.DepartmentId;
            await db.SaveChangesAsync(ct);
            return AcademicResult.Success(AcademicViews.ToInfo(course));
        }
        catch (Exception exception) when (exception is not OperationCanceledException && AcademicErrors.Translate<CourseInfo>(exception) is { } failure)
        {
            return failure;
        }
    }

    private static void CheckPlace(int studyYear, int semesterNo, int ects, Dictionary<string, string[]> errors)
    {
        AcademicValidation.InRange(studyYear, 1, 6, "studyYear", errors);
        AcademicValidation.InRange(semesterNo, 1, 2, "semesterNo", errors);
        AcademicValidation.InRange(ects, 0, 30, "ects", errors);
    }

    private static IReadOnlyDictionary<string, int>? CheckHours(IReadOnlyDictionary<string, decimal>? input, Dictionary<string, string[]> errors)
    {
        var (hours, error) = NominalHours.Validate(input);
        if (error is not null)
        {
            errors["nominalWeeklyHours"] = [error];
        }

        return hours;
    }

    // jsonb normalises key order and whitespace, so the stored text is compared by content: restating the same hours writes nothing.
    private static bool JsonEqual(string stored, string wanted) =>
        NominalHours.FromJson(stored).OrderBy(h => h.Key, StringComparer.Ordinal).SequenceEqual(NominalHours.FromJson(wanted).OrderBy(h => h.Key, StringComparer.Ordinal));
}
