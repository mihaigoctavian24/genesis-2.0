using System.Text.Json;
using System.Xml.Linq;

namespace Genesis.ArchitectureTests.Rules;

/// <summary>Reads the resolved package graph (obj/project.assets.json) of a project.</summary>
internal static class PackageGraphRule
{
    /// <summary>Resolved libraries and framework references of the project that start with a forbidden prefix.</summary>
    public static IReadOnlyList<string> Check(string projectDir, IReadOnlyList<string> forbiddenPrefixes)
    {
        ArgumentNullException.ThrowIfNull(forbiddenPrefixes);
        var assetsPath = Path.Combine(projectDir, "obj", "project.assets.json");
        if (!File.Exists(assetsPath))
        {
            throw new FileNotFoundException("Run restore first; resolved package graph not found.", assetsPath);
        }

        using var doc = JsonDocument.Parse(File.ReadAllText(assetsPath));
        var hits = new List<string>();

        if (doc.RootElement.TryGetProperty("libraries", out var libraries))
        {
            foreach (var library in libraries.EnumerateObject())
            {
                if (StartsWithAny(library.Name, forbiddenPrefixes))
                {
                    hits.Add("package " + library.Name);
                }
            }
        }

        if (doc.RootElement.TryGetProperty("project", out var project)
            && project.TryGetProperty("frameworks", out var frameworks))
        {
            foreach (var framework in frameworks.EnumerateObject())
            {
                if (!framework.Value.TryGetProperty("frameworkReferences", out var references))
                {
                    continue;
                }

                foreach (var reference in references.EnumerateObject())
                {
                    if (StartsWithAny(reference.Name, forbiddenPrefixes))
                    {
                        hits.Add("framework reference " + reference.Name);
                    }
                }
            }
        }

        return hits;
    }

    private static bool StartsWithAny(string value, IReadOnlyList<string> prefixes) =>
        prefixes.Any(p => value.StartsWith(p, StringComparison.OrdinalIgnoreCase));
}

/// <summary>Reads the ProjectReference items of a csproj.</summary>
internal static class ProjectReferenceRule
{
    public static IReadOnlyList<string> References(string csprojPath) =>
        [.. XDocument.Load(csprojPath)
            .Descendants("ProjectReference")
            .Select(e => (string?)e.Attribute("Include"))
            .Where(i => i is not null)
            .Select(i => Path.GetFileNameWithoutExtension(i!.Replace('\\', '/')))];

    /// <summary>Referenced projects that are not in <paramref name="allowed"/>.</summary>
    public static IReadOnlyList<string> Check(string csprojPath, params string[] allowed) =>
        [.. References(csprojPath).Where(r => !allowed.Contains(r, StringComparer.Ordinal))];
}
