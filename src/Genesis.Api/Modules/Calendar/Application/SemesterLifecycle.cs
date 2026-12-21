using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Modules.Calendar.Domain;
using Genesis.Api.Modules.Calendar.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Genesis.Api.Modules.Calendar.Application;

/// <summary>
/// The date-driven transition of a semester from <c>planning</c> to <c>teaching</c>. It is a plain domain command: no
/// hosted service runs it here, a scheduled job calls it. "Today" is the date in the institution's time zone, so the
/// switch happens at local midnight whatever the daylight-saving offset is.
/// </summary>
internal sealed class SemesterLifecycle(IUnitOfWork unitOfWork, IInstitutionTimeZone institutionTimeZone)
{
    /// <summary>Moves every <c>planning</c> semester whose start date has come to <c>teaching</c>; running it again changes nothing.</summary>
    /// <returns>The number of semesters advanced.</returns>
    public async Task<int> AdvanceDueSemesters(TimeProvider timeProvider, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);

        var (today, due) = await FindDueAsync(timeProvider, ct);
        var advanced = 0;
        foreach (var semesterId in due)
        {
            if (await AdvanceAsync(semesterId, today, ct))
            {
                advanced++;
            }
        }

        return advanced;
    }

    private static RlsContext SystemContext() => new SystemRlsContextProvider().Current;

    private async Task<(DateOnly Today, List<Guid> Due)> FindDueAsync(TimeProvider timeProvider, CancellationToken ct)
    {
        await using var scope = await unitOfWork.BeginAsync(SystemContext(), ct);
        var zone = await institutionTimeZone.GetAsync(scope, ct);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(timeProvider.GetUtcNow(), zone).DateTime);

        await using var db = scope.CreateDbContext<CalendarDbContext>();
        var due = await db.Semesters.AsNoTracking()
            .Where(s => s.Status == SemesterStatus.Planning && s.StartDate <= today)
            .OrderBy(s => s.Id)
            .Select(s => s.Id)
            .ToListAsync(ct);
        return (today, due);
    }

    /// <summary>One semester in its own transaction: lock, re-read under the lock, change, commit. A concurrent change that got there first is respected.</summary>
    private async Task<bool> AdvanceAsync(Guid semesterId, DateOnly today, CancellationToken ct)
    {
        await using var scope = await unitOfWork.BeginAsync(SystemContext(), ct);
        await SemesterLock.AcquireAsync(scope, semesterId, ct);

        await using var db = scope.CreateDbContext<CalendarDbContext>();
        var semester = await db.Semesters.FirstOrDefaultAsync(s => s.Id == semesterId, ct);
        if (semester is null || semester.Status != SemesterStatus.Planning || semester.StartDate > today)
        {
            return false;
        }

        semester.Status = SemesterStatus.Teaching;
        await db.SaveChangesAsync(ct);
        await scope.CommitAsync(ct);
        return true;
    }
}
