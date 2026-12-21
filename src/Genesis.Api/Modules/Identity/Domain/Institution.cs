using Genesis.Api.Infrastructure.Persistence.Auditing;

namespace Genesis.Api.Modules.Identity.Domain;

/// <summary>The single institution of the installation (a fixed id), with its language and e-mail domain settings.</summary>
[Audited("institution")]
internal sealed class Institution
{
    /// <summary>The fixed id of the one institution row.</summary>
    public static readonly Guid SingleId = new("00000000-0000-0000-0000-000000000001");

    private Institution()
    {
    }

    public Institution(string name, string shortName)
    {
        Id = SingleId;
        Name = name;
        ShortName = shortName;
    }

    public Guid Id { get; private set; }

    public string Name { get; set; } = string.Empty;

    public string ShortName { get; set; } = string.Empty;

    public string? LogoUrl { get; set; }

    public string TimeZone { get; set; } = "Europe/Bucharest";

    public string DefaultLanguage { get; set; } = "ro";

    public string[] AllowedEmailDomains { get; set; } = [];

    public string[] StudentEmailDomains { get; set; } = [];

    /// <summary>A JSON object, stored as <c>jsonb</c>.</summary>
    public string Settings { get; set; } = "{}";

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public Guid? CreatedBy { get; set; }

    /// <summary>PostgreSQL <c>xmin</c>: optimistic concurrency token.</summary>
    public uint Version { get; private set; }
}
