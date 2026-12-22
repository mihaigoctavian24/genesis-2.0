using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Infrastructure.ProblemDetails;
using Genesis.Api.Modules.Academic.Domain;
using Genesis.Api.Modules.Academic.Persistence;
using Genesis.Api.Modules.Academic.Public;
using Genesis.Api.Modules.Calendar.Public;
using Genesis.Contracts.Academic;
using Microsoft.EntityFrameworkCore;

namespace Genesis.Api.Modules.Academic.Application;

/// <summary>
/// Creates the offerings of a semester from the curricula (D-18, SRS-ACA-05, SRS-ACA-06), inside the caller's transaction: the
/// offering of each course of the chosen programmes and years of study, its components from the nominal weekly hours, its
/// default audience, its sections by the level of each activity, and the meeting series of every component. It holds no unit of
/// work and commits nothing, and it never reads the cached calendar.
/// </summary>
internal sealed class OfferingGenerator(
    ISemesterService semesters,
    ISemesterCalendar calendar,
    ITimeGridService grids,
    AcademicAccess access)
{
    /// <summary>Most programmes one generation covers.</summary>
    public const int MaxPrograms = 50;

    /// <summary>The session length used when a programme's time grid cannot be read.</summary>
    private const int DefaultSessionMinutes = 80;

    /// <summary>Most years of study one generation covers.</summary>
    public const int MaxStudyYears = 6;

    /// <summary>Why a course was not offered.</summary>
    public static class SkipReasons
    {
        public const string NoHours = "no_hours";
        public const string SessionsOutOfRange = "sessions_out_of_range";
        public const string PeriodMissing = "period_missing";
        public const string NoGroups = "no_groups";
        public const string JointAudience = "joint_audience";
    }

    /// <summary>What happened to one course.</summary>
    internal enum Outcome
    {
        Created,
        Completed,
        Existing,
        Skipped,
    }

    /// <summary>The result of offering one course.</summary>
    /// <param name="Outcome">What happened.</param>
    /// <param name="Reason">Why the course was skipped; null otherwise.</param>
    /// <param name="Offering">The offering that was created or completed; null otherwise.</param>
    internal sealed record CourseResult(Outcome Outcome, string? Reason = null, CourseOffering? Offering = null);

    /// <summary>The semester a generation runs for, with its calendar read in the caller's transaction.</summary>
    internal sealed record Run(SemesterSummary Semester, SemesterCalendarView Calendar);

    private sealed record ProgramRun(StudyProgram Program, int SessionMinutes, string PeriodCode, Guid? PeriodId, int PeriodWeeks, IReadOnlyList<TreeNode> Nodes);

    private sealed record Planned(string Activity, int Sessions, SectionLayoutResult Layout);

    /// <summary>Generates the offerings of <paramref name="request"/>; all of it or nothing.</summary>
    public async Task<AcademicResult<OfferingGenerationResultDto>> GenerateAsync(IUnitOfWorkScope scope, OfferingGenerationRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);

        var errors = new Dictionary<string, string[]>();
        if (request is null)
        {
            return AcademicValidation.InvalidResult<OfferingGenerationResultDto>(new() { ["body"] = ["A generation request is required."] }, "The request is not valid.");
        }

        var programIds = (request.ProgramIds ?? []).Distinct().ToList();
        var years = (request.StudyYears ?? []).Distinct().ToList();
        if (request.SemesterId == Guid.Empty)
        {
            errors["semesterId"] = ["A semester is required."];
        }

        if (programIds.Count is 0 or > MaxPrograms)
        {
            errors["programIds"] = [$"Name 1 to {MaxPrograms} programs."];
        }

        if (years.Count is 0 or > MaxStudyYears || years.Any(y => y is < 1 or > 6))
        {
            errors["studyYears"] = [$"Name 1 to {MaxStudyYears} years of study, each from 1 to 6."];
        }

        if (errors.Count > 0)
        {
            return AcademicValidation.InvalidResult<OfferingGenerationResultDto>(errors, "The request is not valid.");
        }

        await using var db = scope.CreateDbContext<AcademicDbContext>();
        try
        {
            var programs = await db.Programs.AsNoTracking().Where(p => programIds.Contains(p.Id)).ToListAsync(ct);
            if (programs.Count != programIds.Count)
            {
                return AcademicValidation.InvalidResult<OfferingGenerationResultDto>(new() { ["programIds"] = ["A program does not exist."] }, "The request is not valid.");
            }

            // Every faculty is checked before anything is read or written, so a foreign program refuses the whole request.
            foreach (var faculty in programs.Select(p => p.FacultyId).Distinct())
            {
                if (await access.RequireManageAsync(faculty, ct) is { } forbidden)
                {
                    return AcademicResult.Failed<OfferingGenerationResultDto>(forbidden);
                }
            }

            var begun = await BeginAsync(scope, request.SemesterId, ct);
            if (!begun.IsSuccess)
            {
                return begun.FailureAs<OfferingGenerationResultDto>();
            }

            var run = begun.Value;
            var shortYears = years.Select(y => (short)y).ToList();
            var courses = await db.Courses.AsNoTracking()
                .Where(c => programIds.Contains(c.OwnerProgramId) && shortYears.Contains(c.StudyYear) && c.SemesterNo == run.Semester.Number)
                .ToListAsync(ct);
            courses = [.. courses.OrderBy(c => c.OwnerProgramId).ThenBy(c => c.StudyYear).ThenBy(c => c.Code, StringComparer.Ordinal)];

            var courseIds = courses.Select(c => c.Id).ToList();
            var existing = await db.Offerings.AsNoTracking()
                .Where(o => o.SemesterId == run.Semester.Id && courseIds.Contains(o.CourseId))
                .ToDictionaryAsync(o => o.CourseId, ct);
            var existingIds = existing.Values.Select(o => o.Id).ToList();
            var activities = (await db.Components.AsNoTracking()
                    .Where(c => existingIds.Contains(c.OfferingId))
                    .Select(c => new { c.OfferingId, c.ActivityType })
                    .ToListAsync(ct))
                .ToLookup(c => c.OfferingId, c => c.ActivityType);

            var programRuns = new Dictionary<Guid, ProgramRun>();
            foreach (var program in programs)
            {
                programRuns[program.Id] = await PrepareProgramAsync(scope, db, run, program, ct);
            }

            int created = 0, completed = 0, alreadyThere = 0;
            var skipped = new List<OfferingSkippedDto>();
            foreach (var course in courses)
            {
                existing.TryGetValue(course.Id, out var offering);
                var result = await OfferCourseAsync(
                    scope,
                    db,
                    run,
                    programRuns[course.OwnerProgramId],
                    course,
                    offering,
                    offering is null ? [] : [.. activities[offering.Id]],
                    null,
                    ct);
                if (!result.IsSuccess)
                {
                    return result.FailureAs<OfferingGenerationResultDto>();
                }

                var courseResult = result.Value;
                switch (courseResult.Outcome)
                {
                    case Outcome.Created:
                        created++;
                        break;
                    case Outcome.Completed:
                        completed++;
                        break;
                    case Outcome.Existing:
                        alreadyThere++;
                        break;
                    default:
                        skipped.Add(new OfferingSkippedDto(course.Id, course.Code, courseResult.Reason!));
                        break;
                }
            }

            return AcademicResult.Success(new OfferingGenerationResultDto(created, completed, alreadyThere, skipped));
        }
        catch (Exception exception) when (exception is not OperationCanceledException && AcademicErrors.Translate<OfferingGenerationResultDto>(exception) is { } failure)
        {
            return failure;
        }
    }

    /// <summary>
    /// Offers one course the way the generation does. A course that is already offered is 409; a course that cannot be offered
    /// is 422 naming the reason. The caller has already checked the course's faculty.
    /// </summary>
    public async Task<AcademicResult<CourseOffering>> CreateAsync(IUnitOfWorkScope scope, OfferingCreate create, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);
        if (create is null)
        {
            return AcademicValidation.InvalidResult<CourseOffering>(new() { ["body"] = ["An offering definition is required."] }, "The offering is not valid.");
        }

        await using var db = scope.CreateDbContext<AcademicDbContext>();
        try
        {
            var course = await db.Courses.AsNoTracking().FirstOrDefaultAsync(c => c.Id == create.CourseId, ct);
            if (course is null)
            {
                return AcademicValidation.InvalidResult<CourseOffering>(new() { ["courseId"] = ["The course does not exist."] }, "The offering is not valid.");
            }

            var program = await db.Programs.AsNoTracking().FirstAsync(p => p.Id == course.OwnerProgramId, ct);
            if (await access.RequireManageAsync(program.FacultyId, ct) is { } forbidden)
            {
                return AcademicResult.Failed<CourseOffering>(forbidden);
            }

            var begun = await BeginAsync(scope, create.SemesterId, ct);
            if (!begun.IsSuccess)
            {
                return begun.FailureAs<CourseOffering>();
            }

            var run = begun.Value;
            if (await db.Offerings.AsNoTracking().AnyAsync(o => o.CourseId == course.Id && o.SemesterId == run.Semester.Id, ct))
            {
                return AcademicResult.Failed<CourseOffering>(StatusCodes.Status409Conflict, ErrorCodes.AcademicOfferingDuplicate, "The course is already offered in this semester.");
            }

            if (create.DeliveryPeriodId is { } period && run.Calendar.PeriodMask(period).IsEmpty)
            {
                return AcademicValidation.InvalidResult<CourseOffering>(new() { ["deliveryPeriodId"] = ["The semester has no such delivery period."] }, "The offering is not valid.");
            }

            var programRun = await PrepareProgramAsync(scope, db, run, program, ct);
            var result = await OfferCourseAsync(scope, db, run, programRun, course, null, [], create.DeliveryPeriodId, ct);
            if (!result.IsSuccess)
            {
                return result.FailureAs<CourseOffering>();
            }

            return result.Value.Outcome == Outcome.Created
                ? AcademicResult.Success(result.Value.Offering!)
                : AcademicValidation.InvalidResult<CourseOffering>(new() { ["courseId"] = [SkipMessage(result.Value.Reason)] }, "The course cannot be offered.");
        }
        catch (Exception exception) when (exception is not OperationCanceledException && AcademicErrors.Translate<CourseOffering>(exception) is { } failure)
        {
            return failure;
        }
    }

    /// <summary>The semester of a generation with its calendar, or 404 when it is not visible and 409 when it is archived.</summary>
    public async Task<AcademicResult<Run>> BeginAsync(IUnitOfWorkScope scope, Guid semesterId, CancellationToken ct)
    {
        var semester = await semesters.FindAsync(scope, semesterId, ct);
        if (semester is null)
        {
            return AcademicValidation.NotFound<Run>("semester");
        }

        if (semester.Status == "archived")
        {
            return AcademicResult.Failed<Run>(StatusCodes.Status409Conflict, ErrorCodes.CalendarSemesterArchived, "The semester is archived and no longer accepts changes.");
        }

        var view = await calendar.GetAsync(scope, semesterId, ct);
        return view is null ? AcademicValidation.NotFound<Run>("semester") : AcademicResult.Success(new Run(semester, view));
    }

    private async Task<ProgramRun> PrepareProgramAsync(IUnitOfWorkScope scope, AcademicDbContext db, Run run, StudyProgram program, CancellationToken ct)
    {
        var grid = await grids.FindAsync(scope, program.TimeGridId, ct);
        var code = program.CalendarMode == "modular" ? "M1" : "FULL";
        var periodId = run.Calendar.PeriodId(code);
        var weeks = periodId is { } id ? run.Calendar.PeriodMask(id).Count : 0;
        var nodes = await db.Groups.AsNoTracking()
            .Where(g => g.ProgramId == program.Id && g.AcademicYearId == run.Semester.AcademicYearId)
            .Select(g => new TreeNode(g.Id, g.ParentId, g.Kind, g.StudyYear, g.Code, g.Size))
            .ToListAsync(ct);
        return new ProgramRun(program, grid?.SessionMinutes ?? DefaultSessionMinutes, code, periodId, weeks, nodes);
    }

    private static async Task<AcademicResult<CourseResult>> OfferCourseAsync(
        IUnitOfWorkScope scope,
        AcademicDbContext db,
        Run run,
        ProgramRun program,
        Course course,
        CourseOffering? existing,
        HashSet<string> existingActivities,
        Guid? requestedPeriod,
        CancellationToken ct)
    {
        Guid periodId;
        int weeks;
        if (existing is not null)
        {
            periodId = existing.DeliveryPeriodId;
            weeks = run.Calendar.PeriodMask(periodId).Count;
        }
        else if (requestedPeriod is { } requested)
        {
            periodId = requested;
            weeks = run.Calendar.PeriodMask(requested).Count;
        }
        else if (program.PeriodId is { } standard && program.PeriodWeeks > 0)
        {
            periodId = standard;
            weeks = program.PeriodWeeks;
        }
        else
        {
            return Done(new CourseResult(Outcome.Skipped, SkipReasons.PeriodMissing));
        }

        // An offering being completed already has its audience, possibly with groups of other programmes and faculties that were
        // accepted; the new activity's sections cover every accepted audience group, not only the owner programme's year.
        (IReadOnlyList<TreeNode> Nodes, IReadOnlyList<TreeNode> Roots)? joint = existing is null ? null : await AcceptedAudienceTreeAsync(db, run, existing.Id, ct);

        var hours = NominalHours.FromJson(course.NominalWeeklyHoursJson);
        var planned = new List<Planned>();
        foreach (var activity in NominalHours.ActivityTypes)
        {
            if (existingActivities.Contains(activity))
            {
                continue;
            }

            var count = SessionCount.Compute(hours.GetValueOrDefault(activity), weeks, program.SessionMinutes);
            if (count.Reason == SessionCountReasons.NoHours)
            {
                continue;
            }

            if (count.Sessions is not { } sessions)
            {
                return Done(new CourseResult(Outcome.Skipped, SkipReasons.SessionsOutOfRange));
            }

            var layout = joint is { } tree
                ? SectionLayout.PlanFrom(tree.Nodes, tree.Roots, activity)
                : SectionLayout.Plan(program.Nodes, course.StudyYear, activity);
            if (layout.Sections.Count == 0)
            {
                return Done(new CourseResult(Outcome.Skipped, SkipReasons.NoGroups));
            }

            if (layout.Sections.DistinctBy(s => s.Label, StringComparer.Ordinal).Count() != layout.Sections.Count)
            {
                return Done(new CourseResult(Outcome.Skipped, SkipReasons.JointAudience));
            }

            planned.Add(new Planned(activity, sessions, layout));
        }

        if (planned.Count == 0)
        {
            return Done(existing is not null ? new CourseResult(Outcome.Existing) : new CourseResult(Outcome.Skipped, SkipReasons.NoHours));
        }

        var offering = existing;
        if (offering is null)
        {
            offering = new CourseOffering(course.Id, run.Semester.Id, program.Program.FacultyId, periodId) { CreatedBy = scope.Context.UserId };
            db.Offerings.Add(offering);
            var primary = true;
            foreach (var year in SectionLayout.YearNodes(program.Nodes, course.StudyYear))
            {
                db.Audiences.Add(new OfferingAudience(offering.Id, year.Id, primary) { CreatedBy = scope.Context.UserId });
                primary = false;
            }
        }

        var components = new List<OfferingComponent>();
        foreach (var plan in planned)
        {
            var component = new OfferingComponent(offering.Id, plan.Activity, (short)plan.Sessions, (short)program.SessionMinutes, plan.Layout.Level, DefaultRoomTypes.For(plan.Activity))
            {
                CreatedBy = scope.Context.UserId,
            };
            db.Components.Add(component);
            components.Add(component);
            foreach (var spec in plan.Layout.Sections)
            {
                var section = new ComponentSection(component.Id, offering.InitiatingFacultyId, spec.Label, spec.ExpectedSize) { CreatedBy = scope.Context.UserId };
                db.Sections.Add(section);
                db.SectionGroups.Add(new SectionGroup(section.Id, spec.GroupId) { CreatedBy = scope.Context.UserId });
            }
        }

        await db.SaveChangesAsync(ct);

        // The calendar of the run gives the period's weeks; the components of the course are derived in one write (WR-A-05).
        var derived = await SeriesDerivationService.DeriveAsync(scope, components, run.Calendar.PeriodMask(periodId), ct);
        if (!derived.IsSuccess)
        {
            return derived.FailureAs<CourseResult>();
        }

        db.ChangeTracker.Clear();
        return Done(new CourseResult(existing is null ? Outcome.Created : Outcome.Completed, Offering: offering));
    }

    private static AcademicResult<CourseResult> Done(CourseResult result) => AcademicResult.Success(result);

    // The accepted audience groups of an offering and the trees of their programmes in the semester's academic year.
    private static async Task<(IReadOnlyList<TreeNode> Nodes, IReadOnlyList<TreeNode> Roots)> AcceptedAudienceTreeAsync(
        AcademicDbContext db,
        Run run,
        Guid offeringId,
        CancellationToken ct)
    {
        var audience = await db.Audiences.AsNoTracking()
            .Where(a => a.OfferingId == offeringId && a.Status == "accepted")
            .Select(a => a.StudentGroupId)
            .ToListAsync(ct);
        var programs = await db.Groups.AsNoTracking().Where(g => audience.Contains(g.Id)).Select(g => g.ProgramId).Distinct().ToListAsync(ct);
        var nodes = await db.Groups.AsNoTracking()
            .Where(g => programs.Contains(g.ProgramId) && g.AcademicYearId == run.Semester.AcademicYearId)
            .Select(g => new TreeNode(g.Id, g.ParentId, g.Kind, g.StudyYear, g.Code, g.Size))
            .ToListAsync(ct);
        var roots = audience.ToHashSet();
        return (nodes, [.. nodes.Where(n => roots.Contains(n.Id))]);
    }

    private static string SkipMessage(string? reason) => reason switch
    {
        SkipReasons.NoHours => "The course has no weekly hours in its curriculum.",
        SkipReasons.SessionsOutOfRange => "An activity of the course would need fewer than 1 or more than 126 sessions.",
        SkipReasons.PeriodMissing => "The semester has no delivery period for the program's calendar.",
        SkipReasons.NoGroups => "The program has no student groups in this year of study.",
        SkipReasons.JointAudience => "The audience groups of the joint offering would give two sections the same label; add the activity by hand.",
        _ => "The course cannot be offered.",
    };
}
