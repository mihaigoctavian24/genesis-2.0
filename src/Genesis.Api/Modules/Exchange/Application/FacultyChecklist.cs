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

    /// <summary>The checklist of <paramref name="facultyId"/> for the semester, for the secretariat of that faculty and the general level.</summary>
    public async Task<IResult> GetAsync(Guid facultyId, Guid? semesterId, HttpRequest request, HttpResponse response, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(response);

        if (!await caller.IsInAnyRoleAsync(GlobalReaders, ct) && !await facultyScope.CanManageAsync(facultyId, ct))
        {
            return ProblemResults.Problem(StatusCodes.Status403Forbidden, ErrorCodes.Forbidden, "The caller may not see the checklist of this faculty.");
        }

        if (semesterId is null)
        {
            return SemesterProblem("The semester is required.");
        }

        await using var scope = await unitOfWork.BeginAsync(await caller.GetRlsContextAsync(ct), ct);
        var semester = await semesters.FindAsync(scope, semesterId.Value, ct);
        if (semester is null)
        {
            return SemesterProblem("The semester does not exist.");
        }

        if (await curriculum.FindFacultyAsync(scope, facultyId, ct) is null)
        {
            return UndisclosedResource.NotFound();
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

        var tag = ConcurrencyHeaders.ForCollection(
            $"checklist:{facultyId:N}:{semester.Id:N}",
            steps.Select(s => ($"{s.Key}|{s.Status}|{s.Done}|{s.Total}|{s.Issues}", 0u)));
        return ConditionalGet.Respond(request, response, tag, new OnboardingChecklistDto(facultyId, semester.Id, steps));
    }

    private static OnboardingStepDto Progress(string key, int done, int total, int issues) =>
        new(key, done == 0 ? Missing : done < total ? Incomplete : Done, done, total, issues);

    private static ProblemHttpResult SemesterProblem(string message) =>
        ProblemResults.Problem(
            StatusCodes.Status422UnprocessableEntity,
            ErrorCodes.ValidationFailed,
            message,
            new Dictionary<string, string[]> { ["semester"] = [message] });
}
