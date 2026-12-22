using Genesis.Api.Infrastructure.Idempotency;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Modules.Academic.Persistence;
using Genesis.Api.Modules.Academic.Public;
using Genesis.Contracts.Academic;

namespace Genesis.Api.Modules.Academic.Application;

/// <summary>
/// The audience of an offering behind the endpoints (D-23, D-24; SRS-ACA-13, ACA-14, ACA-17): everyone who may read the offering
/// reads it, the secretariat of the initiating faculty replaces it, and the secretariat of a group's faculty decides on a proposed
/// group. Each write opens its own unit of work and hands the rules to <see cref="CouplingService"/>; an accepted or rejected
/// group stores the response of its <c>Idempotency-Key</c> in the same transaction.
/// </summary>
internal sealed class Audience(
    AcademicWriter writer,
    AcademicReadScope readScope,
    Offerings offerings,
    CouplingService service,
    IIdempotencyStore idempotency)
{
    /// <summary>The audience of an offering the caller may read; 404 otherwise.</summary>
    public async Task<AcademicResult<AudienceInfo>> GetAsync(Guid offeringId, CancellationToken ct)
    {
        var view = await readScope.ReadAsync(
            async scope =>
            {
                await using var db = scope.CreateDbContext<AcademicDbContext>();
                return await offerings.CanReadAsync(db, offeringId, ct) ? await service.GetAudienceAsync(scope, offeringId, ct) : null;
            },
            ct);
        return view is null ? AcademicValidation.NotFound<AudienceInfo>("offering") : AcademicResult.Success(view);
    }

    /// <summary>
    /// Replaces the audience of the offering. Needs the tag of the audience in <c>If-Match</c> (428 absent, 412 stale).
    /// </summary>
    public Task<AcademicResult<AudienceInfo>> ReplaceAsync(Guid offeringId, IReadOnlyList<AudienceInput>? body, HttpRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        return writer.RunAsync(
            scope => service.ReplaceAudienceAsync(scope, offeringId, body, tag => AcademicPreconditions.Check(request, tag), ct),
            ct);
    }

    /// <summary>The receiving faculty accepts a proposed group.</summary>
    public Task<AcademicResult<AudienceDto>> AcceptAsync(Guid offeringId, Guid groupId, IdempotencyContext? idempotent, CancellationToken ct) =>
        DecideAsync(scope => service.AcceptAsync(scope, offeringId, groupId, ct), idempotent, ct);

    /// <summary>The receiving faculty rejects a proposed group with a reason.</summary>
    public Task<AcademicResult<AudienceDto>> RejectAsync(Guid offeringId, Guid groupId, CouplingDecision? body, IdempotencyContext? idempotent, CancellationToken ct) =>
        DecideAsync(scope => service.RejectAsync(scope, offeringId, groupId, body?.Reason, ct), idempotent, ct);

    /// <summary>The receiving faculty comments on a proposed group.</summary>
    public Task<AcademicResult<AudienceDto>> CommentAsync(Guid offeringId, Guid groupId, CouplingComment? body, CancellationToken ct) =>
        writer.RunAsync(scope => service.CommentAsync(scope, offeringId, groupId, body?.Comment, ct), ct);

    private Task<AcademicResult<AudienceDto>> DecideAsync(Func<IUnitOfWorkScope, Task<AcademicResult<AudienceDto>>> decide, IdempotencyContext? idempotent, CancellationToken ct) =>
        writer.RunAsync(
            async scope =>
            {
                var result = await decide(scope);
                if (result.IsSuccess && idempotent is not null)
                {
                    await idempotency.CompleteAsync(scope, idempotent, StatusCodes.Status200OK, result.Value, null, ct);
                }

                return result;
            },
            ct);
}
