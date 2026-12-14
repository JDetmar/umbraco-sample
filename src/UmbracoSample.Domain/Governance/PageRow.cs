namespace UmbracoSample.Domain.Governance;

/// <summary>
/// One published page, with everything the summary counts and the list shows (data-model.md, "Page row"). Folders and
/// other nodes only pass values down and have no row.
/// </summary>
/// <param name="Key">The page's key.</param>
/// <param name="Site">The site's home page.</param>
/// <param name="Page">The page's name.</param>
/// <param name="Address">The page's absolute address.</param>
/// <param name="Section">The node directly under the home page on the page's path; the home page for itself.</param>
/// <param name="Owner">The effective owner, or null when there is none or the account is disabled or deleted (FR-005).</param>
/// <param name="OwnerSetOn">The page or folder the owner was set on, kept even when that owner is no longer active, so an editor can find where to fix it; null when no owner is set on the path.</param>
/// <param name="Cycle">The effective review cycle.</param>
/// <param name="CycleSetOn">The page or folder the cycle was set on, or null for the default.</param>
/// <param name="LastReviewed">The page's own last-reviewed date, as entered.</param>
/// <param name="Due">The due date, or null while the governance start date is not set.</param>
/// <param name="Findings">What needs attention.</param>
public sealed record PageRow(
    Guid Key,
    NodeRef Site,
    string Page,
    string? Address,
    NodeRef Section,
    Owner? Owner,
    NodeRef? OwnerSetOn,
    ReviewCycle Cycle,
    NodeRef? CycleSetOn,
    DateOnly? LastReviewed,
    DateOnly? Due,
    Finding Findings);
