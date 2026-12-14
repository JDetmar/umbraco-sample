namespace UmbracoSample.Domain.Governance;

/// <summary>Every published page's row, and a summary for each site, from one walk.</summary>
public sealed record GovernanceResult(IReadOnlyList<PageRow> Rows, IReadOnlyList<SiteSummary> Sites);

/// <summary>
/// Applies the governance rules to the nodes of a walk: inheritance, due dates, findings and the per-site summary. One
/// rule set for the summary, the list and the scheduled check, so the three never disagree (ADR 0018).
/// </summary>
public static class GovernanceEvaluation
{
    /// <summary>Evaluates every site of the walk at once.</summary>
    /// <param name="nodesInTreeOrder">The walk's nodes, every parent before its children; each root is a site.</param>
    /// <param name="owners">The owners the nodes name, by id. An id that is missing is a deleted account.</param>
    /// <param name="startDate">The environment's governance start date, if set.</param>
    /// <param name="today">Today, in UTC.</param>
    public static GovernanceResult Evaluate(
        IEnumerable<GovernanceNode> nodesInTreeOrder,
        IReadOnlyDictionary<OwnerId, Owner> owners,
        DateOnly? startDate,
        DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(owners);

        var rows = new List<PageRow>();
        var roots = new List<ResolvedNode>();

        foreach (var node in Inheritance.Resolve(nodesInTreeOrder))
        {
            if (node.Node.ParentKey is null)
            {
                roots.Add(node);
            }

            if (node.Node.Kind == NodeKind.Page)
            {
                rows.Add(Row(node, owners, startDate, today));
            }
        }

        var rowsBySite = rows.ToLookup(row => row.Site.Key);
        var sites = roots
            .Select(root => Summarise(root, rowsBySite[root.Node.Key].ToList(), ActiveOwner(root.Owner, owners) is not null, startDate is not null))
            .ToList();

        return new GovernanceResult(rows, sites);
    }

    private static PageRow Row(ResolvedNode node, IReadOnlyDictionary<OwnerId, Owner> owners, DateOnly? startDate, DateOnly today)
    {
        var page = node.Node;
        var owner = ActiveOwner(node.Owner, owners);
        var due = DueDate.For(page.Key, page.Created, page.LastReviewed, node.Cycle.Value, startDate, today);

        return new PageRow(
            page.Key,
            node.Site,
            page.Name,
            page.Address,
            node.Section,
            owner,
            node.Owner?.Source,
            node.Cycle.Value,
            node.Cycle.Source,
            page.LastReviewed,
            due,
            Findings.For(owner is not null, due, today));
    }

    /// <summary>The effective owner if the account exists and is not disabled; otherwise no owner, with no fallback (FR-005).</summary>
    private static Owner? ActiveOwner(Inherited<OwnerId>? owner, IReadOnlyDictionary<OwnerId, Owner> owners) =>
        owner is not null && owners.TryGetValue(owner.Value, out var found) && found.Active ? found : null;

    private static SiteSummary Summarise(ResolvedNode root, List<PageRow> rows, bool homePageHasOwner, bool startDateSet)
    {
        var flagged = rows.Where(row => row.Findings != Finding.None).ToList();

        var topSections = Rank(flagged.GroupBy(row => row.Section.Key), group => group.First().Section.Name);
        var topOwners = Rank(flagged.Where(row => row.Owner is not null).GroupBy(row => row.Owner!.Id), group => group.First().Owner!.DisplayName);

        var errors = (homePageHasOwner ? GovernanceError.None : GovernanceError.HomePageNoOwner)
            | (startDateSet ? GovernanceError.None : GovernanceError.StartDateUnset);

        return new SiteSummary(
            root.Node.Ref,
            rows.Count,
            rows.Count(row => row.Findings.HasFlag(Finding.NoOwner)),
            rows.Count(row => row.Findings.HasFlag(Finding.Overdue)),
            rows.Count(row => row.Findings.HasFlag(Finding.DueSoon)),
            topSections,
            topOwners,
            errors);
    }

    /// <summary>
    /// The groups with the most pages, most first; ties by name, ignoring case, then by name exactly, then in the order
    /// first seen (tree order), so the order is the same on every run.
    /// </summary>
    private static List<RankedName> Rank<TKey>(IEnumerable<IGrouping<TKey, PageRow>> groups, Func<IGrouping<TKey, PageRow>, string> name) =>
        [.. groups
            .Select(group => new RankedName(name(group), group.Count()))
            .OrderByDescending(entry => entry.Pages)
            .ThenBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(entry => entry.Name, StringComparer.Ordinal)
            .Take(SiteSummary.Top)];
}
