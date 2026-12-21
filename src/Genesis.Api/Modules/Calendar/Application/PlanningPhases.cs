using System.Globalization;
using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.Http;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Infrastructure.ProblemDetails;
using Genesis.Api.Modules.Calendar.Domain;
using Genesis.Api.Modules.Calendar.Persistence;
using Genesis.Contracts.Calendar;
using Microsoft.EntityFrameworkCore;

namespace Genesis.Api.Modules.Calendar.Application;

/// <summary>The planning phases of a semester with the entity tag of the collection.</summary>
/// <param name="Phases">The phases ordered by number; empty until the general secretariat sets them.</param>
/// <param name="ETag">The collection entity tag over the semester and (phase number, row version).</param>
internal sealed record PhasesView(IReadOnlyList<PlanningPhaseDto> Phases, string ETag);

/// <summary>
/// <c>GET</c> and <c>PUT /semesters/{id}/phases</c>: the dates of the six planning phases 0 to 5. The phases guide the
/// faculties and never block an operation, so the write is not structural: it stays allowed after publication, but it is
/// serialised by the semester lock like every other write to the semester.
/// </summary>
internal sealed class PlanningPhases(IUnitOfWork unitOfWork, ICallerContext caller, CalendarAccess access)
{
    /// <summary>The number of phases of a semester; they are numbered 0 to <c>PhaseCount - 1</c>.</summary>
    public const int PhaseCount = 6;

    /// <summary>The phases of a semester with their collection entity tag, or 404 when the semester is invisible.</summary>
    public async Task<CalendarResult<PhasesView>> ListAsync(Guid id, CancellationToken ct)
    {
        var context = await caller.GetRlsContextAsync(ct);
        await using var scope = await unitOfWork.BeginAsync(context, ct);
        await using var db = scope.CreateDbContext<CalendarDbContext>();

        var loaded = await access.LoadVisibleSemesterAsync(db, id, forWrite: false, ct);
        if (!loaded.IsSuccess)
        {
            return loaded.FailureAs<PhasesView>();
        }

        return CalendarResult<PhasesView>.Success(await ReadAsync(db, id, ct));
    }

    /// <summary>
    /// Sets the six phases under the semester lock. Order of refusals: lock wait (409 busy), unknown or invisible (404),
    /// archived (409), missing or stale <c>If-Match</c> (428, 412), then the body (422). Nothing is saved when any phase is wrong.
    /// </summary>
    public async Task<CalendarResult<PhasesView>> ReplaceAsync(Guid id, IReadOnlyList<PlanningPhaseInput>? body, HttpRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);

        var context = await caller.GetRlsContextAsync(ct);
        await using var scope = await unitOfWork.BeginAsync(context, ct);

        var locked = await StructuralGuard.LockAndCheckAsync(scope, id, structural: false, ct);
        if (!locked.IsSuccess)
        {
            return locked.FailureAs<PhasesView>();
        }

        await using var db = scope.CreateDbContext<CalendarDbContext>();
        try
        {
            var loaded = await access.LoadVisibleSemesterAsync(db, id, forWrite: true, ct);
            if (!loaded.IsSuccess)
            {
                return loaded.FailureAs<PhasesView>();
            }

            var existing = await db.PlanningPhases.Where(p => p.SemesterId == id).ToListAsync(ct);
            if (Preconditions.Check(request, CollectionTag(id, existing)) is { } refused)
            {
                return CalendarResult<PhasesView>.Failed(refused);
            }

            var wanted = Validate(body);
            if (!wanted.IsSuccess)
            {
                return wanted.FailureAs<PhasesView>();
            }

            Apply(db, id, existing, wanted.Value, context.UserId);
            await db.SaveChangesAsync(ct);

            db.ChangeTracker.Clear();
            var view = await ReadAsync(db, id, ct);
            await scope.CommitAsync(ct);
            return CalendarResult<PhasesView>.Success(view);
        }
        catch (Exception exception) when (exception is not OperationCanceledException && CalendarErrors.Translate<PhasesView>(exception) is { } failure)
        {
            return failure;
        }
    }

    /// <summary>The entity tag of the phases of a semester: the semester, then the phase numbers and row versions.</summary>
    public static string CollectionTag(Guid semesterId, IEnumerable<PlanningPhase> phases) =>
        ConcurrencyHeaders.ForCollection(semesterId.ToString("N"), phases.Select(p => (p.PhaseNo.ToString(CultureInfo.InvariantCulture), p.Version)));

    public static PlanningPhaseDto ToDto(PlanningPhase phase) => new(phase.PhaseNo, phase.Name, phase.StartsOn, phase.EndsOn);

    // The body is exactly the six phases 0 to 5, each within the calendar's date bounds and ending no earlier than it
    // starts, and every phase starting and ending no earlier than the one before it (UC-SG-01, 6a). A phase out of order is named by its number in `phases[n]`.
    private static CalendarResult<PlanningPhaseInput[]> Validate(IReadOnlyList<PlanningPhaseInput>? body)
    {
        if (body is null)
        {
            return Invalid("The body is the list of the six planning phases.", new Dictionary<string, string[]> { ["phases"] = ["A list of six phases is required."] });
        }

        if (body.Count != PhaseCount)
        {
            return Invalid(
                string.Create(CultureInfo.InvariantCulture, $"A semester has exactly {PhaseCount} planning phases, numbered 0 to {PhaseCount - 1}."),
                new Dictionary<string, string[]> { ["phases"] = [string.Create(CultureInfo.InvariantCulture, $"{body.Count} phases given, {PhaseCount} required.")] });
        }

        var errors = new Dictionary<string, string[]>();
        var byNumber = new PlanningPhaseInput?[PhaseCount];
        for (var i = 0; i < body.Count; i++)
        {
            var path = string.Create(CultureInfo.InvariantCulture, $"phases[{i}]");
            var item = body[i];
            if (item is null)
            {
                errors[path] = ["A phase entry is empty."];
            }
            else if (item.PhaseNo is < 0 or >= PhaseCount)
            {
                errors[path + ".phaseNo"] = [string.Create(CultureInfo.InvariantCulture, $"Phases are numbered 0 to {PhaseCount - 1}.")];
            }
            else if (byNumber[item.PhaseNo] is not null)
            {
                errors[path + ".phaseNo"] = [string.Create(CultureInfo.InvariantCulture, $"Phase {item.PhaseNo} is given twice.")];
            }
            else if (item.StartsOn < SemesterSetup.EarliestDate || item.EndsOn > SemesterSetup.LatestDate)
            {
                // A second barrier behind the required JSON members: a defaulted date (0001-01-01) is never stored.
                errors[path] = [string.Create(CultureInfo.InvariantCulture, $"Phase dates must lie between {SemesterSetup.EarliestDate:yyyy-MM-dd} and {SemesterSetup.LatestDate:yyyy-MM-dd}.")];
                byNumber[item.PhaseNo] = item;
            }
            else if (item.StartsOn > item.EndsOn)
            {
                errors[path] = [string.Create(CultureInfo.InvariantCulture, $"Phase {item.PhaseNo} ends on {item.EndsOn:yyyy-MM-dd}, before it starts on {item.StartsOn:yyyy-MM-dd}.")];
                byNumber[item.PhaseNo] = item;
            }
            else
            {
                byNumber[item.PhaseNo] = item;
            }
        }

        if (errors.Count > 0)
        {
            return Invalid("The planning phases are not valid.", errors);
        }

        var ordered = new PlanningPhaseInput[PhaseCount];
        for (var number = 0; number < PhaseCount; number++)
        {
            ordered[number] = byNumber[number]!;
            if (number > 0 && (ordered[number].StartsOn < ordered[number - 1].StartsOn || ordered[number].EndsOn < ordered[number - 1].EndsOn))
            {
                errors[string.Create(CultureInfo.InvariantCulture, $"phases[{number}]")] =
                [
                    string.Create(CultureInfo.InvariantCulture, $"Phase {number} must not start or end before phase {number - 1}."),
                ];
            }
        }

        return errors.Count > 0
            ? Invalid("The planning phases are not in chronological order.", errors)
            : CalendarResult<PlanningPhaseInput[]>.Success(ordered);
    }

    private static CalendarResult<PlanningPhaseInput[]> Invalid(string detail, Dictionary<string, string[]> errors) =>
        CalendarResult<PlanningPhaseInput[]>.Failed(StatusCodes.Status422UnprocessableEntity, ErrorCodes.ValidationFailed, detail, errors);

    private static void Apply(CalendarDbContext db, Guid semesterId, List<PlanningPhase> existing, PlanningPhaseInput[] wanted, Guid? actor)
    {
        var byNumber = existing.ToDictionary(p => (int)p.PhaseNo);
        foreach (var item in wanted)
        {
            if (byNumber.TryGetValue(item.PhaseNo, out var phase))
            {
                phase.StartsOn = item.StartsOn;
                phase.EndsOn = item.EndsOn;
            }
            else
            {
                db.PlanningPhases.Add(new PlanningPhase(semesterId, (short)item.PhaseNo, item.StartsOn, item.EndsOn) { CreatedBy = actor });
            }
        }
    }

    private static async Task<PhasesView> ReadAsync(CalendarDbContext db, Guid semesterId, CancellationToken ct)
    {
        var rows = await db.PlanningPhases.AsNoTracking().Where(p => p.SemesterId == semesterId).OrderBy(p => p.PhaseNo).ToListAsync(ct);
        return new PhasesView([.. rows.Select(ToDto)], CollectionTag(semesterId, rows));
    }
}
