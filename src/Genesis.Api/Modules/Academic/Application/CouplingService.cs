using System.Globalization;
using System.Text.Json;
using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Infrastructure.ProblemDetails;
using Genesis.Api.Modules.Academic.Domain;
using Genesis.Api.Modules.Academic.Persistence;
using Genesis.Api.Modules.Academic.Public;
using Genesis.Api.Modules.Audit.Public;
using Genesis.Contracts.Academic;
using Microsoft.EntityFrameworkCore;

namespace Genesis.Api.Modules.Academic.Application;

/// <summary>
/// The audience of an offering and the agreement protocol of its cross-faculty groups (<see cref="ICouplingService"/>), run in the
/// caller's transaction. The faculty that offers the course proposes groups of other faculties; only the faculty of a group's
/// programme decides on it, once, from <c>proposed</c> (D-23, D-24). It holds no unit of work and commits nothing.
/// </summary>
internal sealed class CouplingService(
    AcademicAccess access,
    IGroupHierarchy groups,
    OfferingGenerator generator,
    CapacityWarnings capacity,
    IAuditWriter audit,
    ICallerContext caller,
    TimeProvider time) : ICouplingService
{
    /// <summary>The longest reason or comment a receiving faculty writes.</summary>
    public const int MaxTextLength = 1000;

    /// <summary>The most groups an audience names.</summary>
    public const int MaxAudience = 200;

    private const string Proposed = "proposed";
    private const string Accepted = "accepted";
    private const string Rejected = "rejected";
    private const string CrossFaculty = "cross_faculty";
    private const string IntraFaculty = "intra_faculty";
    private const string Outgoing = "outgoing";
    private const string Incoming = "incoming";

    private static readonly string[] GlobalReaders = [AppRoles.Admin, AppRoles.GeneralSecretariat];
    private static readonly string[] Statuses = [Proposed, Accepted, Rejected];
    private static readonly string[] Directions = [Outgoing, Incoming];

    /// <inheritdoc />
    public async Task<AudienceInfo?> GetAudienceAsync(IUnitOfWorkScope scope, Guid offeringId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);

        await using var db = scope.CreateDbContext<AcademicDbContext>();
        return await db.Offerings.AsNoTracking().AnyAsync(o => o.Id == offeringId, ct) ? await LoadAsync(scope, db, offeringId, ct) : null;
    }

    /// <inheritdoc />
    public async Task<AcademicResult<AudienceInfo>> ReplaceAudienceAsync(
        IUnitOfWorkScope scope,
        Guid offeringId,
        IReadOnlyList<AudienceInput>? audience,
        Func<string, AcademicFailure?>? precondition,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);

        await using var db = scope.CreateDbContext<AcademicDbContext>();
        var offering = await db.Offerings.AsNoTracking().FirstOrDefaultAsync(o => o.Id == offeringId, ct);
        if (offering is null)
        {
            return AcademicValidation.NotFound<AudienceInfo>("offering");
        }

        if (await access.RequireManageAsync(offering.InitiatingFacultyId, ct) is { } forbidden)
        {
            return AcademicResult.Failed<AudienceInfo>(forbidden);
        }

        // The tag is computed under the offering's lock, so a concurrent replace waits and then sees the tag this one leaves.
        await OfferingLock.LockAsync(db, offeringId, ct);
        if (precondition is not null)
        {
            await using var current = scope.CreateDbContext<AcademicDbContext>();
            if (precondition((await LoadAsync(scope, current, offeringId, ct)).ETag) is { } refused)
            {
                return AcademicResult.Failed<AudienceInfo>(refused);
            }
        }

        if (audience is null)
        {
            return AcademicValidation.InvalidResult<AudienceInfo>(new() { ["body"] = ["The audience is required."] }, "The audience is not valid.");
        }

        var begun = await generator.BeginAsync(scope, offering.SemesterId, ct);
        if (!begun.IsSuccess)
        {
            return begun.FailureAs<AudienceInfo>();
        }

        var wanted = await ResolveAsync(db, offering, begun.Value.Semester.AcademicYearId, audience, ct);
        if (!wanted.IsSuccess)
        {
            return wanted.FailureAs<AudienceInfo>();
        }

        var existing = await db.Audiences.Where(a => a.OfferingId == offeringId).ToListAsync(ct);
        var removed = existing.Where(a => wanted.Value.All(w => w.GroupId != a.StudentGroupId)).ToList();
        if (removed.Any(a => a.IsPrimary))
        {
            return AcademicValidation.InvalidResult<AudienceInfo>(
                new() { ["audience"] = ["The groups of the programme that owns the course stay in the audience."] },
                "The audience is not valid.");
        }

        var userId = scope.Context.UserId;
        var now = time.GetUtcNow();
        var changes = new List<(string Action, OfferingAudience Row, string? OldStatus, string? OldComment)>();
        foreach (var group in wanted.Value)
        {
            var current = existing.FirstOrDefault(a => a.StudentGroupId == group.GroupId);
            if (current is null)
            {
                var row = new OfferingAudience(offeringId, group.GroupId, false)
                {
                    JointType = group.JointType,
                    Status = group.JointType == CrossFaculty ? Proposed : Accepted,
                    RequestedBy = group.JointType == CrossFaculty ? userId : null,
                    CreatedBy = userId,
                };
                db.Audiences.Add(row);
                changes.Add(("create", row, null, null));
            }
            else if (current.Status == Rejected)
            {
                // Negotiating again: the proposal starts over and the old reason stays only in the audit trail.
                changes.Add(("update", current, current.Status, current.Comment));
                current.Status = Proposed;
                current.Comment = null;
                current.AcceptedBy = null;
                current.DecidedAt = null;
                current.RequestedBy = userId;
            }
        }

        if (await SchedulingFacultyLostAsync(db, offering, existing, removed, ct) is { } lost)
        {
            return AcademicResult.Failed<AudienceInfo>(lost);
        }

        if (await GroupsLeftInSectionsAsync(db, offering, existing, removed, wanted.Value, ct) is { } held)
        {
            return AcademicResult.Failed<AudienceInfo>(held);
        }

        foreach (var gone in removed)
        {
            changes.Add(("delete", gone, gone.Status, gone.Comment));
        }

        db.Audiences.RemoveRange(removed);
        await db.SaveChangesAsync(ct);

        // P09 §6.2: CouplingRequested is emitted here from phase 14 (outbox) for every row that entered or returned as proposed; D-25.
        foreach (var (action, row, oldStatus, oldComment) in changes)
        {
            await WriteAuditAsync(scope, offering, action, row, oldStatus, oldComment, action == "delete" ? null : row.Status, action == "delete" ? null : row.Comment, null, ct);
        }

        await using var read = scope.CreateDbContext<AcademicDbContext>();
        return AcademicResult.Success(await LoadAsync(scope, read, offeringId, ct));
    }

    /// <inheritdoc />
    public Task<AcademicResult<AudienceDto>> AcceptAsync(IUnitOfWorkScope scope, Guid offeringId, Guid groupId, CancellationToken ct) =>
        DecideAsync(scope, offeringId, groupId, Accepted, null, ct);

    /// <inheritdoc />
    public Task<AcademicResult<AudienceDto>> RejectAsync(IUnitOfWorkScope scope, Guid offeringId, Guid groupId, string? reason, CancellationToken ct) =>
        DecideAsync(scope, offeringId, groupId, Rejected, reason, ct);

    /// <inheritdoc />
    public Task<AcademicResult<AudienceDto>> CommentAsync(IUnitOfWorkScope scope, Guid offeringId, Guid groupId, string? comment, CancellationToken ct) =>
        DecideAsync(scope, offeringId, groupId, null, comment, ct);

    /// <inheritdoc />
    public async Task<AcademicResult<CouplingListInfo>> ListAsync(IUnitOfWorkScope scope, CouplingQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(query);

        if (query.Status is not null && !Statuses.Contains(query.Status, StringComparer.Ordinal))
        {
            return Malformed<CouplingListInfo>("status is one of " + string.Join(", ", Statuses) + ".");
        }

        if (query.Direction is not null && !Directions.Contains(query.Direction, StringComparer.Ordinal))
        {
            return Malformed<CouplingListInfo>("direction is one of " + string.Join(", ", Directions) + ".");
        }

        var everything = await caller.IsInAnyRoleAsync(GlobalReaders, ct);
        IReadOnlyList<Guid> mine = everything ? [] : [.. (await caller.FacultyIdsForAsync(AppRoles.FacultySecretariat, ct)).Distinct().Order()];

        await using var db = scope.CreateDbContext<AcademicDbContext>();
        var rows = from a in db.Audiences.AsNoTracking()
                   where a.JointType == CrossFaculty
                   join o in db.Offerings.AsNoTracking() on a.OfferingId equals o.Id
                   join c in db.Courses.AsNoTracking() on o.CourseId equals c.Id
                   join g in db.Groups.AsNoTracking() on a.StudentGroupId equals g.Id
                   join p in db.Programs.AsNoTracking() on g.ProgramId equals p.Id
                   select new
                   {
                       Audience = a,
                       o.SemesterId,
                       o.InitiatingFacultyId,
                       CourseCode = c.Code,
                       CourseName = c.Name,
                       GroupCode = g.Code,
                       ReceivingFacultyId = p.FacultyId,
                       UpdatedAt = EF.Property<DateTimeOffset>(a, "UpdatedAt"),
                   };
        if (!everything)
        {
            rows = (query.Direction ?? string.Empty) switch
            {
                Outgoing => rows.Where(r => mine.Contains(r.InitiatingFacultyId)),
                Incoming => rows.Where(r => mine.Contains(r.ReceivingFacultyId)),
                _ => rows.Where(r => mine.Contains(r.InitiatingFacultyId) || mine.Contains(r.ReceivingFacultyId)),
            };
        }

        if (query.Semester is { } semester)
        {
            rows = rows.Where(r => r.SemesterId == semester);
        }

        if (query.Status is { } status)
        {
            rows = rows.Where(r => r.Audience.Status == status);
        }

        var found = await rows.OrderBy(r => r.CourseCode).ThenBy(r => r.GroupCode).ThenBy(r => r.Audience.OfferingId).ToListAsync(ct);
        var dtos = found.Select(r => new CouplingDto(
            r.Audience.OfferingId,
            r.SemesterId,
            r.CourseCode,
            r.CourseName,
            r.InitiatingFacultyId,
            r.Audience.StudentGroupId,
            r.GroupCode,
            r.ReceivingFacultyId,
            r.Audience.Status,
            r.Audience.RequestedBy,
            r.Audience.AcceptedBy,
            r.Audience.DecidedAt,
            r.Audience.Comment)).ToList();

        // The tag is for what this caller sees: the same query by another faculty is another list.
        var visibility = everything ? "all" : string.Join(',', mine.Select(f => f.ToString("N", CultureInfo.InvariantCulture)));
        var scopeTag = string.Create(
            CultureInfo.InvariantCulture,
            $"couplings:{visibility}:{query.Semester:N}:{query.Status}:{query.Direction}");
        var tags = found.Select(r => string.Create(
            CultureInfo.InvariantCulture,
            $"{r.Audience.OfferingId:N}:{r.Audience.StudentGroupId:N}:{r.Audience.Status}:{r.UpdatedAt.UtcTicks}"));
        return AcademicResult.Success(new CouplingListInfo(dtos, AcademicViews.CollectionTag(scopeTag, tags)));
    }

    // Accept (status Accepted), reject (status Rejected, the text is the reason) or comment (no status, the text is the comment).
    private async Task<AcademicResult<AudienceDto>> DecideAsync(IUnitOfWorkScope scope, Guid offeringId, Guid groupId, string? decision, string? text, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);

        await using var db = scope.CreateDbContext<AcademicDbContext>();
        var offering = await db.Offerings.AsNoTracking().FirstOrDefaultAsync(o => o.Id == offeringId, ct);
        var row = offering is null ? null : await db.Audiences.AsNoTracking().FirstOrDefaultAsync(a => a.OfferingId == offeringId && a.StudentGroupId == groupId, ct);
        if (offering is null || row is null)
        {
            return AcademicValidation.NotFound<AudienceDto>(offering is null ? "offering" : "audience group");
        }

        // Only the faculty of the group's programme decides; the faculty that proposed it, and any third faculty, are refused.
        var receiving = await groups.ProgramFacultyOfGroupAsync(scope, groupId, ct) ?? throw new InvalidOperationException("The group of an audience row cannot be read.");
        if (await access.RequireManageAsync(receiving, ct) is { } forbidden)
        {
            return AcademicResult.Failed<AudienceDto>(forbidden);
        }

        var cleaned = text?.Trim();
        if (decision != Accepted && string.IsNullOrEmpty(cleaned))
        {
            return decision == Rejected
                ? AcademicResult.Failed<AudienceDto>(
                    StatusCodes.Status422UnprocessableEntity,
                    ErrorCodes.AcademicCouplingReasonRequired,
                    "A rejection needs a reason.",
                    new Dictionary<string, string[]> { ["reason"] = ["Say why the group is refused."] })
                : AcademicValidation.InvalidResult<AudienceDto>(new() { ["comment"] = ["A comment is required."] }, "The comment is not valid.");
        }

        if (cleaned is not null && cleaned.Length > MaxTextLength)
        {
            var field = decision == Rejected ? "reason" : "comment";
            return AcademicValidation.InvalidResult<AudienceDto>(
                new() { [field] = [string.Create(CultureInfo.InvariantCulture, $"A value has at most {MaxTextLength} characters.")] },
                "The text is not valid.");
        }

        var begun = await generator.BeginAsync(scope, offering.SemesterId, ct);
        if (!begun.IsSuccess)
        {
            return begun.FailureAs<AudienceDto>();
        }

        var userId = scope.Context.UserId;
        var now = time.GetUtcNow();

        // The status in the filter makes the transition happen once, whatever a concurrent request does.
        var proposed = db.Audiences.Where(a => a.OfferingId == offeringId && a.StudentGroupId == groupId && a.Status == Proposed);
        var changed = decision switch
        {
            Accepted => await proposed.ExecuteUpdateAsync(
                set => set
                    .SetProperty(a => a.Status, Accepted)
                    .SetProperty(a => a.AcceptedBy, (Guid?)userId)
                    .SetProperty(a => a.DecidedAt, (DateTimeOffset?)now),
                ct),
            Rejected => await proposed.ExecuteUpdateAsync(
                set => set
                    .SetProperty(a => a.Status, Rejected)
                    .SetProperty(a => a.Comment, cleaned)
                    .SetProperty(a => a.DecidedAt, (DateTimeOffset?)now),
                ct),
            _ => await proposed.ExecuteUpdateAsync(set => set.SetProperty(a => a.Comment, cleaned), ct),
        };
        if (changed == 0)
        {
            return AcademicResult.Failed<AudienceDto>(
                StatusCodes.Status409Conflict,
                ErrorCodes.AcademicCouplingNotProposed,
                "Only a proposed group can be decided on or commented; this one is " + row.Status + ".");
        }

        // P09 §6.2: CouplingDecided is emitted here from phase 14 (outbox) for an acceptance or a rejection; D-25.
        await WriteAuditAsync(
            scope,
            offering,
            "update",
            row,
            row.Status,
            row.Comment,
            decision ?? row.Status,
            decision == Accepted ? row.Comment : cleaned,
            decision == Rejected ? cleaned : null,
            ct);

        await using var read = scope.CreateDbContext<AcademicDbContext>();
        var audience = await LoadAsync(scope, read, offeringId, ct);
        return AcademicResult.Success(audience.Audience.First(a => a.GroupId == groupId));
    }

    // The groups an audience request names, checked against the database, with the joint type each one gets.
    private static async Task<AcademicResult<IReadOnlyList<Wanted>>> ResolveAsync(
        AcademicDbContext db,
        CourseOffering offering,
        Guid academicYearId,
        IReadOnlyList<AudienceInput> audience,
        CancellationToken ct)
    {
        var errors = new Dictionary<string, string[]>();
        if (audience.Count is 0 or > MaxAudience)
        {
            errors["audience"] = [string.Create(CultureInfo.InvariantCulture, $"An audience has 1 to {MaxAudience} groups.")];
        }

        var seen = new HashSet<Guid>();
        for (var i = 0; i < audience.Count; i++)
        {
            if (audience[i] is null)
            {
                errors[string.Create(CultureInfo.InvariantCulture, $"audience[{i}]")] = ["A group is required."];
            }
            else if (!seen.Add(audience[i].GroupId))
            {
                errors[string.Create(CultureInfo.InvariantCulture, $"audience[{i}].groupId")] = ["The group is named twice."];
            }
        }

        if (errors.Count > 0)
        {
            return AcademicValidation.InvalidResult<IReadOnlyList<Wanted>>(errors, "The audience is not valid.");
        }

        var ownerProgram = await db.Courses.AsNoTracking().Where(c => c.Id == offering.CourseId).Select(c => c.OwnerProgramId).FirstAsync(ct);
        var ids = seen.ToList();
        var known = await (
            from g in db.Groups.AsNoTracking()
            where ids.Contains(g.Id)
            join p in db.Programs.AsNoTracking() on g.ProgramId equals p.Id
            select new { g.Id, g.ProgramId, g.AcademicYearId, p.FacultyId })
            .ToDictionaryAsync(g => g.Id, ct);

        var wanted = new List<Wanted>();
        for (var i = 0; i < audience.Count; i++)
        {
            var at = string.Create(CultureInfo.InvariantCulture, $"audience[{i}].groupId");
            if (!known.TryGetValue(audience[i].GroupId, out var group))
            {
                errors[at] = ["The student group does not exist."];
            }
            else if (group.AcademicYearId != academicYearId)
            {
                errors[at] = ["The student group belongs to another academic year than the semester."];
            }
            else
            {
                wanted.Add(new Wanted(group.Id, group.FacultyId, JointTypeOf(offering.InitiatingFacultyId, ownerProgram, group.FacultyId, group.ProgramId)));
            }
        }

        return errors.Count > 0
            ? AcademicValidation.InvalidResult<IReadOnlyList<Wanted>>(errors, "The audience is not valid.")
            : AcademicResult.Success<IReadOnlyList<Wanted>>(wanted);
    }

    private static string JointTypeOf(Guid initiatingFaculty, Guid ownerProgram, Guid groupFaculty, Guid groupProgram) =>
        groupFaculty != initiatingFaculty ? CrossFaculty : groupProgram != ownerProgram ? IntraFaculty : JointTypes.None;

    // A section scheduled by a faculty that the audience no longer brings in cannot be left behind: the faculties that may schedule are the initiating one and those of the accepted groups.
    private static async Task<AcademicFailure?> SchedulingFacultyLostAsync(
        AcademicDbContext db,
        CourseOffering offering,
        IReadOnlyList<OfferingAudience> existing,
        IReadOnlyList<OfferingAudience> removed,
        CancellationToken ct)
    {
        var scheduling = await (
            from s in db.Sections.AsNoTracking()
            join c in db.Components.AsNoTracking() on s.ComponentId equals c.Id
            where c.OfferingId == offering.Id && s.SchedulingFacultyId != offering.InitiatingFacultyId
            select new { s.Label, s.SchedulingFacultyId })
            .ToListAsync(ct);
        if (scheduling.Count == 0)
        {
            return null;
        }

        var groupFaculty = await (
            from g in db.Groups.AsNoTracking()
            where existing.Select(a => a.StudentGroupId).Contains(g.Id)
            join p in db.Programs.AsNoTracking() on g.ProgramId equals p.Id
            select new { g.Id, p.FacultyId })
            .ToDictionaryAsync(g => g.Id, g => g.FacultyId, ct);
        var removedIds = removed.Select(a => a.StudentGroupId).ToHashSet();
        var stays = existing.Where(a => a.Status == Accepted && !removedIds.Contains(a.StudentGroupId)).Select(a => groupFaculty[a.StudentGroupId]);
        var allowed = stays.Append(offering.InitiatingFacultyId).ToHashSet();
        var lost = scheduling.Where(s => !allowed.Contains(s.SchedulingFacultyId)).Select(s => s.Label).Order(StringComparer.Ordinal).ToList();
        return lost.Count == 0
            ? null
            : new AcademicFailure(
                StatusCodes.Status422UnprocessableEntity,
                ErrorCodes.AcademicSectionSchedulingFacultyInvalid,
                "A section is scheduled by a faculty that the audience would no longer bring in; change the scheduling faculty of the section first.",
                new Dictionary<string, string[]> { ["audience"] = [.. lost.Select(l => $"Section {l} is scheduled by a faculty of a group that would leave the audience.")] });
    }

    // INV-06: a group that leaves the audience cannot stay in a section of the offering, nor can a group below it, unless another
    // audience group that stays accepted still covers it. The secretariat takes it out of the section first.
    private static async Task<AcademicFailure?> GroupsLeftInSectionsAsync(
        AcademicDbContext db,
        CourseOffering offering,
        List<OfferingAudience> existing,
        List<OfferingAudience> removed,
        IReadOnlyList<Wanted> wanted,
        CancellationToken ct)
    {
        if (removed.Count == 0)
        {
            return null;
        }

        var used = await (
            from sg in db.SectionGroups.AsNoTracking()
            join s in db.Sections.AsNoTracking() on sg.SectionId equals s.Id
            join c in db.Components.AsNoTracking() on s.ComponentId equals c.Id
            where c.OfferingId == offering.Id
            select new { s.Label, sg.StudentGroupId })
            .ToListAsync(ct);
        if (used.Count == 0)
        {
            return null;
        }

        var removedIds = removed.Select(a => a.StudentGroupId).ToHashSet();
        var staying = existing.Where(a => a.Status == Accepted && !removedIds.Contains(a.StudentGroupId)).Select(a => a.StudentGroupId)
            .Concat(wanted.Where(w => w.JointType != CrossFaculty).Select(w => w.GroupId))
            .ToHashSet();
        var usedIds = used.Select(u => u.StudentGroupId).Distinct().ToList();
        var programs = await db.Groups.AsNoTracking().Where(g => usedIds.Contains(g.Id)).Select(g => g.ProgramId).Distinct().ToListAsync(ct);
        var parents = await db.Groups.AsNoTracking()
            .Where(g => programs.Contains(g.ProgramId))
            .Select(g => new { g.Id, g.ParentId })
            .ToDictionaryAsync(g => g.Id, g => g.ParentId, ct);

        var held = used
            .Where(u =>
            {
                var chain = GroupTree.Ancestry(u.StudentGroupId, parents).ToList();
                return chain.Any(removedIds.Contains) && !chain.Any(staying.Contains);
            })
            .Select(u => u.Label)
            .Distinct()
            .Order(StringComparer.Ordinal)
            .ToList();
        return held.Count == 0
            ? null
            : new AcademicFailure(
                StatusCodes.Status409Conflict,
                ErrorCodes.AcademicAudienceGroupInSection,
                "A group that would leave the audience is still in a section of the offering; take it out of the section first.",
                new Dictionary<string, string[]> { ["audience"] = [.. held.Select(l => $"Section {l} holds a group that would leave the audience, or a group below it.")] });
    }

    private async Task<AudienceInfo> LoadAsync(IUnitOfWorkScope scope, AcademicDbContext db, Guid offeringId, CancellationToken ct)
    {
        var rows = await (
            from a in db.Audiences.AsNoTracking()
            where a.OfferingId == offeringId
            join g in db.Groups.AsNoTracking() on a.StudentGroupId equals g.Id
            join p in db.Programs.AsNoTracking() on g.ProgramId equals p.Id
            select new AudienceRow(a, g.Code, g.ProgramId, p.FacultyId, EF.Property<DateTimeOffset>(a, "UpdatedAt")))
            .ToListAsync(ct);

        // The warnings of a group are those of the sections it is part of: a section no room can hold is a problem of its groups.
        var components = await db.Components.AsNoTracking().Where(c => c.OfferingId == offeringId).ToListAsync(ct);
        var componentIds = components.Select(c => c.Id).ToList();
        var sections = await db.Sections.AsNoTracking().Where(s => componentIds.Contains(s.ComponentId)).OrderBy(s => s.Label).ThenBy(s => s.Id).ToListAsync(ct);
        var sectionIds = sections.Select(s => s.Id).ToList();
        var sectionGroups = await db.SectionGroups.AsNoTracking().Where(sg => sectionIds.Contains(sg.SectionId)).ToListAsync(ct);

        // A section is made of nodes of the group tree, usually below the year the audience names, so each node is walked up to the audience group that covers it.
        var programIds = rows.Select(r => r.ProgramId).Distinct().ToList();
        var tree = await db.Groups.AsNoTracking()
            .Where(g => programIds.Contains(g.ProgramId))
            .Select(g => new GroupNode(g.Id, g.ParentId, g.Kind, g.Size))
            .ToListAsync(ct);
        var parents = tree.ToDictionary(g => g.Id, g => g.ParentId);
        var sizes = GroupTreeRules.EffectiveSizes(tree).Effective;
        var audienceGroups = rows.Select(r => r.Audience.StudentGroupId).ToHashSet();
        var sectionsOfGroup = sectionGroups
            .SelectMany(sg => CoveringAudienceGroups(sg.StudentGroupId, parents, audienceGroups).Select(covering => (Covering: covering, sg.SectionId)))
            .ToLookup(x => x.Covering, x => x.SectionId);
        var bySection = new Dictionary<Guid, IReadOnlyList<WarningDto>>();
        var byUncoveredGroup = new Dictionary<Guid, List<WarningDto>>();
        foreach (var component in components)
        {
            var componentSections = sections.Where(s => s.ComponentId == component.Id).ToList();
            foreach (var (sectionId, warnings) in await capacity.ForSectionsAsync(scope, component, componentSections, ct))
            {
                bySection[sectionId] = warnings;
            }

            await ProjectUncoveredAsync(scope, component, componentSections, sectionGroups, rows, sectionsOfGroup, sizes, bySection, byUncoveredGroup, ct);
        }

        var order = sections.Select((s, i) => (s.Id, i)).ToDictionary(x => x.Id, x => x.i);
        var dtos = new List<AudienceDto>();
        var tags = new List<string>();
        foreach (var row in rows.OrderByDescending(r => r.Audience.IsPrimary).ThenBy(r => r.GroupCode, StringComparer.Ordinal))
        {
            IReadOnlyList<WarningDto> warnings = row.Audience.Status == Rejected
                ? []
                :
                [
                    .. sectionsOfGroup[row.Audience.StudentGroupId].Distinct().Where(bySection.ContainsKey).OrderBy(s => order[s]).SelectMany(s => bySection[s]),
                    .. byUncoveredGroup.GetValueOrDefault(row.Audience.StudentGroupId) ?? [],
                ];
            var a = row.Audience;
            dtos.Add(new AudienceDto(a.StudentGroupId, row.GroupCode, row.ProgramId, row.FacultyId, a.IsPrimary, a.JointType, a.Status, a.RequestedBy, a.AcceptedBy, a.DecidedAt, a.Comment, warnings));
            tags.Add(string.Create(
                CultureInfo.InvariantCulture,
                $"{a.StudentGroupId:N}:{a.Status}:{a.JointType}:{a.IsPrimary}:{row.UpdatedAt.UtcTicks}:{string.Join(',', warnings.Select(w => w.Code + w.Data.GetRawText()))}"));
        }

        return new AudienceInfo(dtos, AcademicViews.CollectionTag($"audience:{offeringId:N}", tags));
    }

    // D-26 on the audience itself: a group that is in the audience (proposed or accepted) but in no section of a component yet still
    // takes seats in it. When the component has one section, the group joins that section, so the section's size with every such
    // group added is compared with the largest room, and the warning is shown on the section's groups and on the new ones; when the
    // component has several sections (or none), where the group goes is the secretariat's choice, so only a group that no room can
    // hold alone is reported. A rejected group takes no seats.
    private async Task ProjectUncoveredAsync(
        IUnitOfWorkScope scope,
        OfferingComponent component,
        List<ComponentSection> componentSections,
        List<SectionGroup> sectionGroups,
        List<AudienceRow> rows,
        ILookup<Guid, Guid> sectionsOfGroup,
        IReadOnlyDictionary<Guid, int> sizes,
        Dictionary<Guid, IReadOnlyList<WarningDto>> bySection,
        Dictionary<Guid, List<WarningDto>> byUncoveredGroup,
        CancellationToken ct)
    {
        var ids = componentSections.Select(s => s.Id).ToHashSet();
        var uncovered = rows
            .Where(r => r.Audience.Status != Rejected && !sectionsOfGroup[r.Audience.StudentGroupId].Any(ids.Contains))
            .OrderBy(r => r.GroupCode, StringComparer.Ordinal)
            .ToList();
        if (uncovered.Count == 0)
        {
            return;
        }

        var largest = await capacity.LargestAsync(scope, component, ct);
        void Add(Guid group, WarningDto warning)
        {
            if (!byUncoveredGroup.TryGetValue(group, out var list))
            {
                byUncoveredGroup[group] = list = [];
            }

            list.Add(warning);
        }

        if (componentSections is [var only])
        {
            var projected = only.ExpectedSize + uncovered.Sum(r => sizes.GetValueOrDefault(r.Audience.StudentGroupId));
            if (CapacityWarnings.Evaluate(only.Label, projected, largest) is { } warning)
            {
                bySection[only.Id] = [warning];
                foreach (var row in uncovered)
                {
                    Add(row.Audience.StudentGroupId, warning);
                }
            }

            return;
        }

        foreach (var row in uncovered)
        {
            if (CapacityWarnings.Evaluate(row.GroupCode, sizes.GetValueOrDefault(row.Audience.StudentGroupId), largest) is { } warning)
            {
                Add(row.Audience.StudentGroupId, warning);
            }
        }
    }

    // The key of an audience row is two identifiers, which the entity audit cannot identify; the change is recorded here, on the offering.
    private async Task WriteAuditAsync(
        IUnitOfWorkScope scope,
        CourseOffering offering,
        string action,
        OfferingAudience row,
        string? oldStatus,
        string? oldComment,
        string? newStatus,
        string? newComment,
        string? reason,
        CancellationToken ct)
    {
        using var diff = JsonSerializer.SerializeToDocument(
            new
            {
                groupId = row.StudentGroupId,
                jointType = row.JointType,
                status = new { old = oldStatus, @new = newStatus },
                comment = new { old = oldComment, @new = newComment },
            },
            JsonSerializerOptions.Web);
        await audit.WriteAsync(scope, new AuditEntry(action, "offering_audience", offering.Id, offering.InitiatingFacultyId, diff, reason, offering.SemesterId), ct);
    }

    // The audience group a node of the tree is, or sits below.
    private static IEnumerable<Guid> CoveringAudienceGroups(Guid node, Dictionary<Guid, Guid?> parents, HashSet<Guid> audienceGroups)
    {
        Guid? current = node;
        var steps = 0;
        while (current is { } id && steps++ <= GroupKinds.All.Count)
        {
            if (audienceGroups.Contains(id))
            {
                yield return id;
            }

            current = parents.GetValueOrDefault(id);
        }
    }

    private static AcademicResult<T> Malformed<T>(string detail) =>
        AcademicResult.Failed<T>(StatusCodes.Status400BadRequest, ErrorCodes.MalformedRequest, detail);

    private sealed record Wanted(Guid GroupId, Guid FacultyId, string JointType);

    private sealed record AudienceRow(OfferingAudience Audience, string GroupCode, Guid ProgramId, Guid FacultyId, DateTimeOffset UpdatedAt);
}
