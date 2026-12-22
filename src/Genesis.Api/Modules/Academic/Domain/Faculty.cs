using System.Text.RegularExpressions;
using Genesis.Api.Infrastructure.Persistence.Auditing;

namespace Genesis.Api.Modules.Academic.Domain;

/// <summary>A faculty. It is deactivated, never deleted: programs, rooms and role grants refer to it.</summary>
[Audited("faculty")]
internal sealed partial class Faculty
{
    /// <summary>Whether <paramref name="code"/> is a short code the table accepts: a capital, then up to 15 capitals, digits or underscores.</summary>
    public static bool IsValidShortCode(string code) => UpperCode.IsValid(code);

    /// <summary>Whether <paramref name="color"/> is <c>#RRGGBB</c>.</summary>
    public static bool IsValidColor(string color) => ColorPattern().IsMatch(color);

    private Faculty()
    {
    }

    public Faculty(string shortCode, string name, string color)
    {
        Id = Guid.CreateVersion7();
        ShortCode = shortCode;
        Name = name;
        Color = color;
    }

    public Guid Id { get; private set; }

    public string ShortCode { get; private set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string? NameEn { get; set; }

    public string Color { get; set; } = string.Empty;

    public Guid? HomeBuildingId { get; set; }

    public bool IsActive { get; set; } = true;

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public Guid? CreatedBy { get; set; }

    /// <summary>PostgreSQL <c>xmin</c>: optimistic concurrency token.</summary>
    public uint Version { get; private set; }

    [GeneratedRegex("^#[0-9A-Fa-f]{6}$", RegexOptions.CultureInvariant)]
    private static partial Regex ColorPattern();
}
