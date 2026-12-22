using Genesis.Api.Infrastructure.Http;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Modules.Academic.Persistence;
using Genesis.Api.Modules.Academic.Public;
using Genesis.Api.Modules.Calendar.Public;
using Genesis.Api.Modules.Spaces.Public;
using Genesis.Contracts.Academic;
using Microsoft.EntityFrameworkCore;

namespace Genesis.Api.Modules.Academic.Application;

/// <summary>A component after an update, what the regeneration did, the warnings, and the entity tag of the offering's components.</summary>
/// <param name="Result">The body of the response.</param>
/// <param name="ETag">The tag of the offering's component collection after the update.</param>
internal sealed record ComponentUpdateInfo(ComponentUpdateResultDto Result, string ETag);

/// <summary>
/// The component edits behind the endpoint (SRS-ACA-06, SRS-ACA-08..10; D-20, D-21): the secretariat of the initiating faculty
/// changes sessions, length, audience level, room types, required features, recurrence policy, custom mask and parity, and the
/// series of every section are derived again in the same unit of work, matched by ordinal so the placements on them stay. A
/// series something refers to that would vanish refuses the whole change.
/// </summary>
internal sealed class Components(
    AcademicWriter writer,
    AcademicAccess access,
    OfferingGenerator generator,
    IRoomService rooms,
    ITimeGridService grids,
    CapacityWarnings capacity)
{
    /// <summary>
    /// Changes one component and regenerates its series. Needs the component's entity tag, or the tag of the offering's
    /// component collection the client read it from, in <c>If-Match</c> (428 absent, 412 stale).
    /// </summary>
    public Task<AcademicResult<ComponentUpdateInfo>> UpdateAsync(Guid offeringId, Guid componentId, ComponentUpdate? update, HttpRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        return writer.RunAsync(scope => UpdateAsync(scope, offeringId, componentId, update, request, ct), ct);
    }

    private async Task<AcademicResult<ComponentUpdateInfo>> UpdateAsync(
        IUnitOfWorkScope scope,
        Guid offeringId,
        Guid componentId,
        ComponentUpdate? update,
        HttpRequest request,
        CancellationToken ct)
    {
        await using var db = scope.CreateDbContext<AcademicDbContext>();
        var offering = await db.Offerings.AsNoTracking().FirstOrDefaultAsync(o => o.Id == offeringId, ct);
        var component = offering is null ? null : await db.Components.FirstOrDefaultAsync(c => c.Id == componentId && c.OfferingId == offeringId, ct);
        if (offering is null || component is null)
        {
            return AcademicValidation.NotFound<ComponentUpdateInfo>(offering is null ? "offering" : "component");
        }

        if (await access.RequireManageAsync(offering.InitiatingFacultyId, ct) is { } forbidden)
        {
            return AcademicResult.Failed<ComponentUpdateInfo>(forbidden);
        }

        // The series of every section are rewritten below: the offering's lock keeps a concurrent replace of its collections out
        // until this one commits. The row tag is the component's own; a client that only read the collection names the collection's tag.
        await OfferingLock.LockAsync(db, offeringId, ct);
        var refused = await AcademicPreconditions.CheckRowOrCollectionAsync(
            request,
            ConcurrencyHeaders.ForRow(component.Id, component.Version),
            async () => (await Offerings.LoadComponentsAsync(scope, db, capacity, offeringId, ct)).ETag);
        if (refused is not null)
        {
            return AcademicResult.Failed<ComponentUpdateInfo>(refused);
        }

        if (update is null)
        {
            return AcademicValidation.InvalidResult<ComponentUpdateInfo>(new() { ["body"] = ["A change is required."] }, "The component is not valid.");
        }

        var begun = await generator.BeginAsync(scope, offering.SemesterId, ct);
        if (!begun.IsSuccess)
        {
            return begun.FailureAs<ComponentUpdateInfo>();
        }

        var errors = new Dictionary<string, string[]>();
        var change = ComponentRules.Apply(
            update,
            component,
            begun.Value.Calendar.PeriodMask(offering.DeliveryPeriodId),
            await WidestWindowAsync(scope, db, offering.CourseId, ct),
            errors);
        string? featuresJson = null;
        if (change is not null && update.RequiredFeatures is { } features)
        {
            var checkedFeatures = await rooms.ValidateRequiredFeaturesAsync(scope, features, ct);
            if (checkedFeatures.IsSuccess)
            {
                featuresJson = checkedFeatures.Value;
            }
            else
            {
                return AcademicResult.Failed<ComponentUpdateInfo>(
                    checkedFeatures.Failure.Status,
                    checkedFeatures.Failure.Code,
                    checkedFeatures.Failure.Detail,
                    checkedFeatures.Failure.Errors?.ToDictionary(e => "requiredFeatures" + e.Key["features".Length..], e => e.Value));
            }
        }

        if (change is null)
        {
            return AcademicValidation.InvalidResult<ComponentUpdateInfo>(errors, "The component is not valid.");
        }

        component.TotalSessions = change.TotalSessions;
        component.SessionMinutes = change.SessionMinutes;
        component.AudienceLevel = change.AudienceLevel;
        component.RoomTypes = change.RoomTypes;
        component.RequiredFeaturesJson = featuresJson ?? component.RequiredFeaturesJson;
        component.RecurrencePolicy = change.RecurrencePolicy;
        component.CustomWeekMask = change.CustomWeekMask;
        component.Parity = change.Parity;
        await db.SaveChangesAsync(ct);

        var derived = await SeriesDerivationService.DeriveAsync(scope, [component], begun.Value.Calendar.PeriodMask(offering.DeliveryPeriodId), ct);
        if (!derived.IsSuccess)
        {
            return derived.FailureAs<ComponentUpdateInfo>();
        }

        await using var read = scope.CreateDbContext<AcademicDbContext>();
        var view = await Offerings.LoadComponentsAsync(scope, read, capacity, offeringId, ct);
        var dto = view.Components.First(c => c.Id == componentId);
        return AcademicResult.Success(new ComponentUpdateInfo(new ComponentUpdateResultDto(dto, DiffOf(derived.Value), change.Warnings), view.ETag));
    }

    // The widest day window of the grid of the program that owns the offering's course; 0 when the grid or its windows cannot be read.
    private async Task<int> WidestWindowAsync(IUnitOfWorkScope scope, AcademicDbContext db, Guid courseId, CancellationToken ct)
    {
        var gridId = await db.Courses.AsNoTracking()
            .Where(c => c.Id == courseId)
            .Join(db.Programs.AsNoTracking(), c => c.OwnerProgramId, p => p.Id, (c, p) => (Guid?)p.TimeGridId)
            .FirstOrDefaultAsync(ct);
        return gridId is { } id && await grids.FindAsync(scope, id, ct) is { } grid ? grid.WidestWindowMinutes : 0;
    }

    private static SeriesDiffDto DiffOf(IReadOnlyList<SeriesChange> changes)
    {
        List<SeriesRefDto> Of(SeriesChangeKind kind) =>
            [.. changes.Where(c => c.Kind == kind).OrderBy(c => c.SectionId).ThenBy(c => c.Ordinal).Select(c => new SeriesRefDto(c.SectionId, c.Ordinal))];

        return new SeriesDiffDto(Of(SeriesChangeKind.Kept), Of(SeriesChangeKind.Updated), Of(SeriesChangeKind.Added), Of(SeriesChangeKind.Removed));
    }
}
