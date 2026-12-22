using Genesis.Api.Infrastructure.Caching;
using Genesis.Api.Infrastructure.Persistence;
using Genesis.Api.Modules.Academic.Persistence;
using Genesis.Api.Modules.Academic.Public;
using Microsoft.EntityFrameworkCore;

namespace Genesis.Api.Modules.Academic.Application;

/// <summary>
/// The cached reads of the academic structure (D-44): the faculties, departments and programs under
/// <c>ref:academic:structure</c>, and each faculty's groups under <c>ref:academic:faculty:{id}</c>. A loader runs in a read-only
/// unit of work of its own; these tables let every caller read every row, so the content is the same for everyone. Every
/// Academic write invalidates its tags after its commit.
/// </summary>
internal sealed class AcademicRowsCache(ReferenceDataCache cache, AcademicReadScope readScope)
{
    /// <summary>Every faculty by short code, each with its entity tag.</summary>
    public async Task<IReadOnlyList<FacultyInfo>> FacultiesAsync(CancellationToken ct) =>
        (await cache.GetAsync<FacultyRows>(
            "ref:academic:faculties",
            [ReferenceTags.AcademicStructure],
            async token => await readScope.ReadAsync(LoadFacultiesAsync, token),
            ct))!.Items;

    /// <summary>Every department by code, each with its entity tag.</summary>
    public async Task<IReadOnlyList<DepartmentInfo>> DepartmentsAsync(CancellationToken ct) =>
        (await cache.GetAsync<DepartmentRows>(
            "ref:academic:departments",
            [ReferenceTags.AcademicStructure],
            async token => await readScope.ReadAsync(LoadDepartmentsAsync, token),
            ct))!.Items;

    /// <summary>Every program by faculty and code, each with its entity tag.</summary>
    public async Task<IReadOnlyList<ProgramInfo>> ProgramsAsync(CancellationToken ct) =>
        (await cache.GetAsync<ProgramRows>(
            "ref:academic:programs",
            [ReferenceTags.AcademicStructure],
            async token => await readScope.ReadAsync(LoadProgramsAsync, token),
            ct))!.Items;

    /// <summary>The groups of every program of the faculty, each with its entity tag.</summary>
    public async Task<IReadOnlyList<GroupInfo>> GroupsOfFacultyAsync(Guid facultyId, CancellationToken ct) =>
        (await cache.GetAsync<GroupRows>(
            $"ref:academic:groups:{facultyId:N}",
            [ReferenceTags.AcademicFaculty(facultyId)],
            async token => await readScope.ReadAsync(scope => LoadGroupsAsync(scope, facultyId), token),
            ct))!.Items;

    private static async Task<FacultyRows> LoadFacultiesAsync(IUnitOfWorkScope scope)
    {
        await using var db = scope.CreateDbContext<AcademicDbContext>();
        var rows = await db.Faculties.AsNoTracking().OrderBy(f => f.ShortCode).ToListAsync();
        return new FacultyRows([.. rows.Select(AcademicViews.ToInfo)]);
    }

    private static async Task<DepartmentRows> LoadDepartmentsAsync(IUnitOfWorkScope scope)
    {
        await using var db = scope.CreateDbContext<AcademicDbContext>();
        var rows = await db.Departments.AsNoTracking().OrderBy(d => d.Code).ToListAsync();
        return new DepartmentRows([.. rows.Select(AcademicViews.ToInfo)]);
    }

    private static async Task<ProgramRows> LoadProgramsAsync(IUnitOfWorkScope scope)
    {
        await using var db = scope.CreateDbContext<AcademicDbContext>();
        var rows = await db.Programs.AsNoTracking().OrderBy(p => p.FacultyId).ThenBy(p => p.Code).ToListAsync();
        return new ProgramRows([.. rows.Select(AcademicViews.ToInfo)]);
    }

    private static async Task<GroupRows> LoadGroupsAsync(IUnitOfWorkScope scope, Guid facultyId)
    {
        await using var db = scope.CreateDbContext<AcademicDbContext>();
        var rows = await db.Groups.AsNoTracking()
            .Where(g => db.Programs.Any(p => p.Id == g.ProgramId && p.FacultyId == facultyId))
            .OrderBy(g => g.ProgramId)
            .ThenBy(g => g.AcademicYearId)
            .ThenBy(g => g.StudyYear)
            .ThenBy(g => g.Code)
            .ToListAsync();
        return new GroupRows([.. rows.Select(AcademicViews.ToInfo)]);
    }

    // A cached value is a reference type, so each list is wrapped.
    internal sealed record FacultyRows(IReadOnlyList<FacultyInfo> Items);

    internal sealed record DepartmentRows(IReadOnlyList<DepartmentInfo> Items);

    internal sealed record ProgramRows(IReadOnlyList<ProgramInfo> Items);

    internal sealed record GroupRows(IReadOnlyList<GroupInfo> Items);
}
