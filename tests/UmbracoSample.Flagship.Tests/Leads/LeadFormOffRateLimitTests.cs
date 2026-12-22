using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Shouldly;
using UmbracoSample.Flagship.Leads;
using UmbracoSample.Hosting.Web;
using UmbracoSample.Leads;

namespace UmbracoSample.Flagship.Tests.Leads;

/// <summary>
/// The flagship runs the rate limiter on every request for site search, also with the form off. The form's post still
/// names the <c>lead-form</c> policy (<c>LeadFormController</c>), so with the form off that name must still resolve,
/// limiting nothing, and the post reaches the controller, which answers 404 as before.
/// </summary>
public sealed class LeadFormOffRateLimitTests
{
    [Fact]
    public async Task With_the_form_off_its_post_reaches_the_controller_unlimited()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.Services.AddLeadSite(builder.Configuration, builder.Environment);
        builder.Services.AddSearchRateLimit(builder.Configuration);
        await using var app = builder.Build();
        app.UseRouting();
        app.UseRateLimiter();
        app.MapPost("/form", () => Results.NotFound()).RequireRateLimiting(LeadFormRateLimitPolicy.Name);
        await app.StartAsync(TestContext.Current.CancellationToken);
        var address = app.Services.GetRequiredService<IServer>().Features.GetRequiredFeature<IServerAddressesFeature>().Addresses.First();
        using var http = new HttpClient { BaseAddress = new Uri(address) };

        for (var i = 0; i < 10; i++)
        {
            using var body = new StringContent(string.Empty);
            using var response = await http.PostAsync("/form", body, TestContext.Current.CancellationToken);
            response.StatusCode.ShouldBe(HttpStatusCode.NotFound, "the form's own 404, never a 500 for a missing policy or a 429");
        }
    }
}
