using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.Http;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Infrastructure.ProblemDetails;
using Genesis.Api.Modules.Academic.Persistence;
using Genesis.Api.Modules.Academic.Public;
using Genesis.Contracts;
using Genesis.Contracts.Academic;
using Microsoft.EntityFrameworkCore;

namespace Genesis.Api.Modules.Academic.Application;

/// <summary>One page of courses with the entity tag of that page.</summary>
/// <param name="Page">The courses and the cursor of the next page.</param>
/// <param name="ETag">The tag of the query and of every course on the page.</param>
internal sealed record CoursesView(Page<CourseDto> Page, string ETag);

/// <summary>The parameters of a course search, as the request names them.</summary>
/// <param name="Program">Only the courses of this program.</param>
/// <param name="StudyYear">Only this year of study.</param>
/// <param name="SemesterNo">Only this semester of the year.</param>
/// <param name="Q">Text the code or the name contains.</param>
/// <param name="Cursor">The cursor of the page to read.</param>
/// <param name="Limit">Items per page.</param>
internal sealed record CourseQuery(Guid? Program, int? StudyYear, int? SemesterNo, string? Q, string? Cursor, int? Limit);

/// <summary>
/// The courses behind the endpoints (D-14): the administrator and the general secretariat read every course, a faculty
/// secretariat or dean office those of its own faculties; the secretariat of the owning faculty writes them. Each write opens
/// its own unit of work and hands the rules to <see cref="CurriculumService"/>, so the API and the import apply the same ones.
/// Courses are plan data and are not cached.
/// </summary>
internal sealed class Courses(AcademicWriter writer, AcademicReadScope readScope, ICallerContext caller, CurriculumService curriculum)
{
    private const int MaxSearchLength = 100;

    private static readonly string[] GlobalReaders = [AppRoles.Admin, AppRoles.GeneralSecretariat];

    /// <summary>One course with its entity tag, or 404 when it does not exist or is not the caller's to read.</summary>
    public async Task<AcademicResult<CourseInfo>> GetAsync(Guid id, CancellationToken ct)
    {
        var visible = await VisibleFacultiesAsync(ct);
        var found = await readScope.ReadAsync(
            async scope =>
            {
                await using var db = scope.CreateDbContext<AcademicDbContext>();
                var row = await db.Courses.AsNoTracking()
                    .Where(c => c.Id == id)
                    .Join(db.Programs, c => c.OwnerProgramId, p => p.Id, (course, program) => new { Course = course, program.FacultyId })
                    .FirstOrDefaultAsync(ct);
                return row is not null && (visible is null || visible.Contains(row.FacultyId)) ? AcademicViews.ToInfo(row.Course) : null;
            },
            ct);
        return found is null ? AcademicValidation.NotFound<CourseInfo>("course") : AcademicResult.Success(found);
    }

    /// <summary>
    /// One page of the courses the caller may read, ordered by year of study, semester and code. A parameter that is not valid,
    /// or a cursor this API did not issue, is 400.
    /// </summary>
    public async Task<AcademicResult<CoursesView>> ListAsync(CourseQuery query, string queryString, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);

        var limit = query.Limit ?? PageCursor.DefaultLimit;
        if (limit is < 1 or > PageCursor.MaxLimit)
        {
            return Malformed("limit must be from 1 to " + PageCursor.MaxLimit + ".");
        }

        if (query.StudyYear is < 1 or > 6 || query.SemesterNo is < 1 or > 2)
        {
            return Malformed("studyYear is 1 to 6 and semesterNo is 1 or 2.");
        }

        var text = query.Q?.Trim();
        if (text is { Length: > MaxSearchLength } || text?.Any(char.IsControl) == true)
        {
            return Malformed($"q has at most {MaxSearchLength} characters and no control characters.");
        }

        CourseCursor? after = null;
        if (!string.IsNullOrEmpty(query.Cursor))
        {
            if (!PageCursor.TryDecodeKeys(query.Cursor, out var keys) || CourseCursor.From(keys) is not { } cursor)
            {
                return Malformed("The cursor is not one this API issued for this list.");
            }

            after = cursor;
        }

        var visible = await VisibleFacultiesAsync(ct);
        var courses = await readScope.ReadAsync(scope => SearchAsync(scope, query, text, after, visible, limit + 1, ct), ct);
        var hasMore = courses.Count > limit;
        var page = courses.Take(limit).Select(AcademicViews.ToInfo).ToList();
        var next = hasMore ? CourseCursor.Encode(page[^1].Course) : null;
        var tag = AcademicViews.CollectionTag("courses?" + queryString, page.Select(c => c.ETag).Append("next:" + next));
        return AcademicResult.Success(new CoursesView(new Page<CourseDto>([.. page.Select(c => c.Course)], next, hasMore), tag));
    }

    /// <summary>Creates a course in a program of a faculty the caller manages; a code already used in the program is 409.</summary>
    public Task<AcademicResult<CourseInfo>> CreateAsync(CourseCreate? body, CancellationToken ct) =>
        writer.RunAsync(scope => curriculum.CreateCourseAsync(scope, body!, ct), ct);

    /// <summary>Changes the given members of a course. Needs the course's entity tag in <c>If-Match</c> (428 absent, 412 stale).</summary>
    public Task<AcademicResult<CourseInfo>> PatchAsync(Guid id, CoursePatch? patch, HttpRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        return writer.RunAsync(
            scope => curriculum.UpdateCourseAsync(scope, id, patch!, ct, tag => AcademicPreconditions.Check(request, tag)),
            ct);
    }

    private static async Task<List<Domain.Course>> SearchAsync(
        IUnitOfWorkScope scope,
        CourseQuery query,
        string? text,
        CourseCursor? after,
        IReadOnlyList<Guid>? visible,
        int take,
        CancellationToken ct)
    {
        await using var db = scope.CreateDbContext<AcademicDbContext>();
        var courses = db.Courses.AsNoTracking().AsQueryable();
        if (visible is not null)
        {
            courses = courses.Where(c => db.Programs.Any(p => p.Id == c.OwnerProgramId && visible.Contains(p.FacultyId)));
        }

        if (query.Program is { } program)
        {
            courses = courses.Where(c => c.OwnerProgramId == program);
        }

        if (query.StudyYear is { } studyYear)
        {
            courses = courses.Where(c => c.StudyYear == studyYear);
        }

        if (query.SemesterNo is { } semesterNo)
        {
            courses = courses.Where(c => c.SemesterNo == semesterNo);
        }

        if (!string.IsNullOrEmpty(text))
        {
            var pattern = "%" + text.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal) + "%";
            courses = courses.Where(c => EF.Functions.ILike(c.Code, pattern, "\\") || EF.Functions.ILike(c.Name, pattern, "\\"));
        }

        if (after is { } cursor)
        {
            var (year, semester, code, id) = (cursor.StudyYear, cursor.SemesterNo, cursor.Code, cursor.Id);
            courses = courses.Where(c =>
                c.StudyYear > year
                || (c.StudyYear == year && c.SemesterNo > semester)
                || (c.StudyYear == year && c.SemesterNo == semester && c.Code.CompareTo(code) > 0)
                || (c.StudyYear == year && c.SemesterNo == semester && c.Code == code && c.Id.CompareTo(id) > 0));
        }

        return await courses
            .OrderBy(c => c.StudyYear)
            .ThenBy(c => c.SemesterNo)
            .ThenBy(c => c.Code)
            .ThenBy(c => c.Id)
            .Take(take)
            .ToListAsync(ct);
    }

    // Null: every faculty. Otherwise the faculties whose courses the caller reads.
    private async Task<IReadOnlyList<Guid>?> VisibleFacultiesAsync(CancellationToken ct)
    {
        if (await caller.IsInAnyRoleAsync(GlobalReaders, ct))
        {
            return null;
        }

        return
        [
            .. (await caller.FacultyIdsForAsync(AppRoles.FacultySecretariat, ct))
                .Concat(await caller.FacultyIdsForAsync(AppRoles.DeanOffice, ct))
                .Distinct(),
        ];
    }

    private static AcademicResult<CoursesView> Malformed(string detail) =>
        AcademicResult.Failed<CoursesView>(StatusCodes.Status400BadRequest, ErrorCodes.MalformedRequest, detail);

    private readonly record struct CourseCursor(int StudyYear, int SemesterNo, string Code, Guid Id)
    {
        public static CourseCursor? From(IReadOnlyList<CursorKey> keys) =>
            keys is [{ Kind: CursorKind.Number } year, { Kind: CursorKind.Number } semester, { Kind: CursorKind.Text } code, { Kind: CursorKind.Id } id]
            && year.Number is >= 1 and <= 6 && semester.Number is >= 1 and <= 2
                ? new CourseCursor((int)year.Number, (int)semester.Number, code.Text!, id.Id)
                : null;

        public static string Encode(CourseDto last) =>
            PageCursor.EncodeKeys([CursorKey.OfNumber(last.StudyYear), CursorKey.OfNumber(last.SemesterNo), CursorKey.OfText(last.Code), CursorKey.OfId(last.Id)]);
    }
}
