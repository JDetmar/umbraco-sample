using Microsoft.Extensions.Options;
using UmbracoSample.Security;

namespace UmbracoSample.MultiSite.Sites;

/// <summary>
/// One site of this host: the keys of its content root, its media folder and its page-not-found page (ADR 0024). All
/// three are seed content in this host's uSync folder, imported where content import is on (Development, CI and dev).
/// Where it is off, the roots must exist with these keys, or the binding reports the missing one and the host never
/// becomes ready.
/// </summary>
public sealed class SiteRoot
{
    public Guid Content { get; set; }

    public Guid Media { get; set; }

    public Guid NotFound { get; set; }
}

/// <summary>
/// The <c>Site:Roots</c> section: each site this host serves, by site name (the first label of its hostname, ADR 0026).
/// Committed in <c>appsettings.json</c>, because it names no hostname; the hostnames come from <c>Site:Hostnames</c>.
/// </summary>
public sealed class SiteRootsOptions
{
    public const string Section = "Site:Roots";

    public Dictionary<string, SiteRoot> Sites { get; } = new(StringComparer.Ordinal);
}

/// <summary>
/// Refuses a site name that could never match, a missing key, and a configured hostname whose site has no root, so a
/// typo stops the site at startup instead of serving a hostname from no root (ES-021).
/// </summary>
public sealed class SiteRootsOptionsValidator(SiteNames sites) : IValidateOptions<SiteRootsOptions>
{
    public ValidateOptionsResult Validate(string? name, SiteRootsOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var failures = new List<string>();
        if (options.Sites.Count == 0)
        {
            failures.Add($"{SiteRootsOptions.Section} names no site; this host serves at least one.");
        }

        foreach (var (site, root) in options.Sites)
        {
            if (!SiteName.IsValid(site))
            {
                failures.Add($"{SiteRootsOptions.Section} has '{site}', which is not a site name (the first label of the site's hostname, lower-case, ADR 0026).");
            }

            if (root.Content == Guid.Empty || root.Media == Guid.Empty || root.NotFound == Guid.Empty)
            {
                failures.Add($"{SiteRootsOptions.Section}:{site} needs Content, Media and NotFound keys.");
            }
        }

        foreach (var (hostname, site) in sites.Hostnames)
        {
            if (!options.Sites.ContainsKey(site))
            {
                failures.Add($"Site:Hostnames has '{hostname}', but {SiteRootsOptions.Section} has no site '{site}' to serve it from.");
            }
        }

        var keys = options.Sites.Values.SelectMany(root => new[] { root.Content, root.Media, root.NotFound }).Where(key => key != Guid.Empty).ToList();
        if (keys.Count != keys.Distinct().Count())
        {
            failures.Add($"{SiteRootsOptions.Section} names the same key twice; each site has its own root, media folder and page-not-found page.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
