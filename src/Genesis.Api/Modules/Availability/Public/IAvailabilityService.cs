using Genesis.Api.Infrastructure.Persistence;
using Genesis.Contracts.Availability;

namespace Genesis.Api.Modules.Availability.Public;

/// <summary>
/// The recurrent availability of the teachers for the modules that read or replace it inside a transaction of their own
/// (the rule checks, the checklist and imports). Each teacher has one availability per semester, valid at every faculty the
/// teacher is affiliated with. Every member works in the caller's scope.
/// </summary>
public interface IAvailabilityService
{
    /// <summary>The availability of the teacher in the semester with its entity tag, or 404 when either does not exist; no intervals when none was entered.</summary>
    Task<AvailabilityResult<AvailabilityInfo>> GetAsync(IUnitOfWorkScope scope, Guid teacherId, Guid semesterId, CancellationToken ct);

    /// <summary>
    /// Replaces the availability. Only the teacher and a faculty secretariat of a faculty the teacher is affiliated with may
    /// (403 <c>availability.teacher.not_affiliated</c> otherwise); the intervals are checked against the institutional window,
    /// the five-minute grid, the semester's weeks and each other. <paramref name="precondition"/> receives the current tag.
    /// </summary>
    Task<AvailabilityResult<AvailabilityInfo>> ReplaceAsync(
        IUnitOfWorkScope scope,
        Guid teacherId,
        Guid semesterId,
        IReadOnlyList<AvailabilityIntervalDto> intervals,
        Func<string, AvailabilityFailure?>? precondition,
        CancellationToken ct);

    /// <summary>Whether the teacher has entered any interval in the semester.</summary>
    Task<bool> HasAvailabilityAsync(IUnitOfWorkScope scope, Guid teacherId, Guid semesterId, CancellationToken ct);

    /// <summary>The number of teachers affiliated with the faculty who have entered an availability in the semester.</summary>
    Task<int> CountTeachersWithAvailabilityAsync(IUnitOfWorkScope scope, Guid facultyId, Guid semesterId, CancellationToken ct);
}

/// <summary>An availability with the entity tag of its collection.</summary>
/// <param name="Availability">The availability in its API form.</param>
/// <param name="ETag">The tag of the collection of intervals.</param>
public sealed record AvailabilityInfo(AvailabilityDto Availability, string ETag);
