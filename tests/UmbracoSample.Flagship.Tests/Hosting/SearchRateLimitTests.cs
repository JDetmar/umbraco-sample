using System.Net;
using System.Reflection;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Shouldly;
using Umbraco.Cms.Core.Models.PublishedContent;
using Umbraco.Cms.Core.Routing;
using Umbraco.Cms.Web.Common.Routing;
using UmbracoSample.Components.Search;
using UmbracoSample.Hosting.Web;

namespace UmbracoSample.Flagship.Tests.Hosting;

/// <summary>
/// Site search's per-client limit (ES-026, ES-045, DEV-021; docs/components/search.md) on a real Kestrel server. A step
/// in front of the limiter routes the request as Umbraco's route value transformer does: <c>/search/</c> to a page of
/// type <c>searchResults</c>, <c>/about/</c> to another page. The connection is always loopback here, so distinct clients
/// are made with the edge's headers once an edge mode is configured. The integration tests prove the real content route.
/// </summary>
public sealed class SearchRateLimitTests
{
    private const string Search = "/search/?q=word";

    [Fact]
    public async Task The_31st_search_from_one_client_gets_429_and_is_not_cached()
    {
        await using var site = await Site.StartAsync();
        for (var i = 0; i < 30; i++)
        {
            (await site.Get(Search)).StatusCode.ShouldBe(HttpStatusCode.OK, $"search {i + 1}");
        }

        var refused = await site.Get(Search);
        refused.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        refused.Headers.CacheControl!.NoStore.ShouldBeTrue();
        (await refused.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("/search/")]
    [InlineData("/about/")]
    [InlineData("/about/?q=word")]
    public async Task A_refused_client_is_still_served_the_bare_search_page_and_a_normal_page(string path)
    {
        await using var site = await Site.StartAsync(("Search:PermitLimit", "1"));
        (await site.Get(Search)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await site.Get(Search)).StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);

        (await site.Get(path)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Theory]
    [InlineData("/search/")]
    [InlineData("/about/?q=word")]
    [InlineData("/elsewhere/?q=word")]
    public async Task Requests_that_are_not_searches_are_never_limited(string path)
    {
        await using var site = await Site.StartAsync();
        for (var i = 0; i < 40; i++)
        {
            (await site.Get(path)).StatusCode.ShouldBe(HttpStatusCode.OK, $"request {i + 1}");
        }
    }

    [Fact]
    public async Task Two_clients_behind_the_edge_are_counted_apart()
    {
        await using var site = await Site.StartAsync(("Search:PermitLimit", "2"), ("Leads:Edge:FrontDoorId", "fd-1234"));
        (string, string)[] first = [("X-Azure-FDID", "fd-1234"), ("X-Azure-ClientIP", "203.0.113.1")];
        (string, string)[] second = [("X-Azure-FDID", "fd-1234"), ("X-Azure-ClientIP", "203.0.113.2")];
        (await site.Get(Search, first)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await site.Get(Search, first)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await site.Get(Search, first)).StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);

        (await site.Get(Search, second)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Two_clients_the_ingress_names_are_counted_apart()
    {
        await using var site = await Site.StartAsync(("Search:PermitLimit", "2"), ("Leads:Edge:TrustIngressForwardedFor", "true"));

        // The ingress appends the address it accepted the connection from; only that last entry is believed.
        (await site.Get(Search, ("X-Forwarded-For", "198.51.100.9, 203.0.113.1"))).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await site.Get(Search, ("X-Forwarded-For", "198.51.100.8, 203.0.113.1"))).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await site.Get(Search, ("X-Forwarded-For", "198.51.100.7, 203.0.113.1"))).StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);

        (await site.Get(Search, ("X-Forwarded-For", "203.0.113.1, 203.0.113.2"))).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_forged_client_header_does_not_change_the_client()
    {
        await using var site = await Site.StartAsync();
        for (var i = 0; i < 30; i++)
        {
            (await site.Get(Search, ("X-Forwarded-For", $"198.51.100.{i}"), ("X-Azure-ClientIP", $"203.0.113.{i}"))).StatusCode
                .ShouldBe(HttpStatusCode.OK, $"search {i + 1}");
        }

        (await site.Get(Search, ("X-Forwarded-For", "198.51.100.99"), ("X-Azure-ClientIP", "203.0.113.99"))).StatusCode
            .ShouldBe(HttpStatusCode.TooManyRequests);
    }

    // Owner ruling 3: a request counts only when the page would search, read as the view reads it (first value of each
    // key, keys without case).
    [Theory]
    [InlineData("/search/?q=word&q=")]
    [InlineData("/search/?Q=word")]
    [InlineData("/search/?q=word&page=2")]
    public async Task A_query_the_page_would_search_for_is_counted(string path)
    {
        await using var site = await Site.StartAsync(("Search:PermitLimit", "2"));
        (await site.Get(path)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await site.Get(path)).StatusCode.ShouldBe(HttpStatusCode.OK);

        (await site.Get(path)).StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
    }

    [Theory]
    [InlineData("/search/?q=&q=word")]
    [InlineData("/search/?q=*")]
    [InlineData("/search/?q=")]
    [InlineData("/search/?page=2")]
    public async Task A_query_the_page_would_not_search_for_is_never_counted(string path)
    {
        await using var site = await Site.StartAsync(("Search:PermitLimit", "2"));
        for (var i = 0; i < 10; i++)
        {
            (await site.Get(path)).StatusCode.ShouldBe(HttpStatusCode.OK, $"request {i + 1}");
        }

        // The client's searches are all still there.
        (await site.Get(Search)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Theory]
    [InlineData("Search:PermitLimit", "0")]
    [InlineData("Search:Window", "00:00:00")]
    public async Task An_invalid_limit_stops_the_site(string key, string value) =>
        await Should.ThrowAsync<OptionsValidationException>(async () => await (await Site.StartAsync((key, value))).DisposeAsync());

    [Fact]
    public async Task The_container_disposes_the_limiter_at_shutdown()
    {
        var site = await Site.StartAsync();
        var limiter = site.Services.GetRequiredService<SearchRateLimiter>().Limiter;
        await site.DisposeAsync();

        Should.Throw<ObjectDisposedException>(() => limiter.AttemptAcquire(new DefaultHttpContext()));
    }

    [Fact]
    public void The_parameters_are_the_first_value_of_each_key_without_case()
    {
        var parameters = SearchParameters.From(new QueryCollection(new Dictionary<string, Microsoft.Extensions.Primitives.StringValues>(StringComparer.OrdinalIgnoreCase)
        {
            ["Q"] = new(["", "word"]),
            ["page"] = "2",
        }));

        parameters["q"].ShouldBe(string.Empty);
        parameters["PAGE"].ShouldBe("2");
    }

    private sealed class Site : IAsyncDisposable
    {
        private readonly WebApplication _app;
        private readonly HttpClient _http;

        private Site(WebApplication app, HttpClient http)
        {
            _app = app;
            _http = http;
        }

        public IServiceProvider Services => _app.Services;

        public static async Task<Site> StartAsync(params (string Key, string Value)[] settings)
        {
            var builder = WebApplication.CreateSlimBuilder();
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.Logging.ClearProviders();
            builder.Configuration.AddInMemoryCollection(settings.Select(s => new KeyValuePair<string, string?>(s.Key, s.Value)));
            builder.Services.AddSearchRateLimit(builder.Configuration);
            var app = builder.Build();
            app.Use(RouteAsUmbracoDoes);
            app.UseRateLimiter();
            app.Run(context => context.Response.WriteAsync("page"));
            try
            {
                await app.StartAsync(TestContext.Current.CancellationToken);
            }
            catch
            {
                await app.DisposeAsync();
                throw;
            }

            var address = app.Services.GetRequiredService<IServer>().Features.GetRequiredFeature<IServerAddressesFeature>().Addresses.First();
            return new Site(app, new HttpClient { BaseAddress = new Uri(address) });
        }

        public async Task<HttpResponseMessage> Get(string path, params (string Name, string Value)[] headers)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, path);
            foreach (var (name, value) in headers)
            {
                request.Headers.Add(name, value);
            }

            return await _http.SendAsync(request, TestContext.Current.CancellationToken);
        }

        public async ValueTask DisposeAsync()
        {
            _http.Dispose();
            await _app.DisposeAsync();
        }

        // What Umbraco's route value transformer leaves for later middleware: the page the request resolved to.
        private static Task RouteAsUmbracoDoes(HttpContext context, RequestDelegate next)
        {
            var alias = context.Request.Path.Value switch
            {
                "/search/" => SearchFields.SearchResultsAlias,
                "/about/" => "contentPage",
                _ => null,
            };
            if (alias is not null)
            {
                var descriptor = new ControllerActionDescriptor { ControllerName = "Render", ActionName = "Index", ControllerTypeInfo = typeof(object).GetTypeInfo() };
                context.Features.Set(new UmbracoRouteValues(Routed.Request(alias), descriptor));
            }

            return next(context);
        }
    }

    /// <summary>A routed request, its page and the page's type: only the members the limit reads answer (ES-004).</summary>
    public class Routed : DispatchProxy
    {
        private object? _value;

        public static IPublishedRequest Request(string alias)
        {
            var type = Create<IPublishedContentType, Routed>();
            ((Routed)(object)type)._value = alias;
            var content = Create<IPublishedContent, Routed>();
            ((Routed)(object)content)._value = type;
            var request = Create<IPublishedRequest, Routed>();
            ((Routed)(object)request)._value = content;
            return request;
        }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => targetMethod?.Name switch
        {
            "get_PublishedContent" or "get_ContentType" or "get_Alias" => _value,
            _ => throw new NotSupportedException($"The search limit is not expected to read {targetMethod?.Name}."),
        };
    }
}
