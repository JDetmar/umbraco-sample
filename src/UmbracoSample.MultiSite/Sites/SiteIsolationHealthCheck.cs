using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Core.Strings;
using UmbracoSample.Security;

namespace UmbracoSample.MultiSite.Sites;

/// <summary>
/// Reads back, from Umbraco itself, what <see cref="SiteBinding"/> set: each site's root carries exactly its configured
/// hostnames, and its editor group starts at its own root and media folder with exactly the Editors group's sections and
/// permissions (ADR 0024, ADR 0027). Served on <c>/health/sites</c> and kept out of readiness: an editor group changed by hand in the back
/// office shows here until the next start resets it, without taking the site out of rotation.
/// </summary>
public sealed class SiteIsolationHealthCheck(
    IOptions<SiteRootsOptions> roots,
    SiteNames sites,
    IDomainService domains,
    IUserGroupService groups,
    IEntityService entities,
    IShortStringHelper strings) : IHealthCheck
{
    public const string Tag = "sites";
    public const string Path = "/health/sites";

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var problems = new List<string>();
        var template = await groups.GetAsync(Constants.Security.EditorGroupKey);
        if (template is null)
        {
            return HealthCheckResult.Unhealthy("Umbraco's built-in Editors group is missing.");
        }

        foreach (var (site, root) in roots.Value.Sites)
        {
            var wanted = sites.Hostnames.Where(entry => entry.Value == site).Select(entry => entry.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var bound = (await domains.GetAssignedDomainsAsync(root.Content, includeWildcards: true)).Select(domain => domain.DomainName).ToList();
            if (bound.Count != wanted.Count || !bound.All(wanted.Contains))
            {
                problems.Add($"{site}: its root carries {bound.Count} hostname(s), not its {wanted.Count} configured.");
            }

            var group = await groups.GetAsync(SiteBinding.GroupAlias(strings, site));
            if (group is null)
            {
                problems.Add($"{site}: no editor group.");
                continue;
            }

            var ids = (entities.Get(root.Content, UmbracoObjectTypes.Document)?.Id, entities.Get(root.Media, UmbracoObjectTypes.Media)?.Id);
            if (!SiteBinding.Matches(group, ids, template))
            {
                problems.Add($"{site}: the editor group does not start at the site's own root and media folder with the Editors group's access.");
            }
        }

        return problems.Count == 0
            ? HealthCheckResult.Healthy("Every site has only its own hostnames and editors.")
            : HealthCheckResult.Unhealthy(string.Join(" ", problems));
    }
}

public static class SiteIsolationEndpoint
{
    /// <summary>Maps <c>/health/sites</c>: 200 while every site is isolated, 503 otherwise; only the overall status.</summary>
    public static WebApplication MapSiteIsolationEndpoint(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        app.MapHealthChecks(SiteIsolationHealthCheck.Path, new HealthCheckOptions
        {
            Predicate = registration => registration.Tags.Contains(SiteIsolationHealthCheck.Tag),
        });
        return app;
    }
}
