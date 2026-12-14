namespace UmbracoSample.Governance;

/// <summary>
/// The schema aliases the governance reader depends on (research R5 and R6). A policy test on the uSync files keeps them
/// in step with the shared schema.
/// </summary>
public static class GovernanceAliases
{
    /// <summary>Composed by every page type; a node whose type composes it is a page.</summary>
    public const string PageComposition = "contentGovernance";

    /// <summary>Composed by every folder type that holds pages; a node whose type composes it is a folder.</summary>
    public const string FolderComposition = "folderGovernance";

    /// <summary>The user picker that names the owner, on pages and folders.</summary>
    public const string Owner = "contentOwner";

    /// <summary>The single-choice dropdown of review cycles, on pages and folders.</summary>
    public const string Cycle = "reviewCycle";

    /// <summary>The date-only field an editor sets on reviewing a page, on pages only.</summary>
    public const string LastReviewed = "lastReviewed";
}
