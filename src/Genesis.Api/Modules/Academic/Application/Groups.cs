using Genesis.Api.Infrastructure.Http;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Modules.Academic.Public;
using Genesis.Contracts.Academic;

namespace Genesis.Api.Modules.Academic.Application;

/// <summary>
/// The student-group tree behind the endpoints (D-15): everyone signed in reads it, the secretariat of the program's faculty
/// changes it. Reads come from the cached groups of the faculty (D-44); each write opens its own unit of work and hands the
/// rules to <see cref="GroupHierarchy"/>, so the API and the import apply the same ones.
/// </summary>
internal sealed class Groups(AcademicWriter writer, AcademicRowsCache rows, GroupHierarchy hierarchy)
{
    /// <summary>
    /// The groups, optionally of one program and academic year, with the entity tag of the list. <paramref name="leavesOnly"/>
    /// keeps the nodes without children. A tree needs the program and the academic year (400).
    /// </summary>
    public async Task<AcademicResult<ListView<GroupDto>>> ListAsync(Guid? program, Guid? academicYear, bool leavesOnly, string queryString, CancellationToken ct)
    {
        var groups = await SelectAsync(program, academicYear, ct);
        if (leavesOnly)
        {
            var parents = groups.Where(g => g.Group.ParentId is not null).Select(g => g.Group.ParentId!.Value).ToHashSet();
            groups = [.. groups.Where(g => !parents.Contains(g.Group.Id))];
        }

        var scope = program is { } p && academicYear is { } y && !leavesOnly
            ? AcademicViews.GroupListScope(p, y)
            : AcademicViews.ListScope("groups", queryString);
        return AcademicResult.Success(new ListView<GroupDto>([.. groups.Select(g => g.Group)], AcademicViews.CollectionTag(scope, groups.Select(g => g.ETag))));
    }

    /// <summary>The tree of a program in an academic year with the effective sizes; an unknown program is 404.</summary>
    public async Task<AcademicResult<GroupTreeView>> TreeAsync(Guid program, Guid academicYear, CancellationToken ct)
    {
        if (!(await rows.ProgramsAsync(ct)).Any(p => p.Program.Id == program))
        {
            return AcademicValidation.NotFound<GroupTreeView>("program");
        }

        var groups = await SelectAsync(program, academicYear, ct);
        return AcademicResult.Success(new GroupTreeView(
            AcademicViews.BuildTree(program, academicYear, [.. groups.Select(g => g.Group)]),
            AcademicViews.CollectionTag(AcademicViews.GroupTreeScope(program, academicYear), groups.Select(g => g.ETag))));
    }

    /// <summary>Adds a node to the tree of a program the caller manages.</summary>
    public Task<AcademicResult<GroupInfo>> CreateAsync(GroupCreate? body, CancellationToken ct) =>
        writer.RunAsync(scope => hierarchy.CreateAsync(scope, body!, settleParentSize: true, ct), ct);

    /// <summary>Changes a node. Needs the node's entity tag, or the tag of its program's list or tree, in <c>If-Match</c>.</summary>
    public Task<AcademicResult<GroupInfo>> PatchAsync(Guid id, GroupPatch? patch, HttpRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        return writer.RunAsync(
            scope => hierarchy.UpdateAsync(scope, id, patch!, ct, group => CheckAsync(scope, request, group, ct)),
            ct);
    }

    /// <summary>Deletes a leaf node. Needs the same <c>If-Match</c> as a change.</summary>
    public Task<AcademicResult<bool>> DeleteAsync(Guid id, HttpRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        return writer.RunAsync(
            scope => hierarchy.DeleteAsync(scope, id, ct, group => CheckAsync(scope, request, group, ct)),
            ct,
            deleting: true);
    }

    private async Task<IReadOnlyList<GroupInfo>> SelectAsync(Guid? program, Guid? academicYear, CancellationToken ct)
    {
        IEnumerable<Guid> faculties;
        if (program is { } id)
        {
            var found = (await rows.ProgramsAsync(ct)).FirstOrDefault(p => p.Program.Id == id);
            if (found is null)
            {
                return [];
            }

            faculties = [found.Program.FacultyId];
        }
        else
        {
            faculties = (await rows.FacultiesAsync(ct)).Select(f => f.Faculty.Id);
        }

        var groups = new List<GroupInfo>();
        foreach (var faculty in faculties)
        {
            groups.AddRange((await rows.GroupsOfFacultyAsync(faculty, ct))
                .Where(g => (program is null || g.Group.ProgramId == program) && (academicYear is null || g.Group.AcademicYearId == academicYear)));
        }

        return groups;
    }

    // The node's own tag, or the tag of the list or tree of its program and year.
    private async Task<AcademicFailure?> CheckAsync(IUnitOfWorkScope scope, HttpRequest request, GroupInfo group, CancellationToken ct) =>
        await AcademicPreconditions.CheckRowOrCollectionAsync(
            request,
            group.ETag,
            async () =>
            {
                var all = await hierarchy.ListAsync(scope, group.Group.ProgramId, group.Group.AcademicYearId, ct);
                var tags = all.Select(g => g.ETag).ToList();
                var flat = AcademicViews.CollectionTag(AcademicViews.GroupListScope(group.Group.ProgramId, group.Group.AcademicYearId), tags);
                var tree = AcademicViews.CollectionTag(AcademicViews.GroupTreeScope(group.Group.ProgramId, group.Group.AcademicYearId), tags);

                // Both are acceptable; the check takes one tag, so the one the request names is the one compared.
                return ConcurrencyHeaders.Evaluate(request, flat) == PreconditionOutcome.Match ? flat : tree;
            });
}
