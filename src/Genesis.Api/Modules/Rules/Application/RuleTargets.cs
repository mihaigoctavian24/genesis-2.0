using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Infrastructure.ProblemDetails;
using Genesis.Api.Modules.Academic.Public;
using Genesis.Api.Modules.Availability.Public;
using Genesis.Api.Modules.Calendar.Public;
using Genesis.Api.Modules.Rules.Domain;
using Genesis.Api.Modules.Rules.Public;
using Genesis.Contracts.Academic;
using Genesis.Scheduling.Rules;

namespace Genesis.Api.Modules.Rules.Application;

/// <summary>A rule's target after it was found and checked against the owner faculty and the semester.</summary>
/// <param name="Kind">The kind of target.</param>
/// <param name="Id">The target.</param>
/// <param name="ProgramId">The programme whose time grid the target is timetabled on; null for a teacher and a faculty.</param>
/// <param name="Section">The place of the target when it is a section.</param>
/// <param name="Teacher">The affiliations of the target when it is a teacher.</param>
internal sealed record ResolvedTarget(string Kind, Guid Id, Guid? ProgramId, SectionRef? Section, TeacherAffiliations? Teacher);

/// <summary>
/// Finds the target of a rule through the public ports of Academic and Availability (D-53) and checks that the owner faculty may
/// attach a rule to it. A rule is never attached to something of another faculty, so a secretariat cannot constrain another
/// faculty's timetable; a teacher shared by several faculties is the exception, by design (SRS-RUL-04).
/// </summary>
internal sealed class RuleTargets(
    IGroupHierarchy groups,
    IOfferingService offerings,
    ICurriculumService curriculum,
    ITeacherDirectory teachers)
{
    /// <summary>The target of a rule of <paramref name="owner"/> in <paramref name="semester"/>: 422 when it does not exist or is not of the semester, 403 when it is of another faculty.</summary>
    public async Task<RulesResult<ResolvedTarget>> ResolveAsync(IUnitOfWorkScope scope, string kind, Guid id, SemesterSummary semester, Guid owner, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(semester);

        switch (kind)
        {
            case RuleTargetKinds.Teacher:
                {
                    var found = (await teachers.GetAffiliationsAsync(scope, [id], ct)).GetValueOrDefault(id);
                    if (found is null)
                    {
                        return NotFound(kind);
                    }

                    return found.FacultyIds.Contains(owner)
                        ? Ok(new ResolvedTarget(kind, id, null, null, found))
                        : RulesResult.Failed<ResolvedTarget>(
                            StatusCodes.Status422UnprocessableEntity,
                            ErrorCodes.AvailabilityTeacherNotAffiliated,
                            "A rule can be given to a teacher affiliated with the owner faculty; affiliate the teacher first.",
                            new Dictionary<string, string[]> { ["targetId"] = ["The teacher is not affiliated with the owner faculty."] });
                }

            case RuleTargetKinds.Faculty:
                {
                    if (await curriculum.FindFacultyAsync(scope, id, ct) is null)
                    {
                        return NotFound(kind);
                    }

                    return id == owner ? Ok(new ResolvedTarget(kind, id, null, null, null)) : Foreign();
                }

            case RuleTargetKinds.Program:
                {
                    var program = await curriculum.FindProgramAsync(scope, id, ct);
                    if (program is null)
                    {
                        return NotFound(kind);
                    }

                    return program.Program.FacultyId == owner ? Ok(new ResolvedTarget(kind, id, id, null, null)) : Foreign();
                }

            case RuleTargetKinds.Group:
                {
                    var group = await groups.FindByIdAsync(scope, id, ct);
                    if (group is null || group.Group.AcademicYearId != semester.AcademicYearId)
                    {
                        return NotFound(kind, group is not null);
                    }

                    var program = await curriculum.FindProgramAsync(scope, group.Group.ProgramId, ct);
                    return program is not null && program.Program.FacultyId == owner ? Ok(new ResolvedTarget(kind, id, group.Group.ProgramId, null, null)) : Foreign();
                }

            case RuleTargetKinds.Component:
                {
                    var component = await offerings.FindComponentAsync(scope, id, ct);
                    if (component is null || component.SemesterId != semester.Id)
                    {
                        return NotFound(kind, component is not null);
                    }

                    return component.InitiatingFacultyId == owner ? Ok(new ResolvedTarget(kind, id, component.ProgramId, null, null)) : Foreign();
                }

            case RuleTargetKinds.Section:
                {
                    var section = await offerings.FindSectionAsync(scope, id, ct);
                    if (section is null || section.SemesterId != semester.Id)
                    {
                        return NotFound(kind, section is not null);
                    }

                    return section.InitiatingFacultyId == owner || section.SchedulingFacultyId == owner
                        ? Ok(new ResolvedTarget(kind, id, section.ProgramId, section, null))
                        : Foreign();
                }

            default:
                return NotFound(kind);
        }
    }

    /// <summary>The targets among <paramref name="targetsToCheck"/> that still exist, as (kind, identifier).</summary>
    public async Task<IReadOnlySet<(string Kind, Guid Id)>> ExistingAsync(IUnitOfWorkScope scope, IEnumerable<(string Kind, Guid Id)> targetsToCheck, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(targetsToCheck);

        var found = new HashSet<(string, Guid)>();
        foreach (var byKind in targetsToCheck.Distinct().GroupBy(t => t.Kind, t => t.Id))
        {
            var ids = byKind.ToArray();
            IEnumerable<Guid> existing = byKind.Key switch
            {
                RuleTargetKinds.Teacher => (await teachers.GetAffiliationsAsync(scope, ids, ct)).Keys,
                RuleTargetKinds.Group => await groups.ExistingAsync(scope, ids, ct),
                RuleTargetKinds.Component => await offerings.ExistingComponentsAsync(scope, ids, ct),
                RuleTargetKinds.Section => await offerings.ExistingSectionsAsync(scope, ids, ct),
                RuleTargetKinds.Program => await ExistingByLookupAsync(ids, id => curriculum.FindProgramAsync(scope, id, ct)),
                RuleTargetKinds.Faculty => await ExistingByLookupAsync(ids, id => curriculum.FindFacultyAsync(scope, id, ct)),
                _ => [],
            };
            foreach (var id in existing)
            {
                found.Add((byKind.Key, id));
            }
        }

        return found;
    }

    /// <summary>
    /// The ancestors in the hierarchy of each target of <paramref name="targetsToExpand"/>, the targets whose rules bind it too
    /// (SA-C-03): a section has its component, the component's programme and that programme's faculty; a component has the
    /// programme and the faculty; a group has its parent groups up to the year node, its programme and the faculty; a programme has
    /// its faculty. A teacher and a faculty have none, and a target that is gone has none. Each lookup is made once.
    /// </summary>
    /// <remarks>
    /// The groups a section serves are not ancestors here: the public port of Academic gives a section's place in the offering, not
    /// its groups, so a <c>free_day</c> or a <c>blocked_window</c> of a group is not checked against a section's <c>fixed_day</c> or
    /// <c>time_window</c>. The engine's preflight (phase 8) reads the whole model and checks those.
    /// </remarks>
    public async Task<IReadOnlyDictionary<RuleTarget, IReadOnlyList<RuleTarget>>> AncestorsAsync(
        IUnitOfWorkScope scope, IEnumerable<(string Kind, Guid Id)> targetsToExpand, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(targetsToExpand);

        var facultyOfProgram = new Dictionary<Guid, Guid?>();
        var groupsById = new Dictionary<Guid, GroupDto?>();
        var result = new Dictionary<RuleTarget, IReadOnlyList<RuleTarget>>();

        async Task<List<RuleTarget>> ProgramChainAsync(Guid programId)
        {
            if (!facultyOfProgram.TryGetValue(programId, out var faculty))
            {
                faculty = (await curriculum.FindProgramAsync(scope, programId, ct))?.Program.FacultyId;
                facultyOfProgram[programId] = faculty;
            }

            List<RuleTarget> chain = [new(RuleTargetKinds.Program, programId)];
            if (faculty is { } f)
            {
                chain.Add(new(RuleTargetKinds.Faculty, f));
            }

            return chain;
        }

        async Task<GroupDto?> GroupAsync(Guid id)
        {
            if (!groupsById.TryGetValue(id, out var group))
            {
                group = (await groups.FindByIdAsync(scope, id, ct))?.Group;
                groupsById[id] = group;
            }

            return group;
        }

        foreach (var (kind, id) in targetsToExpand.Distinct())
        {
            List<RuleTarget>? chain = null;
            switch (kind)
            {
                case RuleTargetKinds.Section when await offerings.FindSectionAsync(scope, id, ct) is { } section:
                    chain = [new(RuleTargetKinds.Component, section.ComponentId), .. await ProgramChainAsync(section.ProgramId)];
                    break;
                case RuleTargetKinds.Component when await offerings.FindComponentAsync(scope, id, ct) is { } component:
                    chain = await ProgramChainAsync(component.ProgramId);
                    break;
                case RuleTargetKinds.Group when await GroupAsync(id) is { } group:
                    chain = [];
                    var seen = new HashSet<Guid> { id };
                    for (var parent = group.ParentId; parent is { } p && seen.Add(p) && await GroupAsync(p) is { } node; parent = node.ParentId)
                    {
                        chain.Add(new(RuleTargetKinds.Group, p));
                    }

                    chain.AddRange(await ProgramChainAsync(group.ProgramId));
                    break;
                case RuleTargetKinds.Program:
                    chain = await ProgramChainAsync(id);
                    chain.RemoveAt(0);
                    break;
            }

            if (chain is { Count: > 0 })
            {
                result[new RuleTarget(kind, id)] = chain;
            }
        }

        return result;
    }

    /// <summary>The affiliations of the teachers among <paramref name="ids"/> that exist.</summary>
    public Task<IReadOnlyDictionary<Guid, TeacherAffiliations>> TeacherAffiliationsAsync(IUnitOfWorkScope scope, IReadOnlyCollection<Guid> ids, CancellationToken ct) =>
        ids.Count == 0
            ? Task.FromResult<IReadOnlyDictionary<Guid, TeacherAffiliations>>(new Dictionary<Guid, TeacherAffiliations>())
            : teachers.GetAffiliationsAsync(scope, ids, ct);

    // Programmes and faculties are few; each is looked up once.
    private static async Task<List<Guid>> ExistingByLookupAsync<T>(Guid[] ids, Func<Guid, Task<T?>> find)
        where T : class
    {
        var existing = new List<Guid>();
        foreach (var id in ids)
        {
            if (await find(id) is not null)
            {
                existing.Add(id);
            }
        }

        return existing;
    }

    private static RulesResult<ResolvedTarget> Ok(ResolvedTarget target) => RulesResult.Success(target);

    private static RulesResult<ResolvedTarget> NotFound(string kind, bool otherSemester = false) =>
        RulesResult.Failed<ResolvedTarget>(
            StatusCodes.Status422UnprocessableEntity,
            ErrorCodes.RulesTargetNotFound,
            otherSemester ? $"The {kind} does not belong to the semester." : $"The {kind} does not exist.",
            new Dictionary<string, string[]> { ["targetId"] = [otherSemester ? $"The {kind} is not part of the semester of the rule." : $"There is no {kind} with this identifier."] });

    private static RulesResult<ResolvedTarget> Foreign() =>
        RulesResult.Failed<ResolvedTarget>(
            StatusCodes.Status403Forbidden,
            ErrorCodes.Forbidden,
            "A rule can only be given to something of the owner faculty.");
}
