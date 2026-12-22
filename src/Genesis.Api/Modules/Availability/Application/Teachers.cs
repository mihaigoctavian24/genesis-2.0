using System.Globalization;
using Genesis.Api.Infrastructure.Http;
using Genesis.Api.Infrastructure.ProblemDetails;
using Genesis.Api.Modules.Availability.Persistence;
using Genesis.Api.Modules.Availability.Public;
using Genesis.Contracts;
using Genesis.Contracts.Availability;
using Microsoft.EntityFrameworkCore;

namespace Genesis.Api.Modules.Availability.Application;

/// <summary>One page of teachers with the entity tag of the page.</summary>
/// <param name="Page">The teachers, with the cursor of the next page.</param>
/// <param name="ETag">The tag of the query and of every teacher on the page.</param>
internal sealed record TeachersView(Page<TeacherDto> Page, string ETag);

/// <summary>A teacher with the entity tag of the view the caller got.</summary>
/// <param name="Teacher">The teacher.</param>
/// <param name="ETag">The tag.</param>
internal sealed record TeacherView(TeacherDto Teacher, string ETag);

/// <summary>
/// The teachers behind the endpoints (D-27): each write opens a unit of work of its own and hands the rules to
/// <see cref="TeacherDirectory"/>, so the API and the import apply the same ones. A teacher is deactivated, never deleted. The
/// address is returned only to the general secretariat, to a secretariat the teacher is affiliated with and to the teacher.
/// </summary>
internal sealed class Teachers(AvailabilityWriter writer, AvailabilityReadScope reader, TeacherAccess access, TeacherDirectory directory)
{
    /// <param name="Query">Text to find in the name, or null.</param>
    /// <param name="Faculty">Only the teachers affiliated with this faculty, or null.</param>
    /// <param name="Cursor">The cursor of the page, or null for the first.</param>
    /// <param name="Limit">The page size, or null for the default.</param>
    internal sealed record TeacherQuery(string? Query, Guid? Faculty, string? Cursor, int? Limit);

    /// <summary>One page of the teachers by name; a limit or a cursor that is not valid is 400.</summary>
    public async Task<AvailabilityResult<TeachersView>> ListAsync(TeacherQuery query, string queryString, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(queryString);

        if (query.Limit is < 1 or > PageCursor.MaxLimit)
        {
            return Bad<TeachersView>("limit", string.Create(CultureInfo.InvariantCulture, $"Use between 1 and {PageCursor.MaxLimit}."));
        }

        string? after = null;
        Guid afterId = default;
        if (query.Cursor is not null)
        {
            if (!PageCursor.TryDecodeKeys(query.Cursor, out var keys) || keys is not [{ Kind: CursorKind.Text } name, { Kind: CursorKind.Id } id])
            {
                return Bad<TeachersView>("cursor", "The cursor is not one this API issued.");
            }

            after = name.Text;
            afterId = id.Id;
        }

        var text = query.Query?.Trim();
        if (text is { Length: > 100 })
        {
            return Bad<TeachersView>("q", "Use at most 100 characters.");
        }

        var take = query.Limit ?? PageCursor.DefaultLimit;
        var institutional = await access.IsInstitutionalAsync(ct);
        var own = (await access.SecretariatFacultiesAsync(ct)).ToHashSet();
        if (!institutional && own.Count == 0)
        {
            return AvailabilityResult.Failed<TeachersView>(AvailabilityValidation.Forbidden("Teachers are listed for the secretariats."));
        }

        return await reader.ReadAsync(
            async scope =>
            {
                await using var db = scope.CreateDbContext<AvailabilityDbContext>();
                var teachers = db.Teachers.AsNoTracking();
                if (text is { Length: > 0 })
                {
                    var pattern = "%" + text.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal) + "%";
                    teachers = teachers.Where(t => EF.Functions.ILike(t.FullName, pattern, "\\"));
                }

                if (query.Faculty is { } faculty)
                {
                    teachers = teachers.Where(t => t.FacultyId == faculty || db.Assignments.Any(a => a.TeacherId == t.Id && a.FacultyId == faculty));
                }

                var ordered = teachers.Select(t => new { Teacher = t, Key = EF.Functions.Collate(t.FullName, "C") });
                if (after is not null)
                {
#pragma warning disable CA1309 // the key is collated "C" in the statement, which is the ordinal order the cursor carries
                    ordered = ordered.Where(x => string.Compare(x.Key, after) > 0 || (x.Key == after && x.Teacher.Id.CompareTo(afterId) > 0));
#pragma warning restore CA1309
                }

                var rows = await ordered.OrderBy(x => x.Key).ThenBy(x => x.Teacher.Id).Take(take + 1).Select(x => x.Teacher).ToListAsync(ct);
                var more = rows.Count > take;
                if (more)
                {
                    rows.RemoveAt(rows.Count - 1);
                }

                var ids = rows.Select(r => r.Id).ToArray();
                var assignments = (await db.Assignments.AsNoTracking().Where(a => ids.Contains(a.TeacherId)).ToListAsync(ct)).ToLookup(a => a.TeacherId);

                var items = new List<TeacherDto>(rows.Count);
                var tags = new List<string>(rows.Count);
                foreach (var row in rows)
                {
                    var rowAssignments = assignments[row.Id].ToList();
                    var withEmail = institutional || TeacherViews.Faculties(row, rowAssignments).Overlaps(own);
                    items.Add(TeacherViews.ToDto(row, rowAssignments, withEmail));
                    tags.Add(TeacherViews.Tag(row, rowAssignments, withEmail));
                }

                var next = more ? PageCursor.EncodeKeys([CursorKey.OfText(rows[^1].FullName), CursorKey.OfId(rows[^1].Id)]) : null;
                var etag = ConcurrencyHeaders.ForCollection("teachers?" + queryString, tags.Select(t => (t, 0u)).Append(("next:" + next, 0u)));
                return AvailabilityResult.Success(new TeachersView(new Page<TeacherDto>(items, next, more), etag));
            },
            ct);
    }

    /// <summary>One teacher, or 404; the secretariats and the general secretariat read any teacher, a teacher only themselves (403 otherwise).</summary>
    public Task<AvailabilityResult<TeacherView>> GetAsync(Guid id, CancellationToken ct) =>
        reader.ReadAsync(
            async scope =>
            {
                await using var db = scope.CreateDbContext<AvailabilityDbContext>();
                var teacher = await db.Teachers.AsNoTracking().FirstOrDefaultAsync(t => t.Id == id, ct);
                if (teacher is null)
                {
                    return AvailabilityValidation.NotFound<TeacherView>("teacher");
                }

                var assignments = await db.Assignments.AsNoTracking().Where(a => a.TeacherId == id).ToListAsync(ct);
                var standing = await access.StandingAsync(TeacherViews.Faculties(teacher, assignments), teacher.UserId, ct);
                if (!standing.CanRead)
                {
                    return AvailabilityResult.Failed<TeacherView>(AvailabilityValidation.Forbidden("A teacher can be read by the secretariats and by the teacher."));
                }

                return AvailabilityResult.Success(new TeacherView(
                    TeacherViews.ToDto(teacher, assignments, standing.CanSeeEmail),
                    TeacherViews.Tag(teacher, assignments, standing.CanSeeEmail)));
            },
            ct);

    /// <summary>
    /// Adds the teacher or finds the one with this address. A faculty secretariat gets its own faculty (the only one it manages,
    /// or the one the body names) as the primary faculty of a new teacher and as an affiliation of an existing one; the general
    /// secretariat names the primary faculty of a new teacher and leaves an existing one as it is.
    /// </summary>
    public async Task<AvailabilityResult<TeacherUpsert>> CreateAsync(TeacherCreate? body, CancellationToken ct)
    {
        if (body is null)
        {
            return AvailabilityValidation.InvalidResult<TeacherUpsert>(new() { ["body"] = ["A teacher definition is required."] }, "The teacher is not valid.");
        }

        Guid? affiliate = null;
        if (!await access.IsInstitutionalAsync(ct))
        {
            var faculties = await access.SecretariatFacultiesAsync(ct);
            if (body.FacultyId is { } named)
            {
                affiliate = named;
            }
            else if (faculties.Count == 1)
            {
                affiliate = faculties[0];
            }
            else if (faculties.Count > 1)
            {
                return AvailabilityValidation.InvalidResult<TeacherUpsert>(
                    new() { ["facultyId"] = ["Name the faculty the teacher belongs to; the caller manages several."] },
                    "The teacher is not valid.");
            }
        }

        return await writer.RunAsync(scope => directory.FindOrCreateAsync(scope, body, affiliate, ct), ct);
    }

    /// <summary>Changes the given members of a teacher. Needs the teacher's entity tag in <c>If-Match</c>.</summary>
    public Task<AvailabilityResult<TeacherInfo>> PatchAsync(Guid id, TeacherPatch? patch, HttpRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        return writer.RunAsync(scope => directory.PatchAsync(scope, id, patch, tag => AvailabilityPreconditions.Check(request, tag), ct), ct);
    }

    /// <summary>Replaces the affiliations of a teacher. Needs the teacher's entity tag in <c>If-Match</c>.</summary>
    public Task<AvailabilityResult<TeacherInfo>> SetAffiliationsAsync(Guid id, IReadOnlyList<TeacherAffiliationDto>? affiliations, HttpRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        return writer.RunAsync(scope => directory.SetAffiliationsAsync(scope, id, affiliations, tag => AvailabilityPreconditions.Check(request, tag), ct), ct);
    }

    private static AvailabilityResult<T> Bad<T>(string field, string message) =>
        AvailabilityResult.Failed<T>(StatusCodes.Status400BadRequest, ErrorCodes.MalformedRequest, "The request is not valid.", new Dictionary<string, string[]> { [field] = [message] });
}
