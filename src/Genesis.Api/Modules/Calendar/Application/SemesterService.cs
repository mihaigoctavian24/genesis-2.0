using Genesis.Api.Infrastructure.Auth;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Infrastructure.ProblemDetails;
using Genesis.Api.Modules.Calendar.Persistence;
using Genesis.Api.Modules.Calendar.Public;
using Genesis.Contracts.Calendar;
using Microsoft.EntityFrameworkCore;

namespace Genesis.Api.Modules.Calendar.Application;

/// <summary>Creates semesters (<c>POST /semesters</c>) and looks them up for the other modules (<see cref="ISemesterService"/>).</summary>
internal sealed class SemesterService(IUnitOfWork unitOfWork, ICallerContext caller, SemesterQueries queries) : ISemesterService
{
    public Task<SemesterSummary?> FindAsync(Guid id, CancellationToken ct) => queries.FindSummaryAsync(id, ct);

    /// <summary>
    /// Creates the semester in <c>setup</c> with its proposed teaching weeks, the no-teaching days of the partial vacation
    /// weeks and the default periods, in one transaction.
    /// </summary>
    public async Task<CalendarResult<SemesterDto>> CreateAsync(SemesterCreate request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);

        var context = await caller.GetRlsContextAsync(ct);
        await using var scope = await unitOfWork.BeginAsync(context, ct);
        await using var db = scope.CreateDbContext<CalendarDbContext>();

        var year = await db.AcademicYears.AsNoTracking().FirstOrDefaultAsync(y => y.Id == request.AcademicYearId, ct);
        if (year is null)
        {
            return CalendarResult<SemesterDto>.Failed(
                StatusCodes.Status422UnprocessableEntity,
                ErrorCodes.ValidationFailed,
                "The academic year does not exist.",
                new Dictionary<string, string[]> { ["academicYearId"] = ["No academic year has this identifier."] });
        }

        var planned = SemesterSetup.Plan(request.Number, request.StartDate, request.EndDate, request.Vacations, year.StartDate, year.EndDate, string.Empty);
        if (!planned.IsSuccess)
        {
            return planned.FailureAs<SemesterDto>();
        }

        var plan = planned.Value;
        if (await SemesterSetup.FindOverlapAsync(db, year.Id, null, (short)plan.Number, plan.StartDate, plan.EndDate, ct) is { } other)
        {
            return SemesterSetup.Overlap<SemesterDto>(other);
        }

        try
        {
            var semester = SemesterSetup.AddSemester(db, year.Id, plan, context.UserId);
            await db.SaveChangesAsync(ct);
            var weekCount = SemesterSetup.AddChildren(db, semester, plan, context.UserId);
            await db.SaveChangesAsync(ct);
            await scope.CommitAsync(ct);
            return CalendarResult<SemesterDto>.Success(SemesterQueries.ToDto(semester, weekCount));
        }
        catch (Exception exception) when (exception is not OperationCanceledException && CalendarErrors.Translate<SemesterDto>(exception) is { } failure)
        {
            return failure;
        }
    }
}
