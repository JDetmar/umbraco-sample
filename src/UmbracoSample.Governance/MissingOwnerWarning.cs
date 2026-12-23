using System.Globalization;
using Umbraco.Cms.Core.Events;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Notifications;
using Umbraco.Cms.Core.Services;
using UmbracoSample.Domain.Governance;

namespace UmbracoSample.Governance;

/// <summary>
/// Warns the editor who publishes a page that has no active effective owner (FR-020, research R10), without blocking the
/// publish. The effective owner is the page's own published owner, else the nearest page or folder above it that sets
/// one, worked out by the same inheritance rule as the summary. The back office shows the warning from the publish
/// response's <c>Umb-Notifications</c> header. Publishing with descendants runs in the background, where no editor sees
/// a message, so that path is skipped; the summary still counts those pages. A page that comes back only because a section
/// above it was published again is not checked either: the editor did not publish it.
/// </summary>
public sealed class MissingOwnerWarning(IContentService contents, IContentTypeService types, OwnerDirectory owners)
    : INotificationHandler<ContentPublishedNotification>
{
    /// <summary>At most this many page names in the one message; the count is always exact.</summary>
    public const int ListedPages = 5;

    public void Handle(ContentPublishedNotification notification)
    {
        ArgumentNullException.ThrowIfNull(notification);
        if (notification.IncludeDescendants)
        {
            return;
        }

        // PublishedCultures names the pages the editor published, not those published again with a section above them.
        // Without it the two cannot be told apart, so every page is checked.
        var pages = notification.PublishedEntities
            .Where(page => notification.PublishedCultures is not { } published || published.ContainsKey(page.Key))
            .Select(page => (Page: page, Path: Path(page)))
            .Where(item => item.Path[^1].Kind == NodeKind.Page)
            .ToList();
        var directory = owners.Load(pages.Select(item => EffectiveOwner(item.Path)).OfType<OwnerId>());
        var ownerless = pages
            .Where(item => !(EffectiveOwner(item.Path) is { } owner && directory.TryGetValue(owner, out var found) && found.Active))
            .Select(item => string.IsNullOrEmpty(item.Page.Name) ? item.Page.Key.ToString() : item.Page.Name)
            .ToList();

        if (Message(ownerless) is { } message)
        {
            notification.Messages.Add(new EventMessage("Content owner", message, EventMessageType.Warning));
        }
    }

    /// <summary>
    /// The owner the last node of <paramref name="path"/> inherits: its own, else the nearest node above it that is a page
    /// or a folder and sets one (ADR 0018). <paramref name="path"/> runs from the root down to the page.
    /// </summary>
    public static OwnerId? EffectiveOwner(IReadOnlyList<GovernanceNode> path) =>
        Inheritance.Resolve(path)[^1].Owner?.Value;

    /// <summary>The warning for the pages just published with no active owner, or null when there are none.</summary>
    public static string? Message(IReadOnlyCollection<string> pageNames)
    {
        ArgumentNullException.ThrowIfNull(pageNames);
        if (pageNames.Count == 0)
        {
            return null;
        }

        var names = string.Join(", ", pageNames.Take(ListedPages));
        var more = pageNames.Count > ListedPages
            ? $" and {(pageNames.Count - ListedPages).ToString(CultureInfo.InvariantCulture)} more"
            : string.Empty;
        var subject = pageNames.Count == 1 ? $"{names} is published but has" : $"{names}{more} are published but have";
        return $"{subject} no active content owner. Set Content owner on the page, or on the section or folder above it.";
    }

    /// <summary>The page and its ancestors as governance nodes, root first, with their published owners.</summary>
    private List<GovernanceNode> Path(IContent page)
    {
        var path = contents.GetAncestors(page).OrderBy(ancestor => ancestor.Level).Append(page).ToList();
        var nodes = new List<GovernanceNode>(path.Count);
        foreach (var item in path)
        {
            var kind = KindOf(item);
            var owner = kind is NodeKind.Page or NodeKind.Folder
                && OwnerId.TryParse(Convert.ToString(item.GetValue(GovernanceAliases.Owner, published: true), CultureInfo.InvariantCulture), out var id)
                    ? id
                    : (OwnerId?)null;
            nodes.Add(new GovernanceNode(item.Key, nodes.Count == 0 ? null : nodes[^1].Key, item.Name ?? string.Empty, kind, default, null, owner, null, null));
        }

        return nodes;
    }

    private NodeKind KindOf(IContent content)
    {
        var aliases = types.Get(content.ContentTypeId)?.CompositionAliases().ToHashSet(StringComparer.Ordinal) ?? [];
        return aliases.Contains(GovernanceAliases.PageComposition) ? NodeKind.Page
            : aliases.Contains(GovernanceAliases.FolderComposition) ? NodeKind.Folder
            : NodeKind.Other;
    }
}
