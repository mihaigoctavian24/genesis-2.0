using System.Text.Json;

namespace Genesis.Migrator.Init;

/// <summary>Installation file read by <c>genesis-migrator init</c>. Unknown properties are rejected.</summary>
internal sealed record InitConfig(
    InstitutionConfig Institution,
    IReadOnlyList<FacultyConfig> Faculties,
    AccountConfig FirstAdmin,
    AccountConfig FirstGeneralSecretariat,
    int InvitationValidDays = 30)
{
    private static readonly JsonSerializerOptions Options = new()
    {
        UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow,
        RespectNullableAnnotations = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    /// <summary>Parses the file content; throws <see cref="JsonException"/> on malformed or unexpected content.</summary>
    public static InitConfig Parse(string json) =>
        JsonSerializer.Deserialize<InitConfig>(json, Options)
        ?? throw new JsonException("The file is empty.");

    /// <summary>
    /// The configuration with faculty short codes in their stored form (upper case, invariant culture), so the
    /// validator's duplicate check, the database key and the idempotency of a re-run all compare the same text.
    /// </summary>
    public InitConfig Normalized() =>
        Faculties is null
            ? this
            : this with { Faculties = [.. Faculties.Select(f => f?.ShortCode is null ? f! : f with { ShortCode = f.ShortCode.ToUpperInvariant() })] };
}

internal sealed record InstitutionConfig(
    string Name,
    string ShortName,
    string? LogoUrl,
    string TimeZone,
    string DefaultLanguage,
    IReadOnlyList<string> AllowedEmailDomains,
    IReadOnlyList<string> StudentEmailDomains);

internal sealed record FacultyConfig(string ShortCode, string Name, string? NameEn, string Color);

internal sealed record AccountConfig(string Email, string DisplayName);
