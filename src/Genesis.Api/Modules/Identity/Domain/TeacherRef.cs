namespace Genesis.Api.Modules.Identity.Domain;

/// <summary>A teacher record that is linked to a user account, read-only: teachers are owned by another module.</summary>
internal sealed record TeacherRef(Guid Id, Guid UserId);
