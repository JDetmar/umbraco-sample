using System.Reflection;
using Shouldly;
using Umbraco.Cms.Core.Events;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Notifications;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Core.Strings;
using UmbracoSample.Components;

namespace UmbracoSample.Flagship.Tests.Components;

/// <summary>
/// One <c>siteSettings</c> node per site: saving, copying or moving a second one beside it is refused, whichever way the
/// back office tries (docs/components/site-chrome.md).
/// </summary>
public sealed class OnePerSiteRootTests
{
    private const int HomeId = 1000;
    private const int OtherHomeId = 2000;
    private static readonly Guid HomeKey = Guid.NewGuid();
    private static readonly Guid OtherHomeKey = Guid.NewGuid();

    private static readonly IShortStringHelper Strings = new DefaultShortStringHelper(new DefaultShortStringHelperConfig());
    private static readonly ContentType SettingsType = new(Strings, -1) { Alias = SiteChromeMapper.SettingsAlias };
    private static readonly ContentType PageType = new(Strings, -1) { Alias = "contentPage" };
    private static readonly ContentType PeopleFolderType = new(Strings, -1) { Alias = UmbracoSample.Components.People.PeopleFields.FolderAlias };
    private static readonly ContentType TaxonomyType = new(Strings, -1) { Alias = UmbracoSample.Components.Articles.ArticleFields.TaxonomyAlias };

    [Fact]
    public void Creating_the_first_settings_node_is_allowed()
    {
        using var messages = new EventMessages();
        var notification = Saving(messages, New(SettingsType, HomeId));

        Handler(Children(HomeId, Existing(PageType, HomeId, 10))).Handle(notification);

        notification.Cancel.ShouldBeFalse();
    }

    [Fact]
    public void A_second_taxonomy_is_refused_but_one_beside_the_settings_node_is_allowed()
    {
        using var first = new EventMessages();
        var allowed = Saving(first, New(TaxonomyType, HomeId));
        Handler(Children(HomeId, Existing(SettingsType, HomeId, 11))).Handle(allowed);
        allowed.Cancel.ShouldBeFalse("a settings node and a taxonomy are different types");

        using var second = new EventMessages();
        var refused = Saving(second, New(TaxonomyType, HomeId));
        Handler(Children(HomeId, Existing(TaxonomyType, HomeId, 12))).Handle(refused);
        refused.Cancel.ShouldBeTrue();
    }

    [Fact]
    public void A_second_people_folder_is_refused()
    {
        using var messages = new EventMessages();
        var notification = Saving(messages, New(PeopleFolderType, HomeId));

        Handler(Children(HomeId, Existing(PeopleFolderType, HomeId, 13))).Handle(notification);

        notification.Cancel.ShouldBeTrue();
    }

    [Fact]
    public void Creating_a_second_settings_node_is_refused_with_a_message()
    {
        using var messages = new EventMessages();
        var notification = Saving(messages, New(SettingsType, HomeId));

        Handler(Children(HomeId, Existing(SettingsType, HomeId, 11))).Handle(notification);

        notification.Cancel.ShouldBeTrue();
        notification.Messages.GetAll().ShouldHaveSingleItem().MessageType.ShouldBe(EventMessageType.Error);
    }

    [Fact]
    public void Saving_the_existing_settings_node_again_is_allowed()
    {
        var existing = Existing(SettingsType, HomeId, 11);
        using var messages = new EventMessages();
        var notification = Saving(messages, existing);

        Handler(Children(HomeId, existing)).Handle(notification);

        notification.Cancel.ShouldBeFalse();
    }

    [Fact]
    public void Two_new_settings_nodes_saved_together_are_refused()
    {
        using var messages = new EventMessages();
        var notification = Saving(messages, New(SettingsType, HomeId), New(SettingsType, HomeId));

        Handler(Children(HomeId)).Handle(notification);

        notification.Cancel.ShouldBeTrue();
    }

    [Fact]
    public void A_settings_node_under_another_site_root_does_not_count()
    {
        using var messages = new EventMessages();
        var notification = Saving(messages, New(SettingsType, HomeId));

        Handler(Children(HomeId), Children(OtherHomeId, Existing(SettingsType, OtherHomeId, 21))).Handle(notification);

        notification.Cancel.ShouldBeFalse();
    }

    [Fact]
    public void Copying_settings_beside_existing_settings_is_refused()
    {
        var original = Existing(SettingsType, HomeId, 11);
        using var messages = new EventMessages();
        var notification = new ContentCopyingNotification(original, New(SettingsType, HomeId), HomeId, HomeKey, messages);

        Handler(Children(HomeId, original)).Handle(notification);

        notification.Cancel.ShouldBeTrue();
    }

    [Fact]
    public void Copying_settings_to_a_site_without_any_is_allowed()
    {
        var original = Existing(SettingsType, HomeId, 11);
        using var messages = new EventMessages();
        var notification = new ContentCopyingNotification(original, New(SettingsType, OtherHomeId), OtherHomeId, OtherHomeKey, messages);

        Handler(Children(HomeId, original), Children(OtherHomeId)).Handle(notification);

        notification.Cancel.ShouldBeFalse();
    }

    [Fact]
    public void Moving_settings_under_a_site_that_has_its_own_is_refused()
    {
        var moving = Existing(SettingsType, HomeId, 11);
        using var messages = new EventMessages();
        var notification = new ContentMovingNotification(new MoveEventInfo<IContent>(moving, string.Empty, OtherHomeId, OtherHomeKey), messages);

        Handler(Children(HomeId, moving), Children(OtherHomeId, Existing(SettingsType, OtherHomeId, 21))).Handle(notification);

        notification.Cancel.ShouldBeTrue();
    }

    [Fact]
    public void Moving_a_page_is_never_refused()
    {
        var moving = Existing(PageType, HomeId, 12);
        using var messages = new EventMessages();
        var notification = new ContentMovingNotification(new MoveEventInfo<IContent>(moving, string.Empty, OtherHomeId, OtherHomeKey), messages);

        Handler(Children(HomeId, moving), Children(OtherHomeId, Existing(SettingsType, OtherHomeId, 21))).Handle(notification);

        notification.Cancel.ShouldBeFalse();
    }

    private static ContentSavingNotification Saving(EventMessages messages, params IContent[] content) => new(content, messages);

    private static Content New(ContentType type, int parentId) => new("New", parentId, type);

    private static Content Existing(ContentType type, int parentId, int id) => new("Existing", parentId, type) { Id = id };

    private static (int ParentId, Guid ParentKey, IContent[] Children) Children(int parentId, params IContent[] children) =>
        (parentId, parentId == HomeId ? HomeKey : OtherHomeKey, children);

    private static OnePerSiteRoot Handler(params (int ParentId, Guid ParentKey, IContent[] Children)[] tree) =>
        new(FakeContentService.Create(tree));

    /// <summary>
    /// A behavioural fake of the two content service calls the handler makes (ES-004): children of a parent, and a
    /// parent by key. Any other call fails the test.
    /// </summary>
    public class FakeContentService : DispatchProxy
    {
        private (int ParentId, Guid ParentKey, IContent[] Children)[] _tree = [];

        public static IContentService Create((int ParentId, Guid ParentKey, IContent[] Children)[] tree)
        {
            var service = Create<IContentService, FakeContentService>();
            ((FakeContentService)service)._tree = tree;
            return service;
        }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            ArgumentNullException.ThrowIfNull(targetMethod);
            ArgumentNullException.ThrowIfNull(args);

            switch (targetMethod.Name)
            {
                case nameof(IContentService.GetPagedChildren):
                    var children = _tree.Where(node => node.ParentId == (int)args[0]!).SelectMany(node => node.Children).ToList();
                    args[3] = (long)children.Count;
                    return children;
                case nameof(IContentService.GetById) when args[0] is Guid key:
                    return _tree.Where(node => node.ParentKey == key)
                        .Select(node => new Content("Home", -1, PageType) { Id = node.ParentId, Key = key })
                        .FirstOrDefault();
                default:
                    throw new NotSupportedException($"The handler is not expected to call {targetMethod.Name}.");
            }
        }
    }
}
