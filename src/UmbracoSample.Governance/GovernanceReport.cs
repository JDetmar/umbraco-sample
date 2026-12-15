using System.Globalization;
using System.Net;
using Umbraco.Cms.Core.HealthChecks;
using UmbracoSample.Domain.Governance;

namespace UmbracoSample.Governance;

/// <summary>
/// Turns site summaries into health check statuses (research R13, FR-014): for each site, its set-up errors, one status
/// per finding with its count, the sections and owners with the most pages to look at, and success or "nothing to check".
/// It counts pages and names at most twenty sections and owners per site, so it fits on one screen at any size (SC-007).
/// Every status starts with the site's name, and every name is HTML-encoded, because the back office renders the message
/// as HTML. Each site ends with a link to the list (spec US3 scenario 4). The back office in 17.9.0 shows a status's
/// <see cref="HealthCheckStatus.ReadMoreLink"/> as a button labelled only "Read more", so the link is in the message
/// instead, with the address as its text, which an administrator can pass on to editors (research R13).
/// </summary>
public static class GovernanceReport
{
    public static IEnumerable<HealthCheckStatus> Summarise(IEnumerable<SiteSummary> sites)
    {
        ArgumentNullException.ThrowIfNull(sites);
        return sites.SelectMany(Summarise);
    }

    /// <summary>
    /// The last status of every site, whatever its state: where the list of pages is. The address is a constant, and the
    /// link opens in a new tab, as the back office opens a status's own link, so the back office's router leaves it alone.
    /// </summary>
    public static string ListMessage(string siteName)
    {
        ArgumentNullException.ThrowIfNull(siteName);
        return $"{Encode(siteName)}: the list of published pages, with each page's owner, section and due date, is at "
            + $"<a href=\"{GovernanceExportEndpoint.Path}\" target=\"_blank\" rel=\"noopener\">{GovernanceExportEndpoint.Path}</a>.";
    }

    private static IEnumerable<HealthCheckStatus> Summarise(SiteSummary site) =>
        Statuses(site).Append(Status(StatusResultType.Info, ListMessage(site.Site.Name)));

    private static IEnumerable<HealthCheckStatus> Statuses(SiteSummary site)
    {
        var name = Encode(site.Site.Name);

        if (site.Errors.HasFlag(GovernanceError.HomePageNoOwner))
        {
            yield return Status(StatusResultType.Error, $"{name}: the home page has no active owner, so every page that sets none of its own has none either. Set an owner on the home page.");
        }

        if (site.Errors.HasFlag(GovernanceError.StartDateUnset))
        {
            yield return Status(StatusResultType.Error, $"{name}: the governance start date ({GovernanceOptions.Section}:StartDate) is not set, so no page has a due date. Set it for this environment.");
        }

        switch (site.State)
        {
            case SiteState.NothingToCheck:
                yield return Status(StatusResultType.Info, $"{name}: no published pages to check.");
                yield break;
            case SiteState.Success:
                yield return Status(StatusResultType.Success, site.Pages == 1
                    ? $"{name}: its one published page has an active owner and is not overdue or due for review within {Findings.DueSoonDays} days."
                    : $"{name}: all {Pages(site.Pages)} have an active owner, and none is overdue or due for review within {Findings.DueSoonDays} days.");
                yield break;
        }

        if (site.NoOwner > 0)
        {
            yield return Status(StatusResultType.Error, $"{name}: {Pages(site.NoOwner)} {Have(site.NoOwner)} no active owner.");
        }

        if (site.Overdue > 0)
        {
            yield return Status(StatusResultType.Error, $"{name}: {Pages(site.Overdue)} {Are(site.Overdue)} overdue for review.");
        }

        if (site.DueSoon > 0)
        {
            yield return Status(StatusResultType.Warning, $"{name}: {Pages(site.DueSoon)} {Are(site.DueSoon)} due for review within {Findings.DueSoonDays} days.");
        }

        if (site.TopSections.Count > 0)
        {
            yield return Status(StatusResultType.Info, $"{name}: the sections with the most pages to look at: {Ranked(site.TopSections)}.");
        }

        if (site.TopOwners.Count > 0)
        {
            yield return Status(StatusResultType.Info, $"{name}: the owners with the most pages to look at: {Ranked(site.TopOwners)}.");
        }
    }

    private static HealthCheckStatus Status(StatusResultType result, string message) => new(message) { ResultType = result };

    private static string Pages(int count) => count == 1 ? "1 published page" : $"{Count(count)} published pages";

    private static string Have(int count) => count == 1 ? "has" : "have";

    private static string Are(int count) => count == 1 ? "is" : "are";

    private static string Ranked(IEnumerable<RankedName> names) =>
        string.Join(", ", names.Take(SiteSummary.Top).Select(ranked => $"{Encode(ranked.Name)} ({Count(ranked.Pages)})"));

    private static string Count(int count) => count.ToString(CultureInfo.InvariantCulture);

    private static string Encode(string text) => WebUtility.HtmlEncode(text);
}
