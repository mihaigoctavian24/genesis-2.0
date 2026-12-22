using System.Text.Json;
using System.Text.Json.Serialization;

namespace Genesis.Contracts.Spaces;

/// <summary>A building of the institution.</summary>
/// <param name="Id">Identifier.</param>
/// <param name="Code">Short unique code, such as <c>B</c> or <c>SC</c>.</param>
/// <param name="Name">Display name.</param>
/// <param name="Address">Postal address, when known.</param>
/// <param name="Geo">Location as a JSON object (<c>lat</c> and <c>lng</c>), when known.</param>
/// <param name="IsActive">False once the building is deactivated; buildings are never deleted.</param>
public sealed record BuildingDto(Guid Id, string Code, string Name, string? Address, JsonElement? Geo, bool IsActive);

/// <summary>Body of <c>POST /buildings</c>.</summary>
/// <param name="Code">Unique code: 1 to 16 characters from <c>A-Z</c>, <c>0-9</c>, <c>_</c> and <c>-</c>, starting with a letter or digit.</param>
/// <param name="Name">Display name.</param>
/// <param name="Address">Postal address.</param>
/// <param name="Geo">A JSON object; <c>lat</c> and <c>lng</c>, when present, are coordinates in degrees.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record BuildingCreate(string Code, string Name, string? Address = null, JsonElement? Geo = null);

/// <summary>Body of <c>PATCH /buildings/{id}</c>; a null member is absent (F-15). The code never changes.</summary>
/// <param name="Name">New name, or null.</param>
/// <param name="Address">New address, or null; an empty string clears it.</param>
/// <param name="Geo">New location, or null.</param>
/// <param name="IsActive">False deactivates the building, true reactivates it.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record BuildingPatch(string? Name = null, string? Address = null, JsonElement? Geo = null, bool? IsActive = null);
