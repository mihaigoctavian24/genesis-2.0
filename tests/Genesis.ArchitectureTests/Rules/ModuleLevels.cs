namespace Genesis.ArchitectureTests.Rules;

/// <summary>
/// The API modules with their level and the allowed same-level edges (modules architecture figure).
/// Calls go to a strictly lower level, or along one of the listed same-level edges; events go up.
/// </summary>
internal static class ModuleLevels
{
    public static readonly IReadOnlyDictionary<string, int> Levels = new Dictionary<string, int>(StringComparer.Ordinal)
    {
        ["Identity"] = 0,
        ["Calendar"] = 0,
        ["Audit"] = 0,
        ["Spaces"] = 1,
        ["Bookings"] = 1,
        ["Academic"] = 2,
        ["Availability"] = 2,
        ["Rules"] = 2,
        ["Overrides"] = 2,
        ["Timetabling"] = 3,
        ["Publishing"] = 3,
        ["Conflicts"] = 4,
        ["Notifications"] = 5,
        ["Exchange"] = 5,
    };

    /// <summary>Same-level edges written as "From>To".</summary>
    public static readonly IReadOnlySet<string> AllowedSameLevelEdges = new HashSet<string>(StringComparer.Ordinal)
    {
        "Bookings>Spaces",
        "Availability>Academic",
        "Rules>Availability",
        "Rules>Academic",
        "Overrides>Academic",
        "Publishing>Timetabling",
    };

    public static bool IsKnown(string module) => Levels.ContainsKey(module);

    /// <summary>True when <paramref name="from"/> may call <paramref name="to"/> by level alone.</summary>
    public static bool MayCall(string from, string to) =>
        Levels.TryGetValue(from, out var fromLevel)
        && Levels.TryGetValue(to, out var toLevel)
        && (toLevel < fromLevel || AllowedSameLevelEdges.Contains(from + ">" + to));

    /// <summary>
    /// True when <paramref name="targetNamespace"/> is exactly <c>{modulesRoot}.{to}.Public</c> or below it; a
    /// look-alike nested elsewhere (<c>...Spaces.Domain.Spaces.Public</c>) is not Public.
    /// </summary>
    public static bool IsPublic(string modulesRoot, string to, string targetNamespace)
    {
        ArgumentNullException.ThrowIfNull(targetNamespace);
        var published = $"{modulesRoot}.{to}.Public";
        return targetNamespace == published
            || targetNamespace.StartsWith(published + ".", StringComparison.Ordinal);
    }

    /// <summary>Decision of the boundary rule for one dependency.</summary>
    public static bool IsAllowed(string modulesRoot, string from, string to, string targetNamespace) =>
        MayCall(from, to) && IsPublic(modulesRoot, to, targetNamespace);
}
