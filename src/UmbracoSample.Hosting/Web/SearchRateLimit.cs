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
/// Site search's per-client limit (ES-026, ES-045; docs/components/search.md), bound from <c>Search</c>. The defaults are
/// the decided ones: 30 searches per minute per client.
/// </summary>
public sealed class SearchRateLimitOptions
{
    public const string Section = "Search";

    [Range(1, 10_000)]
    public int PermitLimit { get; set; } = 30;

    public TimeSpan Window { get; set; } = TimeSpan.FromMinutes(1);
}

/// <summary>
/// Site search's limiter (ES-026, ES-045; threat model 0002, T11). It counts a request only when Umbraco has routed it to a
/// search results page and the page would search: the query read as the view reads it (<see cref="SearchParameters"/>)
/// gives <see cref="SearchQuery.CanSearch"/>. Each client (<see cref="ClientIdentity"/>) gets a fixed window with no queue,
/// so a search over the limit is refused at once and waits on nothing. Every other request, the bare search page included,
/// is never limited. Counts are kept in memory on each replica and reset with each window; the client's address is a
/// partition key only and is never logged. A singleton, so the container disposes the limiter at shutdown.
/// </summary>
public sealed class SearchRateLimiter : IDisposable
{
    // No client key is empty (ClientIdentity falls back to "unknown"), so the requests that are never limited share none.
    private const string NotASearch = "";

    private readonly SearchRateLimitOptions _limit;
    private readonly EdgeOptions _edge;

    public SearchRateLimiter(IOptions<SearchRateLimitOptions> limit, IOptions<EdgeOptions> edge)
    {
        ArgumentNullException.ThrowIfNull(limit);
        ArgumentNullException.ThrowIfNull(edge);
        _limit = limit.Value;
        _edge = edge.Value;
        Limiter = PartitionedRateLimiter.Create<HttpContext, string>(Partition);
    }

    public PartitionedRateLimiter<HttpContext> Limiter { get; }

    /// <summary>True when the request is for a search results page that would search.</summary>
    public static bool IsSearch(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context.Features.Get<UmbracoRouteValues>()?.PublishedRequest.PublishedContent?.ContentType.Alias == SearchFields.SearchResultsAlias
            && SearchQuery.Parse(SearchParameters.From(context.Request.Query)).CanSearch;
    }

    /// <summary>The answer to a refused search: 429, never cached, no body. Nothing is logged.</summary>
    public static ValueTask Refuse(OnRejectedContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
        context.HttpContext.Response.Headers.CacheControl = "no-store";
        return ValueTask.CompletedTask;
    }

    public void Dispose() => Limiter.Dispose();

    private RateLimitPartition<string> Partition(HttpContext context) =>
        IsSearch(context)
            ? RateLimitPartition.GetFixedWindowLimiter(ClientIdentity.Resolve(context, _edge), _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = _limit.PermitLimit,
                Window = _limit.Window,
                QueueLimit = 0,
                AutoReplenishment = true,
            })
            : RateLimitPartition.GetNoLimiter(NotASearch);
}

public static class SearchRateLimitServiceCollectionExtensions
{
    /// <summary>
    /// Registers site search's rate limit, bound from <c>Search</c> and validated at startup, as the global limiter. The
    /// host calls <c>UseRateLimiter</c> after Umbraco has routed the request (after <c>UseWebsite</c>), so the limit can
    /// see which page the request is for.
    /// </summary>
    public static IServiceCollection AddSearchRateLimit(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        services.AddEdgeOptions(configuration);
        services.AddOptions<SearchRateLimitOptions>().Bind(configuration.GetSection(SearchRateLimitOptions.Section)).ValidateDataAnnotations()
            .Validate(o => o.Window > TimeSpan.Zero, "Search:Window must be positive.").ValidateOnStart();
        services.AddSingleton<SearchRateLimiter>();

        // Applies before any endpoint policy, such as the lead form's, which keeps its own answer to a refusal.
        services.AddRateLimiter(_ => { });
        services.AddOptions<RateLimiterOptions>().Configure<SearchRateLimiter>((options, search) =>
        {
            options.GlobalLimiter = search.Limiter;
            options.OnRejected = SearchRateLimiter.Refuse;
        });
        return services;
    }
}
