namespace UmbracoSample.Domain.Governance;

/// <summary>What a published item is, for governance (research R5).</summary>
public enum NodeKind
{
    /// <summary>Content a visitor can open. It has a row in the list and can set an owner and a cycle.</summary>
    Page,

    /// <summary>A folder that holds pages. It can set an owner and a cycle for the pages in it, and is never listed.</summary>
    Folder,

    /// <summary>Anything else, such as site settings. It passes the values above it to its children and is never listed.</summary>
    Other,
}

/// <summary>A page or folder named in a result, such as the source of an inherited value or a page's section.</summary>
public sealed record NodeRef(Guid Key, string Name);

/// <summary>
/// One published item from the walk of the published cache, carrying only what governance needs and the values it sets
/// itself (data-model.md, "Governance node"). The walk gives nodes in tree order: every parent before its children.
/// </summary>
/// <param name="Key">The item's key; it is stable, and a page's first due date is worked out from it.</param>
/// <param name="ParentKey">The parent's key, or null for a site's root.</param>
/// <param name="Name">The name shown in the summary and the list.</param>
/// <param name="Kind">Page, folder that holds pages, or other.</param>
/// <param name="Created">The day the item was created, in UTC.</param>
/// <param name="Address">The page's absolute address; null for anything but a page.</param>
/// <param name="Owner">The owner set on this item, if any.</param>
/// <param name="Cycle">The cycle set on this item, if any; null also when the stored value is not one of the four.</param>
/// <param name="LastReviewed">The day the page was last reviewed, if set; pages only.</param>
public sealed record GovernanceNode(
    Guid Key,
    Guid? ParentKey,
    string Name,
    NodeKind Kind,
    DateOnly Created,
    string? Address,
    OwnerId? Owner,
    ReviewCycle? Cycle,
    DateOnly? LastReviewed)
{
    public NodeRef Ref => new(Key, Name);

    /// <summary>Only pages and folders that hold pages set an owner or a cycle; anything else passes them on (research R5).</summary>
    public bool CanSetValues => Kind is NodeKind.Page or NodeKind.Folder;
}
