using System.Text.Json.Serialization;

namespace Genesis.Contracts.Identity;

/// <summary>Body of <c>PATCH /me</c>: only the fields present are changed.</summary>
/// <param name="Language">Interface language, <c>ro</c> or <c>en</c>.</param>
/// <param name="DisplayName">The name shown in the interface, 1 to 120 characters.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record MeUpdate(string? Language = null, string? DisplayName = null);
