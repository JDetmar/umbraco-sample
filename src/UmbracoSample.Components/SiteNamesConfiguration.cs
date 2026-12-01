using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using UmbracoSample.Security;

namespace UmbracoSample.Components;

/// <summary>
/// The hostnames this host serves, from <c>Site:Hostnames</c> (set by the stack in dev, and by the AppHost under
/// <c>make run</c>; ADR 0024), and the site each names (ADR 0026).
/// </summary>
public static class SiteNamesConfiguration
{
    public const string Section = "Site:Hostnames";

    /// <summary>Reads <c>Site:Hostnames</c>; an invalid list throws, so the site does not start.</summary>
    public static SiteNames From(IConfiguration configuration) =>
        new(configuration.GetSection(Section).Get<string[]>() ?? []);

    /// <summary>Registers <see cref="SiteNames"/> once, from configuration.</summary>
    public static IServiceCollection AddSiteNames(this IServiceCollection services, IConfiguration configuration)
    {
        services.TryAddSingleton(_ => From(configuration));
        return services;
    }
}
