using System.Text.Json.Serialization;

namespace Genesis.Contracts.Academic;

/// <summary>A department of the university.</summary>
/// <param name="Id">Identifier.</param>
/// <param name="Code">Unique upper-case code such as <c>CIEAA</c>; the natural key of an import.</param>
/// <param name="Name">Display name.</param>
/// <param name="NameEn">English name, when there is one.</param>
/// <param name="HomeFacultyId">The host faculty; null when the department has none.</param>
/// <param name="IsActive">False once the department is deactivated.</param>
public sealed record DepartmentDto(Guid Id, string Code, string Name, string? NameEn, Guid? HomeFacultyId, bool IsActive);

/// <summary>Body of <c>POST /departments</c>.</summary>
/// <param name="Code">Unique code: a capital letter, then up to 15 capitals, digits or <c>_</c>.</param>
/// <param name="Name">Display name.</param>
/// <param name="NameEn">English name.</param>
/// <param name="HomeFacultyId">The host faculty.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record DepartmentCreate(string Code, string Name, string? NameEn = null, Guid? HomeFacultyId = null);

/// <summary>Body of <c>PATCH /departments/{id}</c>; a null member is absent (F-15). The code never changes.</summary>
/// <param name="Name">New name, or null.</param>
/// <param name="NameEn">New English name, or null; an empty string clears it.</param>
/// <param name="HomeFacultyId">New host faculty, or null.</param>
/// <param name="IsActive">False deactivates the department, true reactivates it.</param>
/// <param name="ClearHomeFaculty">True removes the host faculty; it cannot come with a new one.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record DepartmentPatch(string? Name = null, string? NameEn = null, Guid? HomeFacultyId = null, bool? IsActive = null, bool? ClearHomeFaculty = null);
