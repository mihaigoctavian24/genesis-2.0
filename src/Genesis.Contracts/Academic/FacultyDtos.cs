using System.Text.Json.Serialization;

namespace Genesis.Contracts.Academic;

/// <summary>A faculty of the institution.</summary>
/// <param name="Id">Identifier.</param>
/// <param name="ShortCode">Unique upper-case code such as <c>IM</c>; it never changes.</param>
/// <param name="Name">Display name.</param>
/// <param name="NameEn">English name, when there is one.</param>
/// <param name="Color">Colour of the faculty in cross-faculty views, <c>#RRGGBB</c>.</param>
/// <param name="HomeBuildingId">The faculty's main building, when it has one.</param>
/// <param name="IsActive">False once the faculty is deactivated.</param>
public sealed record FacultyDto(Guid Id, string ShortCode, string Name, string? NameEn, string Color, Guid? HomeBuildingId, bool IsActive);

/// <summary>Body of <c>POST /faculties</c>.</summary>
/// <param name="ShortCode">Unique code: a capital letter, then up to 15 capitals, digits or <c>_</c>.</param>
/// <param name="Name">Display name.</param>
/// <param name="Color">Colour as <c>#RRGGBB</c>.</param>
/// <param name="NameEn">English name.</param>
/// <param name="HomeBuildingId">The faculty's main building.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FacultyCreate(string ShortCode, string Name, string Color, string? NameEn = null, Guid? HomeBuildingId = null);

/// <summary>Body of <c>PATCH /faculties/{id}</c>; a null member is absent (F-15). The short code never changes.</summary>
/// <param name="Name">New name, or null.</param>
/// <param name="NameEn">New English name, or null; an empty string clears it.</param>
/// <param name="Color">New colour, or null.</param>
/// <param name="HomeBuildingId">New main building, or null.</param>
/// <param name="IsActive">False deactivates the faculty, true reactivates it.</param>
/// <param name="ClearHomeBuilding">True removes the main building; it cannot come with a new one.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FacultyPatch(
    string? Name = null,
    string? NameEn = null,
    string? Color = null,
    Guid? HomeBuildingId = null,
    bool? IsActive = null,
    bool? ClearHomeBuilding = null);
