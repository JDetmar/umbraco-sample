using System.ComponentModel.DataAnnotations;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using Umbraco.Cms.Web.Common.ApplicationBuilder;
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
/// Site search's limiter (ES-026, ES-045; threat model 0002, T11). It counts a request only when it would search: Umbraco
/// has resolved it to the search results template, whose view runs the search, and the query read as that view reads it
/// (<see cref="SearchParameters"/>) gives <see cref="SearchQuery.CanSearch"/>. The template decides, not the page's
/// document type, because an alternative template (<c>?altTemplate=</c>) renders any page with any template: a page of
/// another type rendered with the search template searches, and the search page rendered with another template does not. Each client (<see cref="ClientIdentity"/>) gets a fixed window with no queue,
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

    /// <summary>
    /// True when Umbraco has resolved the request to the search results template (the name its render controller gives the
    /// view, compared without case) and the query is one that view would search for.
    /// </summary>
    public static bool IsSearch(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return string.Equals(context.Features.Get<UmbracoRouteValues>()?.TemplateName, SearchFields.SearchResultsTemplateAlias, StringComparison.OrdinalIgnoreCase)
            && SearchQuery.Parse(SearchParameters.From(context.Request.Query)).CanSearch;
    }

    /// <summary>The answer to a refused search: 429, never cached, no body.</summary>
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
    /// <summary>The Umbraco pipeline filter that places <c>UseRateLimiter</c>.</summary>
    public const string PipelineFilterName = "UmbracoSample.RateLimiter";

    /// <summary>
    /// Registers site search's rate limit, bound from <c>Search</c> and validated at startup, as the global limiter, and
    /// places <c>UseRateLimiter</c> in Umbraco's pipeline right after its routing (an <see cref="UmbracoPipelineFilter"/>'s
    /// post-routing step). There Umbraco has resolved the request's page and template, so the limit can tell a search
    /// apart, and an endpoint's own policy, such as the lead form's, is selected. It is also before Umbraco's website
    /// output cache, which Umbraco adds after authorization when that cache is enabled, so a cached search results page
    /// is never served to a client over its limit. The host therefore never calls <c>UseRateLimiter</c> itself. Calling
    /// this twice registers it once.
    /// </summary>
    public static IServiceCollection AddSearchRateLimit(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        if (services.Any(d => d.ServiceType == typeof(SearchRateLimiter)))
        {
            return services;
        }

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
        services.Configure<UmbracoPipelineOptions>(options => options.AddFilter(new UmbracoPipelineFilter(PipelineFilterName)
        {
            PostRouting = app => app.UseRateLimiter(),
        }));
        return services;
    }
}
