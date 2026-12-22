using System.Text.Json;
using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.Http;
using Genesis.Api.Infrastructure.Idempotency;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Infrastructure.ProblemDetails;
using Genesis.Api.Modules.Academic.Domain;
using Genesis.Api.Modules.Academic.Persistence;
using Genesis.Api.Modules.Academic.Public;
using Genesis.Contracts;
using Genesis.Contracts.Academic;
using Microsoft.EntityFrameworkCore;

namespace Genesis.Api.Modules.Academic.Application;

/// <summary>One page of offerings with the entity tag of that page.</summary>
/// <param name="Page">The offerings and the cursor of the next page.</param>
/// <param name="ETag">The tag of the query and of every offering on the page.</param>
internal sealed record OfferingsView(Page<OfferingDto> Page, string ETag);

/// <summary>The components of an offering with the entity tag of the collection.</summary>
/// <param name="Components">The components with their sections and series.</param>
/// <param name="ETag">The tag of the offering's components, sections and series.</param>
internal sealed record ComponentsView(IReadOnlyList<ComponentDto> Components, string ETag);

/// <summary>The parameters of an offering search, as the request names them.</summary>
/// <param name="Semester">Only the offerings of this semester.</param>
/// <param name="Faculty">Only the offerings this faculty initiates.</param>
/// <param name="Program">Only the offerings of courses of this program.</param>
/// <param name="Status">Only this status: <c>draft</c>, <c>ready</c> or <c>cancelled</c>.</param>
/// <param name="Joint">Only joint (true) or only not joint (false) offerings.</param>
/// <param name="Cursor">The cursor of the page to read.</param>
/// <param name="Limit">Items per page.</param>
internal sealed record OfferingQuery(Guid? Semester, Guid? Faculty, Guid? Program, string? Status, bool? Joint, string? Cursor, int? Limit);

/// <summary>
/// The offerings behind the endpoints (D-18, D-19): the administrator and the general secretariat read every offering, a faculty
/// secretariat or dean office those its faculty initiates or whose audience includes a program of its faculty; the secretariat of the
/// initiating faculty writes them. Each write opens its own unit of work and hands the rules to <see cref="OfferingGenerator"/> and
/// <see cref="SeriesDerivationService"/>, so the API and the import apply the same ones. Offerings are operational data and are
/// not cached (D-44).
/// </summary>
internal sealed class Offerings(
    AcademicWriter writer,
    AcademicReadScope readScope,
    ICallerContext caller,
    AcademicAccess access,
    OfferingGenerator generator,
    OfferingService service,
    IIdempotencyStore idempotency,
    CapacityWarnings capacity)
{
    private static readonly string[] GlobalReaders = [AppRoles.Admin, AppRoles.GeneralSecretariat];

    /// <summary>One offering with its entity tag, or 404 when it does not exist or is not the caller's to read.</summary>
    public async Task<AcademicResult<OfferingInfo>> GetAsync(Guid id, CancellationToken ct)
    {
        var visible = await VisibleFacultiesAsync(ct);
        var found = await readScope.ReadAsync(
            async scope =>
            {
                await using var db = scope.CreateDbContext<AcademicDbContext>();
                return await IsVisibleAsync(db, id, visible, ct) ? await service.GetAsync(scope, id, ct) : null;
            },
            ct);
        return found is null ? AcademicValidation.NotFound<OfferingInfo>("offering") : AcademicResult.Success(found);
    }

    /// <summary>One page of the offerings the caller may read, ordered by course code. A parameter that is not valid, or a cursor this API did not issue, is 400.</summary>
    public async Task<AcademicResult<OfferingsView>> ListAsync(OfferingQuery query, string queryString, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);

        var limit = query.Limit ?? PageCursor.DefaultLimit;
        if (limit is < 1 or > PageCursor.MaxLimit)
        {
            return Malformed<OfferingsView>("limit must be from 1 to " + PageCursor.MaxLimit + ".");
        }

        if (query.Status is not null && !OfferingStatuses.All.Contains(query.Status, StringComparer.Ordinal))
        {
            return Malformed<OfferingsView>("status is one of " + string.Join(", ", OfferingStatuses.All) + ".");
        }

        OfferingCursor? after = null;
        if (!string.IsNullOrEmpty(query.Cursor))
        {
            if (!PageCursor.TryDecodeKeys(query.Cursor, out var keys) || OfferingCursor.From(keys) is not { } cursor)
            {
                return Malformed<OfferingsView>("The cursor is not one this API issued for this list.");
            }

            after = cursor;
        }

        var visible = await VisibleFacultiesAsync(ct);
        var rows = await readScope.ReadAsync(scope => SearchAsync(scope, query, after, visible, limit + 1, ct), ct);
        var hasMore = rows.Count > limit;
        var page = rows.Take(limit).Select(r => OfferingViews.ToInfo(r.Offering, r.Course, r.Joint)).ToList();
        var next = hasMore ? OfferingCursor.Encode(page[^1].Offering) : null;
        var tag = AcademicViews.CollectionTag("offerings?" + queryString, page.Select(OfferingViews.ListTag).Append("next:" + next));
        return AcademicResult.Success(new OfferingsView(new Page<OfferingDto>([.. page.Select(p => p.Offering)], next, hasMore), tag));
    }

    /// <summary>The components of an offering the caller may read, with their sections and series; 404 otherwise.</summary>
    public async Task<AcademicResult<ComponentsView>> ComponentsAsync(Guid offeringId, CancellationToken ct)
    {
        var visible = await VisibleFacultiesAsync(ct);
        var view = await readScope.ReadAsync(
            async scope =>
            {
                await using var db = scope.CreateDbContext<AcademicDbContext>();
                return await IsVisibleAsync(db, offeringId, visible, ct) ? await LoadComponentsAsync(scope, db, capacity, offeringId, ct) : null;
            },
            ct);
        return view is null ? AcademicValidation.NotFound<ComponentsView>("offering") : AcademicResult.Success(view);
    }

    /// <summary>Offers one course of a program the caller manages; a course already offered in the semester is 409.</summary>
    public Task<AcademicResult<OfferingInfo>> CreateAsync(OfferingCreate? body, CancellationToken ct) =>
        writer.RunAsync(
            async scope =>
            {
                var created = await generator.CreateAsync(scope, body!, ct);
                return created.IsSuccess ? AcademicResult.Success(await ReadAsync(scope, created.Value.Id, ct)) : created.FailureAs<OfferingInfo>();
            },
            ct);

    /// <summary>
    /// Changes the status or the delivery period of an offering; a new period derives the series of every component again. Needs
    /// the offering's entity tag in <c>If-Match</c> (428 absent, 412 stale).
    /// </summary>
    public Task<AcademicResult<OfferingInfo>> PatchAsync(Guid id, OfferingPatch? patch, HttpRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        return writer.RunAsync(scope => PatchAsync(scope, id, patch, request, ct), ct);
    }

    /// <summary>
    /// Generates the offerings of a semester from the curricula. When the request carries an <c>Idempotency-Key</c>, the response is
    /// stored in the same transaction as the offerings, so a retry gets the same response and writes nothing.
    /// </summary>
    public Task<AcademicResult<OfferingGenerationResultDto>> GenerateAsync(OfferingGenerationRequest? body, IdempotencyContext? idempotent, CancellationToken ct) =>
        writer.RunAsync(
            async scope =>
            {
                var result = await service.GenerateAsync(scope, body!, ct);
                if (result.IsSuccess && idempotent is not null)
                {
                    await idempotency.CompleteAsync(scope, idempotent, StatusCodes.Status200OK, result.Value, null, ct);
                }

                return result;
            },
            ct);

    private async Task<AcademicResult<OfferingInfo>> PatchAsync(IUnitOfWorkScope scope, Guid id, OfferingPatch? patch, HttpRequest request, CancellationToken ct)
    {
        await using var db = scope.CreateDbContext<AcademicDbContext>();
        var offering = await db.Offerings.FirstOrDefaultAsync(o => o.Id == id, ct);
        if (offering is null)
        {
            return AcademicValidation.NotFound<OfferingInfo>("offering");
        }

        if (await access.RequireManageAsync(offering.InitiatingFacultyId, ct) is { } forbidden)
        {
            return AcademicResult.Failed<OfferingInfo>(forbidden);
        }

        var course = await db.Courses.AsNoTracking().FirstAsync(c => c.Id == offering.CourseId, ct);
        if (AcademicPreconditions.Check(request, OfferingViews.ToInfo(offering, course, false).ETag) is { } refused)
        {
            return AcademicResult.Failed<OfferingInfo>(refused);
        }

        if (patch is null)
        {
            return AcademicValidation.InvalidResult<OfferingInfo>(new() { ["body"] = ["A change is required."] }, "The offering is not valid.");
        }

        var begun = await generator.BeginAsync(scope, offering.SemesterId, ct);
        if (!begun.IsSuccess)
        {
            return begun.FailureAs<OfferingInfo>();
        }

        var errors = new Dictionary<string, string[]>();
        if (patch.Status is not null)
        {
            AcademicValidation.OneOf(patch.Status, OfferingStatuses.All, "status", errors);
        }

        if (patch.Status is { } status && errors.Count == 0 && !OfferingStatuses.CanMove(offering.Status, status))
        {
            return AcademicResult.Failed<OfferingInfo>(
                StatusCodes.Status409Conflict,
                ErrorCodes.AcademicOfferingInvalidTransition,
                $"An offering that is {offering.Status} cannot become {status}: a draft becomes ready or cancelled, a ready one cancelled, and a cancelled one stays cancelled.",
                new Dictionary<string, string[]> { ["status"] = [$"{offering.Status} cannot become {status}."] });
        }

        var periodChanged = patch.DeliveryPeriodId is { } period && period != offering.DeliveryPeriodId;
        if (patch.DeliveryPeriodId is { } wanted && begun.Value.Calendar.PeriodMask(wanted).IsEmpty)
        {
            errors["deliveryPeriodId"] = ["The semester has no such delivery period."];
        }

        if (errors.Count > 0)
        {
            return AcademicValidation.InvalidResult<OfferingInfo>(errors, "The offering is not valid.");
        }

        try
        {
            offering.Status = patch.Status ?? offering.Status;
            offering.DeliveryPeriodId = patch.DeliveryPeriodId ?? offering.DeliveryPeriodId;
            await db.SaveChangesAsync(ct);

            if (periodChanged)
            {
                // The calendar the request already read gives the new period's weeks; every component is derived in one write.
                var components = await db.Components.AsNoTracking().Where(c => c.OfferingId == id).ToListAsync(ct);
                var derived = await SeriesDerivationService.DeriveAsync(scope, components, begun.Value.Calendar.PeriodMask(offering.DeliveryPeriodId), ct);
                if (!derived.IsSuccess)
                {
                    return derived.FailureAs<OfferingInfo>();
                }
            }

            return AcademicResult.Success(await ReadAsync(scope, id, ct));
        }
        catch (Exception exception) when (exception is not OperationCanceledException
            && PostgresErrors.Unwrap(exception) is { SqlState: "23514", ConstraintName: "placement_mask_in_period" })
        {
            // The database's period guard (CR-A-01): a placement of the offering's series has weeks outside the new period.
            return AcademicResult.Failed<OfferingInfo>(
                StatusCodes.Status409Conflict,
                ErrorCodes.AcademicSeriesRegenerationConflict,
                "mask_outside_period: a placement of the offering has weeks outside the new delivery period; move it first.",
                new Dictionary<string, string[]> { ["deliveryPeriodId"] = ["A placement of the offering has weeks outside this delivery period."] });
        }
        catch (Exception exception) when (exception is not OperationCanceledException && AcademicErrors.Translate<OfferingInfo>(exception) is { } failure)
        {
            return failure;
        }
    }

    private async Task<OfferingInfo> ReadAsync(IUnitOfWorkScope scope, Guid id, CancellationToken ct) =>
        await service.GetAsync(scope, id, ct) ?? throw new InvalidOperationException("The offering that was just written cannot be read.");

    private static async Task<List<OfferingRow>> SearchAsync(
        IUnitOfWorkScope scope,
        OfferingQuery query,
        OfferingCursor? after,
        IReadOnlyList<Guid>? visible,
        int take,
        CancellationToken ct)
    {
        await using var db = scope.CreateDbContext<AcademicDbContext>();
        var offerings = db.Offerings.AsNoTracking().AsQueryable();
        if (visible is not null)
        {
            // An offering is also the business of a faculty whose program has a group in its audience.
            offerings = offerings.Where(o => visible.Contains(o.InitiatingFacultyId)
                || db.Audiences.Any(a => a.OfferingId == o.Id
                    && db.Groups.Any(g => g.Id == a.StudentGroupId && db.Programs.Any(p => p.Id == g.ProgramId && visible.Contains(p.FacultyId)))));
        }

        if (query.Semester is { } semester)
        {
            offerings = offerings.Where(o => o.SemesterId == semester);
        }

        if (query.Faculty is { } faculty)
        {
            offerings = offerings.Where(o => o.InitiatingFacultyId == faculty);
        }

        if (query.Status is { } status)
        {
            offerings = offerings.Where(o => o.Status == status);
        }

        if (query.Joint is { } joint)
        {
            offerings = offerings.Where(o => db.Audiences.Any(a => a.OfferingId == o.Id && a.JointType != "none") == joint);
        }

        var rows = offerings.Join(db.Courses.AsNoTracking(), o => o.CourseId, c => c.Id, (o, c) => new { Offering = o, Course = c });
        if (query.Program is { } program)
        {
            rows = rows.Where(r => r.Course.OwnerProgramId == program);
        }

        if (after is { } cursor)
        {
            var (code, id) = (cursor.Code, cursor.Id);
            rows = rows.Where(r => r.Course.Code.CompareTo(code) > 0 || (r.Course.Code == code && r.Offering.Id.CompareTo(id) > 0));
        }

        return await rows
            .OrderBy(r => r.Course.Code)
            .ThenBy(r => r.Offering.Id)
            .Take(take)
            .Select(r => new OfferingRow(r.Offering, r.Course, db.Audiences.Any(a => a.OfferingId == r.Offering.Id && a.JointType != "none")))
            .ToListAsync(ct);
    }

    private static async Task<bool> IsVisibleAsync(AcademicDbContext db, Guid offeringId, IReadOnlyList<Guid>? visible, CancellationToken ct) =>
        visible is null
            ? await db.Offerings.AnyAsync(o => o.Id == offeringId, ct)
            : await db.Offerings.AnyAsync(
                o => o.Id == offeringId
                    && (visible.Contains(o.InitiatingFacultyId)
                        || db.Audiences.Any(a => a.OfferingId == o.Id
                            && db.Groups.Any(g => g.Id == a.StudentGroupId && db.Programs.Any(p => p.Id == g.ProgramId && visible.Contains(p.FacultyId))))),
                ct);

    /// <summary>Whether the caller may read the offering: its initiating faculty or a faculty of its audience belongs to the caller, or the caller reads every faculty.</summary>
    internal async Task<bool> CanReadAsync(AcademicDbContext db, Guid offeringId, CancellationToken ct) =>
        await IsVisibleAsync(db, offeringId, await VisibleFacultiesAsync(ct), ct);

    /// <summary>
    /// The components of an offering with their sections (groups, teachers, warnings) and series, and the entity tag of the
    /// collection. The tag changes with any of them, and with the largest room a section is compared with.
    /// </summary>
    internal static async Task<ComponentsView> LoadComponentsAsync(IUnitOfWorkScope scope, AcademicDbContext db, CapacityWarnings capacity, Guid offeringId, CancellationToken ct)
    {
        var components = (await db.Components.AsNoTracking().Where(c => c.OfferingId == offeringId).ToListAsync(ct))
            .OrderBy(c => NominalHours.ActivityTypes.ToList().IndexOf(c.ActivityType))
            .ToList();
        var componentIds = components.Select(c => c.Id).ToList();
        var sections = await db.Sections.AsNoTracking().Where(s => componentIds.Contains(s.ComponentId)).OrderBy(s => s.Label).ToListAsync(ct);
        var sectionIds = sections.Select(s => s.Id).ToList();
        var groups = (await db.SectionGroups.AsNoTracking().Where(g => sectionIds.Contains(g.SectionId)).ToListAsync(ct)).ToLookup(g => g.SectionId, g => g.StudentGroupId);
        var series = (await db.Series.AsNoTracking().Where(s => sectionIds.Contains(s.SectionId) && s.RetiredAt == null).ToListAsync(ct)).ToLookup(s => s.SectionId);
        var teacherRows = (await db.SectionTeachers.AsNoTracking().Where(t => sectionIds.Contains(t.SectionId)).ToListAsync(ct)).ToLookup(t => t.SectionId);
        var names = await TeacherAffiliations.LoadAsync(db, [.. teacherRows.SelectMany(g => g).Select(t => t.TeacherId).Distinct()], ct);

        var tags = new List<string>();
        var dtos = new List<ComponentDto>();
        foreach (var component in components)
        {
            var sectionDtos = new List<SectionDto>();
            var custom = false;
            var componentSections = sections.Where(s => s.ComponentId == component.Id).ToList();
            var warnings = await capacity.ForSectionsAsync(scope, component, componentSections, ct);
            foreach (var section in componentSections)
            {
                var groupIds = groups[section.Id].OrderBy(g => g).ToList();
                var seriesDtos = series[section.Id].OrderBy(s => s.Ordinal).Select(ToDto).ToList();
                var teacherDtos = teacherRows[section.Id]
                    .OrderBy(t => t.Role, StringComparer.Ordinal)
                    .ThenBy(t => names.TryGetValue(t.TeacherId, out var known) ? known.FullName : string.Empty, StringComparer.Ordinal)
                    .ThenBy(t => t.TeacherId)
                    .Select(t => new SectionTeacherDto(t.TeacherId, names.TryGetValue(t.TeacherId, out var known) ? known.FullName : string.Empty, t.Role))
                    .ToList();
                var sectionWarnings = warnings.TryGetValue(section.Id, out var found) ? found : [];
                custom |= seriesDtos.Any(s => s.Pattern == SeriesPatterns.Custom);
                tags.Add(ConcurrencyHeaders.ForRow(section.Id, section.Version) + ":" + string.Join(',', groupIds));
                tags.AddRange(series[section.Id].OrderBy(s => s.Ordinal).Select(s => ConcurrencyHeaders.ForRow(s.Id, s.Version)));
                tags.AddRange(teacherDtos.Select(t => $"teacher:{section.Id:N}:{t.TeacherId:N}:{t.Role}:{t.FullName}"));
                tags.AddRange(sectionWarnings.Select(w => $"warning:{section.Id:N}:{w.Code}:{w.Data.GetRawText()}"));
                sectionDtos.Add(new SectionDto(section.Id, component.Id, section.Label, section.ExpectedSize, section.SchedulingFacultyId, groupIds, teacherDtos, seriesDtos, sectionWarnings));
            }

            tags.Add(ConcurrencyHeaders.ForRow(component.Id, component.Version));
            dtos.Add(new ComponentDto(
                component.Id,
                component.OfferingId,
                component.ActivityType,
                component.TotalSessions,
                component.SessionMinutes,
                component.AudienceLevel,
                component.RoomTypes,
                JsonElement.Parse(component.RequiredFeaturesJson),
                component.RecurrencePolicy,
                component.CustomWeekMask?.ToInt64(),
                component.Parity,
                component.RecurrencePolicy == RecurrencePolicies.Derived && custom,
                sectionDtos));
        }

        return new ComponentsView(dtos, AcademicViews.CollectionTag($"components:{offeringId:N}", tags));
    }

    private static SeriesDto ToDto(MeetingSeries series) =>
        new(
            series.Id,
            series.Ordinal,
            series.WeekPattern,
            series.Parity,
            series.FixedWeekMask?.ToInt64(),
            series.FixedWeekMask is { } mask ? [.. mask.Weeks()] : [],
            series.DurationMinutes);

    // Null: every faculty. Otherwise the faculties whose offerings the caller reads.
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

    private static AcademicResult<T> Malformed<T>(string detail) =>
        AcademicResult.Failed<T>(StatusCodes.Status400BadRequest, ErrorCodes.MalformedRequest, detail);

    private sealed record OfferingRow(Domain.CourseOffering Offering, Domain.Course Course, bool Joint);

    private readonly record struct OfferingCursor(string Code, Guid Id)
    {
        public static OfferingCursor? From(IReadOnlyList<CursorKey> keys) =>
            keys is [{ Kind: CursorKind.Text } code, { Kind: CursorKind.Id } id] ? new OfferingCursor(code.Text!, id.Id) : null;

        public static string Encode(OfferingDto last) => PageCursor.EncodeKeys([CursorKey.OfText(last.CourseCode), CursorKey.OfId(last.Id)]);
    }
}
