using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Modules.Calendar.Persistence;
using Genesis.Api.Modules.Calendar.Public;
using Microsoft.EntityFrameworkCore;

namespace Genesis.Api.Modules.Calendar.Application;

/// <summary>
/// Time-grid lookup for the other modules (<see cref="ITimeGridService"/>). It reads in the caller's transaction and holds no
/// unit of work, so it keeps the promise of a scope-taking port.
/// </summary>
internal sealed class TimeGridLookup : ITimeGridService
{
    /// <inheritdoc />
    public async Task<TimeGridSummary?> FindAsync(IUnitOfWorkScope scope, Guid id, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);

        await using var db = scope.CreateDbContext<CalendarDbContext>();
        return await db.TimeGrids.AsNoTracking()
            .Where(g => g.Id == id)
            .Select(g => new TimeGridSummary(g.Id, g.TickMinutes, g.SessionMinutes))
            .FirstOrDefaultAsync(ct);
    }
}
