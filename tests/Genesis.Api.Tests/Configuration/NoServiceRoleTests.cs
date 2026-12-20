using System.Text.RegularExpressions;

namespace Genesis.Api.Tests.Configuration;

/// <summary>The Supabase secret / service-role key must never be configured for the web or the API.</summary>
public sealed partial class NoServiceRoleTests
{
    [GeneratedRegex(@"service_role|SUPABASE_SECRET_KEY|SUPABASE_SERVICE_ROLE", RegexOptions.IgnoreCase)]
    private static partial Regex ForbiddenName();

    [Fact]
    public void LineFilterSkipsCommentsAndDetectsAssignments()
    {
        var content = "# The Supabase secret key must never be configured: SUPABASE_SECRET_KEY\n   # SUPABASE_SERVICE_ROLE\nSUPABASE_SECRET_KEY=x\n";

        var hits = FindForbiddenLines(content);

        hits.Should().ContainSingle().Which.Should().Be("SUPABASE_SECRET_KEY=x");
    }

    [Fact]
    public void NoConfigurationFileAssignsAServiceRoleKey()
    {
        var root = RepositoryRoot();
        var files = ConfigurationFiles(root).ToList();
        files.Should().NotBeEmpty();

        var offenders = files
            .SelectMany(file => FindForbiddenLines(File.ReadAllText(file)).Select(line => $"{Path.GetRelativePath(root, file)}: {line}"))
            .ToList();

        offenders.Should().BeEmpty();
    }

    private static IEnumerable<string> FindForbiddenLines(string content) =>
        content.Split('\n')
            .Select(line => line.Trim())
            .Where(line => line.Length > 0 && !line.StartsWith('#'))
            .Where(line => ForbiddenName().IsMatch(line));

    private static IEnumerable<string> ConfigurationFiles(string root)
    {
        var src = Path.Combine(root, "src");
        foreach (var file in Directory.EnumerateFiles(src, "appsettings*.json", SearchOption.AllDirectories)
                     .Where(f => !IsBuildOutput(f)))
        {
            yield return file;
        }

        var envExample = Path.Combine(root, "web", ".env.example");
        if (File.Exists(envExample))
        {
            yield return envExample;
        }

        foreach (var folder in new[] { "deploy", ".github" })
        {
            var path = Path.Combine(root, folder);
            if (!Directory.Exists(path))
            {
                continue;
            }

            foreach (var file in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories))
            {
                yield return file;
            }
        }
    }

    private static bool IsBuildOutput(string path) =>
        path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
        || path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal);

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
