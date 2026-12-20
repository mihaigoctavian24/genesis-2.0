namespace Genesis.ArchitectureTests.Rules;

/// <summary>Locates the repository root and project folders from the test output directory.</summary>
internal static class SolutionPaths
{
    public static string Root { get; } = FindRoot();

    public static string Src(string project) => Path.Combine(Root, "src", project);

    public static string Tests(string project) => Path.Combine(Root, "tests", project);

    private static string FindRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "genesis.slnx")))
            {
                return dir.FullName;
            }

            dir = dir.Parent;
        }

        throw new InvalidOperationException("genesis.slnx not found above " + AppContext.BaseDirectory);
    }
}
