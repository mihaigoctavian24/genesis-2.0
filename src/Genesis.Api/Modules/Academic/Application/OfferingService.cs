using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Modules.Academic.Persistence;
using Genesis.Api.Modules.Academic.Public;
using Genesis.Contracts.Academic;
using Microsoft.EntityFrameworkCore;

namespace Genesis.Api.Modules.Academic.Application;

/// <summary>
/// The offerings for the other modules and the import (<see cref="IOfferingService"/>), run in the caller's transaction. It holds
/// no unit of work and commits nothing: the endpoints' service and the import open the scope and commit it, so both generate
/// offerings through exactly the same code and the same faculty check.
/// </summary>
internal sealed class OfferingService(OfferingGenerator generator) : IOfferingService
{
    /// <inheritdoc />
    public Task<AcademicResult<OfferingGenerationResultDto>> GenerateAsync(IUnitOfWorkScope scope, OfferingGenerationRequest request, CancellationToken ct) =>
        generator.GenerateAsync(scope, request, ct);

    /// <inheritdoc />
    public async Task<OfferingInfo?> GetAsync(IUnitOfWorkScope scope, Guid id, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);

        await using var db = scope.CreateDbContext<AcademicDbContext>();
        var row = await (
            from o in db.Offerings.AsNoTracking()
            where o.Id == id
            join c in db.Courses.AsNoTracking() on o.CourseId equals c.Id
            select new { Offering = o, Course = c, Joint = db.Audiences.Any(a => a.OfferingId == o.Id && a.JointType != "none") })
            .FirstOrDefaultAsync(ct);
        return row is null ? null : OfferingViews.ToInfo(row.Offering, row.Course, row.Joint);
    }

    /// <inheritdoc />
    public async Task<Guid?> FacultyOfOfferingAsync(IUnitOfWorkScope scope, Guid id, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);

        await using var db = scope.CreateDbContext<AcademicDbContext>();
        return await db.Offerings.AsNoTracking().Where(o => o.Id == id).Select(o => (Guid?)o.InitiatingFacultyId).FirstOrDefaultAsync(ct);
    }

    /// <inheritdoc />
    public async Task<OfferingCounts> CountsForFacultyAsync(IUnitOfWorkScope scope, Guid facultyId, Guid semesterId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);

        await using var db = scope.CreateDbContext<AcademicDbContext>();
        var offerings = db.Offerings.AsNoTracking().Where(o => o.InitiatingFacultyId == facultyId && o.SemesterId == semesterId);
        var components = db.Components.AsNoTracking().Where(c => offerings.Any(o => o.Id == c.OfferingId));
        var sections = db.Sections.AsNoTracking().Where(s => components.Any(c => c.Id == s.ComponentId));
        var series = db.Series.AsNoTracking().Where(s => s.RetiredAt == null && sections.Any(x => x.Id == s.SectionId));
        return new OfferingCounts(
            await offerings.CountAsync(ct),
            await components.CountAsync(ct),
            await sections.CountAsync(ct),
            await series.CountAsync(ct));
    }
}
