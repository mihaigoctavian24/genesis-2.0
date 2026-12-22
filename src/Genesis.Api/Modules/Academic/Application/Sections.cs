using System.Globalization;
using System.Text.Json;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Infrastructure.ProblemDetails;
using Genesis.Api.Modules.Academic.Domain;
using Genesis.Api.Modules.Academic.Persistence;
using Genesis.Api.Modules.Academic.Public;
using Genesis.Api.Modules.Audit.Public;
using Genesis.Contracts.Academic;
using Microsoft.EntityFrameworkCore;

namespace Genesis.Api.Modules.Academic.Application;

/// <summary>The sections of an offering with the entity tag of the collection.</summary>
/// <param name="Sections">The sections of every component, components in activity order and sections by label, with groups, teachers, series and warnings.</param>
/// <param name="ETag">The tag of the sections, their groups, teachers and series, and of the rooms they are compared with.</param>
internal sealed record SectionsView(IReadOnlyList<SectionDto> Sections, string ETag);

/// <summary>
/// The sections of an offering behind the endpoints (D-16, D-26; SRS-ACA-11, ACA-12, ACA-15, ACA-17): the secretariat of the
/// initiating faculty replaces them, with their groups, their teachers and the faculty that schedules each. A teacher is chosen
/// among the existing ones and must be affiliated with the section's scheduling faculty, which this module learns from a read-only
/// view of the teacher tables, never from Availability. A section that placements refer to cannot be removed.
/// </summary>
internal sealed class Sections(
    AcademicWriter writer,
    AcademicReadScope readScope,
    AcademicAccess access,
    OfferingGenerator generator,
    CapacityWarnings capacity,
    Offerings offerings,
    IAuditWriter audit)
{
    private const string AcceptedAudience = "accepted";

    /// <summary>The sections of an offering the caller may read; 404 otherwise.</summary>
    public async Task<AcademicResult<SectionsView>> GetAsync(Guid offeringId, CancellationToken ct)
    {
        var view = await readScope.ReadAsync(
            async scope =>
            {
                await using var db = scope.CreateDbContext<AcademicDbContext>();
                return await offerings.CanReadAsync(db, offeringId, ct) ? await LoadAsync(scope, db, offeringId, ct) : null;
            },
            ct);
        return view is null ? AcademicValidation.NotFound<SectionsView>("offering") : AcademicResult.Success(view);
    }

    /// <summary>
    /// Replaces the sections of the offering with <paramref name="body"/>: a section is matched with the existing one of its
    /// component by label and changed in place, a new label inserts a section, an existing label that is missing deletes it.
    /// Needs the tag of the sections in <c>If-Match</c> (428 absent, 412 stale).
    /// </summary>
    public Task<AcademicResult<SectionsView>> ReplaceAsync(Guid offeringId, IReadOnlyList<SectionInput>? body, HttpRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        return writer.RunAsync(scope => ReplaceAsync(scope, offeringId, body, request, ct), ct);
    }

    private async Task<SectionsView> LoadAsync(IUnitOfWorkScope scope, AcademicDbContext db, Guid offeringId, CancellationToken ct)
    {
        var components = await Offerings.LoadComponentsAsync(scope, db, capacity, offeringId, ct);
        return new SectionsView(
            [.. components.Components.SelectMany(c => c.Sections)],
            AcademicViews.CollectionTag($"sections:{offeringId:N}", [components.ETag]));
    }

    private async Task<AcademicResult<SectionsView>> ReplaceAsync(
        IUnitOfWorkScope scope,
        Guid offeringId,
        IReadOnlyList<SectionInput>? body,
        HttpRequest request,
        CancellationToken ct)
    {
        await using var db = scope.CreateDbContext<AcademicDbContext>();
        var offering = await db.Offerings.AsNoTracking().FirstOrDefaultAsync(o => o.Id == offeringId, ct);
        if (offering is null)
        {
            return AcademicValidation.NotFound<SectionsView>("offering");
        }

        if (await access.RequireManageAsync(offering.InitiatingFacultyId, ct) is { } forbidden)
        {
            return AcademicResult.Failed<SectionsView>(forbidden);
        }

        // The tag is computed under the offering's lock, so a concurrent replace waits and then sees the tag this one leaves.
        await OfferingLock.LockAsync(db, offeringId, ct);
        await using (var current = scope.CreateDbContext<AcademicDbContext>())
        {
            if (AcademicPreconditions.Check(request, (await LoadAsync(scope, current, offeringId, ct)).ETag) is { } refused)
            {
                return AcademicResult.Failed<SectionsView>(refused);
            }
        }

        if (body is null)
        {
            return AcademicValidation.InvalidResult<SectionsView>(new() { ["body"] = ["The sections are required; send an empty list for none."] }, "The sections are not valid.");
        }

        var begun = await generator.BeginAsync(scope, offering.SemesterId, ct);
        if (!begun.IsSuccess)
        {
            return begun.FailureAs<SectionsView>();
        }

        var errors = new Dictionary<string, string[]>();
        SectionRules.Validate(body, errors);
        if (errors.Count > 0)
        {
            return AcademicValidation.InvalidResult<SectionsView>(errors, "The sections are not valid.");
        }

        var components = await db.Components.AsNoTracking().Where(c => c.OfferingId == offeringId).ToDictionaryAsync(c => c.Id, ct);
        if (await CheckAsync(db, offering, body, components, ct) is { } failure)
        {
            return AcademicResult.Failed<SectionsView>(failure);
        }

        var removedLabels = new List<string>();
        var added = new HashSet<Guid>();
        try
        {
            await ApplyAsync(scope, db, offering, body, components.Keys, added, removedLabels, ct);
            await db.SaveChangesAsync(ct);
        }

        catch (Exception exception) when (exception is not OperationCanceledException
            && PostgresErrors.Unwrap(exception) is { SqlState: "23503", TableName: "placement" or "session_occurrence" or "reconciliation_item" })
        {
            return AcademicResult.Failed<SectionsView>(
                StatusCodes.Status409Conflict,
                ErrorCodes.AcademicSectionHasPlacements,
                "A section that placements or scheduled sessions refer to cannot be removed; move them first.",
                new Dictionary<string, string[]> { ["sections"] = [.. removedLabels.Select(l => $"{l} is used by placements or scheduled sessions.")] });
        }

        // The series follow the component, so only a component that got a section needs them derived again.
        if (added.Count > 0)
        {
            var derived = await SeriesDerivationService.DeriveAsync(
                scope,
                [.. added.Select(id => components[id])],
                begun.Value.Calendar.PeriodMask(offering.DeliveryPeriodId),
                ct);
            if (!derived.IsSuccess)
            {
                return derived.FailureAs<SectionsView>();
            }
        }

        await using var read = scope.CreateDbContext<AcademicDbContext>();
        return AcademicResult.Success(await LoadAsync(scope, read, offeringId, ct));
    }

    // What the request names that only the database knows: the components, the groups, the faculties of the audience and the teachers.
    private static async Task<AcademicFailure?> CheckAsync(
        AcademicDbContext db,
        CourseOffering offering,
        IReadOnlyList<SectionInput> body,
        Dictionary<Guid, OfferingComponent> components,
        CancellationToken ct)
    {
        var wantedGroups = body.SelectMany(s => s.GroupIds).Distinct().ToList();
        var known = await db.Groups.AsNoTracking().Where(g => wantedGroups.Contains(g.Id)).Select(g => new { g.Id, g.ProgramId }).ToListAsync(ct);
        var knownGroups = known.Select(g => g.Id).ToHashSet();
        var acceptedAudience = (await db.Audiences.AsNoTracking()
            .Where(a => a.OfferingId == offering.Id && a.Status == AcceptedAudience)
            .Select(a => a.StudentGroupId)
            .ToListAsync(ct)).ToHashSet();
        var audienceFaculties = await db.Audiences.AsNoTracking()
            .Where(a => a.OfferingId == offering.Id && a.Status == AcceptedAudience)
            .Join(db.Groups.AsNoTracking(), a => a.StudentGroupId, g => g.Id, (a, g) => g.ProgramId)
            .Join(db.Programs.AsNoTracking(), programId => programId, p => p.Id, (programId, p) => p.FacultyId)
            .Distinct()
            .ToListAsync(ct);

        // INV-06: a group of a section is an accepted audience group or a node below one; the walk up the tree of its program finds it.
        var programs = known.Select(g => g.ProgramId).Distinct().ToList();
        var parents = await db.Groups.AsNoTracking()
            .Where(g => programs.Contains(g.ProgramId))
            .Select(g => new { g.Id, g.ParentId })
            .ToDictionaryAsync(g => g.Id, g => g.ParentId, ct);
        bool InAudience(Guid group) => GroupTree.Ancestry(group, parents).Any(acceptedAudience.Contains);
        var schedulable = audienceFaculties.Append(offering.InitiatingFacultyId).ToHashSet();
        var teachers = await TeacherAffiliations.LoadAsync(db, [.. body.SelectMany(s => s.Teachers).Select(t => t.TeacherId).Distinct()], ct);
        var facultyCodes = await db.Faculties.AsNoTracking().Select(f => new { f.Id, f.ShortCode }).ToDictionaryAsync(f => f.Id, f => f.ShortCode, ct);

        var invalid = new Dictionary<string, string[]>();
        var outsideAudience = new Dictionary<string, string[]>();
        var badFaculty = new Dictionary<string, string[]>();
        var notAffiliated = new Dictionary<string, string[]>();
        for (var i = 0; i < body.Count; i++)
        {
            var section = body[i];
            var at = string.Create(CultureInfo.InvariantCulture, $"sections[{i}]");
            if (!components.ContainsKey(section.ComponentId))
            {
                invalid[at + ".componentId"] = ["The offering has no such component."];
            }

            if (section.GroupIds.Any(g => !knownGroups.Contains(g)))
            {
                invalid[at + ".groupIds"] = ["A student group does not exist."];
            }
            else if (section.GroupIds.Any(g => !InAudience(g)))
            {
                outsideAudience[at + ".groupIds"] = ["A student group is not in the accepted audience of the offering, neither as an audience group nor below one."];
            }

            var faculty = section.SchedulingFacultyId ?? offering.InitiatingFacultyId;
            var facultyValid = schedulable.Contains(faculty);
            if (!facultyValid)
            {
                badFaculty[at + ".schedulingFacultyId"] = ["The scheduling faculty is the initiating faculty or a faculty present in the audience of the offering."];
            }

            for (var t = 0; t < section.Teachers.Count; t++)
            {
                var field = string.Create(CultureInfo.InvariantCulture, $"{at}.teachers[{t}].teacherId");
                if (!teachers.TryGetValue(section.Teachers[t].TeacherId, out var teacher))
                {
                    invalid[field] = ["The teacher does not exist."];
                }
                else if (!teacher.IsActive)
                {
                    invalid[field] = ["The teacher is not active."];
                }
                else if (facultyValid && !teacher.IsAffiliatedWith(faculty))
                {
                    var code = facultyCodes.GetValueOrDefault(faculty, "the faculty");
                    notAffiliated[field] = [$"{teacher.FullName} is not affiliated with {code}, which schedules the section; add the affiliation to the teacher, then assign the teacher."];
                }
            }
        }

        if (invalid.Count > 0)
        {
            return AcademicValidation.Invalid(Merge(invalid, outsideAudience, badFaculty, notAffiliated), "The sections are not valid.");
        }

        if (outsideAudience.Count > 0)
        {
            return new AcademicFailure(
                StatusCodes.Status422UnprocessableEntity,
                ErrorCodes.AcademicSectionGroupNotInAudience,
                "A section holds a group that is not in the accepted audience of the offering; a group of another faculty enters a section once its faculty accepts it.",
                Merge(outsideAudience, badFaculty, notAffiliated));
        }

        if (badFaculty.Count > 0)
        {
            return new AcademicFailure(
                StatusCodes.Status422UnprocessableEntity,
                ErrorCodes.AcademicSectionSchedulingFacultyInvalid,
                "The scheduling faculty of a section is the initiating faculty or a faculty present in the audience of the offering.",
                Merge(badFaculty, notAffiliated));
        }

        if (notAffiliated.Count > 0)
        {
            return new AcademicFailure(
                StatusCodes.Status422UnprocessableEntity,
                ErrorCodes.AvailabilityTeacherNotAffiliated,
                "A teacher is not affiliated with the faculty that schedules the section; add the affiliation to the teacher first.",
                notAffiliated);
        }

        return null;
    }

    private static Dictionary<string, string[]> Merge(params Dictionary<string, string[]>[] parts) =>
        parts.SelectMany(p => p).ToDictionary(p => p.Key, p => p.Value);

    private async Task ApplyAsync(
        IUnitOfWorkScope scope,
        AcademicDbContext db,
        CourseOffering offering,
        IReadOnlyList<SectionInput> body,
        IEnumerable<Guid> componentIds,
        HashSet<Guid> added,
        List<string> removedLabels,
        CancellationToken ct)
    {
        var components = componentIds.ToList();
        var sections = await db.Sections.Where(s => components.Contains(s.ComponentId)).ToListAsync(ct);
        var sectionIds = sections.Select(s => s.Id).ToList();
        var groupRows = (await db.SectionGroups.Where(g => sectionIds.Contains(g.SectionId)).ToListAsync(ct)).ToLookup(g => g.SectionId);
        var teacherRows = (await db.SectionTeachers.Where(t => sectionIds.Contains(t.SectionId)).ToListAsync(ct)).ToLookup(t => t.SectionId);
        var byKey = sections.ToDictionary(s => (s.ComponentId, s.Label));
        var kept = new HashSet<Guid>();

        foreach (var input in body)
        {
            var label = input.Label.Trim();
            var faculty = input.SchedulingFacultyId ?? offering.InitiatingFacultyId;
            ComponentSection section;
            if (byKey.TryGetValue((input.ComponentId, label), out var existing))
            {
                section = existing;
                section.SchedulingFacultyId = faculty;
                section.ExpectedSize = input.ExpectedSize;
                kept.Add(section.Id);
            }
            else
            {
                section = new ComponentSection(input.ComponentId, faculty, label, input.ExpectedSize) { CreatedBy = scope.Context.UserId };
                db.Sections.Add(section);
                added.Add(input.ComponentId);
            }

            var wantedGroups = input.GroupIds.ToHashSet();
            var currentGroups = groupRows[section.Id].ToList();
            db.SectionGroups.RemoveRange(currentGroups.Where(g => !wantedGroups.Contains(g.StudentGroupId)));
            foreach (var group in wantedGroups.Except(currentGroups.Select(g => g.StudentGroupId)))
            {
                db.SectionGroups.Add(new SectionGroup(section.Id, group) { CreatedBy = scope.Context.UserId });
            }

            await AuditGroupsAsync(scope, offering, section, [.. currentGroups.Select(g => g.StudentGroupId)], wantedGroups, ct);
            await ReplaceTeachersAsync(scope, db, offering, section, teacherRows[section.Id].ToList(), input.Teachers, ct);
        }

        foreach (var gone in sections.Where(s => !kept.Contains(s.Id)))
        {
            removedLabels.Add(gone.Label);
            await AuditGroupsAsync(scope, offering, gone, [.. groupRows[gone.Id].Select(g => g.StudentGroupId)], [], ct);
            db.SectionGroups.RemoveRange(groupRows[gone.Id]);
            db.SectionTeachers.RemoveRange(teacherRows[gone.Id]);

            // The series go with the section (the database cascades); one that a placement refers to refuses the removal.
            db.Sections.Remove(gone);
        }
    }

    private async Task ReplaceTeachersAsync(
        IUnitOfWorkScope scope,
        AcademicDbContext db,
        CourseOffering offering,
        ComponentSection section,
        List<SectionTeacher> current,
        IReadOnlyList<SectionTeacherInput> wanted,
        CancellationToken ct)
    {
        var before = current.Select(t => (t.TeacherId, t.Role)).OrderBy(t => t.TeacherId).ToList();
        var after = wanted.Select(t => (t.TeacherId, t.Role)).OrderBy(t => t.TeacherId).ToList();
        if (before.SequenceEqual(after))
        {
            return;
        }

        var wantedIds = wanted.Select(t => t.TeacherId).ToHashSet();
        db.SectionTeachers.RemoveRange(current.Where(t => !wantedIds.Contains(t.TeacherId)));
        foreach (var teacher in wanted)
        {
            var row = current.FirstOrDefault(t => t.TeacherId == teacher.TeacherId);
            if (row is null)
            {
                db.SectionTeachers.Add(new SectionTeacher(section.Id, teacher.TeacherId, teacher.Role) { CreatedBy = scope.Context.UserId });
            }
            else
            {
                row.Role = teacher.Role;
            }
        }

        // The key of a teacher row is two identifiers, which the entity audit cannot identify; the change is recorded here, on the
        // section, for a new section as well as for an existing one.
        using var diff = JsonSerializer.SerializeToDocument(
            new
            {
                teachers = new
                {
                    old = before.Select(t => new { t.TeacherId, t.Role }),
                    @new = after.Select(t => new { t.TeacherId, t.Role }),
                },
            },
            JsonSerializerOptions.Web);
        await audit.WriteAsync(scope, new AuditEntry("update", "section_teacher", section.Id, offering.InitiatingFacultyId, diff, SemesterId: offering.SemesterId), ct);
    }

    // The groups of a section decide which students follow it. A change of the set alone writes no row of the section, so the
    // entity audit would not see it; it is recorded here, on the section, with the old and the new set (D-16).
    private async Task AuditGroupsAsync(IUnitOfWorkScope scope, CourseOffering offering, ComponentSection section, IReadOnlyCollection<Guid> before, IReadOnlyCollection<Guid> after, CancellationToken ct)
    {
        var old = before.Order().ToList();
        var @new = after.Order().ToList();
        if (old.SequenceEqual(@new))
        {
            return;
        }

        using var diff = JsonSerializer.SerializeToDocument(new { groups = new { old, @new } }, JsonSerializerOptions.Web);
        await audit.WriteAsync(scope, new AuditEntry("update", "section_group", section.Id, offering.InitiatingFacultyId, diff, SemesterId: offering.SemesterId), ct);
    }
}
