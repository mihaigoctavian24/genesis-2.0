using System.Text.Json;
using Genesis.Api.Infrastructure.Http;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Infrastructure.ProblemDetails;
using Genesis.Api.Modules.Academic.Public;
using Genesis.Api.Modules.Availability.Public;
using Genesis.Api.Modules.Calendar.Public;
using Genesis.Api.Modules.Rules.Domain;
using Genesis.Api.Modules.Rules.Persistence;
using Genesis.Api.Modules.Rules.Public;
using Genesis.Api.Modules.Spaces.Public;
using Genesis.Contracts.Rules;
using Genesis.Scheduling.Rules;
using Microsoft.EntityFrameworkCore;

namespace Genesis.Api.Modules.Rules.Application;

/// <summary>
/// <see cref="IRuleService"/> over the caller's scope: the rules of the secretariats (D-31), their targets read through the public
/// ports of Academic and Availability (D-53), contradictions and combination from the pure logic of <c>Genesis.Scheduling</c>
/// (D-32, D-33). It holds no unit of work and commits nothing; the endpoints' service and the import open the scope and commit it.
/// Changes are audited by the interceptor (the rule is an audited entity).
/// </summary>
internal sealed class RuleService(
    ISemesterService semesters,
    ITimeGridService grids,
    ICurriculumService curriculum,
    IOfferingService offerings,
    IRoomService rooms,
    RuleAccess access,
    RuleTargets targets) : IRuleService
{
    private const string RecurrencePolicyBiweekly = "biweekly";

    private static readonly JsonSerializerOptions WarningJson = new(JsonSerializerDefaults.Web);

    /// <inheritdoc />
    public async Task<RulesResult<RuleWriteInfo>> CreateAsync(IUnitOfWorkScope scope, RuleCreate create, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);
        if (create is null)
        {
            return RuleValidation.InvalidResult<RuleWriteInfo>(ErrorCodes.ValidationFailed, new() { ["body"] = ["A rule definition is required."] }, "The rule is not valid.");
        }

        var owner = await ResolveOwnerAsync(create.OwnerFacultyId, ct);
        if (!owner.IsSuccess)
        {
            return owner.FailureAs<RuleWriteInfo>();
        }

        var semester = await OpenSemesterAsync(scope, create.SemesterId, ct);
        if (!semester.IsSuccess)
        {
            return semester.FailureAs<RuleWriteInfo>();
        }

        var valid = RuleValidation.CheckCreate(create);
        if (!valid.IsSuccess)
        {
            return valid.FailureAs<RuleWriteInfo>();
        }

        var target = await targets.ResolveAsync(scope, valid.Value.TargetKind, create.TargetId, semester.Value, owner.Value, ct);
        if (!target.IsSuccess)
        {
            return target.FailureAs<RuleWriteInfo>();
        }

        if (await CheckReferencesAsync(scope, valid.Value, target.Value, semester.Value, ct) is { } refused)
        {
            return RulesResult.Failed<RuleWriteInfo>(refused);
        }

        var rule = new SchedulingRule(
            semester.Value.Id,
            owner.Value,
            valid.Value.TargetKind,
            create.TargetId,
            valid.Value.Type.Key,
            valid.Value.ParamsJson,
            valid.Value.Strength,
            valid.Value.Weight)
        {
            IsActive = create.IsActive ?? true,
            Note = valid.Value.Note,
            CreatedBy = scope.Context.UserId,
        };

        await using var db = scope.CreateDbContext<RulesDbContext>();
        db.Rules.Add(rule);
        await db.SaveChangesAsync(ct);
        return RulesResult.Success(await WrittenAsync(scope, db, rule, valid.Value.Type, target.Value, ct));
    }

    /// <inheritdoc />
    public async Task<RulesResult<RuleWriteInfo>> UpdateAsync(
        IUnitOfWorkScope scope,
        Guid id,
        RulePatch patch,
        Func<string, RulesFailure?>? precondition,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);

        await using var db = scope.CreateDbContext<RulesDbContext>();
        var rule = await db.Rules.FirstOrDefaultAsync(r => r.Id == id, ct);
        if (rule is null)
        {
            return RuleValidation.NotFound<RuleWriteInfo>("rule");
        }

        if (!await access.CanManageAsync(rule.FacultyId, ct))
        {
            return RulesResult.Failed<RuleWriteInfo>(RuleValidation.Forbidden("A rule is changed by the secretariat of the faculty that owns it."));
        }

        var semester = await OpenSemesterAsync(scope, rule.SemesterId, ct);
        if (!semester.IsSuccess)
        {
            return semester.FailureAs<RuleWriteInfo>();
        }

        if (precondition is not null && precondition(RuleViews.Tag(rule)) is { } stale)
        {
            return RulesResult.Failed<RuleWriteInfo>(stale);
        }

        if (patch is null || (patch.Params is null && patch.Strength is null && patch.Weight is null && patch.IsActive is null && patch.Note is null))
        {
            return RuleValidation.InvalidResult<RuleWriteInfo>(ErrorCodes.ValidationFailed, new() { ["body"] = ["A change is required."] }, "The rule is not valid.");
        }

        var type = RuleTypeCatalog.Find(rule.RuleType);
        if (type is null)
        {
            return RuleValidation.InvalidResult<RuleWriteInfo>(
                ErrorCodes.RulesTypeInvalid,
                new() { ["ruleType"] = ["The type of this rule is not in the catalog any more; delete the rule."] },
                "The rule type is not valid.");
        }

        var strength = patch.Strength ?? rule.Strength;
        var weight = strength == RuleStrengths.Hard ? patch.Weight : patch.Weight ?? rule.Weight;
        var valid = RuleValidation.CheckFields(type, rule.TargetKind, strength, weight, patch.Params, patch.Note);
        if (!valid.IsSuccess)
        {
            return valid.FailureAs<RuleWriteInfo>();
        }

        ResolvedTarget? resolved = null;
        if (patch.Params is not null)
        {
            var target = await targets.ResolveAsync(scope, rule.TargetKind, rule.TargetId, semester.Value, rule.FacultyId, ct);
            if (!target.IsSuccess)
            {
                return target.FailureAs<RuleWriteInfo>();
            }

            resolved = target.Value;
            if (await CheckReferencesAsync(scope, valid.Value, resolved, semester.Value, ct) is { } refused)
            {
                return RulesResult.Failed<RuleWriteInfo>(refused);
            }
        }

        if (patch.Params is not null)
        {
            rule.ParamsJson = valid.Value.ParamsJson;
        }

        rule.Strength = strength;
        rule.Weight = valid.Value.Weight;
        rule.IsActive = patch.IsActive ?? rule.IsActive;
        if (patch.Note is not null)
        {
            rule.Note = valid.Value.Note;
        }

        await db.SaveChangesAsync(ct);
        resolved ??= await TargetForImpactAsync(scope, rule, ct);
        return RulesResult.Success(await WrittenAsync(scope, db, rule, type, resolved, ct));
    }

    /// <inheritdoc />
    public async Task<RulesResult<bool>> DeleteAsync(IUnitOfWorkScope scope, Guid id, Func<string, RulesFailure?>? precondition, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);

        await using var db = scope.CreateDbContext<RulesDbContext>();
        var rule = await db.Rules.FirstOrDefaultAsync(r => r.Id == id, ct);
        if (rule is null)
        {
            return RuleValidation.NotFound<bool>("rule");
        }

        if (!await access.CanManageAsync(rule.FacultyId, ct))
        {
            return RulesResult.Failed<bool>(RuleValidation.Forbidden("A rule is deleted by the secretariat of the faculty that owns it."));
        }

        var semester = await OpenSemesterAsync(scope, rule.SemesterId, ct);
        if (!semester.IsSuccess)
        {
            return semester.FailureAs<bool>();
        }

        if (precondition is not null && precondition(RuleViews.Tag(rule)) is { } stale)
        {
            return RulesResult.Failed<bool>(stale);
        }

        db.Rules.Remove(rule);
        await db.SaveChangesAsync(ct);
        return RulesResult.Success(true);
    }

    /// <inheritdoc />
    public async Task<RulesResult<RuleInfo>> GetAsync(IUnitOfWorkScope scope, Guid id, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);

        await using var db = scope.CreateDbContext<RulesDbContext>();
        var rule = await db.Rules.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id, ct);
        if (rule is null)
        {
            return RuleValidation.NotFound<RuleInfo>("rule");
        }

        var viewer = await access.ViewerAsync(ct);
        var affiliations = rule.TargetKind == RuleTargetKinds.Teacher
            ? await targets.TeacherAffiliationsAsync(scope, [rule.TargetId], ct)
            : new Dictionary<Guid, TeacherAffiliations>();
        if (!viewer.Sees(rule.FacultyId, affiliations.GetValueOrDefault(rule.TargetId)))
        {
            // A rule the caller may not see is not disclosed.
            return RuleValidation.NotFound<RuleInfo>("rule");
        }

        var pair = (rule.TargetKind, rule.TargetId);
        var missing = !(await targets.ExistingAsync(scope, [pair], ct)).Contains(pair);
        var contradictions = new List<RuleContradictionDto>();
        if (!missing)
        {
            var (active, found) = await ContradictionsOfAsync(scope, db, rule, ct);
            contradictions.AddRange(RuleContradictions.For(rule.Id, found, active.ToDictionary(r => r.Id, r => r.FacultyId)));
        }

        return RulesResult.Success(new RuleInfo(RuleViews.ToDto(rule, missing, contradictions), RuleViews.Tag(rule)));
    }

    /// <inheritdoc />
    public async Task<RulesResult<RuleListInfo>> ListAsync(IUnitOfWorkScope scope, RuleQuery query, string queryString, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(queryString);

        if (query.Semester is not { } semesterId)
        {
            return Bad<RuleListInfo>("semester", "Name the semester.");
        }

        if (query.TargetKind is not null && !RuleTargetKinds.All.Contains(query.TargetKind, StringComparer.Ordinal))
        {
            return Bad<RuleListInfo>("targetKind", $"Use one of: {string.Join(", ", RuleTargetKinds.All)}.");
        }

        if (query.Strength is not null && !RuleStrengths.All.Contains(query.Strength, StringComparer.Ordinal))
        {
            return Bad<RuleListInfo>("strength", $"Use one of: {string.Join(", ", RuleStrengths.All)}.");
        }

        var viewer = await access.ViewerAsync(ct);
        if (query.Faculty is { } faculty && !viewer.Institutional && !viewer.Faculties.Contains(faculty))
        {
            return RulesResult.Failed<RuleListInfo>(RuleValidation.Forbidden("Rules are listed for the faculties the caller is the secretariat of."));
        }

        if (await semesters.FindAsync(scope, semesterId, ct) is null)
        {
            return RuleValidation.NotFound<RuleListInfo>("semester");
        }

        await using var db = scope.CreateDbContext<RulesDbContext>();
        var rows = db.Rules.AsNoTracking().Where(r => r.SemesterId == semesterId);
        if (query.TargetKind is { } kind)
        {
            rows = rows.Where(r => r.TargetKind == kind);
        }

        if (query.TargetId is { } targetId)
        {
            rows = rows.Where(r => r.TargetId == targetId);
        }

        if (query.Strength is { } strength)
        {
            rows = rows.Where(r => r.Strength == strength);
        }

        if (!viewer.Institutional)
        {
            var own = viewer.Faculties.ToArray();
            rows = rows.Where(r => own.Contains(r.FacultyId) || r.TargetKind == RuleTargetKinds.Teacher);
        }

        var loaded = await rows.OrderBy(r => r.TargetKind).ThenBy(r => r.TargetId).ThenBy(r => r.RuleType).ThenBy(r => r.Id).ToListAsync(ct);
        var affiliations = await targets.TeacherAffiliationsAsync(
            scope,
            [.. loaded.Where(r => r.TargetKind == RuleTargetKinds.Teacher).Select(r => r.TargetId).Distinct()],
            ct);
        var visible = loaded.Where(r => IsVisible(r, viewer, query.Faculty, affiliations)).ToList();

        var pairs = visible.Select(r => (r.TargetKind, r.TargetId)).Distinct().ToList();
        var existing = await targets.ExistingAsync(scope, pairs, ct);
        var present = pairs.Where(existing.Contains).ToList();
        IReadOnlyList<SchedulingRule> active;
        IReadOnlyList<RuleContradiction> found;
        if (present.TrueForAll(t => t.TargetKind == RuleTargetKinds.Teacher))
        {
            // A teacher has no place in the hierarchy: its own rules are all that meet.
            active = await RuleContradictions.ActiveOnAsync(db, semesterId, present, ct);
            found = RuleContradictions.Detect(RuleContradictions.ToInputs(active));
        }
        else
        {
            (active, found) = await RuleContradictions.InSemesterAsync(scope, db, targets, semesterId, ct);
        }

        var inputs = RuleContradictions.ToInputs(active);
        var owners = active.ToDictionary(r => r.Id, r => r.FacultyId);

        var items = visible
            .Select(r => RuleViews.ToDto(r, !existing.Contains((r.TargetKind, r.TargetId)), RuleContradictions.For(r.Id, found, owners)))
            .ToList();

        CombinedConstraintsDto? combined = null;
        if (query is { TargetKind: RuleTargetKinds.Teacher, TargetId: { } teacher } && items.Count > 0 && existing.Contains((RuleTargetKinds.Teacher, teacher)))
        {
            combined = RuleViews.ToDto(RuleContradictions.Combine([.. inputs.Where(i => i.TargetId == teacher)]));
        }

        var shown = visible.Select(r => r.Id).ToHashSet();
        var members = visible
            .Select(r => ($"{r.Id:N}:{(existing.Contains((r.TargetKind, r.TargetId)) ? "present" : "missing")}", r.Version))
            .Concat(active.Where(r => !shown.Contains(r.Id)).Select(r => ($"{r.Id:N}:partner", r.Version)));
        var tag = ConcurrencyHeaders.ForCollection($"rules:{viewer.Class}:{queryString}", members);
        return RulesResult.Success(new RuleListInfo(new RuleListDto(items, combined), tag));
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<RuleDto>> ListForTargetAsync(IUnitOfWorkScope scope, Guid semesterId, string targetKind, Guid targetId, CancellationToken ct)
    {
        var listed = await ListAsync(scope, new RuleQuery(semesterId, targetKind, targetId, null, null), $"?semester={semesterId}", ct);
        return listed.IsSuccess ? listed.Value.List.Items : [];
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<RuleContradiction>> ContradictionsForFacultyAsync(IUnitOfWorkScope scope, Guid facultyId, Guid semesterId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);

        await using var db = scope.CreateDbContext<RulesDbContext>();
        var (_, found) = await RuleContradictions.InSemesterAsync(scope, db, targets, semesterId, ct);
        return [.. found.Where(c => c.OwnerFacultyIds.Contains(facultyId))];
    }

    /// <inheritdoc />
    public async Task<int> CountForFacultyAsync(IUnitOfWorkScope scope, Guid facultyId, Guid semesterId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);

        await using var db = scope.CreateDbContext<RulesDbContext>();
        return await db.Rules.AsNoTracking().CountAsync(r => r.FacultyId == facultyId && r.SemesterId == semesterId && r.IsActive, ct);
    }

    private static bool IsVisible(SchedulingRule rule, RuleViewer viewer, Guid? faculty, IReadOnlyDictionary<Guid, TeacherAffiliations> affiliations)
    {
        var teacher = rule.TargetKind == RuleTargetKinds.Teacher ? affiliations.GetValueOrDefault(rule.TargetId) : null;
        if (!viewer.Sees(rule.FacultyId, teacher))
        {
            return false;
        }

        return faculty is not { } wanted || rule.FacultyId == wanted || (teacher is not null && teacher.FacultyIds.Contains(wanted));
    }

    // The faculty the rule is introduced for: the one named, which the caller must manage, or the only one the caller manages.
    private async Task<RulesResult<Guid>> ResolveOwnerAsync(Guid? requested, CancellationToken ct)
    {
        if (requested is { } named)
        {
            return await access.CanManageAsync(named, ct)
                ? RulesResult.Success(named)
                : RulesResult.Failed<Guid>(RuleValidation.Forbidden("A rule is introduced by the secretariat of the faculty that owns it."));
        }

        var own = await access.SecretariatFacultiesAsync(ct);
        return own.Count switch
        {
            1 => RulesResult.Success(own[0]),
            0 => RulesResult.Failed<Guid>(RuleValidation.Forbidden("A rule is introduced by the secretariat of a faculty.")),
            _ => RuleValidation.InvalidResult<Guid>(
                ErrorCodes.ValidationFailed,
                new() { ["ownerFacultyId"] = ["Name the faculty the rule is introduced for; the caller manages several."] },
                "The rule is not valid."),
        };
    }

    private async Task<RulesResult<SemesterSummary>> OpenSemesterAsync(IUnitOfWorkScope scope, Guid semesterId, CancellationToken ct)
    {
        var semester = await semesters.FindAsync(scope, semesterId, ct);
        if (semester is null)
        {
            return RuleValidation.NotFound<SemesterSummary>("semester");
        }

        return semester.Status == "archived"
            ? RulesResult.Failed<SemesterSummary>(StatusCodes.Status409Conflict, ErrorCodes.CalendarSemesterArchived, "The semester is archived and no longer accepts changes.")
            : RulesResult.Success(semester);
    }

    // The identifiers a rule's parameters name must exist and mean what the type says (D-22 for alternate_with).
    private async Task<RulesFailure?> CheckReferencesAsync(IUnitOfWorkScope scope, ValidRule valid, ResolvedTarget target, SemesterSummary semester, CancellationToken ct)
    {
        var parameters = valid.Params;
        switch (valid.Type.Key)
        {
            case "same_day_as" or "after":
                {
                    var section = await offerings.FindSectionAsync(scope, ReadId(parameters, "section_id"), ct);
                    if (section is null || section.SemesterId != semester.Id)
                    {
                        return ParamFailure(ErrorCodes.RulesTargetNotFound, "section_id", "There is no section of the semester with this identifier.");
                    }

                    return section.Id == target.Id
                        ? ParamFailure(ErrorCodes.RulesParamsInvalid, "section_id", "A rule cannot refer to its own target.")
                        : null;
                }

            case "alternate_with":
                {
                    var other = await offerings.FindSectionAsync(scope, ReadId(parameters, "section_id"), ct);
                    if (other is null || other.SemesterId != semester.Id)
                    {
                        return ParamFailure(ErrorCodes.RulesTargetNotFound, "section_id", "There is no section of the semester with this identifier.");
                    }

                    var own = target.Section;
                    return own is null || other.Id == own.Id || other.ComponentId != own.ComponentId || own.RecurrencePolicy != RecurrencePolicyBiweekly
                        ? ParamFailure(
                            ErrorCodes.RulesAlternateWithInvalid,
                            "section_id",
                            "alternate_with joins two different sections of the same component, which follows the biweekly policy.")
                        : null;
                }

            case "room_pin" or "online_weeks":
                {
                    var room = await rooms.GetAsync(scope, ReadId(parameters, "room_id"), ct);
                    if (room is null)
                    {
                        return ParamFailure(ErrorCodes.RulesParamsInvalid, "room_id", "There is no room with this identifier.");
                    }

                    return valid.Type.Key == "online_weeks" && room.Room.RoomType != "virtual"
                        ? ParamFailure(ErrorCodes.RulesParamsInvalid, "room_id", "The online weeks are held in a virtual room.")
                        : null;
                }

            case "building_only":
                return await BuildingsExistAsync(scope, [ReadId(parameters, "building_id")], "building_id", ct);

            case "preferred_buildings":
                return await BuildingsExistAsync(scope, [.. parameters.GetProperty("building_ids").EnumerateArray().Select(e => Guid.Parse(e.GetString()!))], "building_ids", ct);

            default:
                return null;
        }
    }

    private async Task<RulesFailure?> BuildingsExistAsync(IUnitOfWorkScope scope, IReadOnlyCollection<Guid> ids, string field, CancellationToken ct)
    {
        var existing = await rooms.ExistingBuildingsAsync(scope, ids, ct);
        return ids.All(existing.Contains) ? null : ParamFailure(ErrorCodes.RulesParamsInvalid, field, "A building of the list does not exist.");
    }

    private static Guid ReadId(JsonElement parameters, string name) => Guid.Parse(parameters.GetProperty(name).GetString()!);

    private static RulesFailure ParamFailure(string code, string field, string message) =>
        RuleValidation.Invalid(code, new Dictionary<string, string[]> { ["params." + field] = [message] }, "The parameters do not fit the rule.");

    // The answer to a write: the rule with the contradictions it is part of, the warnings and the impact of a temporal rule.
    private async Task<RuleWriteInfo> WrittenAsync(IUnitOfWorkScope scope, RulesDbContext db, SchedulingRule rule, RuleTypeDefinition type, ResolvedTarget? target, CancellationToken ct)
    {
        var (active, found) = await ContradictionsOfAsync(scope, db, rule, ct);
        var owners = active.ToDictionary(r => r.Id, r => r.FacultyId);
        var warnings = found
            .Where(c => c.RuleIds.Contains(rule.Id))
            .Select(c => new RuleWarningDto(
                ErrorCodes.RulesContradiction,
                "The rule contradicts another hard rule of the same target or of a target above or below it.",
                JsonSerializer.SerializeToElement(new { kind = c.Kind, ruleIds = c.RuleIds, ownerFacultyIds = c.OwnerFacultyIds }, WarningJson)))
            .ToList();

        if (target?.Teacher is { } teacher && teacher.FacultyIds.Where(f => f != rule.FacultyId).Order().ToArray() is { Length: > 0 } others)
        {
            warnings.Add(new RuleWarningDto(
                ErrorCodes.RulesTeacherShared,
                "The rule holds for the whole university: the teacher belongs to other faculties, which see it and are bound by it.",
                JsonSerializer.SerializeToElement(new { facultyIds = others }, WarningJson)));
        }

        var impact = await ImpactAsync(scope, rule, type, target, ct);
        var dto = RuleViews.ToDto(rule, targetMissing: false, RuleContradictions.For(rule.Id, found, owners));
        return new RuleWriteInfo(new RuleWriteResultDto(dto, impact, warnings), RuleViews.Tag(rule));
    }

    // The rules a rule may contradict: those of its teacher, or, on any other target, the rules of the semester checked through
    // the hierarchy, so a rule on a faculty meets the rule of a section below it (SA-C-03).
    private async Task<(IReadOnlyList<SchedulingRule> Active, IReadOnlyList<RuleContradiction> Found)> ContradictionsOfAsync(
        IUnitOfWorkScope scope, RulesDbContext db, SchedulingRule rule, CancellationToken ct)
    {
        if (rule.TargetKind == RuleTargetKinds.Teacher)
        {
            var active = await RuleContradictions.ActiveOnAsync(db, rule.SemesterId, [(rule.TargetKind, rule.TargetId)], ct);
            return (active, RuleContradictions.Detect(RuleContradictions.ToInputs(active)));
        }

        return await RuleContradictions.InSemesterAsync(scope, db, targets, rule.SemesterId, ct);
    }

    // D-34: the fraction of the starts of the target programme's grid a temporal rule removes; null without a single programme.
    private async Task<double?> ImpactAsync(IUnitOfWorkScope scope, SchedulingRule rule, RuleTypeDefinition type, ResolvedTarget? target, CancellationToken ct)
    {
        if (!type.IsTemporal || target?.ProgramId is not { } programId)
        {
            return null;
        }

        var program = await curriculum.FindProgramAsync(scope, programId, ct);
        if (program is null || await grids.FindGridAsync(scope, program.Program.TimeGridId, ct) is not { } grid)
        {
            return null;
        }

        using var document = JsonDocument.Parse(rule.ParamsJson);
        return RuleImpact.Estimate(type, document.RootElement, grid);
    }

    // The target of a rule that a change left alone, for the impact and the warnings of the answer; null when it is gone.
    private async Task<ResolvedTarget?> TargetForImpactAsync(IUnitOfWorkScope scope, SchedulingRule rule, CancellationToken ct)
    {
        var semester = await semesters.FindAsync(scope, rule.SemesterId, ct);
        if (semester is null)
        {
            return null;
        }

        var target = await targets.ResolveAsync(scope, rule.TargetKind, rule.TargetId, semester, rule.FacultyId, ct);
        return target.IsSuccess ? target.Value : null;
    }

    private static RulesResult<T> Bad<T>(string field, string message) =>
        RulesResult.Failed<T>(StatusCodes.Status400BadRequest, ErrorCodes.MalformedRequest, "The request is not valid.", new Dictionary<string, string[]> { [field] = [message] });
}
