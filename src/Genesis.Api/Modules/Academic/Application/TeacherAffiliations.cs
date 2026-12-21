using Genesis.Api.Modules.Academic.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Genesis.Api.Modules.Academic.Application;

/// <summary>A teacher with the faculties they are affiliated with.</summary>
/// <param name="Id">The teacher.</param>
/// <param name="FullName">The teacher's name.</param>
/// <param name="IsActive">Whether the teacher is active.</param>
/// <param name="FacultyIds">The primary faculty and the faculties of the teacher's assignments.</param>
internal sealed record TeacherAffiliation(Guid Id, string FullName, bool IsActive, IReadOnlySet<Guid> FacultyIds)
{
    /// <summary>Whether the teacher is affiliated with <paramref name="facultyId"/>.</summary>
    public bool IsAffiliatedWith(Guid facultyId) => FacultyIds.Contains(facultyId);
}

/// <summary>Reads the teachers a section names through the read-only view of the teacher tables.</summary>
internal static class TeacherAffiliations
{
    /// <summary>The teachers among <paramref name="teacherIds"/> that exist, by id.</summary>
    public static async Task<Dictionary<Guid, TeacherAffiliation>> LoadAsync(AcademicDbContext db, IReadOnlyCollection<Guid> teacherIds, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(teacherIds);

        if (teacherIds.Count == 0)
        {
            return [];
        }

        var rows = await db.TeacherAffiliations.AsNoTracking().Where(r => teacherIds.Contains(r.TeacherId)).ToListAsync(ct);
        return rows
            .GroupBy(r => r.TeacherId)
            .ToDictionary(
                g => g.Key,
                g => new TeacherAffiliation(g.Key, g.First().FullName, g.First().IsActive, g.Select(r => r.FacultyId).ToHashSet()));
    }
}
