using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Umbraco.Cms.Core.DependencyInjection;
using Umbraco.Cms.Core.Notifications;
using UmbracoSample.Components;

namespace UmbracoSample.MultiSite.Sites;

public static class SiteRootsBuilderExtensions
{
    /// <summary>
    /// Registers this host's sites (<c>Site:Roots</c>): validated at startup, bound to their hostnames and editor groups
    /// once Umbraco has started, reported in readiness, and each given its own page-not-found page.
    /// </summary>
    public static IUmbracoBuilder AddSiteRoots(this IUmbracoBuilder builder, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(configuration);

        builder.Services.AddSiteNames(configuration);
        builder.Services.AddOptions<SiteRootsOptions>()
            .Configure(options => configuration.GetSection(SiteRootsOptions.Section).Bind(options.Sites))
            .ValidateOnStart();
        builder.Services.AddSingleton<IValidateOptions<SiteRootsOptions>, SiteRootsOptionsValidator>();
        builder.Services.AddOptions<SiteTestEditorsOptions>().Bind(configuration.GetSection(SiteTestEditorsOptions.Section)).ValidateOnStart();
        builder.Services.AddSingleton<IValidateOptions<SiteTestEditorsOptions>, SiteTestEditorsOptionsValidator>();
        builder.Services.AddTransient<SiteTestEditors>();
        builder.Services.AddTransient<SiteBinding>();
        builder.Services.TryAddSingleton(TimeProvider.System);
        builder.Services.AddSingleton<SiteBindingState>();
        builder.Services.AddHealthChecks()
            .AddCheck<SiteBindingHealthCheck>("site-binding")
            .AddCheck<SiteIsolationHealthCheck>(SiteIsolationHealthCheck.Tag, tags: [SiteIsolationHealthCheck.Tag, HealthCheckTags.NotForReadiness]);
        builder.AddNotificationAsyncHandler<UmbracoApplicationStartedNotification, SiteBinding>();
        builder.SetContentLastChanceFinder<SiteNotFoundFinder>();
        return builder;
    }
}
