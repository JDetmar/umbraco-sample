using System.Net;
using System.Reflection;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Shouldly;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Cache;
using Umbraco.Cms.Core.Logging;
using Umbraco.Cms.Core.Routing;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Core.Web;
using Umbraco.Cms.Infrastructure.Persistence;
using Umbraco.Cms.Web.Common.ApplicationBuilder;
using UmbracoSample.Flagship.Leads;
using UmbracoSample.Hosting.Web;

namespace UmbracoSample.Flagship.Tests.Leads;

/// <summary>
/// The lead form's post-back with the form off, the configuration every deployed environment runs today, routed to the
/// real <see cref="LeadFormController"/> on a real Kestrel server. Site search's limit places <c>UseRateLimiter</c> on
/// every configuration, as Umbraco's pipeline runs its post-routing step, and the Submit action still names the
/// <c>lead-form</c> policy, so the limiter must find that policy or it throws before the controller runs. The controller's
/// own answer with the form off is 404, never cached.
/// </summary>
public sealed class LeadFormOffRoutingTests
{
    [Fact]
    public async Task With_the_form_off_a_post_back_reaches_the_controller_and_gets_its_404()
    {
        await using var site = await Site.StartAsync();
        var token = await site.Http.GetStringAsync("/token", TestContext.Current.CancellationToken);

        using var post = new FormUrlEncodedContent([new("__RequestVerificationToken", token), new("Name", "Ada")]);
        using var response = await site.Http.PostAsync("/lead/Submit", post, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        response.Headers.CacheControl!.NoStore.ShouldBeTrue();
    }

    [Fact]
    public void The_submit_action_still_names_the_lead_form_policy()
    {
        // The test above matters only while the action carries this metadata.
        typeof(LeadFormController).GetMethod(nameof(LeadFormController.Submit))!.GetCustomAttribute<EnableRateLimitingAttribute>()!
            .PolicyName.ShouldBe(UmbracoSample.Leads.LeadFormRateLimitPolicy.Name);
    }

    private sealed class Site : IAsyncDisposable
    {
        private readonly WebApplication _app;

        private Site(WebApplication app, HttpClient http)
        {
            _app = app;
            Http = http;
        }

        public HttpClient Http { get; }

        public static async Task<Site> StartAsync()
        {
            var builder = WebApplication.CreateSlimBuilder();
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.Logging.ClearProviders();

            // As the flagship registers them (Program.cs), with Leads:Enabled unset: the committed default.
            builder.Services.AddLeadSite(builder.Configuration, builder.Environment);
            builder.Services.AddSearchRateLimit(builder.Configuration);

            builder.Services.AddControllersWithViews().ConfigureApplicationPartManager(parts =>
            {
                parts.ApplicationParts.Clear();
                parts.FeatureProviders.Add(new OnlyTheLeadForm());
            });

            // The surface controller's base needs these; with the form off the action reads none of them.
            builder.Services.AddSingleton(Unused.Create<IUmbracoContextAccessor>());
            builder.Services.AddSingleton(Unused.Create<IUmbracoDatabaseFactory>());
            builder.Services.AddSingleton(Unused.Create<IProfilingLogger>());
            builder.Services.AddSingleton(Unused.Create<IPublishedUrlProvider>());
            builder.Services.AddSingleton(ServiceContext.CreatePartial());
            builder.Services.AddSingleton(AppCaches.NoCache);

            // Umbraco's maintenance mode filter, which every Umbraco controller carries: a site that has booted and can route.
            builder.Services.AddSingleton(Running.Create<IRuntimeState>());
            builder.Services.AddSingleton(Running.Create<IContentRoutingReadiness>());

            var app = builder.Build();

            // Umbraco's order (UmbracoApplicationBuilder): routing, then the filters' post-routing steps, where site
            // search's registration places UseRateLimiter.
            app.UseRouting();
            foreach (var filter in app.Services.GetRequiredService<IOptions<UmbracoPipelineOptions>>().Value.PipelineFilters)
            {
                filter.OnPostRouting(app);
            }

            app.MapGet("/token", (IAntiforgery antiforgery, HttpContext context) => antiforgery.GetAndStoreTokens(context).RequestToken);
            app.MapControllerRoute("lead", "lead/{action}", new { controller = "LeadForm" });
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

        public async ValueTask DisposeAsync()
        {
            Http.Dispose();
            await _app.DisposeAsync();
        }
    }

    private sealed class OnlyTheLeadForm : IApplicationFeatureProvider<ControllerFeature>
    {
        public void PopulateFeature(IEnumerable<ApplicationPart> parts, ControllerFeature feature) =>
            feature.Controllers.Add(typeof(LeadFormController).GetTypeInfo());
    }

    /// <summary>A site that has booted and can route: all the maintenance mode filter reads.</summary>
    public class Running : DispatchProxy
    {
        public static T Create<T>()
            where T : class => Create<T, Running>();

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => targetMethod?.Name switch
        {
            "get_" + nameof(IRuntimeState.Level) => RuntimeLevel.Run,
            "get_" + nameof(IContentRoutingReadiness.IsReady) => true,
            _ => throw new NotSupportedException($"The post-back is not expected to call {targetMethod?.DeclaringType?.Name}.{targetMethod?.Name}."),
        };
    }

    /// <summary>A service the post-back with the form off is never expected to call (ES-004).</summary>
    public class Unused : DispatchProxy
    {
        public static T Create<T>()
            where T : class => Create<T, Unused>();

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
            throw new NotSupportedException($"With the form off, {targetMethod?.DeclaringType?.Name}.{targetMethod?.Name} is not expected to be called.");
    }
}
