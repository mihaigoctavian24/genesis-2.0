using Genesis.Api.Modules.Academic.Domain;

namespace Genesis.Api.Modules.Academic.Application;

/// <summary>Walks of a programme's group tree given as a child-to-parent map.</summary>
internal static class GroupTree
{
    /// <summary>
    /// The node and its ancestors, from the node up to its year node. The walk is bounded by the number of levels, so a corrupt
    /// cycle cannot loop; a node missing from <paramref name="parents"/> ends it.
    /// </summary>
    public static IEnumerable<Guid> Ancestry(Guid node, IReadOnlyDictionary<Guid, Guid?> parents)
    {
        ArgumentNullException.ThrowIfNull(parents);

        Guid? current = node;
        var steps = 0;
        while (current is { } id && steps++ <= GroupKinds.All.Count)
        {
            yield return id;
            current = parents.GetValueOrDefault(id);
        }
    }
}
