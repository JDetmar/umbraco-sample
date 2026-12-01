using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using UmbracoSample.Security;

namespace UmbracoSample.Components;

/// <summary>
/// The hostnames this host serves, from <c>Site:Hostnames</c> (set by the stack in dev, and by the AppHost under
/// <c>make run</c>; ADR 0024), and the site each names (ADR 0026).
/// </summary>
public static class SiteNamesConfiguration
{
    public const string Section = "Site:Hostnames";

    /// <summary>
    /// Reads <c>Site:Hostnames</c>, a list (<c>Site__Hostnames__0</c>, <c>Site__Hostnames__1</c>, ...). An invalid list,
    /// or a single value such as a comma-separated string, throws, so the site does not start.
    /// </summary>
    public static SiteNames From(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var section = configuration.GetSection(Section);
        if (section.Value is not null)
        {
            throw new InvalidOperationException($"{Section} is a single value; set one entry per hostname ({Section}:0, {Section}:1, ...).");
        }

        return new SiteNames(section.Get<string[]>() ?? []);
    }

    /// <summary>
    /// Registers <see cref="SiteNames"/>, read from configuration, once, and returns the registered instance, so a host's
    /// middleware and its services always share one.
    /// </summary>
    public static SiteNames AddSiteNames(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        if (services.FirstOrDefault(service => service.ServiceType == typeof(SiteNames))?.ImplementationInstance is SiteNames registered)
        {
            return registered;
        }

        var sites = From(configuration);
        services.AddSingleton(sites);
        return sites;
    }
}
