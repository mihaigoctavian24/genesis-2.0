using Genesis.Api.Infrastructure.Persistence;
using Genesis.Contracts.Academic;

namespace Genesis.Api.Modules.Academic.Public;

/// <summary>
/// The student-group tree for the other modules (P05 §6.1). Every method works inside the caller's transaction and
/// row-level-security context, never opens a unit of work of its own and never reads the cache; the endpoints and the import
/// apply the same validators through it. Writes check that the caller may manage the programme's faculty, are not committed
/// (the caller commits its unit of work) and invalidate the cached structure once it has.
/// </summary>
public interface IGroupHierarchy
{
    /// <summary>The node with this code in the programme's tree of the academic year, or null.</summary>
    Task<GroupInfo?> FindAsync(IUnitOfWorkScope scope, Guid programId, Guid academicYearId, string code, CancellationToken ct);

    /// <summary>Adds a node after the same validation as <c>POST /groups</c>.</summary>
    Task<AcademicResult<GroupInfo>> CreateAsync(IUnitOfWorkScope scope, GroupCreate create, CancellationToken ct);

    /// <summary>
    /// Changes a node after the same validation as <c>PATCH /groups/{id}</c>. When <paramref name="precondition"/> is given it is
    /// called with the node as it is now (its entity tag included) and may refuse the change.
    /// </summary>
    Task<AcademicResult<GroupInfo>> UpdateAsync(
        IUnitOfWorkScope scope,
        Guid id,
        GroupPatch patch,
        CancellationToken ct,
        Func<GroupInfo, Task<AcademicFailure?>>? precondition = null);

    /// <summary>
    /// Deletes a leaf node. A node with children is 409 <c>academic.group.has_children</c>; one that bookings, sections, audiences
    /// or students refer to is 409 <c>academic.group.has_commitments</c>.
    /// </summary>
    Task<AcademicResult<bool>> DeleteAsync(
        IUnitOfWorkScope scope,
        Guid id,
        CancellationToken ct,
        Func<GroupInfo, Task<AcademicFailure?>>? precondition = null);

    /// <summary>Every node of the programme's tree in the academic year, by study year, level and code.</summary>
    Task<IReadOnlyList<GroupInfo>> ListAsync(IUnitOfWorkScope scope, Guid programId, Guid academicYearId, CancellationToken ct);

    /// <summary>The tree of the programme in the academic year, with the effective sizes.</summary>
    Task<GroupTreeDto> GetTreeAsync(IUnitOfWorkScope scope, Guid programId, Guid academicYearId, CancellationToken ct);

    /// <summary>The leaf groups at or below the node: the node itself when it is a leaf. Empty when the node does not exist.</summary>
    Task<IReadOnlyList<Guid>> LeavesUnderAsync(IUnitOfWorkScope scope, Guid groupId, CancellationToken ct);

    /// <summary>The node with this identifier, or null.</summary>
    Task<GroupInfo?> FindByIdAsync(IUnitOfWorkScope scope, Guid id, CancellationToken ct);

    /// <summary>The identifiers among <paramref name="ids"/> that belong to a node.</summary>
    Task<IReadOnlySet<Guid>> ExistingAsync(IUnitOfWorkScope scope, IReadOnlyCollection<Guid> ids, CancellationToken ct);

    /// <summary>The faculty of the node's programme, or null when the node does not exist.</summary>
    Task<Guid?> ProgramFacultyOfGroupAsync(IUnitOfWorkScope scope, Guid groupId, CancellationToken ct);

    /// <summary>The faculty's programmes and how many of them have a group tree in the academic year.</summary>
    Task<ProgramStructureCounts> CountsForFacultyAsync(IUnitOfWorkScope scope, Guid facultyId, Guid academicYearId, CancellationToken ct);
}
