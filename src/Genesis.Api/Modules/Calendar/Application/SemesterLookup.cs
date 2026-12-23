using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Modules.Calendar.Public;

namespace Genesis.Api.Modules.Calendar.Application;

/// <summary>
/// Semester lookup for the other modules (<see cref="ISemesterService"/>). It holds no unit of work: the scope-taking
/// overload reads in the caller's transaction and the other opens one through <see cref="CalendarReadScope"/>.
/// </summary>
internal sealed class SemesterLookup(CalendarReadScope readScope, SemesterQueries queries, IInstitutionTimeZone institutionTimeZone, TimeProvider time) : ISemesterService
{
    /// <inheritdoc />
    public Task<SemesterSummary?> FindAsync(Guid id, CancellationToken ct) =>
        readScope.ReadAsync(scope => queries.FindSummaryAsync(scope, id, ct), ct);

    /// <inheritdoc />
    public Task<SemesterSummary?> FindAsync(IUnitOfWorkScope scope, Guid id, CancellationToken ct) =>
        queries.FindSummaryAsync(scope, id, ct);

    /// <inheritdoc />
    public async Task<SemesterSummary?> FindCurrentAsync(IUnitOfWorkScope scope, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);

        var zone = await institutionTimeZone.GetAsync(scope, ct);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(time.GetUtcNow(), zone).DateTime);
        return await queries.FindCurrentSummaryAsync(scope, today, ct);
    }
}
