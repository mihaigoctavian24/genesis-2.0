using Genesis.Api.Infrastructure.Caching;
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
internal sealed partial class SemesterLifecycle(IUnitOfWork unitOfWork, IInstitutionTimeZone institutionTimeZone, ReferenceDataCache cache, ILogger<SemesterLifecycle> logger)
{
    /// <summary>
    /// Moves every <c>planning</c> semester whose start date has come to <c>teaching</c>; running it again changes nothing.
    /// Each semester runs in its own transaction: one whose lock wait runs past the lock timeout or deadlocks (a
    /// publication or a calendar write holds it) is logged, reported in <see cref="SemesterAdvanceRun.Busy"/> and left for
    /// the next run, and the others still advance.
    /// </summary>
    /// <returns>The semesters advanced and those skipped because they were busy.</returns>
    public async Task<SemesterAdvanceRun> AdvanceDueSemesters(TimeProvider timeProvider, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);

        var (today, due) = await FindDueAsync(timeProvider, ct);
        var advanced = 0;
        var busy = new List<Guid>();
        foreach (var semesterId in due)
        {
            try
            {
                if (await AdvanceAsync(semesterId, today, ct))
                {
                    advanced++;
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException && PostgresErrors.IsRetryable(exception))
            {
                busy.Add(semesterId);
                LogSemesterBusy(semesterId, PostgresErrors.Unwrap(exception)?.SqlState);
            }
        }

        return new SemesterAdvanceRun(advanced, busy);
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
        cache.InvalidateAfterCommit(scope, ReferenceTags.Calendar(semesterId), ReferenceTags.CalendarYears);
        await scope.CommitAsync(ct);
        return true;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Semester {SemesterId} was busy (SQLSTATE {SqlState}) and did not advance to teaching; the next run retries it.")]
    private partial void LogSemesterBusy(Guid semesterId, string? sqlState);
}

/// <summary>The outcome of one run of <see cref="SemesterLifecycle.AdvanceDueSemesters"/>.</summary>
/// <param name="Advanced">The number of semesters moved to <c>teaching</c>.</param>
/// <param name="Busy">The due semesters skipped because their lock could not be taken (lock timeout or deadlock); the next run retries them.</param>
internal sealed record SemesterAdvanceRun(int Advanced, IReadOnlyList<Guid> Busy);
