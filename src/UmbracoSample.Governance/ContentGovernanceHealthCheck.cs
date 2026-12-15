using Umbraco.Cms.Core.HealthChecks;

namespace UmbracoSample.Governance;

/// <summary>
/// The governance summary (FR-014, research R13), in the back office under Settings, Health Check, "Content", which only
/// users with the Settings section can open. For each site it counts the published pages with no active owner, overdue
/// for review and due soon, names the sections and owners with the most pages to look at, and reports set-up errors.
/// Owners and review cycles are inherited down the tree (ADR 0018); the rules are in the domain and run once per call
/// through <see cref="GovernanceEvaluator"/>, over the published cache only.
/// </summary>
[HealthCheck("4f1c2a7e-8d3b-4c55-9a61-2e7f0b9d3c18", "Content governance", Description = "Checks, for each site, that every published page has an active owner and is not overdue for review.", Group = "Content")]
public sealed class ContentGovernanceHealthCheck(GovernanceEvaluator evaluator) : HealthCheck
{
    public override Task<IEnumerable<HealthCheckStatus>> GetStatusAsync() =>
        Task.FromResult<IEnumerable<HealthCheckStatus>>([.. GovernanceReport.Summarise(evaluator.Evaluate().Result.Sites)]);

    public override HealthCheckStatus ExecuteAction(HealthCheckAction action) =>
        throw new InvalidOperationException("Content governance has no automatic fix: an editor sets Content owner, Review cycle or Last reviewed.");
}
