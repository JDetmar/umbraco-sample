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
        builder.Services.AddSingleton<Articles.IArticleSearch, Articles.ExamineArticleSearch>();
        builder.Services.AddSingleton<Articles.ArticleCatalog>();
        builder.Services.AddSingleton<Offices.IOfficeSearch, Offices.ExamineOfficeSearch>();
        builder.Services.AddSingleton<Offices.OfficeCatalog>();
        builder.Services.AddSingleton<People.PeopleCatalog>();
        builder.Services.AddSingleton<Offerings.OfferingCatalog>();
        builder.Services.AddSingleton<Search.SearchDocuments>();
        builder.Services.AddSingleton<Search.ISiteSearch, Search.ExamineSiteSearch>();
        builder.Services.AddSingleton<Search.SiteSearch>();
        builder.Services.AddSingleton<Sitemaps.SiteFiles>();
        builder.Services.ConfigureOptions<ContentIndexOptions>();
        builder.AddNotificationHandler<UmbracoApplicationStartingNotification, ContentIndexFields>();
        builder.Services.TryAddSingleton(TimeProvider.System);
        builder.Services.AddSingleton<SiteChrome>();
        builder.AddNotificationHandler<ContentSavingNotification, OnePerSiteRoot>();
        builder.AddNotificationHandler<ContentCopyingNotification, OnePerSiteRoot>();
        builder.AddNotificationHandler<ContentMovingNotification, OnePerSiteRoot>();
        builder.AddNotificationHandler<ContentPublishedNotification, UnusablePhoneWarning>();
    }
}
