namespace Genesis.Api.Modules.Academic.Domain;

/// <summary>
/// One faculty a teacher is affiliated with: the teacher's primary faculty and each faculty of a faculty assignment. It is a
/// read-only view of the teacher tables, which belong to the Availability module; Academic only reads it to check that a teacher
/// may teach a section, and never adds, changes or removes one.
/// </summary>
/// <param name="TeacherId">The teacher.</param>
/// <param name="FullName">The teacher's name.</param>
/// <param name="IsActive">Whether the teacher is active.</param>
/// <param name="FacultyId">A faculty the teacher is affiliated with.</param>
internal sealed record TeacherAffiliationRef(Guid TeacherId, string FullName, bool IsActive, Guid FacultyId);
