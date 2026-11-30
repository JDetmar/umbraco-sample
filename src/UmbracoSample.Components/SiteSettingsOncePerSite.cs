using Umbraco.Cms.Core.Events;
using Umbraco.Cms.Core.Notifications;
using Umbraco.Cms.Core.Services;

namespace UmbracoSample.Components;

/// <summary>
/// Refuses to create a second <c>siteSettings</c> node under the same parent. Umbraco can limit which types a node
/// allows as children, but not how many, and a second node would be silently ignored (docs/components/site-chrome.md).
/// </summary>
public sealed class SiteSettingsOncePerSite(IContentService contentService) : INotificationHandler<ContentSavingNotification>
{
    private const int PageSize = 100;

    public void Handle(ContentSavingNotification notification)
    {
        ArgumentNullException.ThrowIfNull(notification);

        foreach (var content in notification.SavedEntities.Where(content => content.ContentType.Alias == SiteChromeMapper.SettingsAlias))
        {
            if (IsSecond(content.Id, Siblings(content.ParentId)))
            {
                notification.CancelOperation(new EventMessage(
                    "Site settings",
                    "This site already has a Site settings node. Edit that one instead.",
                    EventMessageType.Error));
                return;
            }
        }
    }

    /// <summary>
    /// True when another settings node already sits beside the one being saved. A node being created has no id yet (0),
    /// so any existing settings node counts; a node being edited never counts itself.
    /// </summary>
    public static bool IsSecond(int savingId, IEnumerable<(int Id, string ContentTypeAlias)> siblings) =>
        siblings.Any(sibling => sibling.ContentTypeAlias == SiteChromeMapper.SettingsAlias && sibling.Id != savingId);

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
