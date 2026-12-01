using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Events;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Models.ContentEditing;
using Umbraco.Cms.Core.Models.Membership;
using Umbraco.Cms.Core.Models.Membership.Permissions;
using Umbraco.Cms.Core.Notifications;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Core.Strings;
using Umbraco.Cms.Core.Sync;
using UmbracoSample.Security;

namespace UmbracoSample.MultiSite.Sites;

/// <summary>
/// Binds each site's hostnames to its root as Umbraco domains, and gives each site an editor group whose start nodes are
/// its root and its media folder, with the sections and permissions of Umbraco's built-in Editors group (ADR 0024,
/// ADR 0027). Runs once Umbraco has started, after uSync has imported the roots, on the one server that runs scheduled
/// work (a single server, or the scheduling publisher), so replicas never race to create the same group. It changes only
/// what differs from configuration, so every start converges on it; a failed binding is retried from readiness.
/// </summary>
public sealed partial class SiteBinding(
    IOptions<SiteRootsOptions> roots,
    SiteNames sites,
    IRuntimeState runtime,
    IServerRoleAccessor serverRole,
    IDomainService domains,
    ILanguageService languages,
    IUserGroupService groups,
    IEntityService entities,
    IShortStringHelper strings,
    SiteTestEditors testEditors,
    SiteBindingState state,
    TimeProvider time,
    ILogger<SiteBinding> logger) : INotificationAsyncHandler<UmbracoApplicationStartedNotification>
{
    /// <summary>How long readiness waits after a failed binding before it tries again.</summary>
    public static readonly TimeSpan RetryInterval = TimeSpan.FromSeconds(30);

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

        if (serverRole.CurrentServerRole is not (ServerRole.Single or ServerRole.SchedulingPublisher))
        {
            // Another server binds; this one reports the result through /health/sites like any other.
            state.Set(HealthCheckResult.Healthy("The sites are bound by the server that runs scheduled work."), time.GetUtcNow());
            return;
        }

        await BindAsync();
    }

    /// <summary>Retries a failed binding, at most once per <see cref="RetryInterval"/>; called from readiness.</summary>
    public async Task RetryIfFailedAsync()
    {
        if (runtime.Level == RuntimeLevel.Run
            && state.Result.Status != HealthStatus.Healthy
            && state.AttemptedAt is { } last
            && time.GetUtcNow() - last >= RetryInterval)
        {
            await BindAsync();
        }
    }

    private async Task BindAsync()
    {
        try
        {
            var isoCode = await languages.GetDefaultIsoCodeAsync();
            var template = await groups.GetAsync(Constants.Security.EditorGroupKey)
                ?? throw new InvalidOperationException("Umbraco's built-in Editors group is missing.");

            foreach (var (site, root) in roots.Value.Sites)
            {
                var ids = Resolve(site, root);
                await BindDomainsAsync(site, root, isoCode);
                var group = await BindEditorGroupAsync(site, ids, template);
                await testEditors.EnsureAsync(site, group);
            }

            state.Set(HealthCheckResult.Healthy("Every site's hostnames and editor group match configuration."), time.GetUtcNow());
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            // Any other failure is reported on /health/ready and retried, instead of stopping the host.
            LogBindingFailed(logger, exception);
            state.Set(HealthCheckResult.Unhealthy("Binding the sites failed; see the log.", exception), time.GetUtcNow());
        }
    }

    /// <summary>The ids of the site's root and media folder; its page-not-found page must sit under its own root.</summary>
    private (int Content, int Media) Resolve(string site, SiteRoot root)
    {
        var content = entities.Get(root.Content, UmbracoObjectTypes.Document)
            ?? throw new InvalidOperationException($"Site '{site}' names content root {root.Content}, which does not exist. Roots are seed content, imported only where content import is on (ADR 0024).");
        var media = entities.Get(root.Media, UmbracoObjectTypes.Media)
            ?? throw new InvalidOperationException($"Site '{site}' names media folder {root.Media}, which does not exist.");
        var notFound = entities.Get(root.NotFound, UmbracoObjectTypes.Document)
            ?? throw new InvalidOperationException($"Site '{site}' names page-not-found page {root.NotFound}, which does not exist.");
        if (!notFound.Path.Split(',').Contains(content.Id.ToString(System.Globalization.CultureInfo.InvariantCulture)))
        {
            throw new InvalidOperationException($"Site '{site}' names a page-not-found page outside its own root, so another site's page would be served.");
        }

        return (content.Id, media.Id);
    }

    private async Task BindDomainsAsync(string site, SiteRoot root, string isoCode)
    {
        var wanted = sites.Hostnames.Where(entry => entry.Value == site).Select(entry => entry.Key).Order(StringComparer.Ordinal).ToList();
        var current = (await domains.GetAssignedDomainsAsync(root.Content, includeWildcards: true))
            .Select(domain => domain.DomainName)
            .Order(StringComparer.Ordinal)
            .ToList();
        if (current.SequenceEqual(wanted, StringComparer.OrdinalIgnoreCase))
        {
            return;
        }

        // Replaces every domain on the root, wildcards included, so the root carries exactly its configured hostnames.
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

    private async Task<IUserGroup> BindEditorGroupAsync(string site, (int Content, int Media) ids, IUserGroup template)
    {
        var alias = GroupAlias(strings, site);
        var group = await groups.GetAsync(alias);
        if (group is null)
        {
            var created = new UserGroup(strings)
            {
                Alias = alias,
                Name = $"{site} editors",
                Description = $"Editors of {site} only: their content and media start at the site's root and media folder (ADR 0027).",
                Icon = "icon-users",
            };
            Reconcile(created, ids, template);

            var result = await groups.CreateAsync(created, Constants.Security.SuperUserKey);
            if (result.Success)
            {
                LogGroupCreated(logger, site);
                return created;
            }

            // Another start may have created it meanwhile; read it back and reconcile it instead.
            group = await groups.GetAsync(alias)
                ?? throw new InvalidOperationException($"Creating the editor group of site '{site}' failed: {result.Status}.");
        }

        if (Matches(group, ids, template))
        {
            return group;
        }

        Reconcile(group, ids, template);
        var updated = await groups.UpdateAsync(group, Constants.Security.SuperUserKey);
        if (!updated.Success)
        {
            throw new InvalidOperationException($"Updating the editor group of site '{site}' failed: {updated.Status}.");
        }

        LogGroupReset(logger, site);
        return group;
    }

    /// <summary>True when the group starts at the site's root and media folder with exactly the Editors group's access.</summary>
    public static bool Matches(IUserGroup group, (int? Content, int? Media) ids, IUserGroup template)
    {
        ArgumentNullException.ThrowIfNull(group);
        ArgumentNullException.ThrowIfNull(template);
        return ids.Content is not null
            && group.StartContentId == ids.Content
            && ids.Media is not null
            && group.StartMediaId == ids.Media
            && group.HasAccessToAllLanguages == template.HasAccessToAllLanguages
            && group.AllowedSections.ToHashSet(StringComparer.Ordinal).SetEquals(template.AllowedSections)
            && group.Permissions.ToHashSet(StringComparer.Ordinal).SetEquals(template.Permissions)
            && group.GranularPermissions.Count == 0;
    }

    private static void Reconcile(IUserGroup group, (int Content, int Media) ids, IUserGroup template)
    {
        group.StartContentId = ids.Content;
        group.StartMediaId = ids.Media;
        group.HasAccessToAllLanguages = template.HasAccessToAllLanguages;
        group.Permissions = new HashSet<string>(template.Permissions, StringComparer.Ordinal);
        group.GranularPermissions = new HashSet<IGranularPermission>();
        group.ClearAllowedSections();
        foreach (var section in template.AllowedSections)
        {
            group.AddAllowedSection(section);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Binding the sites to their hostnames and editor groups failed.")]
    private static partial void LogBindingFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "Bound {Count} hostname(s) to site {Site}.")]
    private static partial void LogDomainsBound(ILogger logger, int count, string site);

    [LoggerMessage(Level = LogLevel.Information, Message = "Created the editor group of site {Site}.")]
    private static partial void LogGroupCreated(ILogger logger, string site);

    [LoggerMessage(Level = LogLevel.Information, Message = "Reset the editor group of site {Site} to its configured start nodes and access.")]
    private static partial void LogGroupReset(ILogger logger, string site);
}

/// <summary>Whether the sites are bound: unhealthy until the first binding has run, and after one that failed.</summary>
public sealed class SiteBindingState
{
    private readonly Lock _lock = new();
    private HealthCheckResult _result = HealthCheckResult.Unhealthy("The sites have not been bound yet.");
    private DateTimeOffset? _attemptedAt;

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

    /// <summary>When the last binding ran on this server; null before the first.</summary>
    public DateTimeOffset? AttemptedAt
    {
        get
        {
            lock (_lock)
            {
                return _attemptedAt;
            }
        }
    }

    public void Set(HealthCheckResult result, DateTimeOffset at)
    {
        lock (_lock)
        {
            _result = result;
            _attemptedAt = at;
        }
    }
}

/// <summary>
/// Part of readiness: a replica whose sites are not bound would serve every hostname from no root, so it takes no
/// traffic until they are (ADR 0024). A failed binding is retried from here.
/// </summary>
public sealed class SiteBindingHealthCheck(SiteBinding binding, SiteBindingState state) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        await binding.RetryIfFailedAsync();
        return state.Result;
    }
}
