using Genesis.Api.Infrastructure.ProblemDetails;
using Genesis.Api.Modules.Availability.Persistence;
using Genesis.Api.Modules.Availability.Public;
using Genesis.Contracts.Availability;
using Microsoft.EntityFrameworkCore;

namespace Genesis.Api.Modules.Availability.Application;

/// <summary>
/// The availability behind the endpoints (D-28, D-29): the teacher and a secretariat of an affiliated faculty edit it, the
/// general secretariat reads it. When the editor is not the teacher and the teacher has an account, the write runs with that
/// account as <c>OnBehalfOf</c>, so every audit event of the write names the user it was made for.
/// </summary>
internal sealed class Availabilities(AvailabilityWriter writer, AvailabilityReadScope reader, TeacherAccess access, AvailabilityService service)
{
    /// <summary>The availability of the teacher in the semester with its tag; 403 for a caller who is neither the general secretariat, an affiliated secretariat nor the teacher.</summary>
    public Task<AvailabilityResult<AvailabilityInfo>> GetAsync(Guid teacherId, Guid? semesterId, CancellationToken ct)
    {
        if (semesterId is null)
        {
            return Task.FromResult(MissingSemester());
        }

        return reader.ReadAsync(
            async scope =>
            {
                await using var db = scope.CreateDbContext<AvailabilityDbContext>();
                var teacher = await db.Teachers.AsNoTracking().FirstOrDefaultAsync(t => t.Id == teacherId, ct);
                if (teacher is null)
                {
                    return AvailabilityValidation.NotFound<AvailabilityInfo>("teacher");
                }

                var assignments = await db.Assignments.AsNoTracking().Where(a => a.TeacherId == teacherId).ToListAsync(ct);
                var standing = await access.StandingAsync(TeacherViews.Faculties(teacher, assignments), teacher.UserId, ct);
                return standing.Institutional || standing.CanEditAvailability
                    ? await service.GetAsync(scope, teacherId, semesterId.Value, ct)
                    : AvailabilityResult.Failed<AvailabilityInfo>(AvailabilityValidation.NotAffiliated());
            },
            ct);
    }

    /// <summary>Replaces the availability of the teacher in the semester. Needs the collection's entity tag in <c>If-Match</c>.</summary>
    public async Task<AvailabilityResult<AvailabilityInfo>> PutAsync(Guid teacherId, Guid? semesterId, AvailabilityUpdate? body, HttpRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (semesterId is null)
        {
            return MissingSemester();
        }

        if (body is null)
        {
            return AvailabilityValidation.InvalidResult<AvailabilityInfo>(new() { ["body"] = ["A list of intervals is required."] }, "The availability is not valid.");
        }

        // The teacher's account is read first because the audit context of a unit of work is fixed when it opens.
        var account = await reader.ReadAsync(
            async scope =>
            {
                await using var db = scope.CreateDbContext<AvailabilityDbContext>();
                return await db.Teachers.AsNoTracking().Where(t => t.Id == teacherId).Select(t => new { t.UserId }).FirstOrDefaultAsync(ct);
            },
            ct);
        if (account is null)
        {
            return AvailabilityValidation.NotFound<AvailabilityInfo>("teacher");
        }

        Guid? onBehalfOf = access.IsCaller(account.UserId) ? null : account.UserId;
        return await writer.RunAsync(
            scope => service.ReplaceAsync(scope, teacherId, semesterId.Value, body.Intervals, tag => AvailabilityPreconditions.Check(request, tag), ct),
            ct,
            onBehalfOf);
    }

    private static AvailabilityResult<AvailabilityInfo> MissingSemester() =>
        AvailabilityResult.Failed<AvailabilityInfo>(
            StatusCodes.Status400BadRequest,
            ErrorCodes.MalformedRequest,
            "The semester query parameter is required.",
            new Dictionary<string, string[]> { ["semester"] = ["Name the semester."] });
}
