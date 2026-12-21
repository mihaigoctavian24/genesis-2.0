namespace Genesis.Api.Modules.Identity.Domain;

/// <summary>A faculty, read-only: the academic structure is owned by another module. Used to check that a role's scope exists.</summary>
internal sealed record FacultyRef(Guid Id);

/// <summary>A study program and its faculty, read-only: the academic structure is owned by another module.</summary>
internal sealed record ProgramRef(Guid Id, Guid FacultyId);
