using System.Text.Json;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Infrastructure.ProblemDetails;
using Genesis.Api.Modules.Audit.Public;
using Genesis.Api.Modules.Availability.Domain;
using Genesis.Api.Modules.Availability.Persistence;
using Genesis.Api.Modules.Availability.Public;
using Genesis.Contracts.Availability;
using Microsoft.EntityFrameworkCore;

namespace Genesis.Api.Modules.Availability.Application;

/// <summary>
/// <see cref="ITeacherDirectory"/> over the caller's scope, and the changes to a teacher the endpoints share with it. A teacher
/// is unique by <c>lower(email)</c>; two creates of one address resolve to one row through the unique index and a re-read. It
/// holds no unit of work: the callers open it.
/// </summary>
internal sealed class TeacherDirectory(IAuditWriter audit, TeacherAccess access) : ITeacherDirectory
{
    private const int MaxPreferencesBytes = 8 * 1024;
    private const int MaxAffiliations = 50;

    private static readonly JsonSerializerOptions AuditJson = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public async Task<TeacherInfo?> FindByEmailAsync(IUnitOfWorkScope scope, string email, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(email);

        var errors = new Dictionary<string, string[]>();
        if (AvailabilityValidation.Email(email, errors) is not { } normalised)
        {
            return null;
        }

        await using var db = scope.CreateDbContext<AvailabilityDbContext>();
        return await LoadByEmailAsync(db, normalised, ct) is { } found ? TeacherViews.ToInfo(found.Teacher, found.Assignments) : null;
    }

    public async Task<AvailabilityResult<TeacherUpsert>> FindOrCreateAsync(IUnitOfWorkScope scope, TeacherCreate create, Guid? affiliateFacultyId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(create);

        // The faculty secretariat changes the data of its own faculty; the general secretariat and the administrators any.
        var allowed = affiliateFacultyId is { } faculty
            ? await access.ManagesFacultyAsync(faculty, ct)
            : await access.IsInstitutionalAsync(ct);
        if (!allowed)
        {
            return AvailabilityResult.Failed<TeacherUpsert>(AvailabilityValidation.Forbidden("Teachers are added by the secretariat of a faculty or by the general secretariat."));
        }

        var errors = new Dictionary<string, string[]>();
        var email = AvailabilityValidation.Email(create.Email, errors);
        var name = AvailabilityValidation.Required(create.FullName, "fullName", AvailabilityValidation.MaxNameLength, errors);
        var title = AvailabilityValidation.Optional(create.AcademicTitle, "academicTitle", AvailabilityValidation.MaxNameLength, errors);
        var employmentOk = AvailabilityValidation.OneOf(create.Employment, Teacher.Employments, "employment", errors);
        var role = create.AffiliationRole;
        if (role is not null)
        {
            AvailabilityValidation.OneOf(role, TeacherFacultyAssignment.Roles, "affiliationRole", errors);
        }

        var primary = affiliateFacultyId ?? create.FacultyId;
        if (primary is null)
        {
            errors["facultyId"] = ["The primary faculty of a new teacher is required."];
        }

        if (errors.Count > 0 || email is null || name is null || primary is null || !employmentOk)
        {
            return AvailabilityValidation.InvalidResult<TeacherUpsert>(errors, "The teacher is not valid.");
        }

        await using var db = scope.CreateDbContext<AvailabilityDbContext>();
        var found = await LoadByEmailAsync(db, email, ct);
        if (found is null)
        {
            var teacher = new Teacher(email, name, primary.Value, create.Employment)
            {
                AcademicTitle = title,
                DepartmentId = create.DepartmentId,
                CreatedBy = scope.Context.UserId,
            };
            var assignment = new TeacherFacultyAssignment(teacher.Id, primary.Value, role ?? TeacherViews.DefaultRole(create.Employment));
            db.Teachers.Add(teacher);
            db.Assignments.Add(assignment);
            try
            {
                await db.SaveChangesAsync(ct);
                await AuditAssignmentAsync(scope, "create", assignment, null, ct);
                return AvailabilityResult.Success(new TeacherUpsert(TeacherViews.ToInfo(teacher, [assignment]), Created: true, AffiliationAdded: false));
            }
            catch (DbUpdateException exception) when (PostgresErrors.Unwrap(exception) is { SqlState: "23505", ConstraintName: AvailabilityErrors.EmailIndex })
            {
                // A concurrent request created the teacher first; its row is committed now, so this one resolves to it.
            }

            await using var again = scope.CreateDbContext<AvailabilityDbContext>();
            found = await LoadByEmailAsync(again, email, ct);
            if (found is null)
            {
                return AvailabilityResult.Failed<TeacherUpsert>(StatusCodes.Status409Conflict, ErrorCodes.AvailabilityTeacherBusy, "The teacher is being changed by another request; try again.");
            }

            return await AffiliateExistingAsync(scope, again, found, affiliateFacultyId, role, ct);
        }

        return await AffiliateExistingAsync(scope, db, found, affiliateFacultyId, role, ct);
    }

    public async Task<AvailabilityResult<TeacherInfo>> AffiliateAsync(IUnitOfWorkScope scope, Guid teacherId, Guid facultyId, string role, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(role);

        if (!await access.ManagesFacultyAsync(facultyId, ct) && !await access.IsInstitutionalAsync(ct))
        {
            return AvailabilityResult.Failed<TeacherInfo>(AvailabilityValidation.Forbidden("A teacher is affiliated with a faculty by the secretariat of that faculty or by the general secretariat."));
        }

        var errors = new Dictionary<string, string[]>();
        if (!AvailabilityValidation.OneOf(role, TeacherFacultyAssignment.Roles, "role", errors))
        {
            return AvailabilityValidation.InvalidResult<TeacherInfo>(errors, "The affiliation is not valid.");
        }

        await using var db = scope.CreateDbContext<AvailabilityDbContext>();
        var teacher = await db.Teachers.FirstOrDefaultAsync(t => t.Id == teacherId, ct);
        if (teacher is null)
        {
            return AvailabilityValidation.NotFound<TeacherInfo>("teacher");
        }

        var assignments = await db.Assignments.Where(a => a.TeacherId == teacherId).ToListAsync(ct);
        if (!TeacherViews.Faculties(teacher, assignments).Contains(facultyId))
        {
            var assignment = new TeacherFacultyAssignment(teacherId, facultyId, role) { CreatedBy = scope.Context.UserId };
            assignments = await TryAddAssignmentAsync(scope, db, assignment, ct) ? [.. assignments, assignment] : await ReadAssignmentsAsync(scope, teacherId, ct);
        }

        return AvailabilityResult.Success(TeacherViews.ToInfo(teacher, assignments));
    }

    public Task<AvailabilityResult<TeacherInfo>> UpdateAdministrativeAsync(IUnitOfWorkScope scope, Guid teacherId, TeacherPatch patch, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(patch);
        return PatchAsync(scope, teacherId, patch, _ => null, ct);
    }

    public async Task<IReadOnlyDictionary<Guid, TeacherAffiliations>> GetAffiliationsAsync(IUnitOfWorkScope scope, IReadOnlyCollection<Guid> teacherIds, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(teacherIds);

        var wanted = teacherIds.ToArray();
        await using var db = scope.CreateDbContext<AvailabilityDbContext>();
        var teachers = await db.Teachers.AsNoTracking().Where(t => wanted.Contains(t.Id)).Select(t => new { t.Id, t.UserId, t.FacultyId }).ToListAsync(ct);
        var assignments = (await db.Assignments.AsNoTracking().Where(a => wanted.Contains(a.TeacherId)).Select(a => new { a.TeacherId, a.FacultyId }).ToListAsync(ct))
            .ToLookup(a => a.TeacherId, a => a.FacultyId);
        return teachers.ToDictionary(
            t => t.Id,
            t => new TeacherAffiliations(t.Id, t.UserId, new HashSet<Guid>(assignments[t.Id]) { t.FacultyId }));
    }

    public async Task<int> CountAffiliatedAsync(IUnitOfWorkScope scope, Guid facultyId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);

        await using var db = scope.CreateDbContext<AvailabilityDbContext>();
        return await db.Teachers.AsNoTracking()
            .CountAsync(t => t.IsActive && (t.FacultyId == facultyId || db.Assignments.Any(a => a.TeacherId == t.Id && a.FacultyId == facultyId)), ct);
    }

    /// <summary>
    /// Changes the given members of a teacher. The general secretariat changes everything; a secretariat of an affiliated faculty
    /// everything but the primary faculty; the teacher only their title and preferences. <paramref name="precondition"/> receives the current tag.
    /// </summary>
    public async Task<AvailabilityResult<TeacherInfo>> PatchAsync(
        IUnitOfWorkScope scope, Guid id, TeacherPatch? patch, Func<string, AvailabilityFailure?> precondition, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(precondition);

        await using var db = scope.CreateDbContext<AvailabilityDbContext>();
        var teacher = await db.Teachers.FirstOrDefaultAsync(t => t.Id == id, ct);
        if (teacher is null)
        {
            return AvailabilityValidation.NotFound<TeacherInfo>("teacher");
        }

        var assignments = await db.Assignments.Where(a => a.TeacherId == id).ToListAsync(ct);
        var standing = await access.StandingAsync(TeacherViews.Faculties(teacher, assignments), teacher.UserId, ct);
        if (!standing.CanManage && !standing.IsSelf)
        {
            return AvailabilityResult.Failed<TeacherInfo>(AvailabilityValidation.NotAffiliated());
        }

        if (patch is null)
        {
            return AvailabilityValidation.InvalidResult<TeacherInfo>(new() { ["body"] = ["A change is required."] }, "The teacher is not valid.");
        }

        if (!standing.Institutional && patch.PrimaryFacultyId is not null)
        {
            return AvailabilityResult.Failed<TeacherInfo>(AvailabilityValidation.Forbidden("Only the general secretariat changes the primary faculty of a teacher."));
        }

        if (!standing.CanManage
            && (patch.FullName is not null || patch.DepartmentId is not null || patch.ClearDepartment is not null || patch.Employment is not null || patch.IsActive is not null || patch.PrimaryFacultyId is not null))
        {
            return AvailabilityResult.Failed<TeacherInfo>(AvailabilityValidation.Forbidden("A teacher changes only their own academic title and preferences."));
        }

        if (precondition(TeacherViews.Tag(teacher, assignments, withEmail: true)) is { } refused)
        {
            return AvailabilityResult.Failed<TeacherInfo>(refused);
        }

        var errors = new Dictionary<string, string[]>();
        var name = patch.FullName is null ? teacher.FullName : AvailabilityValidation.Required(patch.FullName, "fullName", AvailabilityValidation.MaxNameLength, errors);
        var title = patch.AcademicTitle is null ? teacher.AcademicTitle : AvailabilityValidation.Optional(patch.AcademicTitle, "academicTitle", AvailabilityValidation.MaxNameLength, errors);
        var employment = patch.Employment ?? teacher.Employment;
        if (patch.Employment is not null)
        {
            AvailabilityValidation.OneOf(patch.Employment, Teacher.Employments, "employment", errors);
        }

        if (patch.ClearDepartment == true && patch.DepartmentId is not null)
        {
            errors["clearDepartment"] = ["Give a department or clear it, not both."];
        }

        var preferences = teacher.PreferencesJson;
        if (patch.Preferences is { } given)
        {
            if (given.ValueKind != JsonValueKind.Object || given.GetRawText().Length > MaxPreferencesBytes)
            {
                errors["preferences"] = [$"The preferences are a JSON object of at most {MaxPreferencesBytes} characters."];
            }
            else
            {
                preferences = given.GetRawText();
            }
        }

        if (errors.Count > 0)
        {
            return AvailabilityValidation.InvalidResult<TeacherInfo>(errors, "The teacher is not valid.");
        }

        // The old primary faculty may have no assignment row of its own (an import, the seed data): its implicit affiliation,
        // with the role it was shown with, becomes a row before the primary moves, so the faculty does not silently lose the teacher.
        var shownRoleOfOldPrimary = TeacherViews.DefaultRole(teacher.Employment);
        teacher.FullName = name!;
        teacher.AcademicTitle = title;
        teacher.Employment = employment;
        teacher.PreferencesJson = preferences;
        teacher.DepartmentId = patch.ClearDepartment == true ? null : patch.DepartmentId ?? teacher.DepartmentId;
        teacher.IsActive = patch.IsActive ?? teacher.IsActive;
        var added = new List<TeacherFacultyAssignment>();
        if (patch.PrimaryFacultyId is { } primary && primary != teacher.FacultyId)
        {
            if (assignments.TrueForAll(a => a.FacultyId != teacher.FacultyId))
            {
                added.Add(new TeacherFacultyAssignment(id, teacher.FacultyId, shownRoleOfOldPrimary) { CreatedBy = scope.Context.UserId });
            }

            teacher.FacultyId = primary;
            if (assignments.TrueForAll(a => a.FacultyId != primary))
            {
                added.Add(new TeacherFacultyAssignment(id, primary, TeacherViews.DefaultRole(employment)) { CreatedBy = scope.Context.UserId });
            }

            db.Assignments.AddRange(added);
            assignments.AddRange(added);
        }

        await db.SaveChangesAsync(ct);
        foreach (var row in added)
        {
            await AuditAssignmentAsync(scope, "create", row, null, ct);
        }

        return AvailabilityResult.Success(TeacherViews.ToInfo(teacher, assignments));
    }

    /// <summary>
    /// Replaces the affiliations of a teacher. The general secretariat sets any; the secretariat of a faculty changes only its own
    /// faculties' affiliations. The primary faculty stays affiliated. <paramref name="precondition"/> receives the current tag.
    /// </summary>
    public async Task<AvailabilityResult<TeacherInfo>> SetAffiliationsAsync(
        IUnitOfWorkScope scope, Guid id, IReadOnlyList<TeacherAffiliationDto>? requested, Func<string, AvailabilityFailure?> precondition, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(precondition);

        await using var db = scope.CreateDbContext<AvailabilityDbContext>();
        var teacher = await db.Teachers.FirstOrDefaultAsync(t => t.Id == id, ct);
        if (teacher is null)
        {
            return AvailabilityValidation.NotFound<TeacherInfo>("teacher");
        }

        var assignments = await db.Assignments.Where(a => a.TeacherId == id).ToListAsync(ct);
        var standing = await access.StandingAsync(TeacherViews.Faculties(teacher, assignments), teacher.UserId, ct);
        if (!standing.Institutional && standing.SecretariatFaculties == 0)
        {
            return AvailabilityResult.Failed<TeacherInfo>(AvailabilityValidation.Forbidden("The affiliations of a teacher are changed by the secretariats and the general secretariat."));
        }

        if (precondition(TeacherViews.Tag(teacher, assignments, withEmail: true)) is { } refused)
        {
            return AvailabilityResult.Failed<TeacherInfo>(refused);
        }

        var errors = new Dictionary<string, string[]>();
        if (requested is null || requested.Count == 0 || requested.Count > MaxAffiliations)
        {
            errors["affiliations"] = [$"A list of 1 to {MaxAffiliations} affiliations is required."];
            return AvailabilityValidation.InvalidResult<TeacherInfo>(errors, "The affiliations are not valid.");
        }

        var wanted = new Dictionary<Guid, string>();
        for (var index = 0; index < requested.Count; index++)
        {
            var entry = requested[index];
            var path = $"affiliations[{index}]";
            if (entry is null || entry.FacultyId == Guid.Empty || !TeacherFacultyAssignment.Roles.Contains(entry.Role, StringComparer.Ordinal))
            {
                errors[path] = [$"An affiliation names a faculty and a role, one of: {string.Join(", ", TeacherFacultyAssignment.Roles)}."];
            }
            else if (!wanted.TryAdd(entry.FacultyId, entry.Role))
            {
                errors[path] = ["A faculty is listed once."];
            }
        }

        if (errors.Count == 0 && !wanted.ContainsKey(teacher.FacultyId))
        {
            errors["affiliations"] = ["The primary faculty of the teacher stays affiliated; the general secretariat changes the primary faculty first."];
        }

        if (errors.Count > 0)
        {
            return AvailabilityValidation.InvalidResult<TeacherInfo>(errors, "The affiliations are not valid.");
        }

        // The primary faculty may have no assignment row of its own: the effective list shows it with the default role.
        var current = TeacherViews.Affiliations(teacher, assignments).ToDictionary(a => a.FacultyId, a => a.Role);
        var changed = wanted.Where(w => !current.TryGetValue(w.Key, out var role) || role != w.Value).Select(w => w.Key)
            .Concat(current.Keys.Where(k => !wanted.ContainsKey(k)))
            .ToHashSet();
        if (!standing.Institutional)
        {
            var own = (await access.SecretariatFacultiesAsync(ct)).ToHashSet();
            if (!changed.IsSubsetOf(own))
            {
                return AvailabilityResult.Failed<TeacherInfo>(AvailabilityValidation.Forbidden("A faculty secretariat changes only the affiliation of its own faculty."));
            }
        }

        var events = new List<(string Action, TeacherFacultyAssignment Row, string? OldRole)>();
        foreach (var row in assignments.Where(a => !wanted.ContainsKey(a.FacultyId)).ToList())
        {
            db.Assignments.Remove(row);
            assignments.Remove(row);
            events.Add(("delete", row, row.Role));
        }

        foreach (var (faculty, role) in wanted)
        {
            var row = assignments.Find(a => a.FacultyId == faculty);
            if (row is null)
            {
                row = new TeacherFacultyAssignment(id, faculty, role) { CreatedBy = scope.Context.UserId };
                db.Assignments.Add(row);
                assignments.Add(row);
                events.Add(("create", row, null));
            }
            else if (row.Role != role)
            {
                var old = row.Role;
                row.Role = role;
                events.Add(("update", row, old));
            }
        }

        if (events.Count > 0)
        {
            await db.SaveChangesAsync(ct);
            foreach (var (action, row, oldRole) in events)
            {
                await AuditAssignmentAsync(scope, action, row, oldRole, ct);
            }
        }

        return AvailabilityResult.Success(TeacherViews.ToInfo(teacher, assignments));
    }

    private async Task<AvailabilityResult<TeacherUpsert>> AffiliateExistingAsync(
        IUnitOfWorkScope scope, AvailabilityDbContext db, LoadedTeacher found, Guid? affiliateFacultyId, string? role, CancellationToken ct)
    {
        var assignments = found.Assignments;
        if (affiliateFacultyId is not { } faculty || TeacherViews.Faculties(found.Teacher, assignments).Contains(faculty))
        {
            return AvailabilityResult.Success(new TeacherUpsert(TeacherViews.ToInfo(found.Teacher, assignments), Created: false, AffiliationAdded: false));
        }

        var assignment = new TeacherFacultyAssignment(found.Teacher.Id, faculty, role ?? TeacherViews.DefaultRole(found.Teacher.Employment)) { CreatedBy = scope.Context.UserId };
        var added = await TryAddAssignmentAsync(scope, db, assignment, ct);
        var current = added ? [.. assignments, assignment] : await ReadAssignmentsAsync(scope, found.Teacher.Id, ct);
        return AvailabilityResult.Success(new TeacherUpsert(TeacherViews.ToInfo(found.Teacher, current), Created: false, AffiliationAdded: added));
    }

    // Two requests that affiliate one teacher with one faculty at the same time collide on the key of the assignment: the one that
    // lost finds the affiliation in place, which is what it asked for. EF rolls the failed save back to a savepoint, so the
    // transaction stays usable.
    private async Task<bool> TryAddAssignmentAsync(IUnitOfWorkScope scope, AvailabilityDbContext db, TeacherFacultyAssignment assignment, CancellationToken ct)
    {
        db.Assignments.Add(assignment);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException exception) when (PostgresErrors.Unwrap(exception) is { SqlState: "23505", ConstraintName: "teacher_faculty_assignment_pk" })
        {
            db.Entry(assignment).State = EntityState.Detached;
            return false;
        }

        await AuditAssignmentAsync(scope, "create", assignment, null, ct);
        return true;
    }

    private static async Task<List<TeacherFacultyAssignment>> ReadAssignmentsAsync(IUnitOfWorkScope scope, Guid teacherId, CancellationToken ct)
    {
        await using var db = scope.CreateDbContext<AvailabilityDbContext>();
        return await db.Assignments.AsNoTracking().Where(a => a.TeacherId == teacherId).ToListAsync(ct);
    }

    // ToLower() translates to lower(email), the expression of the unique index teacher_email_uk; the culture-aware and
    // StringComparison forms do not translate, and the database lower() does not depend on the thread culture.
#pragma warning disable CA1304, CA1311, CA1862
    private static async Task<LoadedTeacher?> LoadByEmailAsync(AvailabilityDbContext db, string email, CancellationToken ct)
    {
        var teacher = await db.Teachers.FirstOrDefaultAsync(t => t.Email.ToLower() == email, ct);
        if (teacher is null)
        {
            return null;
        }

        return new LoadedTeacher(teacher, await db.Assignments.Where(a => a.TeacherId == teacher.Id).ToListAsync(ct));
    }
#pragma warning restore CA1304, CA1311, CA1862

    // The key of an assignment is composite, which the audit interceptor cannot identify, so its changes are written as events
    // on the teacher with the faculty and the role in the diff.
    private async Task AuditAssignmentAsync(IUnitOfWorkScope scope, string action, TeacherFacultyAssignment row, string? oldRole, CancellationToken ct)
    {
        var diff = JsonSerializer.SerializeToDocument(new SortedDictionary<string, object?>(StringComparer.Ordinal)
        {
            ["faculty_id"] = row.FacultyId,
            ["role"] = action switch
            {
                "create" => new RoleChange(null, row.Role),
                "delete" => new RoleChange(oldRole, null),
                _ => new RoleChange(oldRole, row.Role),
            },
        }, AuditJson);
        try
        {
            await audit.WriteAsync(scope, new AuditEntry(action, "teacher_faculty_assignment", row.TeacherId, row.FacultyId, diff), ct);
        }
        finally
        {
            diff.Dispose();
        }
    }

    private sealed record RoleChange(string? Old, string? New);

    private sealed record LoadedTeacher(Teacher Teacher, List<TeacherFacultyAssignment> Assignments);
}
