using Umbraco.Cms.Core.Events;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Notifications;
using Umbraco.Cms.Core.Services;

namespace UmbracoSample.Components;

/// <summary>
/// Refuses to create, copy or move a second <c>siteSettings</c> node under the same parent. Umbraco can limit which
/// types a node allows as children, but not how many, and a second node would be silently ignored
/// (docs/components/site-chrome.md).
/// </summary>
public sealed class SiteSettingsOncePerSite(IContentService contentService) :
    INotificationHandler<ContentSavingNotification>,
    INotificationHandler<ContentCopyingNotification>,
    INotificationHandler<ContentMovingNotification>
{
    private const int PageSize = 100;

    public void Handle(ContentSavingNotification notification)
    {
        ArgumentNullException.ThrowIfNull(notification);

        var saving = notification.SavedEntities.Where(IsSettings).ToList();
        foreach (var content in saving)
        {
            // Two new settings nodes saved together under one parent are just as much a second node.
            var othersInBatch = saving.Count(other => !ReferenceEquals(other, content) && other.ParentId == content.ParentId && !other.HasIdentity);
            if (IsSecond(content.Id, Siblings(content.ParentId), othersInBatch))
            {
                notification.CancelOperation(Refusal());
                return;
            }
        }
    }

    public void Handle(ContentCopyingNotification notification)
    {
        ArgumentNullException.ThrowIfNull(notification);

        // The copy is a new node (id 0) under the destination parent.
        if (IsSettings(notification.Copy) && IsSecond(0, Siblings(notification.ParentKey)))
        {
            notification.CancelOperation(Refusal());
        }
    }

    public void Handle(ContentMovingNotification notification)
    {
        ArgumentNullException.ThrowIfNull(notification);

        if (notification.MoveInfoCollection.Any(move => IsSettings(move.Entity) && IsSecond(move.Entity.Id, Siblings(move.NewParentKey))))
        {
            notification.CancelOperation(Refusal());
        }
    }

    /// <summary>
    /// True when the parent would end up with two settings nodes: another one already sits there (a node being created
    /// has no id yet, 0, so any existing one counts; a node being edited or moved never counts itself), or another new
    /// one is saved in the same operation.
    /// </summary>
    public static bool IsSecond(int savingId, IEnumerable<(int Id, string ContentTypeAlias)> siblings, int othersInBatch = 0) =>
        othersInBatch > 0
        || siblings.Any(sibling => sibling.ContentTypeAlias == SiteChromeMapper.SettingsAlias && sibling.Id != savingId);

    private static bool IsSettings(IContent content) => content.ContentType.Alias == SiteChromeMapper.SettingsAlias;

    private static EventMessage Refusal() =>
        new("Site settings", "This site already has a Site settings node. Edit that one instead.", EventMessageType.Error);

    /// <summary>The children of the parent with this key; no key means the content root.</summary>
    private IEnumerable<(int Id, string ContentTypeAlias)> Siblings(Guid? parentKey) =>
        parentKey is not { } key ? Siblings(Umbraco.Cms.Core.Constants.System.Root)
        : contentService.GetById(key) is { } parent ? Siblings(parent.Id)
        : [];

    private IEnumerable<(int Id, string ContentTypeAlias)> Siblings(int parentId)
    {
        long page = 0;
        long total;
        do
        {
            foreach (var child in contentService.GetPagedChildren(parentId, page++, PageSize, out total, propertyAliases: [], filter: null, ordering: null, loadTemplates: false))
            {
                yield return (child.Id, child.ContentType.Alias);
            }
        }
        while (page * PageSize < total);
    }
}
