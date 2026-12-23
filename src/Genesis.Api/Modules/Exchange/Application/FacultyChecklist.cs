using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.Http;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Infrastructure.ProblemDetails;
using Genesis.Api.Modules.Academic.Public;
using Genesis.Api.Modules.Availability.Public;
using Genesis.Api.Modules.Calendar.Public;
using Genesis.Api.Modules.Rules.Public;
using Genesis.Contracts.Exchange;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Genesis.Api.Modules.Exchange.Application;

/// <summary>
/// The onboarding checklist of a faculty (UC-SF-01): six steps, each counted by the module that owns the data through its public
/// port, in one read scope. It lives in Exchange, the module that already reads every lower module, because Academic cannot call
/// Availability or Rules. A step is <c>missing</c> when it has nothing, <c>incomplete</c> when it has some but not all of what it
/// needs or an item awaits attention, and <c>done</c> otherwise.
/// </summary>
internal sealed class FacultyChecklist(
    IUnitOfWork unitOfWork,
    ICallerContext caller,
    IFacultyScopeAuthorizer facultyScope,
    ISemesterService semesters,
    ICurriculumService curriculum,
    IGroupHierarchy groups,
    IOfferingService offerings,
    ITeacherDirectory teachers,
    IAvailabilityService availability,
    IRuleService rules)
{
    private const string Done = "done";
    private const string Incomplete = "incomplete";
    private const string Missing = "missing";

    private static readonly string[] GlobalReaders = [AppRoles.Admin, AppRoles.GeneralSecretariat];

    /// <summary>
    /// The checklist of <paramref name="facultyId"/> for the semester (an identifier or <c>current</c>), for the secretariat of that
    /// faculty and the general level.
    /// </summary>
    public async Task<IResult> GetAsync(Guid facultyId, string? semesterReference, HttpRequest request, HttpResponse response, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(response);

        if (!await caller.IsInAnyRoleAsync(GlobalReaders, ct) && !await facultyScope.CanManageAsync(facultyId, ct))
        {
            return ProblemResults.Problem(StatusCodes.Status403Forbidden, ErrorCodes.Forbidden, "The caller may not see the checklist of this faculty.");
        }

        if (string.IsNullOrWhiteSpace(semesterReference))
        {
            return SemesterProblem("The semester is required.");
        }

        await using var scope = await unitOfWork.BeginAsync(await caller.GetRlsContextAsync(ct), ct);
        var resolved = await semesters.ResolveAsync(scope, semesterReference, ct);
        switch (resolved.Outcome)
        {
            case SemesterReferenceOutcome.Malformed:
                return SemesterProblem("Use a semester identifier or current.");
            case SemesterReferenceOutcome.NotFound:
                return SemesterProblem("The semester does not exist.");
            case SemesterReferenceOutcome.NoCurrent:
                return ProblemResults.Problem(StatusCodes.Status404NotFound, ErrorCodes.SemesterNotCurrent, "No semester is current or upcoming.");
        }

        var checklist = await BuildAsync(scope, facultyId, resolved.Semester!, ct);
        return checklist is null
            ? UndisclosedResource.NotFound()
            : ConditionalGet.Respond(request, response, Tag(checklist), checklist);
    }

    /// <summary>
    /// The checklist of a faculty for a semester, counted in the caller's transaction; null when the faculty does not exist. It
    /// checks no access: the caller has done that.
    /// </summary>
    public async Task<OnboardingChecklistDto?> BuildAsync(IUnitOfWorkScope scope, Guid facultyId, SemesterSummary semester, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(semester);

        if (await curriculum.FindFacultyAsync(scope, facultyId, ct) is null)
        {
            return null;
        }

        var structure = await groups.CountsForFacultyAsync(scope, facultyId, semester.AcademicYearId, ct);
        var offered = await offerings.CountsForFacultyAsync(scope, facultyId, semester.Id, ct);
        var teacherCount = await teachers.CountAffiliatedAsync(scope, facultyId, ct);
        var withAvailability = await availability.CountTeachersWithAvailabilityAsync(scope, facultyId, semester.Id, ct);
        var ruleCount = await rules.CountForFacultyAsync(scope, facultyId, semester.Id, ct);
        var contradictions = (await rules.ContradictionsForFacultyAsync(scope, facultyId, semester.Id, ct)).Count;

        IReadOnlyList<OnboardingStepDto> steps =
        [
            new("programs", structure.Programs == 0 ? Missing : Done, structure.Programs, structure.Programs, 0),
            Progress("groups", structure.ProgramsWithGroups, structure.Programs, 0),
            new(
                "plans",
                offered.Components == 0 ? Missing : offered.ComponentsNeedingPattern > 0 ? Incomplete : Done,
                offered.Components - offered.ComponentsNeedingPattern,
                offered.Components,
                offered.ComponentsNeedingPattern),
            new("teachers", teacherCount == 0 ? Missing : Done, teacherCount, teacherCount, 0),
            Progress("availability", withAvailability, teacherCount, 0),
            new("rules", contradictions > 0 ? Incomplete : ruleCount == 0 ? Missing : Done, ruleCount, ruleCount, contradictions),
        ];

        return new OnboardingChecklistDto(facultyId, semester.Id, steps);
    }

    private static string Tag(OnboardingChecklistDto checklist) =>
        ConcurrencyHeaders.ForCollection(
            $"checklist:{checklist.FacultyId:N}:{checklist.SemesterId:N}",
            checklist.Steps.Select(s => ($"{s.Key}|{s.Status}|{s.Done}|{s.Total}|{s.Issues}", 0u)));

    private static OnboardingStepDto Progress(string key, int done, int total, int issues) =>
        new(key, done == 0 ? Missing : done < total ? Incomplete : Done, done, total, issues);

    private static ProblemHttpResult SemesterProblem(string message) =>
        ProblemResults.Problem(
            StatusCodes.Status422UnprocessableEntity,
            ErrorCodes.ValidationFailed,
            message,
            new Dictionary<string, string[]> { ["semester"] = [message] });
}
