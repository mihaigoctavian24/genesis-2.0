namespace Genesis.Api.Modules.Identity.Domain;

/// <summary>A student group and the faculty it belongs to, read-only: the academic structure is owned by another module.</summary>
internal sealed record StudentGroupRef(Guid Id, Guid FacultyId);
