using System.Net;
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
using Umbraco.Cms.Web.Common.Routing;
using UmbracoSample.Hosting.Web;

namespace UmbracoSample.Flagship.Tests.Hosting;

/// <summary>
/// The site search rate limit (docs/components/search.md, Limits; ES-026, ES-045) on a real Kestrel server, registered
/// and placed in the pipeline as the hosts do. A stand-in for Umbraco's route transformer sets the route values after
/// routing: <c>/search/</c> renders the search results template and <c>/about/</c> another one. The connection is always
/// loopback here, so distinct clients are made with the Front Door headers.
/// <para>
/// Each test's requests share a deadline of one window from the moment the site starts, before any client's window can
/// begin, so its counts can only pass within one window: a slow runner fails on the deadline, never on a reset window.
/// </para>
/// </summary>
public sealed class SearchRateLimitTests
{
    private const string FrontDoorId = "fd-1234";

    [Fact]
    public async Task The_31st_search_from_one_client_gets_429_and_is_not_cached()
    {
        await using var site = await Site.Start();

        for (var i = 0; i < 30; i++)
        {
            (await site.Get("/search/?q=word")).StatusCode.ShouldBe(HttpStatusCode.OK, $"search {i + 1}");
        }

        var refused = await site.Get("/search/?q=word");
        refused.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        refused.Headers.CacheControl!.NoStore.ShouldBeTrue();
    }

    [Fact]
    public async Task The_bare_search_page_and_other_pages_are_never_refused()
    {
        await using var site = await Site.Start();

        for (var i = 0; i < 40; i++)
        {
            (await site.Get("/search/")).StatusCode.ShouldBe(HttpStatusCode.OK);
            (await site.Get("/about/")).StatusCode.ShouldBe(HttpStatusCode.OK);
            (await site.Get("/about/?q=word")).StatusCode.ShouldBe(HttpStatusCode.OK, "only the search template searches");
        }

        await site.Exhaust("/search/?q=word");
        (await site.Get("/search/?q=word")).StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        (await site.Get("/search/")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await site.Get("/about/")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await site.Get("/about/?q=word")).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Two_clients_behind_the_edge_are_counted_apart()
    {
        await using var site = await Site.Start();
        (string, string)[] clientA = [("X-Azure-FDID", FrontDoorId), ("X-Azure-ClientIP", "203.0.113.1")];
        (string, string)[] clientB = [("X-Azure-FDID", FrontDoorId), ("X-Azure-ClientIP", "203.0.113.2")];

        await site.Exhaust("/search/?q=word", clientA);

        (await site.Get("/search/?q=word", clientA)).StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        (await site.Get("/search/?q=word", clientB)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_forged_client_address_does_not_change_the_client()
    {
        await using var site = await Site.Start();

        for (var i = 0; i < 30; i++)
        {
            (await site.Get("/search/?q=word", ("X-Forwarded-For", $"198.51.100.{i}"), ("X-Azure-ClientIP", $"203.0.113.{i}")))
                .StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        (await site.Get("/search/?q=word", ("X-Forwarded-For", "198.51.100.99"), ("X-Azure-ClientIP", "203.0.113.99")))
            .StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
    }

    // The page reads the first value of each key, keys case-insensitive, and searches only when that holds a word.
    [Theory]
    [InlineData("?q=word&q=", true)]
    [InlineData("?Q=word", true)]
    [InlineData("?q=&q=word", false)]
    [InlineData("?q=*", false)]
    public async Task A_request_counts_only_when_the_page_would_search(string query, bool counted)
    {
        await using var site = await Site.Start();

        for (var i = 0; i < 30; i++)
        {
            (await site.Get("/search/" + query)).StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        (await site.Get("/search/" + query)).StatusCode.ShouldBe(counted ? HttpStatusCode.TooManyRequests : HttpStatusCode.OK);
    }

    [Fact]
    public async Task The_limit_comes_from_configuration()
    {
        await using var site = await Site.Start(("Search:RateLimit:PermitLimit", "2"));

        (await site.Get("/search/?q=word")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await site.Get("/search/?q=word")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await site.Get("/search/?q=word")).StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
    }

    [Theory]
    [InlineData("Search:RateLimit:PermitLimit", "0")]
    [InlineData("Search:RateLimit:Window", "00:00:00")]
    [InlineData("Leads:Edge:TrustIngressForwardedFor", "true")]
    public async Task An_invalid_setting_stops_the_site(string key, string value) =>
        await Should.ThrowAsync<OptionsValidationException>(async () => await (await Site.Start((key, value))).DisposeAsync());

    private sealed class Site(WebApplication app, HttpClient http, CancellationTokenSource deadline, TimeSpan window) : IAsyncDisposable
    {
        public static async Task<Site> Start(params (string Key, string Value)[] settings)
        {
            var builder = WebApplication.CreateSlimBuilder();
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.Logging.ClearProviders();
            var configuration = new Dictionary<string, string?> { ["Leads:Edge:FrontDoorId"] = FrontDoorId };
            foreach (var (key, value) in settings)
            {
                configuration[key] = value;
            }

            builder.Configuration.AddInMemoryCollection(configuration);
            // Started before the limiter exists, so it ends no later than the first window of any client.
            var deadline = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
            builder.Services.AddSearchRateLimit(builder.Configuration);
            var app = builder.Build();
            app.UseRouting();
            app.Use((context, next) =>
            {
                // What Umbraco's route value transformer records for a content page during routing.
                var template = context.Request.Path.StartsWithSegments("/search") ? "SearchResults" : "ContentPage";
                context.Features.Set(new UmbracoRouteValues(null!, new ControllerActionDescriptor(), template));
                return next(context);
            });
            app.UseRateLimiter();
            app.MapGet("/search/", () => Results.Ok());
            app.MapGet("/about/", () => Results.Ok());
            try
            {
                await app.StartAsync(TestContext.Current.CancellationToken);
            }
            catch
            {
                deadline.Dispose();
                await app.DisposeAsync();
                throw;
            }

            var window = app.Services.GetRequiredService<IOptions<SearchRateLimitOptions>>().Value.Window;
            deadline.CancelAfter(window);
            var address = app.Services.GetRequiredService<IServer>().Features.GetRequiredFeature<IServerAddressesFeature>().Addresses.First();
            return new Site(app, new HttpClient { BaseAddress = new Uri(address), Timeout = Timeout.InfiniteTimeSpan }, deadline, window);
        }

        public async Task Exhaust(string path, params (string Name, string Value)[] headers)
        {
            for (var i = 0; i < 30; i++)
            {
                (await Get(path, headers)).StatusCode.ShouldBe(HttpStatusCode.OK);
            }
        }

        public async Task<HttpResponseMessage> Get(string path, params (string Name, string Value)[] headers)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, path);
            foreach (var (name, value) in headers)
            {
                request.Headers.Add(name, value);
            }

            try
            {
                return await http.SendAsync(request, deadline.Token);
            }
            catch (OperationCanceledException) when (deadline.IsCancellationRequested && !TestContext.Current.CancellationToken.IsCancellationRequested)
            {
                throw new TimeoutException($"The requests took longer than one rate-limit window ({window}), so the counts would no longer be in one window.");
            }
        }

        public async ValueTask DisposeAsync()
        {
            http.Dispose();
            deadline.Dispose();
            await app.DisposeAsync();
        }
    }
}
