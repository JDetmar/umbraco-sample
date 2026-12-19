using System.Net;
using Shouldly;
using UmbracoSample.Integration.Tests.Governance;

namespace UmbracoSample.Integration.Tests;

/// <summary>
/// The Aspire dashboard links each host's back office, labelled with the admin email it signs in with. These tests follow
/// each link as a browser does and sign in as that admin on the link's own host. Signing in ends the admin's other
/// sessions on that host, because the sites refuse concurrent logins, so they run in the governance collection, one at
/// a time with the other tests that sign in as the admin.
/// </summary>
[Trait("Category", "Integration")]
[Collection(GovernanceSequence.Name)]
public sealed class BackOfficeLinkTests(SiteFixture site)
{
    [Theory]
    [InlineData("web")]
    [InlineData("multisite")]
    public async Task The_back_office_link_names_the_admin_and_signs_in_on_its_host(string resource)
    {
        var snapshot = DashboardLinkTests.Snapshot(site, resource);
        var links = DashboardLinkTests.SummaryLinks(snapshot).Where(DashboardLinkTests.IsBackOffice).ToList();
        links.Count.ShouldBe(1, $"{resource} lists one back-office link in the resource list");
        var link = links[0];
        var email = snapshot.EnvironmentVariables.Single(variable => variable.Name == "Umbraco__CMS__Unattended__UnattendedUserEmail").Value;
        email.ShouldBe(SiteFixture.AdminEmail);
        link.Label.ShouldBe($"Back office ({email})", "the label names the admin the AppHost installs, and nothing secret");

        using (var client = new HttpClient(DashboardLinkTests.BrowserLikeHandler()) { Timeout = TimeSpan.FromSeconds(60) })
        using (var response = await client.GetAsync(link.Uri, Cancel))
        {
            response.StatusCode.ShouldBe(HttpStatusCode.OK, $"{link.Uri} answers");
            (await response.Content.ReadAsStringAsync(Cancel)).ShouldContain("<umb-app", customMessage: "the link opens the back office");
        }

        // Signs in on the link's own host, as a developer who follows it does: the multi-site host's AllowedHosts accepts it
        // and the back-office client takes the redirect back to it.
        using var origin = new HttpClient { BaseAddress = new Uri(link.Uri.GetLeftPart(UriPartial.Authority)) };
        using var session = await BackOffice.SignInAsync(origin, email!, site.AdminPassword, Cancel, cookies => DashboardLinkTests.BrowserLikeHandler(cookies));
        var current = await session.CallAsync(HttpMethod.Get, "/user/current", null, Cancel);
        current?["email"]?.GetValue<string>().ShouldBe(email);
    }

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;
}
