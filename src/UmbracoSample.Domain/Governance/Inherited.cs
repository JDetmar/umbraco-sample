namespace UmbracoSample.Domain.Governance;

/// <summary>
/// A value that applies to a node, and the page or folder it came from (FR-004). A null <see cref="Source"/> means the
/// value is the default, which only the review cycle has.
/// </summary>
public sealed record Inherited<T>(T Value, NodeRef? Source);

/// <summary>A node with the values that apply to it, and where it sits.</summary>
/// <param name="Node">The node as the walk gave it.</param>
/// <param name="Site">The root of the node's tree: its site's home page.</param>
/// <param name="Section">The node directly under the root on the node's path; for the root itself, the root (spec, "Section").</param>
/// <param name="Owner">The owner from the nearest page or folder on the path, the node included, that sets one; null if none does.</param>
/// <param name="Cycle">The cycle from the nearest page or folder on the path that sets one, or the default.</param>
public sealed record ResolvedNode(GovernanceNode Node, NodeRef Site, NodeRef Section, Inherited<OwnerId>? Owner, Inherited<ReviewCycle> Cycle);

/// <summary>Works out each node's effective owner and cycle from the nodes above it (FR-002 to FR-004).</summary>
public static class Inheritance
{
    private static readonly Inherited<ReviewCycle> DefaultCycle = new(ReviewCycle.Default, null);

    /// <summary>
    /// Resolves every node in one pass, in the order given, which must be tree order: a node's parent comes before it.
    /// Each node is visited once, so the work is the number of nodes (ES-047).
    /// Whether an owner is still active is not decided here: a disabled owner is still the nearest setter, and the
    /// evaluation resolves it as no owner without looking further up (FR-005).
    /// </summary>
    /// <exception cref="ArgumentException">A node comes before its parent, its parent is not among the nodes, a key is repeated, or a node holds an owner id or cycle that was never parsed (the types' default instances).</exception>
    public static IReadOnlyList<ResolvedNode> Resolve(IEnumerable<GovernanceNode> nodesInTreeOrder)
    {
        ArgumentNullException.ThrowIfNull(nodesInTreeOrder);
        var resolved = new Dictionary<Guid, ResolvedNode>();
        var results = new List<ResolvedNode>();

        foreach (var node in nodesInTreeOrder)
        {
            node.Cycle?.EnsureValid();
            node.Owner?.EnsureValid();

            ResolvedNode result;
            if (node.ParentKey is not { } parentKey)
            {
                result = new ResolvedNode(node, node.Ref, node.Ref, OwnOwner(node), OwnCycle(node) ?? DefaultCycle);
            }
            else if (resolved.TryGetValue(parentKey, out var parent))
            {
                result = new ResolvedNode(
                    node,
                    parent.Site,
                    parent.Node.ParentKey is null ? node.Ref : parent.Section,
                    OwnOwner(node) ?? parent.Owner,
                    OwnCycle(node) ?? parent.Cycle);
            }
            else
            {
                throw new ArgumentException($"Node {node.Key} comes before its parent {parentKey}, or its parent is not in the walk; nodes must be in tree order.", nameof(nodesInTreeOrder));
            }

            if (!resolved.TryAdd(node.Key, result))
            {
                throw new ArgumentException($"Node {node.Key} appears more than once.", nameof(nodesInTreeOrder));
            }

            results.Add(result);
        }

        return results;
    }

    private static Inherited<OwnerId>? OwnOwner(GovernanceNode node) =>
        node.CanSetValues && node.Owner is { } owner ? new Inherited<OwnerId>(owner, node.Ref) : null;

    private static Inherited<ReviewCycle>? OwnCycle(GovernanceNode node) =>
        node.CanSetValues && node.Cycle is { } cycle ? new Inherited<ReviewCycle>(cycle, node.Ref) : null;
}
