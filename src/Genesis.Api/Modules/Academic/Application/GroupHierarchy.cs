using System.Text.Json;
using Genesis.Api.Infrastructure.Caching;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Infrastructure.ProblemDetails;
using Genesis.Api.Modules.Academic.Domain;
using Genesis.Api.Modules.Academic.Persistence;
using Genesis.Api.Modules.Academic.Public;
using Genesis.Contracts.Academic;
using Microsoft.EntityFrameworkCore;

namespace Genesis.Api.Modules.Academic.Application;

/// <summary>
/// The student-group rules (<see cref="IGroupHierarchy"/>), run in the caller's transaction. It holds no unit of work and
/// commits nothing: the endpoints' service and the import open the scope and commit it, so both apply exactly these validators
/// and the same faculty check. Writes register the cache invalidation to run after the caller commits.
/// </summary>
internal sealed class GroupHierarchy(ReferenceDataCache cache, AcademicAccess access) : IGroupHierarchy
{
    /// <inheritdoc />
    public async Task<GroupInfo?> FindAsync(IUnitOfWorkScope scope, Guid programId, Guid academicYearId, string code, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(code);

        await using var db = scope.CreateDbContext<AcademicDbContext>();
        var group = await db.Groups.AsNoTracking()
            .FirstOrDefaultAsync(g => g.ProgramId == programId && g.AcademicYearId == academicYearId && g.Code == code, ct);
        return group is null ? null : AcademicViews.ToInfo(group);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<GroupInfo>> ListAsync(IUnitOfWorkScope scope, Guid programId, Guid academicYearId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);

        await using var db = scope.CreateDbContext<AcademicDbContext>();
        var groups = await db.Groups.AsNoTracking()
            .Where(g => g.ProgramId == programId && g.AcademicYearId == academicYearId)
            .OrderBy(g => g.StudyYear)
            .ThenBy(g => g.Code)
            .ToListAsync(ct);
        return [.. groups.Select(AcademicViews.ToInfo)];
    }

    /// <inheritdoc />
    public async Task<ProgramStructureCounts> CountsForFacultyAsync(IUnitOfWorkScope scope, Guid facultyId, Guid academicYearId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);

        await using var db = scope.CreateDbContext<AcademicDbContext>();
        var programs = db.Programs.AsNoTracking().Where(p => p.FacultyId == facultyId);
        var groups = db.Groups.AsNoTracking().Where(g => g.AcademicYearId == academicYearId && programs.Any(p => p.Id == g.ProgramId));
        return new ProgramStructureCounts(
            await programs.CountAsync(ct),
            await groups.Select(g => g.ProgramId).Distinct().CountAsync(ct),
            await groups.CountAsync(ct));
    }

    /// <inheritdoc />
    public async Task<GroupTreeDto> GetTreeAsync(IUnitOfWorkScope scope, Guid programId, Guid academicYearId, CancellationToken ct) =>
        AcademicViews.BuildTree(programId, academicYearId, [.. (await ListAsync(scope, programId, academicYearId, ct)).Select(g => g.Group)]);

    /// <inheritdoc />
    public async Task<IReadOnlyList<Guid>> LeavesUnderAsync(IUnitOfWorkScope scope, Guid groupId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);

        await using var db = scope.CreateDbContext<AcademicDbContext>();
        var group = await db.Groups.AsNoTracking().FirstOrDefaultAsync(g => g.Id == groupId, ct);
        if (group is null)
        {
            return [];
        }

        var all = await db.Groups.AsNoTracking()
            .Where(g => g.ProgramId == group.ProgramId && g.AcademicYearId == group.AcademicYearId)
            .Select(g => new { g.Id, g.ParentId })
            .ToListAsync(ct);
        var children = all.Where(g => g.ParentId is not null).ToLookup(g => g.ParentId!.Value, g => g.Id);
        var leaves = new List<Guid>();
        var seen = new HashSet<Guid>();
        var pending = new Stack<Guid>();
        pending.Push(groupId);
        while (pending.Count > 0)
        {
            var current = pending.Pop();
            if (!seen.Add(current))
            {
                continue;
            }

            var below = children[current].ToList();
            if (below.Count == 0)
            {
                leaves.Add(current);
            }

            foreach (var child in below)
            {
                pending.Push(child);
            }
        }

        leaves.Sort();
        return leaves;
    }

    /// <inheritdoc />
    public async Task<GroupInfo?> FindByIdAsync(IUnitOfWorkScope scope, Guid id, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);

        await using var db = scope.CreateDbContext<AcademicDbContext>();
        var group = await db.Groups.AsNoTracking().FirstOrDefaultAsync(g => g.Id == id, ct);
        return group is null ? null : AcademicViews.ToInfo(group);
    }

    /// <inheritdoc />
    public async Task<IReadOnlySet<Guid>> ExistingAsync(IUnitOfWorkScope scope, IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(ids);

        var wanted = ids.ToArray();
        await using var db = scope.CreateDbContext<AcademicDbContext>();
        return (await db.Groups.AsNoTracking().Where(g => wanted.Contains(g.Id)).Select(g => g.Id).ToListAsync(ct)).ToHashSet();
    }

    /// <inheritdoc />
    public async Task<Guid?> ProgramFacultyOfGroupAsync(IUnitOfWorkScope scope, Guid groupId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);

        await using var db = scope.CreateDbContext<AcademicDbContext>();
        return await db.Groups.AsNoTracking()
            .Where(g => g.Id == groupId)
            .Join(db.Programs, g => g.ProgramId, p => p.Id, (g, p) => (Guid?)p.FacultyId)
            .FirstOrDefaultAsync(ct);
    }

    /// <inheritdoc />
    public Task<AcademicResult<GroupInfo>> CreateAsync(IUnitOfWorkScope scope, GroupCreate create, CancellationToken ct) =>
        CreateAsync(scope, create, settleParentSize: false, ct);

    /// <summary>
    /// Creates a node. With <paramref name="settleParentSize"/> (a secretariat adding one node through the API), a parent that had a
    /// stored size loses it when the size equals the sum of its children and keeps it with a warning otherwise (code review SA-A-01).
    /// The import does not settle: a file states the size of every node, so a size it gives the parent is the parent's override and
    /// importing the same file again changes nothing.
    /// </summary>
    internal async Task<AcademicResult<GroupInfo>> CreateAsync(IUnitOfWorkScope scope, GroupCreate create, bool settleParentSize, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);
        if (create is null)
        {
            return AcademicValidation.InvalidResult<GroupInfo>(new() { ["body"] = ["A group definition is required."] }, "The group is not valid.");
        }

        var errors = new Dictionary<string, string[]>();
        if (!GroupTreeRules.IsKnownKind(create.Kind))
        {
            errors["kind"] = [$"Use one of: {string.Join(", ", GroupKinds.All)}."];
        }

        var code = AcademicValidation.Required(create.Code, "code", AcademicValidation.MaxCodeLength, errors);
        var label = AcademicValidation.Optional(create.Label, "label", AcademicValidation.MaxLabelLength, errors);
        CheckSize(create.Size, errors);
        if (errors.Count > 0)
        {
            return AcademicValidation.InvalidResult<GroupInfo>(errors, "The group is not valid.");
        }

        await using var db = scope.CreateDbContext<AcademicDbContext>();
        try
        {
            var place = await ResolvePlaceAsync(db, create, errors, ct);
            if (place.Failure is { } failure)
            {
                return AcademicResult.Failed<GroupInfo>(failure);
            }

            var program = place.Program!;
            if (await access.RequireManageAsync(program.FacultyId, ct) is { } forbidden)
            {
                return AcademicResult.Failed<GroupInfo>(forbidden);
            }

            // The node is a leaf until it gets children, and a leaf is sized.
            if (create.Size is null)
            {
                return AcademicResult.Failed<GroupInfo>(
                    StatusCodes.Status422UnprocessableEntity,
                    ErrorCodes.AcademicGroupSizeRequired,
                    "A group without children needs a size.",
                    new Dictionary<string, string[]> { ["size"] = ["A size is required."] });
            }

            var group = new StudentGroup(program.Id, place.AcademicYearId, place.Parent?.Id, create.Kind, place.StudyYear, code!, label ?? code!)
            {
                Size = create.Size,
                CreatedBy = scope.Context.UserId,
            };
            db.Groups.Add(group);
            var warnings = settleParentSize && place.Parent is { } parent ? await SettleParentSizeAsync(db, parent, group, ct) : [];
            await db.SaveChangesAsync(ct);
            cache.InvalidateAfterCommit(scope, ReferenceTags.AcademicFaculty(program.FacultyId));
            var info = AcademicViews.ToInfo(group);
            return AcademicResult.Success(info with { Group = info.Group with { Warnings = warnings } });
        }
        catch (Exception exception) when (exception is not OperationCanceledException && AcademicErrors.Translate<GroupInfo>(exception) is { } failure)
        {
            return failure;
        }
    }

    // A parent with a stored size that gets a child: the size was the parent's own as a leaf and is an override from now on. When
    // it equals the sum of the children it says nothing the tree does not, so it is cleared and the size follows the children;
    // otherwise it is kept, and the answer warns that the parent's size no longer follows its children (code review SA-A-01).
    private static async Task<IReadOnlyList<WarningDto>> SettleParentSizeAsync(AcademicDbContext db, StudentGroup parent, StudentGroup child, CancellationToken ct)
    {
        if (parent.Size is not { } stored)
        {
            return [];
        }

        var nodes = await db.Groups.AsNoTracking()
            .Where(g => g.ProgramId == parent.ProgramId && g.AcademicYearId == parent.AcademicYearId)
            .Select(g => new GroupNode(g.Id, g.ParentId, g.Kind, g.Id == parent.Id ? null : g.Size))
            .ToListAsync(ct);
        nodes.Add(new GroupNode(child.Id, child.ParentId, child.Kind, child.Size));
        var derived = GroupTreeRules.EffectiveSizes(nodes).Effective.GetValueOrDefault(parent.Id);
        if (derived == stored)
        {
            var tracked = await db.Groups.FirstAsync(g => g.Id == parent.Id, ct);
            tracked.Size = null;
            return [];
        }

        var data = JsonSerializer.SerializeToElement(
            new { groupId = parent.Id, groupCode = parent.Code, size = stored, childrenSum = derived },
            JsonSerializerOptions.Web);
        return
        [
            new WarningDto(
                ErrorCodes.AcademicGroupSizeOverrideKept,
                $"{parent.Code} keeps its size {stored} as an override; its children add up to {derived}. Clear the size to follow the children.",
                data),
        ];
    }

    /// <inheritdoc />
    public async Task<AcademicResult<GroupInfo>> UpdateAsync(
        IUnitOfWorkScope scope,
        Guid id,
        GroupPatch patch,
        CancellationToken ct,
        Func<GroupInfo, Task<AcademicFailure?>>? precondition = null)
    {
        ArgumentNullException.ThrowIfNull(scope);

        await using var db = scope.CreateDbContext<AcademicDbContext>();
        try
        {
            var group = await db.Groups.FirstOrDefaultAsync(g => g.Id == id, ct);
            if (group is null)
            {
                return AcademicValidation.NotFound<GroupInfo>("group");
            }

            var program = await db.Programs.AsNoTracking().FirstAsync(p => p.Id == group.ProgramId, ct);
            if (await access.RequireManageAsync(program.FacultyId, ct) is { } forbidden)
            {
                return AcademicResult.Failed<GroupInfo>(forbidden);
            }

            if (precondition is not null && await precondition(AcademicViews.ToInfo(group)) is { } refused)
            {
                return AcademicResult.Failed<GroupInfo>(refused);
            }

            if (patch is null)
            {
                return AcademicValidation.InvalidResult<GroupInfo>(new() { ["body"] = ["A change is required."] }, "The group is not valid.");
            }

            var errors = new Dictionary<string, string[]>();
            var code = patch.Code is null ? group.Code : AcademicValidation.Required(patch.Code, "code", AcademicValidation.MaxCodeLength, errors);
            var label = patch.Label is null ? group.Label : AcademicValidation.Required(patch.Label, "label", AcademicValidation.MaxLabelLength, errors);
            CheckSize(patch.Size, errors);
            if (patch.ClearSize == true && patch.Size is not null)
            {
                errors["clearSize"] = ["Give a size or ask to clear it, not both."];
            }

            if (errors.Count > 0)
            {
                return AcademicValidation.InvalidResult<GroupInfo>(errors, "The group is not valid.");
            }

            var size = patch.ClearSize == true ? null : patch.Size ?? group.Size;
            if (size is null && !await db.Groups.AnyAsync(g => g.ParentId == id, ct))
            {
                return AcademicResult.Failed<GroupInfo>(
                    StatusCodes.Status422UnprocessableEntity,
                    ErrorCodes.AcademicGroupSizeRequired,
                    "A group without children needs a size.",
                    new Dictionary<string, string[]> { ["size"] = ["A size is required."] });
            }

            group.Code = code!;
            group.Label = label!;
            group.Size = size;
            await db.SaveChangesAsync(ct);
            cache.InvalidateAfterCommit(scope, ReferenceTags.AcademicFaculty(program.FacultyId));
            return AcademicResult.Success(AcademicViews.ToInfo(group));
        }
        catch (Exception exception) when (exception is not OperationCanceledException && AcademicErrors.Translate<GroupInfo>(exception) is { } failure)
        {
            return failure;
        }
    }

    /// <inheritdoc />
    public async Task<AcademicResult<bool>> DeleteAsync(
        IUnitOfWorkScope scope,
        Guid id,
        CancellationToken ct,
        Func<GroupInfo, Task<AcademicFailure?>>? precondition = null)
    {
        ArgumentNullException.ThrowIfNull(scope);

        await using var db = scope.CreateDbContext<AcademicDbContext>();
        try
        {
            var group = await db.Groups.FirstOrDefaultAsync(g => g.Id == id, ct);
            if (group is null)
            {
                return AcademicValidation.NotFound<bool>("group");
            }

            var program = await db.Programs.AsNoTracking().FirstAsync(p => p.Id == group.ProgramId, ct);
            if (await access.RequireManageAsync(program.FacultyId, ct) is { } forbidden)
            {
                return AcademicResult.Failed<bool>(forbidden);
            }

            if (precondition is not null && await precondition(AcademicViews.ToInfo(group)) is { } refused)
            {
                return AcademicResult.Failed<bool>(refused);
            }

            if (await db.Groups.AnyAsync(g => g.ParentId == id, ct))
            {
                return AcademicResult.Failed<bool>(
                    StatusCodes.Status409Conflict,
                    ErrorCodes.AcademicGroupHasChildren,
                    "The group has children; delete them first.");
            }

            db.Groups.Remove(group);
            await db.SaveChangesAsync(ct);
            cache.InvalidateAfterCommit(scope, ReferenceTags.AcademicFaculty(program.FacultyId));
            return AcademicResult.Success(true);
        }
        catch (Exception exception) when (exception is not OperationCanceledException && AcademicErrors.Translate<bool>(exception, deleting: true) is { } failure)
        {
            return failure;
        }
    }

    private static void CheckSize(int? size, Dictionary<string, string[]> errors)
    {
        if (size is { } value)
        {
            AcademicValidation.InRange(value, 0, GroupTreeRules.MaxSize, "size", errors);
        }
    }

    // The programme, the academic year and the study year of a new node, and the parent it hangs under.
    private static async Task<Place> ResolvePlaceAsync(AcademicDbContext db, GroupCreate create, Dictionary<string, string[]> errors, CancellationToken ct)
    {
        if (create.Kind == GroupKinds.Year)
        {
            if (create.ParentId is not null)
            {
                return Place.Refused(InvalidLevel("A year node has no parent.", "parentId"));
            }

            if (create.ProgramId is null || create.ProgramId == Guid.Empty)
            {
                errors["programId"] = ["A year node names its program."];
            }

            if (create.AcademicYearId is null || create.AcademicYearId == Guid.Empty)
            {
                errors["academicYearId"] = ["A year node names its academic year."];
            }

            if (create.StudyYear is not { } studyYear || studyYear is < 1 or > 6)
            {
                errors["studyYear"] = ["A year node names its year of study, from 1 to 6."];
            }

            if (errors.Count > 0)
            {
                return Place.Refused(AcademicValidation.Invalid(errors, "The group is not valid."));
            }

            var program = await db.Programs.AsNoTracking().FirstOrDefaultAsync(p => p.Id == create.ProgramId, ct);
            return program is null
                ? Place.Refused(AcademicValidation.Invalid(new() { ["programId"] = ["The program does not exist."] }, "The group is not valid."))
                : new Place(null, program, create.AcademicYearId!.Value, (short)create.StudyYear!.Value, null);
        }

        if (create.ParentId is null || create.ParentId == Guid.Empty)
        {
            return Place.Refused(InvalidLevel($"A {create.Kind} hangs under a node of the level above it.", "parentId"));
        }

        var parent = await db.Groups.AsNoTracking().FirstOrDefaultAsync(g => g.Id == create.ParentId, ct);
        if (parent is null)
        {
            return Place.Refused(AcademicValidation.Invalid(new() { ["parentId"] = ["The parent group does not exist."] }, "The group is not valid."));
        }

        if (!GroupTreeRules.IsValidChild(parent.Kind, create.Kind))
        {
            var expected = GroupTreeRules.ChildKind(parent.Kind);
            return Place.Refused(InvalidLevel(
                expected is null
                    ? $"A {parent.Kind} has no children."
                    : $"A {parent.Kind} has children of level {expected}, not {create.Kind}.",
                "kind"));
        }

        if (create.ProgramId is { } givenProgram && givenProgram != parent.ProgramId)
        {
            errors["programId"] = ["The program must be the parent's."];
        }

        if (create.AcademicYearId is { } givenYear && givenYear != parent.AcademicYearId)
        {
            errors["academicYearId"] = ["The academic year must be the parent's."];
        }

        if (create.StudyYear is { } givenStudyYear && givenStudyYear != parent.StudyYear)
        {
            errors["studyYear"] = ["The year of study must be the parent's."];
        }

        if (errors.Count > 0)
        {
            return Place.Refused(AcademicValidation.Invalid(errors, "The group is not valid."));
        }

        var parentProgram = await db.Programs.AsNoTracking().FirstAsync(p => p.Id == parent.ProgramId, ct);
        return new Place(parent, parentProgram, parent.AcademicYearId, parent.StudyYear, null);
    }

    private static AcademicFailure InvalidLevel(string detail, string field) =>
        new(StatusCodes.Status422UnprocessableEntity, ErrorCodes.AcademicGroupInvalidLevel, detail, new Dictionary<string, string[]> { [field] = [detail] });

    private sealed record Place(StudentGroup? Parent, StudyProgram? Program, Guid AcademicYearId, short StudyYear, AcademicFailure? Failure)
    {
        public static Place Refused(AcademicFailure failure) => new(null, null, Guid.Empty, 0, failure);
    }
}
