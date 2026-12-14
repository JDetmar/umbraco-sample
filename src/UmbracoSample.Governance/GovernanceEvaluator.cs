using Microsoft.Extensions.Options;
using UmbracoSample.Domain.Governance;

namespace UmbracoSample.Governance;

/// <summary>
/// Works out every site's governance state once: reads the published tree, loads the owners it names, and runs the
/// domain rules with today's UTC date and the configured start date. Each outlet (the summary, and later the export and
/// the scheduled check) calls this, so they cannot disagree.
/// </summary>
public sealed class GovernanceEvaluator(PublishedTreeReader reader, OwnerDirectory owners, IOptionsMonitor<GovernanceOptions> options, TimeProvider clock)
{
    public GovernanceResult Evaluate()
    {
        var nodes = reader.Read();
        var directory = owners.Load(nodes.Select(node => node.Owner).OfType<OwnerId>());
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        return GovernanceEvaluation.Evaluate(nodes, directory, options.CurrentValue.Start, today);
    }
}
