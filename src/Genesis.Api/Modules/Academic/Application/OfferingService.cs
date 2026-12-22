using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Modules.Academic.Domain;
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
    public async Task<ComponentRef?> FindComponentAsync(IUnitOfWorkScope scope, Guid id, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);

        await using var db = scope.CreateDbContext<AcademicDbContext>();
        return await (
            from component in db.Components.AsNoTracking()
            where component.Id == id
            join offering in db.Offerings.AsNoTracking() on component.OfferingId equals offering.Id
            join course in db.Courses.AsNoTracking() on offering.CourseId equals course.Id
            select new ComponentRef(component.Id, offering.Id, offering.SemesterId, offering.InitiatingFacultyId, course.OwnerProgramId, component.RecurrencePolicy))
            .FirstOrDefaultAsync(ct);
    }

    /// <inheritdoc />
    public async Task<SectionRef?> FindSectionAsync(IUnitOfWorkScope scope, Guid id, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);

        await using var db = scope.CreateDbContext<AcademicDbContext>();
        return await (
            from section in db.Sections.AsNoTracking()
            where section.Id == id
            join component in db.Components.AsNoTracking() on section.ComponentId equals component.Id
            join offering in db.Offerings.AsNoTracking() on component.OfferingId equals offering.Id
            join course in db.Courses.AsNoTracking() on offering.CourseId equals course.Id
            select new SectionRef(
                section.Id,
                component.Id,
                offering.Id,
                offering.SemesterId,
                offering.InitiatingFacultyId,
                section.SchedulingFacultyId,
                course.OwnerProgramId,
                component.RecurrencePolicy))
            .FirstOrDefaultAsync(ct);
    }

    /// <inheritdoc />
    public async Task<IReadOnlySet<Guid>> ExistingComponentsAsync(IUnitOfWorkScope scope, IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(ids);

        var wanted = ids.ToArray();
        await using var db = scope.CreateDbContext<AcademicDbContext>();
        return (await db.Components.AsNoTracking().Where(c => wanted.Contains(c.Id)).Select(c => c.Id).ToListAsync(ct)).ToHashSet();
    }

    /// <inheritdoc />
    public async Task<IReadOnlySet<Guid>> ExistingSectionsAsync(IUnitOfWorkScope scope, IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(ids);

        var wanted = ids.ToArray();
        await using var db = scope.CreateDbContext<AcademicDbContext>();
        return (await db.Sections.AsNoTracking().Where(s => wanted.Contains(s.Id)).Select(s => s.Id).ToListAsync(ct)).ToHashSet();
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

        // As in the component view: a derived component whose series fell back to a custom pattern is ambiguous until confirmed.
        var needingPattern = components.Where(c => c.RecurrencePolicy == RecurrencePolicies.Derived
            && db.Sections.Any(s => s.ComponentId == c.Id && db.Series.Any(x => x.SectionId == s.Id && x.RetiredAt == null && x.WeekPattern == SeriesPatterns.Custom)));
        return new OfferingCounts(
            await offerings.CountAsync(ct),
            await components.CountAsync(ct),
            await sections.CountAsync(ct),
            await series.CountAsync(ct),
            await needingPattern.CountAsync(ct));
    }
}
