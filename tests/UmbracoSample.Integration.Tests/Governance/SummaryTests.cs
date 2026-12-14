using System.Net;
using Shouldly;
using static UmbracoSample.Integration.Tests.Governance.GovernanceSession;

namespace UmbracoSample.Integration.Tests.Governance;

/// <summary>
/// Spec US3 scenarios 1 to 7 (FR-014, FR-017, FR-018): the summary against the seeded state on both hosts, per site and
/// under each site's name, with drafts never counted, and closed to users without the Settings section.
/// </summary>
[Trait("Category", "Integration")]
[Collection(GovernanceSequence.Name)]
public sealed class SummaryTests(SiteFixture site)
{
    private static readonly CancellationToken Cancel = TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_flagship_summary_counts_the_seeded_findings_and_ranks_sections_and_owners()
    {
        using var session = await SignInAsync(site.Web, site, Cancel);

        var summary = await session.SummaryAsync(Cancel);

        summary.Keys.ShouldBe([Seeded.Site]);
        var home = summary[Seeded.Site];
        home.NoOwner.ShouldBe(Seeded.CareersPages, "only Careers, whose owner's account does not exist");
        home.Sections["Careers"].ShouldBe(Seeded.CareersPages);
        home.Overdue.ShouldBeGreaterThanOrEqualTo(2, "the two articles last reviewed long ago");
        home.Owners.Keys.ShouldBe(["Local Admin"], "the unattended administrator owns every other page, through the home page and People");
        home.Sections.Count.ShouldBeLessThanOrEqualTo(10);
        home.Errors.ShouldBeEmpty();
        home.Success.ShouldBeFalse();
    }

    [Fact]
    public async Task The_multi_site_summary_is_per_site_under_each_site_s_name()
    {
        using var session = await SignInAsync(site.MultiSite, site, Cancel);

        var summary = await session.SummaryAsync(Cancel);

        summary.Keys.ShouldBe(["Example Garden Society", "Sample Cycling Club"], ignoreOrder: true);
        foreach (var each in summary.Values)
        {
            each.NoOwner.ShouldBe(0, $"{each.Site}'s home page is owned and every page inherits it");
            each.Overdue.ShouldBeGreaterThanOrEqualTo(1, $"{each.Site}'s about page was last reviewed long ago");
            each.Sections.ShouldContainKey("About us");
            each.Errors.ShouldBeEmpty();
        }
    }

    [Fact]
    public async Task A_draft_is_not_counted()
    {
        using var session = await SignInAsync(site.Web, site, Cancel);
        var before = await session.SummaryAsync(Seeded.Site, Cancel);
        var key = Guid.NewGuid();
        var name = Unique("Draft");
        await session.BackOffice.CallAsync(HttpMethod.Post, "/document", new
        {
            id = key,
            parent = new { id = Seeded.Careers },
            documentType = new { id = Seeded.ContentPageType },
            template = new { id = Seeded.ContentPageTemplate },
            values = new[] { new { culture = (string?)null, segment = (string?)null, alias = "title", value = name } },
            variants = new[] { new { culture = (string?)null, segment = (string?)null, name } },
        }, Cancel);
        try
        {
            (await session.SummaryAsync(Seeded.Site, Cancel)).NoOwner.ShouldBe(before.NoOwner, "a page that was never published has no published values");
        }
        finally
        {
            await session.TrashAsync(key, Cancel);
        }
    }

    [Fact]
    public async Task A_site_where_every_page_is_owned_and_current_reports_success()
    {
        // A new site root of its own, so the seeded sites' findings play no part: its home page is owned and reviewed today.
        using var session = await SignInAsync(site.Web, site, Cancel);
        var name = Unique("Governance site");
        var root = Guid.NewGuid();
        await session.BackOffice.CallAsync(HttpMethod.Post, "/document/create-and-publish", new
        {
            id = root,
            parent = (object?)null,
            documentType = new { id = Seeded.HomeType },
            template = new { id = Seeded.HomeTemplate },
            values = new object[]
            {
                new { culture = (string?)null, segment = (string?)null, alias = "title", value = (object)name },
                new { culture = (string?)null, segment = (string?)null, alias = "hideFromSearch", value = (object)true },
                new { culture = (string?)null, segment = (string?)null, alias = "hideFromSitemap", value = (object)true },
                new { culture = (string?)null, segment = (string?)null, alias = "contentOwner", value = (object)(await AdminKeyAsync(session)) },
                new { culture = (string?)null, segment = (string?)null, alias = "lastReviewed", value = Date(Today) },
            },
            variants = new[] { new { culture = (string?)null, segment = (string?)null, name } },
            culturesToPublish = Array.Empty<string>(),
        }, Cancel);
        try
        {
            var summary = await session.SummaryAsync(name, Cancel);

            summary.Success.ShouldBeTrue(string.Join(" | ", summary.Messages));
            summary.Messages.ShouldHaveSingleItem().ShouldBe($"{name}: its one published page has an active owner and is not overdue or due for review within 30 days.");
        }
        finally
        {
            await session.TrashAsync(root, Cancel);
        }
    }

    [Fact]
    public async Task A_site_editor_without_the_settings_section_is_refused_the_summary()
    {
        // ADR 0027's multi-site test editor: content and media of one site, no Settings section.
        using var client = new HttpClient { BaseAddress = site.MultiSite.BaseAddress, Timeout = TimeSpan.FromSeconds(60) };
        using var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "client_credentials",
            ["client_id"] = "umbraco-back-office-site-a-test-editor",
            ["client_secret"] = site.TestEditorSecret,
        });
        using (var token = await client.PostAsync(new Uri("/umbraco/management/api/v1/security/back-office/token", UriKind.Relative), form, Cancel))
        {
            token.StatusCode.ShouldBe(HttpStatusCode.OK);
            using var json = System.Text.Json.JsonDocument.Parse(await token.Content.ReadAsStringAsync(Cancel));
            client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", json.RootElement.GetProperty("access_token").GetString());
        }

        using var group = await client.GetAsync(new Uri("/umbraco/management/api/v1/health-check-group/Content", UriKind.Relative), Cancel);
        using var check = await client.PostAsync(new Uri("/umbraco/management/api/v1/health-check-group/Content/check", UriKind.Relative), null, Cancel);

        group.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        check.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await check.Content.ReadAsStringAsync(Cancel)).ShouldNotContain("Local Admin");
    }

    private static async Task<string> AdminKeyAsync(GovernanceSession session) =>
        (string)(await session.BackOffice.CallAsync(HttpMethod.Get, "/user/current", null, Cancel))!["id"]!;
}
