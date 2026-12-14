using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using Umbraco.Cms.Core.Configuration.Models;
using Umbraco.Cms.Core.Models.Membership;
using UmbracoSample.Governance;

namespace UmbracoSample.Flagship.Tests.Governance;

/// <summary>
/// The list's refusals through ASP.NET Core's real cookie handler, configured as Umbraco configures the exposed scheme
/// (sliding expiration): a refusal is a status and an empty body, never a redirect to a sign-in page (SC-006), and the
/// handler never renews a cookie on the list's response, so a copied cookie cannot be kept alive through it (ADR 0033;
/// threat model 0002, T18). The list's own response, rows and audit entry are proven against the real stack
/// (ExportTests in the integration tests).
/// </summary>
public sealed class GovernanceExportEndpointTests : IDisposable
{
    private const string CookieName = "UMB_UCONTEXT_EXPOSED";
    private static readonly DateTimeOffset SignedIn = new(2026, 12, 14, 12, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan TimeOut = TimeSpan.FromMinutes(20);

    private readonly TestTime _clock = new(SignedIn);
    private readonly ServiceProvider _services;
    private readonly List<IServiceScope> _requests = [];

    public GovernanceExportEndpointTests()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDataProtection().UseEphemeralDataProtectionProvider();
        services.AddAuthentication().AddCookie(ExportAuthorization.Scheme, options =>
        {
            options.Cookie.Name = CookieName;
            options.SlidingExpiration = true;
            options.TimeProvider = _clock;
        });
        _services = services.BuildServiceProvider();
    }

    [Fact]
    public async Task A_request_with_no_cookie_is_401_with_an_empty_body_and_no_redirect_even_from_a_browser()
    {
        var (context, response) = Request(cookie: null);
        context.Request.Headers.Accept = "text/html,application/xhtml+xml";

        await Endpoint(disabled: false).HandleAsync(context);
        await response.StartAsync();

        context.Response.StatusCode.ShouldBe(401);
        context.Response.Headers.Location.ShouldBeEmpty();
        context.Response.Headers.CacheControl.ToString().ShouldContain("no-store");
        context.Response.ContentType.ShouldBeNull();
    }

    [Fact]
    public async Task A_cookie_older_than_half_the_time_out_is_401_and_removed_rather_than_renewed()
    {
        var cookie = await SignInAsync();
        _clock.Advance(TimeSpan.FromMinutes(11));
        var (context, response) = Request(cookie);

        await Endpoint(disabled: false).HandleAsync(context);
        await response.StartAsync();

        context.Response.StatusCode.ShouldBe(401);
        Renewed(context).ShouldBeFalse("the list must not give a stale cookie a fresh ticket");
        context.Response.Headers.SetCookie.ShouldContain(header => header != null && header.StartsWith($"{CookieName}=;", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_cookie_handler_on_its_own_would_renew_that_cookie()
    {
        // The control for the test above: authenticating alone, as a plain endpoint would, renews the stale ticket.
        var cookie = await SignInAsync();
        _clock.Advance(TimeSpan.FromMinutes(11));
        var (context, response) = Request(cookie);

        (await context.AuthenticateAsync(ExportAuthorization.Scheme)).Succeeded.ShouldBeTrue();
        await response.StartAsync();

        Renewed(context).ShouldBeTrue();
    }

    [Fact]
    public async Task A_fresh_cookie_of_a_disabled_user_is_403_and_the_cookie_is_left_alone()
    {
        var cookie = await SignInAsync();
        _clock.Advance(TimeSpan.FromMinutes(9));
        var (context, response) = Request(cookie);

        await Endpoint(disabled: true).HandleAsync(context);
        await response.StartAsync();

        context.Response.StatusCode.ShouldBe(403);
        context.Response.Headers.SetCookie.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("Home", 1, 1, 1, "Governance list downloaded: 1 page of Home.")]
    [InlineData("Home", 152, 152, 1, "Governance list downloaded: 152 pages of Home.")]
    [InlineData("Sample Cycling Club", 5, 9, 2, "Governance list downloaded: 5 pages of Sample Cycling Club, in a file of 9 pages from 2 sites.")]
    [InlineData(null, 0, 0, 0, "Governance list downloaded: no pages.")]
    public void An_audit_entry_names_the_site_and_how_many_of_its_pages_were_downloaded(string? site, int pages, int total, int sites, string comment) =>
        GovernanceExportEndpoint.AuditComment(site, pages, total, sites).ShouldBe(comment);

    [Fact]
    public void An_audit_entry_fits_the_audit_trail_s_comment_column() =>
        GovernanceExportEndpoint.AuditComment(new string('x', 5000), 9, 9, 1).Length.ShouldBe(4000);

    public void Dispose()
    {
        _requests.ForEach(scope => scope.Dispose());
        _services.Dispose();
    }

    /// <summary>A scope of its own for each request, as the server gives one; authentication handlers are per request.</summary>
    private IServiceProvider RequestServices()
    {
        var scope = _services.CreateScope();
        _requests.Add(scope);
        return scope.ServiceProvider;
    }

    /// <summary>Signs in to the exposed scheme as Umbraco does on each access token, and returns the cookie as a browser sends it.</summary>
    private async Task<string> SignInAsync()
    {
        var context = new DefaultHttpContext { RequestServices = RequestServices() };
        var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "7")], ExportAuthorization.Scheme));
        await context.SignInAsync(ExportAuthorization.Scheme, principal, new AuthenticationProperties
        {
            IsPersistent = true,
            IssuedUtc = _clock.GetUtcNow(),
            ExpiresUtc = _clock.GetUtcNow() + TimeOut,
        });
        var header = context.Response.Headers.SetCookie.ToString();
        return header[..header.IndexOf(';', StringComparison.Ordinal)];
    }

    private (HttpContext Context, StartingResponse Response) Request(string? cookie)
    {
        var response = new StartingResponse();
        var context = new DefaultHttpContext { RequestServices = RequestServices() };
        context.Features.Set<IHttpResponseFeature>(response);
        context.Request.Method = "GET";
        context.Request.Path = GovernanceExportEndpoint.Path;
        if (cookie is not null)
        {
            context.Request.Headers.Cookie = cookie;
        }

        return (context, response);
    }

    private static bool Renewed(HttpContext context) =>
        context.Response.Headers.SetCookie.Any(header => header != null && header.StartsWith($"{CookieName}=", StringComparison.Ordinal) && !header.StartsWith($"{CookieName}=;", StringComparison.Ordinal));

    /// <summary>
    /// The list with a user that exists, enabled or not. A refused request never reaches the evaluator, the audit trail
    /// or the entity service, so this test leaves them out.
    /// </summary>
    private GovernanceExportEndpoint Endpoint(bool disabled)
    {
        var user = new User(new GlobalSettings(), 7, "Ada Example", "ada@example.test", "ada@example.test", string.Empty, null, [], [], []) { IsApproved = !disabled };
        var authorization = new ExportAuthorization(
            ExportAuthorizationTests.FakeUserService.Create(user),
            ExportAuthorizationTests.FakeEntityService.Create(),
            new FixedOptions<GlobalSettings>(new GlobalSettings { TimeOut = TimeOut }),
            _clock);
        return new GovernanceExportEndpoint(authorization, evaluator: null!, audit: null!, entities: null!, _clock, NullLogger<GovernanceExportEndpoint>.Instance);
    }

    /// <summary>
    /// A response that runs its "on starting" callbacks when the test says the response starts, as the server does
    /// before sending headers; the cookie handler renews a sliding cookie in one of them.
    /// </summary>
    private sealed class StartingResponse : HttpResponseFeature
    {
        private readonly List<(Func<object, Task> Callback, object State)> _starting = [];

        public override void OnStarting(Func<object, Task> callback, object state) => _starting.Add((callback, state));

        public async Task StartAsync()
        {
            for (var i = _starting.Count - 1; i >= 0; i--)
            {
                await _starting[i].Callback(_starting[i].State);
            }
        }
    }
}
