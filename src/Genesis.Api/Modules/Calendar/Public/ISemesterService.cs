using Genesis.Api.Infrastructure.Persistence;

namespace Genesis.Api.Modules.Calendar.Public;

/// <summary>Semester lookup for other modules (P05 §6.1).</summary>
public interface ISemesterService
{
    /// <summary>Finds a semester, or null when it does not exist or is not visible to the caller.</summary>
    Task<SemesterSummary?> FindAsync(Guid id, CancellationToken ct);

    /// <summary>Finds a semester inside the caller's transaction, or null when it does not exist or is not visible to the caller.</summary>
    Task<SemesterSummary?> FindAsync(IUnitOfWorkScope scope, Guid id, CancellationToken ct);
}

/// <summary>The identity, dates and status of a semester.</summary>
/// <param name="Id">Identifier.</param>
/// <param name="Number">Semester number within its academic year.</param>
/// <param name="StartDate">First day.</param>
/// <param name="EndDate">Last day.</param>
/// <param name="Status">One of <c>setup</c>, <c>planning</c>, <c>teaching</c>, <c>archived</c>.</param>
/// <param name="WeekCount">Number of teaching weeks.</param>
/// <param name="AcademicYearId">The academic year the semester belongs to.</param>
public sealed record SemesterSummary(Guid Id, int Number, DateOnly StartDate, DateOnly EndDate, string Status, int WeekCount, Guid AcademicYearId);
