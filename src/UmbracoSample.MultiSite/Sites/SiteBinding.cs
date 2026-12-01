using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Events;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Models.ContentEditing;
using Umbraco.Cms.Core.Models.Membership;
using Umbraco.Cms.Core.Notifications;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Core.Strings;
using UmbracoSample.Security;

namespace UmbracoSample.MultiSite.Sites;

/// <summary>
/// Binds each site's hostnames to its root as Umbraco domains, and gives each site an editor group whose start nodes are
/// its root and its media folder (ADR 0024). Runs once Umbraco has started, after uSync has imported the roots, and is
/// idempotent: it changes only what differs from configuration, so every start and every replica converges on the same
/// state. No hostname or group is set by hand in the back office.
/// </summary>
public sealed partial class SiteBinding(
    IOptions<SiteRootsOptions> roots,
    SiteNames sites,
    IRuntimeState runtime,
    IDomainService domains,
    ILanguageService languages,
    IUserGroupService groups,
    IEntityService entities,
    IShortStringHelper strings,
    SiteBindingState state,
    ILogger<SiteBinding> logger) : INotificationAsyncHandler<UmbracoApplicationStartedNotification>
{
    /// <summary>The alias of a site's editor group, such as <c>siteAEditors</c>.</summary>
    public static string GroupAlias(IShortStringHelper strings, string site)
    {
        ArgumentNullException.ThrowIfNull(strings);
        return strings.CleanStringForSafeAlias($"{site} editors");
    }

    public async Task HandleAsync(UmbracoApplicationStartedNotification notification, CancellationToken cancellationToken)
    {
        if (runtime.Level != RuntimeLevel.Run)
        {
            return;
        }

        try
        {
            var isoCode = await languages.GetDefaultIsoCodeAsync();
            // Each site's editors get the permissions of Umbraco's built-in Editors group, limited to their own site.
            var template = await groups.GetAsync(Constants.Security.EditorGroupKey)
                ?? throw new InvalidOperationException("Umbraco's built-in Editors group is missing.");

            foreach (var (site, root) in roots.Value.Sites)
            {
                await BindDomainsAsync(site, root, isoCode);
                await BindEditorGroupAsync(site, root, template);
            }

            state.Set(HealthCheckResult.Healthy("Every site's hostnames and editor group match configuration."));
        }
#pragma warning disable CA1031 // A failure is reported on /health/ready instead of stopping the host, so it can be read.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            LogBindingFailed(logger, exception);
            state.Set(HealthCheckResult.Unhealthy("Binding the sites failed; see the log.", exception));
        }
    }

    private async Task BindDomainsAsync(string site, SiteRoot root, string isoCode)
    {
        var wanted = sites.Hostnames.Where(entry => entry.Value == site).Select(entry => entry.Key).Order(StringComparer.Ordinal).ToList();
        var current = (await domains.GetAssignedDomainsAsync(root.Content, includeWildcards: false))
            .Select(domain => domain.DomainName)
            .Order(StringComparer.Ordinal)
            .ToList();
        if (current.SequenceEqual(wanted, StringComparer.OrdinalIgnoreCase))
        {
            return;
        }

        var result = await domains.UpdateDomainsAsync(root.Content, new DomainsUpdateModel
        {
            DefaultIsoCode = null,
            Domains = wanted.Select(hostname => new DomainModel { DomainName = hostname, IsoCode = isoCode }),
        });
        if (!result.Success)
        {
            throw new InvalidOperationException($"Binding {wanted.Count} hostname(s) to site '{site}' failed: {result.Status}.");
        }

        LogDomainsBound(logger, wanted.Count, site);
    }

    private async Task BindEditorGroupAsync(string site, SiteRoot root, IUserGroup template)
    {
        var contentId = Id(root.Content, UmbracoObjectTypes.Document, site, "content root");
        var mediaId = Id(root.Media, UmbracoObjectTypes.Media, site, "media folder");
        var alias = GroupAlias(strings, site);

        var group = await groups.GetAsync(alias);
        if (group is null)
        {
            group = new UserGroup(strings)
            {
                Alias = alias,
                Name = $"{site} editors",
                Description = $"Editors of {site} only: their content and media start at the site's root and media folder.",
                Icon = "icon-users",
                HasAccessToAllLanguages = true,
                StartContentId = contentId,
                StartMediaId = mediaId,
                Permissions = new HashSet<string>(template.Permissions),
            };
            group.AddAllowedSection(Constants.Applications.Content);
            group.AddAllowedSection(Constants.Applications.Media);

            var created = await groups.CreateAsync(group, Constants.Security.SuperUserKey);
            if (!created.Success)
            {
                throw new InvalidOperationException($"Creating the editor group of site '{site}' failed: {created.Status}.");
            }

            LogGroupCreated(logger, site);
            return;
        }

        if (group.StartContentId == contentId && group.StartMediaId == mediaId)
        {
            return;
        }

        group.StartContentId = contentId;
        group.StartMediaId = mediaId;
        var updated = await groups.UpdateAsync(group, Constants.Security.SuperUserKey);
        if (!updated.Success)
        {
            throw new InvalidOperationException($"Updating the editor group of site '{site}' failed: {updated.Status}.");
        }

        LogGroupReset(logger, site);
    }

    private int Id(Guid key, UmbracoObjectTypes type, string site, string what)
    {
        var entity = entities.Get(key, type);
        return entity?.Id ?? throw new InvalidOperationException($"Site '{site}' names {what} {key}, which does not exist.");
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Binding the sites to their hostnames and editor groups failed.")]
    private static partial void LogBindingFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "Bound {Count} hostname(s) to site {Site}.")]
    private static partial void LogDomainsBound(ILogger logger, int count, string site);

    [LoggerMessage(Level = LogLevel.Information, Message = "Created the editor group of site {Site}.")]
    private static partial void LogGroupCreated(ILogger logger, string site);

    [LoggerMessage(Level = LogLevel.Information, Message = "Reset the start nodes of the editor group of site {Site}.")]
    private static partial void LogGroupReset(ILogger logger, string site);
}

/// <summary>Whether the sites are bound: unhealthy until the first binding has run, and after one that failed.</summary>
public sealed class SiteBindingState
{
    private readonly Lock _lock = new();
    private HealthCheckResult _result = HealthCheckResult.Unhealthy("The sites have not been bound yet.");

    public HealthCheckResult Result
    {
        get
        {
            lock (_lock)
            {
                return _result;
            }
        }
    }

    public void Set(HealthCheckResult result)
    {
        lock (_lock)
        {
            _result = result;
        }
    }
}

/// <summary>
/// Part of readiness: a replica whose sites are not bound would serve every hostname from no root, so it takes no
/// traffic until they are (ADR 0024).
/// </summary>
public sealed class SiteBindingHealthCheck(SiteBindingState state) : IHealthCheck
{
    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default) =>
        Task.FromResult(state.Result);
}
