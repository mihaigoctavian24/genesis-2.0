using Genesis.Api.Infrastructure.Persistence;
using Genesis.Contracts.Academic;

namespace Genesis.Api.Modules.Academic.Public;

/// <summary>The audience of an offering with the entity tag of the collection.</summary>
/// <param name="Audience">The student groups of the offering, the groups of the owning programme first and then by code.</param>
/// <param name="ETag">The tag of the audience, its agreements and the warnings it carries.</param>
public sealed record AudienceInfo(IReadOnlyList<AudienceDto> Audience, string ETag);

/// <summary>The couplings the caller may read with the entity tag of the list.</summary>
/// <param name="Couplings">The couplings, by course code and group code.</param>
/// <param name="ETag">The tag of the list for this caller's faculties and this query.</param>
public sealed record CouplingListInfo(IReadOnlyList<CouplingDto> Couplings, string ETag);

/// <summary>What a list of couplings is filtered by.</summary>
/// <param name="Semester">Only the offerings of this semester.</param>
/// <param name="Status">Only this status: <c>proposed</c>, <c>accepted</c> or <c>rejected</c>.</param>
/// <param name="Direction"><c>outgoing</c> (the caller's faculty proposed) or <c>incoming</c> (a group of the caller's faculty was proposed); both when absent. A reader of every faculty sees every coupling and the direction does not apply.</param>
public sealed record CouplingQuery(Guid? Semester, string? Status, string? Direction);

/// <summary>
/// The audience of an offering and the agreements of the faculties whose groups it names (D-23, D-24, D-25). Every method works
/// inside the caller's transaction and row-level-security context and never opens a unit of work of its own; writes check the
/// faculty of the caller, are not committed (the caller commits its unit of work) and record what they change in the audit trail.
/// Reading the audience checks nothing about the caller: the endpoints decide who may read the offering.
/// </summary>
public interface ICouplingService
{
    /// <summary>The audience of the offering, or null when it does not exist.</summary>
    Task<AudienceInfo?> GetAudienceAsync(IUnitOfWorkScope scope, Guid offeringId, CancellationToken ct);

    /// <summary>
    /// Replaces the audience of the offering for the secretariat of its initiating faculty. A group of another faculty enters as
    /// <c>proposed</c>, one of the initiating faculty as <c>accepted</c>, and a group that was <c>rejected</c> and is named again
    /// returns to <c>proposed</c> with its reason cleared (the audit trail keeps it). When <paramref name="precondition"/> is given
    /// it is called with the current tag of the audience and may refuse the change.
    /// </summary>
    Task<AcademicResult<AudienceInfo>> ReplaceAudienceAsync(
        IUnitOfWorkScope scope,
        Guid offeringId,
        IReadOnlyList<AudienceInput>? audience,
        Func<string, AcademicFailure?>? precondition,
        CancellationToken ct);

    /// <summary>The receiving faculty accepts a proposed group. A decision of any other faculty is 403, one on a group that is not proposed 409.</summary>
    Task<AcademicResult<AudienceDto>> AcceptAsync(IUnitOfWorkScope scope, Guid offeringId, Guid groupId, CancellationToken ct);

    /// <summary>The receiving faculty rejects a proposed group with a reason of 1 to 1000 characters.</summary>
    Task<AcademicResult<AudienceDto>> RejectAsync(IUnitOfWorkScope scope, Guid offeringId, Guid groupId, string? reason, CancellationToken ct);

    /// <summary>The receiving faculty comments on a proposed group, asking for a change; the group stays proposed.</summary>
    Task<AcademicResult<AudienceDto>> CommentAsync(IUnitOfWorkScope scope, Guid offeringId, Guid groupId, string? comment, CancellationToken ct);

    /// <summary>The couplings of the caller's faculties, or every coupling for a reader of all faculties.</summary>
    Task<AcademicResult<CouplingListInfo>> ListAsync(IUnitOfWorkScope scope, CouplingQuery query, CancellationToken ct);
}
