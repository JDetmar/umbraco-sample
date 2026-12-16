using System.Net;
using System.Net.Sockets;
using Aspire.Hosting.ApplicationModel;
using Shouldly;
using UmbracoSample.Integration.Tests.Governance;

namespace UmbracoSample.Integration.Tests;

/// <summary>
/// Under <c>make run</c> the sites answer only on their own <c>*.localhost</c> hostnames (ADR 0026, docs/themes.md), so
/// the Aspire dashboard links each one, and each host's back office with the admin email it signs in with. These tests
/// read the links the running AppHost publishes, compare them with the hostnames and the admin it gives each host, and
/// open every link the way a browser would, by its hostname.
/// Following a back-office link signs in as the admin, which ends the admin's other sessions, so these tests run in the
/// governance collection, one at a time with the other tests that sign in as the admin.
/// </summary>
[Trait("Category", "Integration")]
[Collection(GovernanceSequence.Name)]
public sealed class DashboardLinkTests(SiteFixture site)
{
    private static readonly string[] SiteHosts = ["web", "multisite"];

    [Theory]
    [InlineData("web")]
    [InlineData("multisite")]
    public void Every_configured_hostname_has_a_dashboard_link(string resource)
    {
        var snapshot = Snapshot(resource);
        var hostnames = snapshot.EnvironmentVariables
            .Where(variable => variable.Name.StartsWith("Site__Hostnames__", StringComparison.Ordinal))
            .Select(variable => variable.Value ?? "")
            .Order()
            .ToList();
        var linked = SiteLinks(snapshot).Select(link => link.Uri.Host).Where(host => host != "localhost").Order().ToList();

        hostnames.ShouldNotBeEmpty($"the AppHost gives {resource} its *.localhost hostnames");
        linked.ShouldBe(hostnames, customMessage: $"{resource} lists one dashboard link per hostname it answers on, and no other");
    }

    [Fact]
    public void The_multisite_localhost_link_is_kept_to_the_details_page()
    {
        var snapshot = Snapshot("multisite");

        SiteLinks(snapshot).Select(link => link.Uri.Host).ShouldNotContain("localhost",
            customMessage: "localhost names no site, so the multi-site host keeps that link out of the resource list");
        snapshot.Urls.ShouldContain(url => url.IsInternal && !url.IsInactive && new Uri(url.Url).Host == "localhost",
            customMessage: "the details page still links localhost, which reaches the back office");
    }

    /// <summary>Each link's label, the site name its home page shows, and the theme bundle it links.</summary>
    public static TheoryData<string, string, string, string> Links => new()
    {
        { "web", "plain theme", "Example Advisory Group", "site-plain.css" },
        { "web", "heather theme", "Example Advisory Group", "site-heather.css" },
        { "web", "harbour theme", "Example Advisory Group", "site-harbour.css" },
        { "multisite", "site-a", "Example Garden Society", "site-heather.css" },
        { "multisite", "site-b", "Sample Cycling Club", "site-harbour.css" },
    };

    [Fact]
    public void Every_dashboard_link_is_opened_below()
    {
        var listed = SiteHosts
            .SelectMany(resource => SiteLinks(Snapshot(resource))
                .Where(link => link.Uri.Host != "localhost")
                .Select(link => $"{resource} {link.Label}"))
            .Order()
            .ToList();
        var opened = Links.Select(row => $"{row.Data.Item1} {row.Data.Item2}").Order().ToList();

        opened.ShouldBe(listed, customMessage: "a site's link added to the AppHost needs a row in Links, so the test opens it");
    }

    [Theory]
    [MemberData(nameof(Links))]
    public async Task Each_link_opens_its_site_in_its_theme(string resource, string label, string siteName, string bundle)
    {
        var labelled = SiteLinks(Snapshot(resource)).Where(link => link.Label == label).ToList();
        labelled.Count.ShouldBe(1, $"{resource} has one dashboard link labelled {label}");
        var link = labelled[0];

        // The link's own absolute address, opened as a browser opens it: *.localhost goes to loopback whatever the machine's
        // resolver does, and never through a proxy.
        using var client = new HttpClient(BrowserLikeHandler()) { Timeout = TimeSpan.FromSeconds(60) };
        using var response = await client.GetAsync(link.Uri, TestContext.Current.CancellationToken);
        var html = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK, $"{link.Uri} answers");
        html.ShouldContain(siteName);
        html.ShouldContain(bundle);
    }

    [Theory]
    [InlineData("web")]
    [InlineData("multisite")]
    public async Task The_back_office_link_names_the_admin_and_signs_in_on_its_host(string resource)
    {
        var snapshot = Snapshot(resource);
        var links = SummaryLinks(snapshot).Where(IsBackOffice).ToList();
        links.Count.ShouldBe(1, $"{resource} lists one back-office link in the resource list");
        var link = links[0];
        var email = snapshot.EnvironmentVariables.Single(variable => variable.Name == "Umbraco__CMS__Unattended__UnattendedUserEmail").Value;
        email.ShouldBe(SiteFixture.AdminEmail);
        link.Label.ShouldBe($"Back office ({email})", "the label names the admin the AppHost installs, and nothing secret");

        using (var client = new HttpClient(BrowserLikeHandler()) { Timeout = TimeSpan.FromSeconds(60) })
        using (var response = await client.GetAsync(link.Uri, Cancel))
        {
            response.StatusCode.ShouldBe(HttpStatusCode.OK, $"{link.Uri} answers");
            (await response.Content.ReadAsStringAsync(Cancel)).ShouldContain("<umb-app", customMessage: "the link opens the back office");
        }

        // Signs in on the link's own host, as a developer who follows it does: the multi-site host's AllowedHosts accepts it
        // and the back-office client takes the redirect back to it.
        using var origin = new HttpClient { BaseAddress = new Uri(link.Uri.GetLeftPart(UriPartial.Authority)) };
        using var session = await BackOffice.SignInAsync(origin, email!, site.AdminPassword, Cancel, cookies => BrowserLikeHandler(cookies));
        var current = await session.CallAsync(HttpMethod.Get, "/user/current", null, Cancel);
        current?["email"]?.GetValue<string>().ShouldBe(email);
    }

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static bool IsBackOffice((Uri Uri, string? Label) link) => link.Uri.AbsolutePath == "/umbraco";

    /// <summary>A handler that reaches a dashboard link's host as a browser does; with cookies, it follows no redirects.</summary>
    private static SocketsHttpHandler BrowserLikeHandler(CookieContainer? cookies = null) => new()
    {
        UseProxy = false,
        AllowAutoRedirect = cookies is null,
        UseCookies = cookies is not null,
        CookieContainer = cookies ?? new CookieContainer(),
        ConnectCallback = async (context, cancellationToken) =>
        {
            context.DnsEndPoint.Host.ShouldMatch(@"^([a-z0-9-]+\.)?localhost$", "a dashboard link names localhost or a *.localhost host");
            var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            try
            {
                await socket.ConnectAsync(new IPEndPoint(IPAddress.Loopback, context.DnsEndPoint.Port), cancellationToken);
                return new NetworkStream(socket, ownsSocket: true);
            }
            catch
            {
                socket.Dispose();
                throw;
            }
        },
    };

    private CustomResourceSnapshot Snapshot(string resource)
    {
        site.App.ResourceNotifications.TryGetCurrentState(resource, out var state).ShouldBeTrue($"{resource} is running");
        return state!.Snapshot;
    }

    /// <summary>The site links in the resource list: every one but the back office.</summary>
    private static List<(Uri Uri, string? Label)> SiteLinks(CustomResourceSnapshot snapshot) =>
        [.. SummaryLinks(snapshot).Where(link => !IsBackOffice(link))];

    /// <summary>The links the dashboard shows in the resource list: active, and not kept to the details view.</summary>
    private static List<(Uri Uri, string? Label)> SummaryLinks(CustomResourceSnapshot snapshot) =>
        [.. snapshot.Urls
            .Where(url => !url.IsInternal && !url.IsInactive)
            .Select(url => (new Uri(url.Url), url.DisplayProperties.DisplayName))];
}
