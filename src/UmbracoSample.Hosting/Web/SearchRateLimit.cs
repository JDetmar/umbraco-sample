using System.ComponentModel.DataAnnotations;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using Umbraco.Cms.Web.Common.Routing;
using UmbracoSample.Components.Search;
using UmbracoSample.Domain.Search;
using UmbracoSample.Security;

namespace UmbracoSample.Hosting.Web;

/// <summary>
/// The site search rate limit (ES-026, ES-045; docs/components/search.md), bound from <c>Search:RateLimit</c>. The
/// defaults are the decided ones: 30 searches a minute per client.
/// </summary>
public sealed class SearchRateLimitOptions
{
    public const string Section = "Search:RateLimit";

    [Range(1, 10_000)]
    public int PermitLimit { get; set; } = 30;

    public TimeSpan Window { get; set; } = TimeSpan.FromMinutes(1);
}

/// <summary>
/// Limits how often one client searches (docs/components/search.md, Limits). A request is a search when Umbraco routed it
/// to the search results template and its query would search, read as the page reads it. Each client, as
/// <see cref="ClientIdentity"/> names it, gets a fixed window of <see cref="SearchRateLimitOptions.PermitLimit"/>
/// searches, counted in memory on each replica; a search over the limit is refused at once, with nothing queued. Every
/// other request shares one partition with no limit. The client's key is used only to count and is never logged.
/// <para>
/// A singleton that the rate-limiting middleware uses as its global limiter, so the container disposes it at shutdown.
/// </para>
/// </summary>
public sealed class SearchRateLimiter : PartitionedRateLimiter<HttpContext>
{
    // Not an address, "unknown" or a /64, so no client can share it.
    private const string NotASearch = "not a search";

    private readonly PartitionedRateLimiter<HttpContext> _limiter;

    public SearchRateLimiter(IOptions<SearchRateLimitOptions> options, IOptions<EdgeOptions> edge)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(edge);
        var limit = options.Value;
        var edgeOptions = edge.Value;
        _limiter = PartitionedRateLimiter.Create<HttpContext, string>(context => IsSearch(context)
            ? RateLimitPartition.GetFixedWindowLimiter(ClientIdentity.Resolve(context, edgeOptions), _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = limit.PermitLimit,
                Window = limit.Window,
                QueueLimit = 0,
                AutoReplenishment = true,
            })
            : RateLimitPartition.GetNoLimiter(NotASearch));
    }

    /// <summary>
    /// True when the request runs a search: Umbraco routed it to the search results template (an alternative template
    /// included) and its query holds a word to search for.
    /// </summary>
    public static bool IsSearch(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context.Features.Get<UmbracoRouteValues>() is { } route
            && string.Equals(route.TemplateName, SearchFields.SearchResultsTemplateAlias, StringComparison.OrdinalIgnoreCase)
            && SearchQuery.Parse(SiteSearch.Parameters(context.Request.Query)).CanSearch;
    }

    public override RateLimiterStatistics? GetStatistics(HttpContext resource) => _limiter.GetStatistics(resource);

    protected override RateLimitLease AttemptAcquireCore(HttpContext resource, int permitCount) =>
        _limiter.AttemptAcquire(resource, permitCount);

    protected override ValueTask<RateLimitLease> AcquireAsyncCore(HttpContext resource, int permitCount, CancellationToken cancellationToken) =>
        _limiter.AcquireAsync(resource, permitCount, cancellationToken);

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _limiter.Dispose();
        }

        base.Dispose(disposing);
    }

    protected override async ValueTask DisposeAsyncCore()
    {
        await _limiter.DisposeAsync().ConfigureAwait(false);
        await base.DisposeAsyncCore().ConfigureAwait(false);
    }
}

public static class SearchRateLimitServiceCollectionExtensions
{
    /// <summary>
    /// Registers the search rate limit: its options, validated at startup, the client identity's options, and
    /// <see cref="SearchRateLimiter"/> as the rate-limiting middleware's global limiter. A refused search gets 429 and is
    /// never cached. The host calls <c>UseRateLimiter</c> after Umbraco's routing, so the route values exist. A policy
    /// with its own rejection handler, such as the lead form's, keeps it.
    /// </summary>
    public static IServiceCollection AddSearchRateLimit(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        services.AddOptions<SearchRateLimitOptions>().Bind(configuration.GetSection(SearchRateLimitOptions.Section)).ValidateDataAnnotations()
            .Validate(o => o.Window > TimeSpan.Zero, "Search:RateLimit:Window must be positive.").ValidateOnStart();
        services.AddEdgeOptions(configuration);
        services.AddSingleton<SearchRateLimiter>();
        services.AddRateLimiter(limiter =>
        {
            limiter.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            limiter.OnRejected = (context, _) =>
            {
                context.HttpContext.Response.Headers.CacheControl = "no-store";
                return ValueTask.CompletedTask;
            };
        });
        services.AddOptions<RateLimiterOptions>().Configure<SearchRateLimiter>((limiter, search) => limiter.GlobalLimiter = search);
        return services;
    }
}
