using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.IdentityModel.Tokens;

namespace Genesis.Api.Tests.Configuration;

/// <summary>
/// The Supabase secret / service-role key must never be configured for the web or the API (SRS-NFR-SEC-08).
/// Both the setting names and the key values themselves are looked for, in every tracked configuration file.
/// </summary>
public sealed partial class NoServiceRoleTests
{
    /// <summary>
    /// Files where D-19 allows the secret key by name (CI or migration tooling only). Values are still never allowed.
    /// Paths are relative to the repository root, with forward slashes.
    /// </summary>
    private static readonly HashSet<string> SecretKeyNameAllowList = new(StringComparer.Ordinal)
    {
        // Local-only tooling: the staging test-user script reads the key from the private .env.local (it refuses CI) and
        // its test uses a generated stand-in value.
        "scripts/staging/seed-test-users.sh",
        "scripts/tests/seed-test-users.test.sh",
    };

    [GeneratedRegex(@"service_role|SUPABASE_SECRET_KEY|SUPABASE_SERVICE_ROLE", RegexOptions.IgnoreCase)]
    private static partial Regex ForbiddenName();

    [GeneratedRegex(@"sb_secret_[A-Za-z0-9_-]{8,}")]
    private static partial Regex SecretKeyValue();

    [GeneratedRegex(@"eyJ[A-Za-z0-9_-]+\.(eyJ[A-Za-z0-9_-]+)\.[A-Za-z0-9_-]*")]
    private static partial Regex JwtValue();

    [Fact]
    public void NameFilterSkipsCommentsAndDetectsAssignments()
    {
        var content = "# The Supabase secret key must never be configured: SUPABASE_SECRET_KEY\n   # SUPABASE_SERVICE_ROLE\n// service_role\nSUPABASE_SECRET_KEY=x\n";

        var hits = FindForbiddenLines(content, checkNames: true);

        hits.Should().ContainSingle().Which.Should().Be("SUPABASE_SECRET_KEY=x");
    }

    // Assembled at run time so the source holds no secret-shaped literal for secret scanners to flag.
    private static readonly string SampleValue = string.Concat("sb", "_sec", "ret_", new string('x', 16));

    [Theory]
    [InlineData("Supabase__Key={0}")]
    [InlineData("\"Key\": \"{0}\"")]
    [InlineData("# even in a comment: {0}")]
    public void SecretKeyValueIsDetectedUnderAnyName(string template)
    {
        var line = string.Format(System.Globalization.CultureInfo.InvariantCulture, template, SampleValue);

        FindForbiddenLines(line, checkNames: false).Should().ContainSingle();
    }

    [Fact]
    public void ServiceRoleJwtIsDetectedButAnonJwtIsNot()
    {
        var serviceRole = $"Supabase__Key={FakeJwt("service_role")}";
        var anon = $"NEXT_PUBLIC_SUPABASE_ANON_KEY={FakeJwt("anon")}";

        FindForbiddenLines(serviceRole, checkNames: false).Should().ContainSingle();
        FindForbiddenLines(anon, checkNames: false).Should().BeEmpty();
    }

    [Fact]
    public void NoConfigurationFileAssignsAServiceRoleKey()
    {
        var root = RepositoryRoot();
        var files = ConfigurationFiles(root).ToList();
        files.Should().Contain(f => f.StartsWith("src/", StringComparison.Ordinal) && f.EndsWith("appsettings.json", StringComparison.Ordinal));
        files.Should().Contain(f => f.StartsWith(".github/", StringComparison.Ordinal));
        files.Should().Contain(f => f.StartsWith("supabase/", StringComparison.Ordinal));
        files.Should().Contain(f => f.EndsWith("launchSettings.json", StringComparison.Ordinal));

        var offenders = files
            .SelectMany(file => FindForbiddenLines(
                    File.ReadAllText(Path.Combine(root, file)),
                    checkNames: !SecretKeyNameAllowList.Contains(file))
                .Select(line => $"{file}: {line}"))
            .ToList();

        offenders.Should().BeEmpty();
    }

    private static IEnumerable<string> FindForbiddenLines(string content, bool checkNames) =>
        content.Split('\n')
            .Select(line => line.Trim())
            .Where(line => line.Length > 0)
            .Where(line => (checkNames && !IsComment(line) && ForbiddenName().IsMatch(line))
                           || SecretKeyValue().IsMatch(line)
                           || JwtValue().Matches(line).Any(match => HasServiceRole(match.Groups[1].Value)));

    private static bool IsComment(string line) => line.StartsWith('#') || line.StartsWith("//", StringComparison.Ordinal);

    private static bool HasServiceRole(string payloadSegment)
    {
        try
        {
            using var payload = JsonDocument.Parse(Base64UrlEncoder.DecodeBytes(payloadSegment));
            return payload.RootElement.ValueKind == JsonValueKind.Object
                && payload.RootElement.TryGetProperty("role", out var role)
                && role.ValueKind == JsonValueKind.String
                && role.GetString() == "service_role";
        }
        catch (Exception ex) when (ex is JsonException or FormatException or ArgumentException)
        {
            return false;
        }
    }

    private static string FakeJwt(string role)
    {
        static string Segment(object value) => Base64UrlEncoder.Encode(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(value)));
        return $"{Segment(new { alg = "HS256", typ = "JWT" })}.{Segment(new { iss = "supabase", role })}.c2lnbmF0dXJl";
    }

    /// <summary>Tracked configuration files: app settings, launch profiles, env examples, deploy, CI, Supabase, scripts and root files.</summary>
    private static IEnumerable<string> ConfigurationFiles(string root) =>
        TrackedFiles(root).Where(file =>
            file.StartsWith("deploy/", StringComparison.Ordinal)
            || file.StartsWith(".github/", StringComparison.Ordinal)
            || file.StartsWith("supabase/", StringComparison.Ordinal)
            || file.StartsWith("scripts/", StringComparison.Ordinal)
            || (file.StartsWith("src/", StringComparison.Ordinal)
                && (Path.GetFileName(file).StartsWith("appsettings", StringComparison.Ordinal)
                    || file.EndsWith("/Properties/launchSettings.json", StringComparison.Ordinal)))
            || (file.StartsWith("web/", StringComparison.Ordinal) && Path.GetFileName(file).StartsWith(".env", StringComparison.Ordinal))
            || (!file.Contains('/', StringComparison.Ordinal) && !file.EndsWith(".md", StringComparison.Ordinal) && !file.StartsWith("LICENSE", StringComparison.Ordinal)));

    private static IEnumerable<string> TrackedFiles(string root)
    {
        var start = new ProcessStartInfo("git", ["-C", root, "ls-files", "-z"])
        {
            RedirectStandardOutput = true,
            UseShellExecute = false,
        };
        using var git = Process.Start(start) ?? throw new InvalidOperationException("git could not be started.");
        var output = git.StandardOutput.ReadToEnd();
        git.WaitForExit();
        if (git.ExitCode != 0)
        {
            throw new InvalidOperationException("git ls-files failed.");
        }

        return output.Split('\0', StringSplitOptions.RemoveEmptyEntries).Where(f => File.Exists(Path.Combine(root, f)));
    }

    private static string RepositoryRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "genesis.slnx")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException("genesis.slnx not found above the test output directory.");
    }
}
