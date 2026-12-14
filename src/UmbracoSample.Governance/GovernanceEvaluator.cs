using Microsoft.Extensions.Options;
using UmbracoSample.Domain.Governance;

namespace UmbracoSample.Governance;

/// <summary>One evaluation: the walk it read and the rows and summaries worked out from it.</summary>
/// <param name="Nodes">The published items, in tree order, which decide which rows a user's start nodes cover.</param>
/// <param name="Result">Every page's row and every site's summary.</param>
public sealed record GovernanceSnapshot(IReadOnlyList<GovernanceNode> Nodes, GovernanceResult Result);

/// <summary>
/// Works out every site's governance state once: reads the published tree, loads the owners it names, and runs the
/// domain rules with today's UTC date and the configured start date. Each outlet (the summary, the list and later the
/// scheduled check) calls this, so they cannot disagree.
/// </summary>
public sealed class GovernanceEvaluator(PublishedTreeReader reader, OwnerDirectory owners, IOptionsMonitor<GovernanceOptions> options, TimeProvider clock)
{
    /// <summary>Evaluates every site.</summary>
    /// <param name="cancellationToken">Stops the walk part way (ES-043).</param>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    public GovernanceSnapshot Evaluate(CancellationToken cancellationToken = default)
    {
        var nodes = reader.Read(cancellationToken);
        var directory = owners.Load(nodes.Select(node => node.Owner).OfType<OwnerId>());
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        return new GovernanceSnapshot(nodes, GovernanceEvaluation.Evaluate(nodes, directory, options.CurrentValue.Start, today));
    }
}
