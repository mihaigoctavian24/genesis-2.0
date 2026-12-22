using System.Globalization;
using System.Text.Json;
using Genesis.Api.Infrastructure.Http;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Modules.Audit.Public;
using Genesis.Api.Modules.Availability.Domain;
using Genesis.Api.Modules.Availability.Persistence;
using Genesis.Api.Modules.Availability.Public;
using Genesis.Api.Modules.Calendar.Public;
using Genesis.Contracts.Availability;
using Genesis.Scheduling.Model;
using Microsoft.EntityFrameworkCore;

namespace Genesis.Api.Modules.Availability.Application;

/// <summary>
/// <see cref="IAvailabilityService"/> over the caller's scope (D-28): one recurrent availability per teacher and semester,
/// replaced as a whole. It holds no unit of work: the callers open it, with the user the caller edits for (D-29) already in the
/// context, so the audit event of a replacement records who it was made for.
/// </summary>
internal sealed class AvailabilityService(IAuditWriter audit, ISemesterCalendar calendar, TeacherAccess access) : IAvailabilityService
{
    private static readonly JsonSerializerOptions AuditJson = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public async Task<AvailabilityResult<AvailabilityInfo>> GetAsync(IUnitOfWorkScope scope, Guid teacherId, Guid semesterId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);

        await using var db = scope.CreateDbContext<AvailabilityDbContext>();
        if (!await db.Teachers.AsNoTracking().AnyAsync(t => t.Id == teacherId, ct))
        {
            return AvailabilityValidation.NotFound<AvailabilityInfo>("teacher");
        }

        if (await calendar.GetAsync(scope, semesterId, ct) is null)
        {
            return AvailabilityValidation.NotFound<AvailabilityInfo>("semester");
        }

        var rows = await ReadAsync(db, teacherId, semesterId, ct);
        return AvailabilityResult.Success(ToInfo(teacherId, semesterId, rows, await LastEditedOnBehalfAsync(db, teacherId, semesterId, ct)));
    }

    public async Task<AvailabilityResult<AvailabilityInfo>> ReplaceAsync(
        IUnitOfWorkScope scope,
        Guid teacherId,
        Guid semesterId,
        IReadOnlyList<AvailabilityIntervalDto> intervals,
        Func<string, AvailabilityFailure?>? precondition,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);

        await using var db = scope.CreateDbContext<AvailabilityDbContext>();
        var teacher = await db.Teachers.AsNoTracking().FirstOrDefaultAsync(t => t.Id == teacherId, ct);
        if (teacher is null)
        {
            return AvailabilityValidation.NotFound<AvailabilityInfo>("teacher");
        }

        var assignments = await db.Assignments.AsNoTracking().Where(a => a.TeacherId == teacherId).ToListAsync(ct);
        var faculties = TeacherViews.Faculties(teacher, assignments);
        var standing = await access.StandingAsync(faculties, teacher.UserId, ct);
        if (!standing.CanEditAvailability)
        {
            return AvailabilityResult.Failed<AvailabilityInfo>(AvailabilityValidation.NotAffiliated());
        }

        var view = await calendar.GetAsync(scope, semesterId, ct);
        if (view is null)
        {
            return AvailabilityValidation.NotFound<AvailabilityInfo>("semester");
        }

        // Replacements of a teacher's availability run one at a time, behind a lock on the teacher's row: the interval rows have no
        // constraint that would stop two writers that both passed the tag from leaving the union of their intervals, so the second
        // waits here and then sees a stale tag.
        await db.Database.ExecuteSqlAsync(
            $"SELECT 1 FROM (SELECT id FROM genesis.teacher WHERE id = {teacherId} FOR NO KEY UPDATE) AS locked", ct);
        var current = await ReadAsync(db, teacherId, semesterId, ct);
        if (precondition is not null && precondition(Tag(teacherId, semesterId, current)) is { } refused)
        {
            return AvailabilityResult.Failed<AvailabilityInfo>(refused);
        }

        var window = await WindowAsync(db, faculties, ct);
        var check = AvailabilityRules.Check(intervals, window, WeekMask.FromWeeks(view.Weeks.Select(w => w.WeekNo)));
        if (!check.IsValid)
        {
            return AvailabilityValidation.InvalidResult<AvailabilityInfo>(new Dictionary<string, string[]>(check.Errors), "The availability is not valid.");
        }

        var wanted = check.Intervals;
        var before = current.Select(r => r.ToInterval()).ToList();
        var editedOnBehalf = !standing.IsSelf;
        if (!Same(before, wanted))
        {
            var tracked = await db.Intervals.Where(i => i.TeacherId == teacherId && i.SemesterId == semesterId).ToListAsync(ct);
            db.Intervals.RemoveRange(tracked);
            var created = wanted.Select(i => new TeacherAvailabilityInterval(teacherId, semesterId, i) { CreatedBy = scope.Context.UserId }).ToList();
            db.Intervals.AddRange(created);
            await db.SaveChangesAsync(ct);
            await AuditAsync(scope, teacher, semesterId, before, wanted, editedOnBehalf, faculties, ct);
            current = created;
        }

        // TeacherAvailabilityChanged (P09 §6.2) is emitted here from phase 14 (outbox): the teacher and the other affiliated faculties are told.
        return AvailabilityResult.Success(ToInfo(teacherId, semesterId, current, editedOnBehalf));
    }

    public async Task<bool> HasAvailabilityAsync(IUnitOfWorkScope scope, Guid teacherId, Guid semesterId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);

        await using var db = scope.CreateDbContext<AvailabilityDbContext>();
        return await db.Intervals.AsNoTracking().AnyAsync(i => i.TeacherId == teacherId && i.SemesterId == semesterId, ct);
    }

    public async Task<int> CountTeachersWithAvailabilityAsync(IUnitOfWorkScope scope, Guid facultyId, Guid semesterId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);

        await using var db = scope.CreateDbContext<AvailabilityDbContext>();
        return await db.Teachers.AsNoTracking()
            .Where(t => t.IsActive && (t.FacultyId == facultyId || db.Assignments.Any(a => a.TeacherId == t.Id && a.FacultyId == facultyId)))
            .CountAsync(t => db.Intervals.Any(i => i.TeacherId == t.Id && i.SemesterId == semesterId), ct);
    }

    // Whether the last replacement of the availability, as the audit trail records it, was made on behalf of the teacher.
    private static async Task<bool> LastEditedOnBehalfAsync(AvailabilityDbContext db, Guid teacherId, Guid semesterId, CancellationToken ct) =>
        await db.Database.SqlQuery<bool>(
            $"""
            SELECT COALESCE((
                SELECT (e.diff ->> 'edited_on_behalf')::boolean
                  FROM genesis.audit_event e
                 WHERE e.entity = 'teacher_availability' AND e.entity_id = {teacherId} AND e.semester_id = {semesterId}
                 ORDER BY e.at DESC, e.id DESC
                 LIMIT 1), false) AS "Value"
            """).SingleAsync(ct);

    private static async Task<List<TeacherAvailabilityInterval>> ReadAsync(AvailabilityDbContext db, Guid teacherId, Guid semesterId, CancellationToken ct) =>
        await db.Intervals.AsNoTracking()
            .Where(i => i.TeacherId == teacherId && i.SemesterId == semesterId)
            .OrderBy(i => i.DayOfWeek).ThenBy(i => i.StartTime).ThenBy(i => i.EndTime).ThenBy(i => i.Kind)
            .ToListAsync(ct);

    // The windows of the grids the programmes of the teacher's faculties use; when none of them uses a grid, the widest of all.
    private static async Task<InstitutionalWindow> WindowAsync(AvailabilityDbContext db, HashSet<Guid> faculties, CancellationToken ct)
    {
        var all = await db.GridWindows.AsNoTracking().ToListAsync(ct);
        var own = all.Where(w => w.FacultyId is { } f && faculties.Contains(f)).ToList();
        var chosen = own.Count > 0 ? own : all;
        return InstitutionalWindow.Union(chosen.DistinctBy(w => w.GridId).Select(w => w.DayWindowJson));
    }

    private static bool Same(List<AvailabilityInterval> left, IReadOnlyList<AvailabilityInterval> right) =>
        left.Count == right.Count && left.Zip(right).All(pair => pair.First == pair.Second);

    private static AvailabilityInfo ToInfo(Guid teacherId, Guid semesterId, IReadOnlyList<TeacherAvailabilityInterval> rows, bool editedOnBehalf) =>
        new(
            new AvailabilityDto(teacherId, semesterId, [.. rows.Select(r => ToDto(r.ToInterval()))], editedOnBehalf, []),
            Tag(teacherId, semesterId, rows));

    private static AvailabilityIntervalDto ToDto(AvailabilityInterval i) =>
        new(i.Day, AvailabilityRules.Format(i.Start), AvailabilityRules.Format(i.End), i.Kind, i.WeekMask?.ToInt64());

    // The tag follows the content, not the row identifiers: a replacement with the same intervals keeps it.
    private static string Tag(Guid teacherId, Guid semesterId, IEnumerable<TeacherAvailabilityInterval> rows) =>
        ConcurrencyHeaders.ForCollection(
            $"availability:{teacherId:N}:{semesterId:N}",
            rows.Select(r => string.Create(CultureInfo.InvariantCulture, $"{r.DayOfWeek}|{r.StartTime:HH:mm}|{r.EndTime:HH:mm}|{r.Kind}|{r.WeekMask?.ToInt64()}")).Select(key => (key, 0u)));

    // One event for the whole replacement, on the teacher: the intervals before and after in the diff, the editing faculty on the event.
    private async Task AuditAsync(
        IUnitOfWorkScope scope,
        Teacher teacher,
        Guid semesterId,
        IReadOnlyList<AvailabilityInterval> before,
        IReadOnlyList<AvailabilityInterval> after,
        bool editedOnBehalf,
        HashSet<Guid> faculties,
        CancellationToken ct)
    {
        var editing = editedOnBehalf ? (await access.SecretariatFacultiesAsync(ct)).FirstOrDefault(faculties.Contains) : Guid.Empty;
        using var diff = JsonSerializer.SerializeToDocument(new SortedDictionary<string, object?>(StringComparer.Ordinal)
        {
            ["edited_on_behalf"] = editedOnBehalf,
            ["intervals"] = new { old = before.Select(ToDto), @new = after.Select(ToDto) },
            ["teacher_id"] = teacher.Id,
        }, AuditJson);
        await audit.WriteAsync(
            scope,
            new AuditEntry("update", "teacher_availability", teacher.Id, editing == Guid.Empty ? null : editing, diff, SemesterId: semesterId),
            ct);
    }
}
