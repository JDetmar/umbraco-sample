using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using Shouldly;
using static UmbracoSample.Integration.Tests.Governance.GovernanceSession;

namespace UmbracoSample.Integration.Tests.Governance;

/// <summary>
/// The list at <c>/umbraco/governance/pages.csv</c> on the real stack (spec US4 scenarios 1 to 7; FR-015 to FR-018,
/// FR-023; SC-006; contracts/governance-export.md; ADR 0033). Each user signs in through the back office's own flow,
/// which sets the exposed cookie a browser then sends when the editor opens the address; the request carries that
/// cookie and nothing else, as a browser's navigation does.
/// </summary>
[Trait("Category", "Integration")]
[Collection(GovernanceSequence.Name)]
public sealed class ExportTests(SiteFixture site)
{
    private static readonly CancellationToken Cancel = TestContext.Current.CancellationToken;

    private const string BrowserNavigation = "text/html,application/xhtml+xml,application/xml;q=0.9,*/*;q=0.8";

    private static readonly string[] Columns =
        ["Site", "Page", "Address", "Section", "Owner", "Owner set on", "Review cycle (months)", "Cycle set on", "Last reviewed", "Due", "Findings"];

    // Refusals (scenario 4, SC-006)

    [Theory]
    [InlineData(false, null)]
    [InlineData(false, BrowserNavigation)]
    [InlineData(true, null)]
    [InlineData(true, BrowserNavigation)]
    public async Task Someone_not_signed_in_gets_401_and_no_page_data_never_a_redirect(bool multiSite, string? accept)
    {
        var download = await GovernanceList.DownloadAsync(multiSite ? site.MultiSite : site.Web, cookie: null, accept, Cancel);

        download.Status.ShouldBe(HttpStatusCode.Unauthorized);
        download.Body.ShouldBeEmpty();
        download.Header("Location").ShouldBeNull();
        download.Header("Cache-Control").ShouldNotBeNull().ShouldContain("no-store");
    }

    [Fact]
    public async Task A_cookie_the_site_did_not_issue_is_401()
    {
        var download = await GovernanceList.DownloadAsync(site.Web, "UMB_UCONTEXT_EXPOSED=CfDJ8forged", BrowserNavigation, Cancel);

        download.Status.ShouldBe(HttpStatusCode.Unauthorized);
        download.Body.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_user_without_the_content_section_gets_403_and_no_page_data()
    {
        using var admin = await SignInAsync(site.Web, site, Cancel);
        var user = await admin.CreateUserAsync(Unique("Translator"), [Seeded.TranslatorGroup], Cancel);
        try
        {
            using var translator = await BackOffice.SignInAsync(site.Web, user.Email, user.Password, Cancel);

            var download = await GovernanceList.DownloadAsync(site.Web, translator.ExposedCookie, BrowserNavigation, Cancel);

            download.Status.ShouldBe(HttpStatusCode.Forbidden);
            download.Body.ShouldBeEmpty();
        }
        finally
        {
            await admin.DisableAsync(user.Key, Cancel);
        }
    }

    [Fact]
    public async Task A_user_disabled_after_signing_in_gets_403_with_a_cookie_that_still_authenticates()
    {
        // Research R2: the exposed cookie keeps authenticating after the account is disabled, so the list loads the user.
        using var admin = await SignInAsync(site.Web, site, Cancel);
        var user = await admin.CreateUserAsync(Unique("Editor"), [Seeded.EditorGroup], Cancel);
        using var editor = await BackOffice.SignInAsync(site.Web, user.Email, user.Password, Cancel);
        (await GovernanceList.DownloadAsync(site.Web, editor.ExposedCookie, null, Cancel)).Status.ShouldBe(HttpStatusCode.OK);

        await admin.DisableAsync(user.Key, Cancel);

        var download = await GovernanceList.DownloadAsync(site.Web, editor.ExposedCookie, null, Cancel);
        download.Status.ShouldBe(HttpStatusCode.Forbidden);
        download.Body.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_cookie_issued_before_the_user_signed_out_is_401_and_a_new_sign_in_gets_the_list()
    {
        // ADR 0034: the list accepts the exposed cookie for its whole life, so signing out must end a copy of it that the
        // browser no longer holds. Signed out through Umbraco's own end-session endpoint, as the back office does.
        using var admin = await SignInAsync(site.Web, site, Cancel);
        var user = await admin.CreateUserAsync(Unique("Editor"), [Seeded.EditorGroup], Cancel);
        using var before = await BackOffice.SignInAsync(site.Web, user.Email, user.Password, Cancel);
        (await GovernanceList.DownloadAsync(site.Web, before.ExposedCookie, null, Cancel)).Status.ShouldBe(HttpStatusCode.OK);

        await before.SignOutAsync(Cancel);

        var copy = await GovernanceList.DownloadAsync(site.Web, before.ExposedCookie, null, Cancel);
        copy.Status.ShouldBe(HttpStatusCode.Unauthorized);
        copy.Body.ShouldBeEmpty();

        // The cookie keeps its issue time in whole seconds and a sign-out in the same second counts as after it, so the
        // next sign-in waits for the next second, as any person's would.
        await Task.Delay(TimeSpan.FromSeconds(1.1), Cancel);
        using var after = await BackOffice.SignInAsync(site.Web, user.Email, user.Password, Cancel);
        (await GovernanceList.DownloadAsync(site.Web, after.ExposedCookie, null, Cancel)).Status.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_cookie_issued_before_a_token_revocation_is_401_without_the_sign_in_cookie()
    {
        // ADR 0034: after one time-out from signing in, Umbraco's end-session endpoint no longer knows who is signing
        // out, because the back-office sign-in cookie has expired. The back office revokes its token first, and Umbraco
        // signs the exposed scheme out in that request, which carries the exposed cookie: that alone must end a copy.
        using var admin = await SignInAsync(site.Web, site, Cancel);
        var user = await admin.CreateUserAsync(Unique("Editor"), [Seeded.EditorGroup], Cancel);
        using var editor = await BackOffice.SignInAsync(site.Web, user.Email, user.Password, Cancel);
        (await GovernanceList.DownloadAsync(site.Web, editor.ExposedCookie, null, Cancel)).Status.ShouldBe(HttpStatusCode.OK);

        await editor.RevokeWithoutTheSignInCookieAsync(Cancel);

        var copy = await GovernanceList.DownloadAsync(site.Web, editor.ExposedCookie, null, Cancel);
        copy.Status.ShouldBe(HttpStatusCode.Unauthorized);
        copy.Body.ShouldBeEmpty();
    }

    [Fact]
    public async Task Opening_the_revocation_address_from_a_link_does_not_end_the_cookie()
    {
        // ADR 0034: Umbraco signs the exposed scheme out on every answer from the revocation endpoint, errors included,
        // and a link from another site sends the exposed cookie with a GET. Only a revocation, a form post, may record a
        // sign-out, or any page could stop an editor's list by sending them to that address.
        using var admin = await SignInAsync(site.Web, site, Cancel);
        var user = await admin.CreateUserAsync(Unique("Editor"), [Seeded.EditorGroup], Cancel);
        using var editor = await BackOffice.SignInAsync(site.Web, user.Email, user.Password, Cancel);

        (await editor.OpenTheRevocationAddressAsync(Cancel)).ShouldBe(HttpStatusCode.BadRequest);

        (await GovernanceList.DownloadAsync(site.Web, editor.ExposedCookie, null, Cancel)).Status.ShouldBe(HttpStatusCode.OK);
    }

    // The list (scenarios 1 to 3, 7)

    [Fact]
    public async Task An_editor_without_the_settings_section_downloads_every_published_page_with_the_contract_s_headers()
    {
        using var admin = await SignInAsync(site.Web, site, Cancel);
        var user = await admin.CreateUserAsync(Unique("Editor"), [Seeded.EditorGroup], Cancel);
        try
        {
            using var editor = await BackOffice.SignInAsync(site.Web, user.Email, user.Password, Cancel);
            var summary = await admin.SummaryAsync(Seeded.Site, Cancel);

            var before = Today;
            var download = await GovernanceList.DownloadAsync(site.Web, editor.ExposedCookie, BrowserNavigation, Cancel);
            var after = Today;

            download.Status.ShouldBe(HttpStatusCode.OK);
            download.Header("Content-Type").ShouldBe("text/csv; charset=utf-8");
            // The file is named for the UTC day it was made, which may have turned during the request.
            new[] { before, after }.Select(day => $"attachment; filename=\"governance-pages-{day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}.csv\"")
                .ShouldContain(download.Header("Content-Disposition"));
            download.Header("Cache-Control").ShouldNotBeNull().ShouldContain("no-store");
            download.Header("X-Content-Type-Options").ShouldBe("nosniff");
            // Every /umbraco path gets the site's back-office policy (SecurityHeaders.BackOfficePolicy), this one included.
            download.Header("Content-Security-Policy").ShouldBe("object-src 'none'; base-uri 'self'; frame-ancestors 'self'");
            download.Body.AsSpan(0, 3).ToArray().ShouldBe(GovernanceList.ByteOrderMark);
            download.Columns.ShouldBe(Columns);

            var rows = download.Rows;
            rows.ShouldAllBe(row => row["Site"] == Seeded.Site);
            rows.Count(row => row["Findings"].Contains("no owner", StringComparison.Ordinal)).ShouldBe(summary.NoOwner, "the list and the summary come from one evaluation");
            rows.Count(row => row["Findings"].Contains("overdue", StringComparison.Ordinal)).ShouldBe(summary.Overdue);
            rows.Count(row => row["Findings"].Contains("due soon", StringComparison.Ordinal)).ShouldBe(summary.DueSoon);
            rows.ShouldAllBe(row => row["Address"].StartsWith("http", StringComparison.Ordinal));
            rows.ShouldAllBe(row => IsDate(row["Due"]), "the start date is set, so every page has a due date");
        }
        finally
        {
            await admin.DisableAsync(user.Key, Cancel);
        }
    }

    [Fact]
    public async Task Each_row_names_where_its_owner_and_cycle_came_from_and_never_an_email_address()
    {
        using var admin = await SignInAsync(site.Web, site, Cancel);

        var rows = (await GovernanceList.DownloadAsync(site.Web, admin.BackOffice.ExposedCookie, null, Cancel)).Rows;

        // Scenario 2: People's person pages take People's owner and 24-month cycle, and name People as the source.
        var people = rows.Where(row => row["Section"] == "People" && row["Page"] != "People").ToList();
        people.Count.ShouldBe(Seeded.PersonPages);
        people.ShouldAllBe(row => row["Owner"] == Seeded.AdminName && row["Owner set on"] == "People" && row["Review cycle (months)"] == "24" && row["Cycle set on"] == "People");

        // Careers names an owner whose account does not exist: no owner, the source still named so an editor can fix it.
        var careers = rows.Where(row => row["Section"] == "Careers").ToList();
        careers.Count.ShouldBe(Seeded.CareersPages);
        careers.ShouldAllBe(row => row["Owner"] == string.Empty && row["Owner set on"] == "Careers" && row["Findings"].StartsWith("no owner", StringComparison.Ordinal));

        // Every other page inherits the home page's owner and the default cycle.
        var home = rows.Single(row => row["Page"] == Seeded.Site && row["Section"] == Seeded.Site);
        home.ShouldSatisfyAllConditions(
            () => home["Owner"].ShouldBe(Seeded.AdminName),
            () => home["Owner set on"].ShouldBe(Seeded.Site),
            () => home["Cycle set on"].ShouldBe("(default)"));

        // Scenario 3 (FR-017): a name, never an email address.
        rows.ShouldAllBe(row => !row["Owner"].Contains('@', StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_new_page_s_first_due_date_falls_within_one_cycle_of_its_creation()
    {
        // Spec US2 scenario 3 (FR-009), deferred here from T031: the summary counts pages, the list shows the date.
        using var admin = await SignInAsync(site.Web, site, Cancel);
        var sectionName = Unique("Due section");
        var section = await admin.CreateSectionAsync(sectionName, new Dictionary<string, object?>(), Cancel);
        try
        {
            var page = Unique("New page");
            var before = Today;
            await admin.CreatePageAsync(section, page, new Dictionary<string, object?>(), Cancel);

            var row = (await GovernanceList.DownloadAsync(site.Web, admin.BackOffice.ExposedCookie, null, Cancel)).Rows.Single(row => row["Page"] == page);
            var after = Today;

            // Within one cycle of the UTC day the page was created, which lies between these two.
            var due = DateOnly.ParseExact(row["Due"], "yyyy-MM-dd", CultureInfo.InvariantCulture);
            due.ShouldBeGreaterThanOrEqualTo(before);
            due.ShouldBeLessThan(after.AddMonths(12));
            row["Last reviewed"].ShouldBeEmpty();
            row["Review cycle (months)"].ShouldBe("12");
            row["Cycle set on"].ShouldBe("(default)");
            row["Section"].ShouldBe(sectionName);
        }
        finally
        {
            await admin.TrashAsync(section, Cancel);
        }
    }

    // Multi-site (scenario 5, FR-016)

    [Fact]
    public async Task A_site_editor_gets_only_their_own_site_s_pages()
    {
        using var admin = await SignInAsync(site.MultiSite, site, Cancel);
        var user = await admin.CreateUserAsync(Unique("Site A editor"), [await admin.GroupAsync("siteAEditors", Cancel)], Cancel);
        try
        {
            using var editor = await BackOffice.SignInAsync(site.MultiSite, user.Email, user.Password, Cancel);

            var download = await GovernanceList.DownloadAsync(site.MultiSite, editor.ExposedCookie, BrowserNavigation, Cancel);

            download.Status.ShouldBe(HttpStatusCode.OK);
            download.Rows.ShouldNotBeEmpty();
            download.Rows.Select(row => row["Site"]).Distinct().ShouldBe(["Example Garden Society"]);
        }
        finally
        {
            await admin.DisableAsync(user.Key, Cancel);
        }
    }

    [Fact]
    public async Task A_user_in_both_sites_editor_groups_gets_both_sites()
    {
        using var admin = await SignInAsync(site.MultiSite, site, Cancel);
        var groups = new[] { await admin.GroupAsync("siteAEditors", Cancel), await admin.GroupAsync("siteBEditors", Cancel) };
        var user = await admin.CreateUserAsync(Unique("Two-site editor"), groups, Cancel);
        try
        {
            using var editor = await BackOffice.SignInAsync(site.MultiSite, user.Email, user.Password, Cancel);

            var rows = (await GovernanceList.DownloadAsync(site.MultiSite, editor.ExposedCookie, null, Cancel)).Rows;

            rows.Select(row => row["Site"]).Distinct().ShouldBe(["Example Garden Society", "Sample Cycling Club"], ignoreOrder: true);
        }
        finally
        {
            await admin.DisableAsync(user.Key, Cancel);
        }
    }

    // Side effects (ES-025, ES-026)

    [Fact]
    public async Task A_download_is_audited_on_the_site_s_home_page_and_the_log_line_names_no_user()
    {
        using var admin = await SignInAsync(site.Web, site, Cancel);
        var name = Unique("Audited editor");
        var user = await admin.CreateUserAsync(name, [Seeded.EditorGroup], Cancel);
        try
        {
            using var editor = await BackOffice.SignInAsync(site.Web, user.Email, user.Password, Cancel);
            await using var siteLogs = new SiteLogs(site);

            var traceId = Guid.NewGuid().ToString("N");
            var rows = (await GovernanceList.DownloadAsync(site.Web, editor.ExposedCookie, null, $"00-{traceId}-{Guid.NewGuid().ToString("N")[..16]}-01", Cancel)).Rows;

            var entry = (await admin.AuditAsync(Seeded.Home, Cancel)).First(entry => entry.User == user.Key);
            entry.Type.ShouldBe("Custom");
            entry.Comment.ShouldBe($"Governance list downloaded: {rows.Count} pages of {Seeded.Site}.");
            entry.Parameters.ShouldBe(entry.Comment, "the back office's history shows a Custom entry's parameters, not its comment");

            // The site logs through Serilog to its console; its spans go to the stub's OTLP sink.
            // The wait ends on this request's own line, by its trace ID, never on one an earlier test's download logged.
            await siteLogs.UntilLineAsync(
                line => line.Contains($"Governance list sent: {rows.Count} rows", StringComparison.Ordinal) && line.Contains(traceId, StringComparison.Ordinal),
                $"the governance list's line for trace {traceId}");
            var logs = siteLogs.Text;
            await TelemetryUntilAsync(GovernanceList.Path);
            await Task.Delay(TimeSpan.FromSeconds(1), Cancel); // one more export interval, for the request's last spans
            foreach (var identifying in new[] { name, user.Email })
            {
                logs.ShouldNotContain(identifying, Case.Insensitive, "the site's logs name no user");
                (await TelemetryContainsAsync(identifying)).ShouldBeFalse("the site's spans name no user");
            }

            // Umbraco's own user management logs the key when the account is set up; the list's lines never do.
            var listLines = logs.Split('\n').Where(line => line.Contains("GovernanceExportEndpoint", StringComparison.Ordinal)).ToList();
            listLines.ShouldNotBeEmpty();
            listLines.ShouldAllBe(line => !line.Contains(user.Key.ToString(), StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            await admin.DisableAsync(user.Key, Cancel);
        }
    }

    private static bool IsDate(string value) =>
        DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _);

    private async Task<bool> TelemetryContainsAsync(string value)
    {
        using var content = new StringContent(value);
        using var response = await site.MapStub.PostAsync(new Uri("/stub/telemetry/search", UriKind.Relative), content, Cancel);
        return (await response.Content.ReadFromJsonAsync<TelemetrySearch>(Cancel))!.Found;
    }

    /// <summary>Waits until the site has exported a log line with <paramref name="value"/>, so an absent value is really absent.</summary>
    private async Task TelemetryUntilAsync(string value)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(Cancel);
        deadline.CancelAfter(TimeSpan.FromSeconds(30));
        while (!await TelemetryContainsAsync(value))
        {
            await Task.Delay(250, deadline.Token);
        }
    }

    private sealed record TelemetrySearch(int Exports, bool Found);
}
