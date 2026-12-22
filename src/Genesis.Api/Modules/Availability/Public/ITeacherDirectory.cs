using Genesis.Api.Infrastructure.Persistence;
using Genesis.Contracts.Availability;

namespace Genesis.Api.Modules.Availability.Public;

/// <summary>
/// The teachers of the university for the modules that add or look them up inside a transaction of their own (imports, the
/// faculty secretariats' create). A teacher is one record for the whole university, unique by e-mail address without regard
/// to case. Every member works in the caller's scope and checks the caller's right to change the teacher, so an import
/// cannot skip the checks of the API.
/// </summary>
public interface ITeacherDirectory
{
    /// <summary>The teacher with this e-mail address, or null when there is none.</summary>
    Task<TeacherInfo?> FindByEmailAsync(IUnitOfWorkScope scope, string email, CancellationToken ct);

    /// <summary>
    /// Finds the teacher by e-mail address or creates one. With <paramref name="affiliateFacultyId"/> (a faculty secretariat's
    /// faculty) a new teacher has that faculty as primary and an existing one is affiliated with it when it was not; without it
    /// (the general secretariat) a new teacher needs <see cref="TeacherCreate.FacultyId"/> and an existing one is left as it is.
    /// Two creates of the same address resolve to one teacher.
    /// </summary>
    Task<AvailabilityResult<TeacherUpsert>> FindOrCreateAsync(IUnitOfWorkScope scope, TeacherCreate create, Guid? affiliateFacultyId, CancellationToken ct);

    /// <summary>Affiliates an existing teacher with <paramref name="facultyId"/> as <paramref name="role"/> (<c>tenured</c> or <c>associate</c>); a teacher already affiliated keeps the affiliation.</summary>
    Task<AvailabilityResult<TeacherInfo>> AffiliateAsync(IUnitOfWorkScope scope, Guid teacherId, Guid facultyId, string role, CancellationToken ct);

    /// <summary>
    /// Changes the administrative members of a teacher (name, title, department, employment) after the same checks and validation
    /// as <c>PATCH /teachers/{id}</c>: the secretariat of an affiliated faculty and the general secretariat may, no entity tag is
    /// compared.
    /// </summary>
    Task<AvailabilityResult<TeacherInfo>> UpdateAdministrativeAsync(IUnitOfWorkScope scope, Guid teacherId, TeacherPatch patch, CancellationToken ct);

    /// <summary>
    /// The faculties each of the teachers is affiliated with (the primary faculty included) and the account each is linked to,
    /// for the identifiers that belong to a teacher; the others are absent. It checks nothing about the caller: the rules module
    /// decides who may see a teacher's rules from it.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, TeacherAffiliations>> GetAffiliationsAsync(IUnitOfWorkScope scope, IReadOnlyCollection<Guid> teacherIds, CancellationToken ct);

    /// <summary>The number of teachers affiliated with the faculty, the primary faculty included.</summary>
    Task<int> CountAffiliatedAsync(IUnitOfWorkScope scope, Guid facultyId, CancellationToken ct);
}

/// <summary>The faculties a teacher is affiliated with and the account they are linked to.</summary>
/// <param name="TeacherId">The teacher.</param>
/// <param name="UserId">The application user the teacher signs in as, or null until the first sign-in.</param>
/// <param name="FacultyIds">The primary faculty and every faculty the teacher is assigned to.</param>
public sealed record TeacherAffiliations(Guid TeacherId, Guid? UserId, IReadOnlySet<Guid> FacultyIds);

/// <summary>A teacher with the entity tag its changes need.</summary>
/// <param name="Teacher">The teacher in its API form, with the address.</param>
/// <param name="ETag">The entity tag of the teacher and their affiliations.</param>
public sealed record TeacherInfo(TeacherDto Teacher, string ETag);

/// <summary>The outcome of finding or creating a teacher.</summary>
/// <param name="Teacher">The teacher.</param>
/// <param name="Created">True when the teacher is new.</param>
/// <param name="AffiliationAdded">True when an existing teacher was affiliated with the caller's faculty.</param>
public sealed record TeacherUpsert(TeacherInfo Teacher, bool Created, bool AffiliationAdded);
