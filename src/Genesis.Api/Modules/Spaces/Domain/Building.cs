using System.Text.RegularExpressions;
using Genesis.Api.Infrastructure.Persistence.Auditing;

namespace Genesis.Api.Modules.Spaces.Domain;

/// <summary>A building. It is deactivated, never deleted: rooms and faculties refer to it.</summary>
[Audited("building")]
internal sealed partial class Building
{
    /// <summary>Longest building code.</summary>
    public const int MaxCodeLength = 16;

    private Building()
    {
    }

    public Building(string code, string name, string? address, string? geoJson)
    {
        Id = Guid.CreateVersion7();
        Code = code;
        Name = name;
        Address = address;
        GeoJson = geoJson;
    }

    public Guid Id { get; private set; }

    public string Code { get; private set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string? Address { get; set; }

    /// <summary>A JSON object, stored as <c>jsonb</c>; null when the location is unknown.</summary>
    public string? GeoJson { get; set; }

    public bool IsActive { get; set; } = true;

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public Guid? CreatedBy { get; set; }

    /// <summary>PostgreSQL <c>xmin</c>: optimistic concurrency token.</summary>
    public uint Version { get; private set; }

    /// <summary>Whether <paramref name="code"/> is a valid building code: capital letters, digits, <c>_</c> and <c>-</c>, up to 16 characters.</summary>
    public static bool IsValidCode(string? code) => code is not null && CodePattern().IsMatch(code);

    [GeneratedRegex(@"^[A-Z0-9][A-Z0-9_-]{0,15}$", RegexOptions.CultureInvariant)]
    private static partial Regex CodePattern();
}
