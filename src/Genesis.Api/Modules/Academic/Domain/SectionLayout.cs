namespace Genesis.Api.Modules.Academic.Domain;

/// <summary>A node of a programme's group tree as the section layout sees it.</summary>
/// <param name="Id">The node.</param>
/// <param name="ParentId">Its parent; null on a year node.</param>
/// <param name="Kind">Its level: <c>year</c>, <c>series</c>, <c>group</c> or <c>subgroup</c>.</param>
/// <param name="StudyYear">The year of study the node belongs to.</param>
/// <param name="Code">Its code, unique in the tree; it labels the section made of the node.</param>
/// <param name="Size">The stored size: entered on a leaf, an override on an inner node.</param>
internal readonly record struct TreeNode(Guid Id, Guid? ParentId, string Kind, int StudyYear, string Code, int? Size);

/// <summary>One section of a component: the node of the tree it is made of, its label and its expected size.</summary>
/// <param name="GroupId">The node.</param>
/// <param name="Kind">The node's level.</param>
/// <param name="Label">The node's code.</param>
/// <param name="ExpectedSize">The node's effective size: its override, else the sum of its leaves.</param>
internal readonly record struct SectionSpec(Guid GroupId, string Kind, string Label, int ExpectedSize);

/// <summary>The sections of one component and the level of the tree they are made of.</summary>
/// <param name="Level">The audience level of the component.</param>
/// <param name="Sections">One section per node, ordered by label.</param>
internal sealed record SectionLayoutResult(string Level, IReadOnlyList<SectionSpec> Sections);

/// <summary>
/// How an activity splits the students of a year of study into sections (D-18): a lecture is given to a series, a seminar and a
/// project to a group, a laboratory to a subgroup. Where a branch of the tree has no node of that level (no series, a group
/// that is not split into subgroups) the section is made of the deepest node it has, so every student is in exactly one section.
/// Pure, so the generation and its tests apply the same rule.
/// </summary>
internal static class SectionLayout
{
    /// <summary>The level an activity is split at.</summary>
    public static string TargetLevel(string activityType) => activityType switch
    {
        "seminar" or "project" => GroupKinds.Group,
        "lab" => GroupKinds.Subgroup,
        _ => GroupKinds.Series,
    };

    /// <summary>The year nodes of a year of study: the roots the audience of an offering of that year is made of.</summary>
    public static IReadOnlyList<TreeNode> YearNodes(IReadOnlyList<TreeNode> nodes, int studyYear)
    {
        ArgumentNullException.ThrowIfNull(nodes);
        return [.. nodes.Where(n => n.Kind == GroupKinds.Year && n.StudyYear == studyYear).OrderBy(n => n.Code, StringComparer.Ordinal)];
    }

    /// <summary>The sections of an activity for a year of study; empty when the year has no year node.</summary>
    public static SectionLayoutResult Plan(IReadOnlyList<TreeNode> nodes, int studyYear, string activityType)
    {
        ArgumentNullException.ThrowIfNull(nodes);
        return PlanFrom([.. nodes.Where(n => n.StudyYear == studyYear)], YearNodes(nodes, studyYear), activityType);
    }

    /// <summary>
    /// The sections of an activity for the students of <paramref name="roots"/>, nodes of the trees in <paramref name="nodes"/>
    /// (several programmes' trees may be given, as for the audience of a joint offering). Each root is covered down to the level
    /// of the activity, as a year node is in <see cref="Plan"/>; a root below another one is covered by that one.
    /// </summary>
    public static SectionLayoutResult PlanFrom(IReadOnlyList<TreeNode> nodes, IReadOnlyList<TreeNode> roots, string activityType)
    {
        ArgumentNullException.ThrowIfNull(nodes);
        ArgumentNullException.ThrowIfNull(roots);
        ArgumentNullException.ThrowIfNull(activityType);

        var target = TargetLevel(activityType);
        var sizes = GroupTreeRules.EffectiveSizes([.. nodes.Select(n => new GroupNode(n.Id, n.ParentId, n.Kind, n.Size))]).Effective;
        var children = nodes.Where(n => n.ParentId is not null).ToLookup(n => n.ParentId!.Value);
        var specs = new List<SectionSpec>();

        void Cover(TreeNode node, int depth)
        {
            // The depth bound keeps a corrupt cycle from recursing forever.
            if (node.Kind == target || depth > GroupKinds.All.Count || !children[node.Id].Any())
            {
                specs.Add(new SectionSpec(node.Id, node.Kind, node.Code, sizes.GetValueOrDefault(node.Id)));
                return;
            }

            foreach (var child in children[node.Id])
            {
                Cover(child, depth + 1);
            }
        }

        var parents = nodes.ToDictionary(n => n.Id, n => n.ParentId);
        var rootIds = roots.Select(r => r.Id).ToHashSet();
        foreach (var root in roots.OrderBy(r => r.Code, StringComparer.Ordinal))
        {
            if (IsBelowAnother(root.Id, parents, rootIds))
            {
                continue;
            }

            // A root at or below the activity's level (a group of the audience for a lecture) is one section as it is.
            if (Level(root.Kind) >= Level(target))
            {
                specs.Add(new SectionSpec(root.Id, root.Kind, root.Code, sizes.GetValueOrDefault(root.Id)));
            }
            else
            {
                Cover(root, 1);
            }
        }

        var ordered = specs.OrderBy(s => s.Label, StringComparer.Ordinal).ToList();
        var level = ordered.Any(s => s.Kind == target) || ordered.Count == 0
            ? target
            : ordered.GroupBy(s => s.Kind).OrderByDescending(g => g.Count()).First().Key;
        return new SectionLayoutResult(level, ordered);
    }

    private static int Level(string kind)
    {
        for (var i = 0; i < GroupKinds.All.Count; i++)
        {
            if (GroupKinds.All[i] == kind)
            {
                return i;
            }
        }

        return GroupKinds.All.Count;
    }

    private static bool IsBelowAnother(Guid node, Dictionary<Guid, Guid?> parents, HashSet<Guid> roots)
    {
        var current = parents.GetValueOrDefault(node);
        for (var steps = 0; current is { } id && steps <= GroupKinds.All.Count; steps++)
        {
            if (roots.Contains(id))
            {
                return true;
            }

            current = parents.GetValueOrDefault(id);
        }

        return false;
    }
}
