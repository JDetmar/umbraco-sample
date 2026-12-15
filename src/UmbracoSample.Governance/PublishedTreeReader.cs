using System.Globalization;
using Umbraco.Cms.Core.Models.PublishedContent;
using Umbraco.Cms.Core.PublishedCache;
using Umbraco.Cms.Core.Routing;
using Umbraco.Cms.Core.Services.Navigation;
using Umbraco.Cms.Core.Web;
using UmbracoSample.Domain.Governance;

namespace UmbracoSample.Governance;

/// <summary>One published item, as the governance walk needs it.</summary>
/// <param name="Compositions">The aliases of the item's type and its compositions.</param>
/// <param name="Created">When the item was created; converted to a UTC day.</param>
/// <param name="Address">The item's absolute address; asked for pages only.</param>
/// <param name="Value">The published value of a property, by alias, or null when it holds none or the type has no such property.</param>
public sealed record PublishedItem(
    Guid Key,
    string Name,
    IReadOnlySet<string> Compositions,
    DateTime Created,
    Func<string?> Address,
    Func<string, object?> Value);

/// <summary>The published tree: the site roots, and each published item's published children, in tree order.</summary>
public interface IPublishedTree
{
    IEnumerable<PublishedItem> Roots();

    IEnumerable<PublishedItem> Children(Guid key);
}

/// <summary>
/// Reads the published tree for the governance rules (research R4): each root's published descendants once, from the
/// root down, as framework-free nodes. Only the published cache is read, so drafts never count (FR-018), and a published
/// page under an unpublished parent is never visited, because the cache does not return it (research R3).
/// </summary>
public sealed class PublishedTreeReader(IUmbracoContextFactory contexts, IDocumentNavigationQueryService navigation, IPublishedUrlProvider urls)
{
    /// <summary>Every published item of every site, parents before children.</summary>
    /// <param name="cancellationToken">Stops the walk between items, such as when the list's caller goes away (ES-043).</param>
    public IReadOnlyList<GovernanceNode> Read(CancellationToken cancellationToken = default)
    {
        using var reference = contexts.EnsureUmbracoContext();
        var cache = reference.UmbracoContext.Content
            ?? throw new InvalidOperationException("The published content cache is not available.");
        return Walk(new UmbracoTree(cache, navigation, urls), cancellationToken);
    }

    /// <summary>
    /// Walks <paramref name="tree"/> depth first, each item once, with an explicit stack, so a deep tree needs no deep
    /// recursion. ES-047: the work is one step per published item, about 1,500 per site.
    /// </summary>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled before the walk ended.</exception>
    public static IReadOnlyList<GovernanceNode> Walk(IPublishedTree tree, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(tree);

        var nodes = new List<GovernanceNode>();
        var pending = new Stack<(PublishedItem Item, Guid? Parent)>(tree.Roots().Reverse().Select(root => (Item: root, Parent: default(Guid?))));
        while (pending.TryPop(out var next))
        {
            cancellationToken.ThrowIfCancellationRequested();
            nodes.Add(ToNode(next.Item, next.Parent));
            foreach (var child in tree.Children(next.Item.Key).Reverse())
            {
                pending.Push((child, next.Item.Key));
            }
        }

        return nodes;
    }

    private static GovernanceNode ToNode(PublishedItem item, Guid? parent)
    {
        var kind = KindOf(item.Compositions);
        var governed = kind is NodeKind.Page or NodeKind.Folder;
        return new GovernanceNode(
            item.Key,
            parent,
            item.Name,
            kind,
            DateOnly.FromDateTime(item.Created.Kind == DateTimeKind.Local ? item.Created.ToUniversalTime() : item.Created),
            kind == NodeKind.Page ? item.Address() : null,
            governed ? OwnerOf(item.Value(GovernanceAliases.Owner)) : null,
            governed ? CycleOf(item.Value(GovernanceAliases.Cycle)) : null,
            kind == NodeKind.Page ? item.Value(GovernanceAliases.LastReviewed) as DateOnly? : null);
    }

    /// <summary>
    /// A page composes the page composition, which every type with a template does; a folder that holds pages composes the
    /// folder composition. Policy tests on the schema keep both rules equal to research R5's.
    /// </summary>
    private static NodeKind KindOf(IReadOnlySet<string> compositions) =>
        compositions.Contains(GovernanceAliases.PageComposition) ? NodeKind.Page
        : compositions.Contains(GovernanceAliases.FolderComposition) ? NodeKind.Folder
        : NodeKind.Other;

    // The user picker stores the user's integer id, which the published cache returns as an int (research R7).
    private static OwnerId? OwnerOf(object? stored) =>
        OwnerId.TryParse(Convert.ToString(stored, CultureInfo.InvariantCulture), out var owner) ? owner : null;

    // The single-choice dropdown converts to its item, or an empty string; anything not one of the four is not set.
    private static ReviewCycle? CycleOf(object? stored) =>
        ReviewCycle.TryParse(stored as string, out var cycle) ? cycle : null;

    private sealed class UmbracoTree(IPublishedContentCache cache, IDocumentNavigationQueryService navigation, IPublishedUrlProvider urls) : IPublishedTree
    {
        public IEnumerable<PublishedItem> Roots() =>
            navigation.TryGetRootKeys(out var keys) ? Published(keys) : [];

        public IEnumerable<PublishedItem> Children(Guid key) =>
            navigation.TryGetChildrenKeys(key, out var keys) ? Published(keys) : [];

        // The navigation service lists drafts too; the cache returns only items that are published with a published path.
        private IEnumerable<PublishedItem> Published(IEnumerable<Guid> keys) =>
            keys.Select(key => cache.GetById(preview: false, key)).OfType<IPublishedContent>().Select(Item);

        private PublishedItem Item(IPublishedContent content) => new(
            content.Key,
            content.Name,
            Compositions(content.ContentType),
            content.CreateDate,
            () => urls.GetUrl(content, UrlMode.Absolute),
            // HasValue first: Umbraco converts every INT-stored editor, the user picker included, to an int, so an empty owner
            // would read as user 0 (IntegerValueTypeConverter).
            alias => content.GetProperty(alias) is { } property && property.HasValue() ? property.GetValue() : null);

        private static HashSet<string> Compositions(IPublishedContentType type) =>
            new([type.Alias, .. type.CompositionAliases], StringComparer.Ordinal);
    }
}
