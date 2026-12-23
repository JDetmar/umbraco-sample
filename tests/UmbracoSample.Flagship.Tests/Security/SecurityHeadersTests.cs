using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using UmbracoSample.Components;
using UmbracoSample.Flagship.Security;
using UmbracoSample.Security;

namespace UmbracoSample.Flagship.Tests.Security;

public sealed class SecurityHeadersTests
{
    private static readonly HashSet<ResourceKind> ScriptOnly = [ResourceKind.Script];

    [Fact]
    public void Policy_with_an_empty_allowlist_allows_only_this_site()
    {
        SecurityHeaders.ContentSecurityPolicy([]).ShouldBe(
            "default-src 'self'; base-uri 'self'; object-src 'none'; form-action 'self'; frame-ancestors 'self'; "
            + "script-src 'self'; style-src 'self'; img-src 'self' data:; font-src 'self'; connect-src 'self'; frame-src 'self'; media-src 'self'");
    }

    [Fact]
    public void No_allowlist_entry_can_widen_where_video_comes_from()
    {
        var everything = new ThirdPartyOrigin("https://cdn.example.com", "Test", Enum.GetValues<ResourceKind>().ToHashSet());

        Directive(SecurityHeaders.ContentSecurityPolicy([everything]), "media-src").ShouldBe("media-src 'self'");
    }

    [Theory]
    [InlineData("video/mp4", "same-site")]
    [InlineData("Video/MP4", "same-site")]
    [InlineData("image/png", null)]
    [InlineData("text/html; charset=utf-8", null)]
    [InlineData("application/pdf", null)]
    [InlineData(null, null)]
    public void Only_video_is_kept_from_being_embedded_by_other_sites(string? contentType, string? expected)
    {
        var context = new DefaultHttpContext();
        context.Request.Path = "/media/x/clip";
        context.Response.ContentType = contentType;

        SecurityHeaders.Apply(context.Request, context.Response.Headers, "policy");

        context.Response.Headers["Cross-Origin-Resource-Policy"].FirstOrDefault().ShouldBe(expected);
        context.Response.Headers["X-Content-Type-Options"].ToString().ShouldBe("nosniff");
    }

    [Fact]
    public void An_allowlisted_origin_appears_only_in_the_directives_it_is_approved_for()
    {
        var policy = SecurityHeaders.ContentSecurityPolicy([new ThirdPartyOrigin("https://cdn.example.com", "Test", ScriptOnly)]);

        Directive(policy, "script-src").ShouldBe("script-src 'self' https://cdn.example.com");
        Directive(policy, "img-src").ShouldNotContain("cdn.example.com");
        Directive(policy, "connect-src").ShouldNotContain("cdn.example.com");
    }

    [Fact]
    public void The_policy_never_allows_inline_or_eval_or_wildcards()
    {
        var policy = SecurityHeaders.ContentSecurityPolicy(ThirdPartyAllowlist.Origins);

        policy.ShouldNotContain("unsafe-");
        policy.ShouldNotContain("*");
        policy.ShouldNotContain("http:");
    }

    [Theory]
    [InlineData("http://cdn.example.com", "Test")]
    [InlineData("https://*.example.com", "Test")]
    [InlineData("https://cdn.example.com/path", "Test")]
    [InlineData("https://cdn.example.com/", "Test")]
    [InlineData("cdn.example.com", "Test")]
    [InlineData("https://cdn.example.com", " ")]
    public void Unsafe_or_undocumented_allowlist_entries_are_rejected(string origin, string purpose)
    {
        Should.Throw<ArgumentException>(() => SecurityHeaders.Validate([new ThirdPartyOrigin(origin, purpose, ScriptOnly)]));
    }

    [Fact]
    public void An_entry_that_allows_nothing_is_rejected()
    {
        Should.Throw<ArgumentException>(() => SecurityHeaders.Validate([new ThirdPartyOrigin("https://cdn.example.com", "Test", new HashSet<ResourceKind>())]));
    }

    [Fact]
    public void The_committed_allowlist_is_valid()
    {
        Should.NotThrow(() => SecurityHeaders.Validate(ThirdPartyAllowlist.Origins));
    }

    [Fact]
    public void An_entry_scoped_to_a_site_appears_only_in_that_sites_policy()
    {
        // ADR 0020: in a shared instance, one site's tag must not widen another site's policy.
        var scoped = new ThirdPartyOrigin("https://tag.example.com", "Test", ScriptOnly, new HashSet<string> { "one" });
        var everywhere = new ThirdPartyOrigin("https://cdn.example.com", "Test", ScriptOnly);
        ThirdPartyOrigin[] allowlist = [scoped, everywhere];

        Directive(SecurityHeaders.ContentSecurityPolicy(allowlist, "one"), "script-src").ShouldBe("script-src 'self' https://cdn.example.com https://tag.example.com");
        Directive(SecurityHeaders.ContentSecurityPolicy(allowlist, "two"), "script-src").ShouldBe("script-src 'self' https://cdn.example.com");
        Directive(SecurityHeaders.ContentSecurityPolicy(allowlist), "script-src").ShouldBe("script-src 'self' https://cdn.example.com");
    }

    [Fact]
    public void Each_site_is_served_its_own_policy_and_unknown_sites_the_shared_one()
    {
        var allowlist = new[] { new ThirdPartyOrigin("https://tag.example.com", "Test", ScriptOnly, new HashSet<string> { "one" }) };
        var policies = SitePolicies.From(allowlist);

        policies.For("ONE").ShouldContain("https://tag.example.com");
        policies.For("two").ShouldNotContain("tag.example.com");
        policies.For(null).ShouldNotContain("tag.example.com");
        policies.For("two").ShouldBe(SecurityHeaders.ContentSecurityPolicy([]));
    }

    [Fact]
    public void The_middleware_selects_a_policy_only_for_a_configured_hostname()
    {
        // ADR 0026: a forged Host header whose first label matches a site never selects that site's policy.
        var allowlist = new[] { new ThirdPartyOrigin("https://tag.example.com", "Test", ScriptOnly, new HashSet<string> { "one" }) };
        var sites = new SiteNames(["one.example.com", "two.example.com"]);

        PolicyServed(allowlist, sites, "one.example.com").ShouldContain("https://tag.example.com");
        PolicyServed(allowlist, sites, "two.example.com").ShouldNotContain("tag.example.com");
        PolicyServed(allowlist, sites, "one.attacker.example").ShouldNotContain("tag.example.com");
        PolicyServed(allowlist, SiteNames.None, "one.example.com").ShouldNotContain("tag.example.com");
    }

    [Fact]
    public void An_allowlist_entry_for_a_site_no_hostname_names_stops_startup()
    {
        // ADR 0026: a renamed subdomain would otherwise leave its entry silently unused (ES-021).
        var allowlist = new[] { new ThirdPartyOrigin("https://tag.example.com", "Test", ScriptOnly, new HashSet<string> { "old" }) };

        Should.Throw<InvalidOperationException>(() => PolicyServed(allowlist, new SiteNames(["new.example.com"]), "new.example.com"))
            .Message.ShouldContain("'old'");
        PolicyServed(allowlist, SiteNames.None, "new.example.com").ShouldNotContain("tag.example.com", customMessage: "with no hostnames there is nothing to check against");
    }

    [Fact]
    public void Hostnames_set_as_one_value_stop_startup()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection([new KeyValuePair<string, string?>("Site:Hostnames", "a.example.com,b.example.com")])
            .Build();

        Should.Throw<InvalidOperationException>(() => SiteNamesConfiguration.From(configuration)).Message.ShouldContain("single value");
    }

    [Fact]
    public void Hostnames_set_as_a_list_name_their_sites()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection([new("Site:Hostnames:0", "a.example.com"), new KeyValuePair<string, string?>("Site:Hostnames:1", "b.example.com")])
            .Build();

        SiteNamesConfiguration.From(configuration).Hostnames.Values.ShouldBe(["a", "b"], ignoreOrder: true);
    }

    [Theory]
    [InlineData("site-a")]
    [InlineData("www")]
    [InlineData("a1")]
    [InlineData("a23456789012345678901234567890123456789012345678901234567890123")]
    public void A_site_name_is_a_lower_case_dns_label(string name) => SiteName.IsValid(name).ShouldBeTrue();

    [Theory]
    [InlineData("Site-A")]
    [InlineData("site.a")]
    [InlineData("-site")]
    [InlineData("site-")]
    [InlineData("")]
    [InlineData("sité")]
    [InlineData("a234567890123456789012345678901234567890123456789012345678901234")]
    public void A_site_name_that_is_not_a_lower_case_dns_label_is_rejected(string name)
    {
        SiteName.IsValid(name).ShouldBeFalse();
        var entry = new ThirdPartyOrigin("https://cdn.example.com", "Test", ScriptOnly, new HashSet<string> { name });

        Should.Throw<ArgumentException>(() => SecurityHeaders.Validate([entry])).Message.ShouldContain("site");
    }

    [Fact]
    public void Each_configured_hostname_names_the_site_of_its_first_label()
    {
        var sites = new SiteNames(["www.sample.example.com", "site-a.sample.example.com", "site-b.localhost"]);

        sites.For("site-a.sample.example.com").ShouldBe("site-a");
        sites.For("SITE-A.sample.example.com").ShouldBe("site-a");
        sites.For("site-b.localhost").ShouldBe("site-b");
        sites.For("www.sample.example.com").ShouldBe("www");
        sites.For("site-a.localhost").ShouldBeNull();
        sites.For("app.azurecontainerapps.example").ShouldBeNull();
        sites.For(null).ShouldBeNull();
    }

    [Theory]
    [InlineData("www.one.example.com", "www.two.example.com", "same first label")]
    [InlineData("Site-A.example.com", null, "not a hostname")]
    [InlineData("site-a.example.com:443", null, "not a hostname")]
    [InlineData("localhost", null, "not a hostname")]
    [InlineData("bücher.example.com", null, "not a hostname")]
    [InlineData("site-a.example.com.", null, "not a hostname")]
    [InlineData("", null, "not a hostname")]
    [InlineData("site-a.example.com", "site-a.example.com", "listed twice")]
    public void An_invalid_hostname_list_stops_startup(string first, string? second, string message)
    {
        string[] hostnames = second is null ? [first] : [first, second];

        Should.Throw<InvalidOperationException>(() => new SiteNames(hostnames)).Message.ShouldContain(message);
    }

    [Theory]
    [InlineData("One.example.com")]
    [InlineData("*.example.com")]
    [InlineData("one.example.com:443")]
    [InlineData("https://one.example.com")]
    [InlineData("one.example.com/path")]
    [InlineData("")]
    [InlineData("bücher.example")]
    [InlineData("example.com.")]
    [InlineData("backup")]
    public void A_host_that_is_not_a_plain_dns_name_is_rejected(string host)
    {
        // A Unicode or trailing-dot spelling would never equal the Host header browsers send, so the entry would silently
        // not apply; such hosts are refused instead (ADR 0020).
        SiteHost.IsValid(host).ShouldBeFalse();
    }

    [Theory]
    [InlineData("www.example.com")]
    [InlineData("xn--bcher-kva.example")]
    [InlineData("a-b.example.co.uk")]
    public void A_lower_case_ascii_host_is_accepted(string host) => SiteHost.IsValid(host).ShouldBeTrue();

    [Fact]
    public void An_empty_site_set_is_rejected_so_every_site_has_one_spelling()
    {
        var entry = new ThirdPartyOrigin("https://cdn.example.com", "Test", ScriptOnly, new HashSet<string>());

        Should.Throw<ArgumentException>(() => SecurityHeaders.Validate([entry])).Message.ShouldContain("empty site set");
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/fixture-maximal/")]
    [InlineData("/dist/example.css")]
    public void Site_responses_get_every_header_and_the_policy(string path)
    {
        var context = Request(path);

        SecurityHeaders.Apply(context.Request, context.Response.Headers, "policy");

        var headers = context.Response.Headers;
        headers.ContentSecurityPolicy.ToString().ShouldBe("policy");
        headers.XContentTypeOptions.ToString().ShouldBe("nosniff");
        headers.XFrameOptions.ToString().ShouldBe("SAMEORIGIN");
        headers["Referrer-Policy"].ToString().ShouldBe("strict-origin-when-cross-origin");
        headers["Permissions-Policy"].ToString().ShouldContain("camera=()");
        headers["Cross-Origin-Opener-Policy"].ToString().ShouldBe("same-origin");
    }

    [Theory]
    [InlineData("/umbraco")]
    [InlineData("/umbraco/backoffice")]
    [InlineData("/UMBRACO/management/api/v1/server/status")]
    public void Back_office_responses_get_the_general_headers_and_only_the_minimal_policy(string path)
    {
        var context = Request(path);

        SecurityHeaders.Apply(context.Request, context.Response.Headers, "policy");

        var headers = context.Response.Headers;
        headers.XContentTypeOptions.ToString().ShouldBe("nosniff");
        headers.XFrameOptions.ToString().ShouldBe("SAMEORIGIN");
        headers.ContentSecurityPolicy.ToString().ShouldBe(SecurityHeaders.BackOfficePolicy);
        headers.ContainsKey("Cross-Origin-Opener-Policy").ShouldBeFalse();
    }

    [Fact]
    public void A_path_that_only_starts_with_the_back_office_name_is_a_site_page()
    {
        SecurityHeaders.IsBackOffice("/umbracofake").ShouldBeFalse();
    }

    [Fact]
    public void Preview_requests_keep_the_site_policy()
    {
        var context = Request("/fixture-maximal/");
        context.Request.Headers.Cookie = $"{Umbraco.Cms.Core.Constants.Web.PreviewCookieName}=preview";

        SecurityHeaders.Apply(context.Request, context.Response.Headers, "policy");

        context.Response.Headers.ContentSecurityPolicy.ToString().ShouldBe("policy");
    }

    /// <summary>The policy the middleware serves for a request with this Host header.</summary>
    private static string PolicyServed(IReadOnlyList<ThirdPartyOrigin> allowlist, SiteNames sites, string host)
    {
        var services = new ServiceCollection().BuildServiceProvider();
        var app = new ApplicationBuilder(services);
        app.UseSecurityHeaders(allowlist, sites);
        var pipeline = app.Build();
        var context = Request("/");
        context.Request.Host = new HostString(host);
        var response = new ResponseStartFeature();
        context.Features.Set<IHttpResponseFeature>(response);

        pipeline(context).GetAwaiter().GetResult();
        response.Start();
        return context.Response.Headers.ContentSecurityPolicy.ToString();
    }

    /// <summary>A response feature that runs the OnStarting callbacks when told to, as a server does.</summary>
    private sealed class ResponseStartFeature : HttpResponseFeature
    {
        private readonly List<(Func<object, Task> Callback, object State)> _starting = [];

        public override void OnStarting(Func<object, Task> callback, object state) => _starting.Add((callback, state));

        public void Start()
        {
            foreach (var (callback, state) in _starting)
            {
                callback(state).GetAwaiter().GetResult();
            }
        }
    }

    private static DefaultHttpContext Request(string path)
    {
        var context = new DefaultHttpContext();
        context.Request.Path = path;
        return context;
    }

    private static string Directive(string policy, string name) =>
        policy.Split("; ").Single(part => part.StartsWith(name + " ", StringComparison.Ordinal));
}
