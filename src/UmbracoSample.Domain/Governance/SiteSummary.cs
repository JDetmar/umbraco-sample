namespace UmbracoSample.Domain.Governance;

/// <summary>A problem with a site's governance set-up, reported apart from page findings.</summary>
[Flags]
public enum GovernanceError
{
    None = 0,

    /// <summary>The site's home page has no active owner, so pages with no owner on their path have none (FR-006).</summary>
    HomePageNoOwner = 1,

    /// <summary>The environment's governance start date is not set, so no page has a due date (FR-011).</summary>
    StartDateUnset = 2,
}

/// <summary>How a site stands overall (data-model.md, "Site summary.State").</summary>
public enum SiteState
{
    /// <summary>The site has no published pages.</summary>
    NothingToCheck,

    /// <summary>The site has pages, and none has a finding and the site has no error.</summary>
    Success,

    /// <summary>At least one page has a finding, or the site has an error.</summary>
    Findings,
}

/// <summary>A section or owner and the number of its pages that have any finding.</summary>
public sealed record RankedName(string Name, int Pages);

/// <summary>The state of one site at a glance (data-model.md, "Site summary"; FR-014).</summary>
/// <param name="Site">The site's home page.</param>
/// <param name="Pages">How many published pages the site has.</param>
/// <param name="NoOwner">Pages with no effective owner.</param>
/// <param name="Overdue">Pages past their due date.</param>
/// <param name="DueSoon">Pages due today or in the next 30 days.</param>
/// <param name="TopSections">At most ten sections with the most pages that have any finding, most first, ties by name.</param>
/// <param name="TopOwners">At most ten owners with the most pages that have any finding, by display name; pages with no owner are only in <paramref name="NoOwner"/>.</param>
/// <param name="Errors">Problems with the site's set-up.</param>
public sealed record SiteSummary(
    NodeRef Site,
    int Pages,
    int NoOwner,
    int Overdue,
    int DueSoon,
    IReadOnlyList<RankedName> TopSections,
    IReadOnlyList<RankedName> TopOwners,
    GovernanceError Errors)
{
    /// <summary>How many sections and how many owners the summary names, so it fits on one screen at any size (SC-007).</summary>
    public const int Top = 10;

    public SiteState State =>
        Pages == 0 ? SiteState.NothingToCheck
        : NoOwner == 0 && Overdue == 0 && DueSoon == 0 && Errors == GovernanceError.None ? SiteState.Success
        : SiteState.Findings;
}
