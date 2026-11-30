using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Umbraco.Cms.Core.Composing;
using Umbraco.Cms.Core.DependencyInjection;
using Umbraco.Cms.Core.Notifications;

namespace UmbracoSample.Components;

/// <summary>Registers the component and chrome services the views use.</summary>
public sealed class ComponentsComposer : IComposer
{
    public void Compose(IUmbracoBuilder builder)
    {
        builder.Services.AddSingleton<PageComponents>();
        builder.Services.TryAddSingleton(TimeProvider.System);
        builder.Services.AddSingleton<SiteChrome>();
        builder.AddNotificationHandler<ContentSavingNotification, SiteSettingsOncePerSite>();
        builder.AddNotificationHandler<ContentCopyingNotification, SiteSettingsOncePerSite>();
        builder.AddNotificationHandler<ContentMovingNotification, SiteSettingsOncePerSite>();
    }
}
