namespace Genesis.Api.Modules.Academic.Domain;

/// <summary>A node of a group tree as the size rules see it.</summary>
/// <param name="Id">The node.</param>
/// <param name="ParentId">Its parent; null on a root.</param>
/// <param name="Kind">Its level.</param>
/// <param name="Size">The stored size: entered on a leaf, an override on an inner node.</param>
internal readonly record struct GroupNode(Guid Id, Guid? ParentId, string Kind, int? Size);

/// <summary>The sizes of a tree.</summary>
/// <param name="Effective">The size that counts for every node: a leaf's own size, an inner node's override or else the sum of its leaves.</param>
/// <param name="LeavesWithoutSize">The leaves that have no size; each counts as 0 until one is entered.</param>
internal sealed record GroupSizes(IReadOnlyDictionary<Guid, int> Effective, IReadOnlyList<Guid> LeavesWithoutSize);

/// <summary>
/// The rules of the student-group tree, pure so the API and the import apply the same ones: a child has the level
/// immediately below its parent, a leaf has a size, and an inner node's size is the sum of its leaves unless it is overridden.
/// </summary>
internal static class GroupTreeRules
{
    /// <summary>Largest size a group may carry.</summary>
    public const int MaxSize = 100_000;

    /// <summary>The level a child of a <paramref name="parentKind"/> node has; null for a subgroup, which has no children, and for an unknown level.</summary>
    public static string? ChildKind(string parentKind)
    {
        ArgumentNullException.ThrowIfNull(parentKind);
        var index = IndexOf(parentKind);
        return index is >= 0 && index < GroupKinds.All.Count - 1 ? GroupKinds.All[index + 1] : null;
    }

    /// <summary>Whether a node of level <paramref name="childKind"/> may hang under a node of level <paramref name="parentKind"/>.</summary>
    public static bool IsValidChild(string parentKind, string childKind) =>
        ChildKind(parentKind) is { } expected && string.Equals(expected, childKind, StringComparison.Ordinal);

    /// <summary>Whether <paramref name="kind"/> is a level of the tree.</summary>
    public static bool IsKnownKind(string? kind) => kind is not null && IndexOf(kind) >= 0;

    /// <summary>
    /// The effective size of every node. A leaf counts its own size (0 when it has none and is listed in
    /// <see cref="GroupSizes.LeavesWithoutSize"/>); an inner node counts its override when set, else the sum of its children.
    /// A parent that is not among <paramref name="nodes"/> makes its child a root, and a cycle in the data counts as no children.
    /// </summary>
    public static GroupSizes EffectiveSizes(IReadOnlyList<GroupNode> nodes)
    {
        ArgumentNullException.ThrowIfNull(nodes);

        var byId = new Dictionary<Guid, GroupNode>(nodes.Count);
        foreach (var node in nodes)
        {
            byId[node.Id] = node;
        }

        var children = nodes
            .Where(n => n.ParentId is { } parent && byId.ContainsKey(parent))
            .ToLookup(n => n.ParentId!.Value, n => n.Id);
        var effective = new Dictionary<Guid, int>(nodes.Count);
        var missing = new List<Guid>();
        var inProgress = new HashSet<Guid>();

        int Size(Guid id)
        {
            if (effective.TryGetValue(id, out var known))
            {
                return known;
            }

            if (!inProgress.Add(id))
            {
                return 0;
            }

            var node = byId[id];
            var below = children[id].ToList();
            int size;
            if (below.Count == 0)
            {
                if (node.Size is null)
                {
                    missing.Add(id);
                }

                size = node.Size ?? 0;
            }
            else
            {
                var sum = 0;
                foreach (var child in below)
                {
                    sum += Size(child);
                }

                size = node.Size ?? sum;
            }

            inProgress.Remove(id);
            effective[id] = size;
            return size;
        }

        foreach (var node in nodes)
        {
            Size(node.Id);
        }

        return new GroupSizes(effective, missing);
    }

    private static int IndexOf(string kind)
    {
        for (var i = 0; i < GroupKinds.All.Count; i++)
        {
            if (string.Equals(GroupKinds.All[i], kind, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }
}
