namespace UmbracoSample.Domain.Governance;

/// <summary>
/// The pages a back-office user may download in the list (data-model.md, "Export scope"; FR-016): those at or under one
/// of the user's content start nodes, or every page of every site when a start node is the content root. Only the rows
/// are limited: owners and cycles are still inherited from above a start node, as the summary works them out.
/// </summary>
public sealed class ExportScope
{
    private readonly HashSet<Guid>? _startNodes;

    private ExportScope(HashSet<Guid>? startNodes) => _startNodes = startNodes;

    /// <summary>Every page of every site: the user's start nodes include the content root.</summary>
    public static ExportScope AllSites { get; } = new(null);

    /// <summary>The pages at or under any of <paramref name="startNodes"/>; none when there are none.</summary>
    public static ExportScope Under(IEnumerable<Guid> startNodes)
    {
        ArgumentNullException.ThrowIfNull(startNodes);
        return new ExportScope([.. startNodes]);
    }

    /// <summary>
    /// The rows in scope, in the order given. A node is in scope when it is a start node or its parent is in scope, so one
    /// pass over the walk in tree order decides every node (ES-047).
    /// </summary>
    /// <param name="nodesInTreeOrder">The walk the rows came from, every parent before its children.</param>
    /// <param name="rows">The rows worked out from that walk.</param>
    public IReadOnlyList<PageRow> Select(IEnumerable<GovernanceNode> nodesInTreeOrder, IEnumerable<PageRow> rows)
    {
        ArgumentNullException.ThrowIfNull(nodesInTreeOrder);
        ArgumentNullException.ThrowIfNull(rows);

        if (_startNodes is null)
        {
            return [.. rows];
        }

        var inScope = new HashSet<Guid>();
        // Lazily, in tree order, so a node's parent has been decided before the node is.
        foreach (var node in nodesInTreeOrder.Where(node => _startNodes.Contains(node.Key) || (node.ParentKey is { } parent && inScope.Contains(parent))))
        {
            inScope.Add(node.Key);
        }

        return [.. rows.Where(row => inScope.Contains(row.Key))];
    }
}
