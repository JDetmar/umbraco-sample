using Shouldly;
using Umbraco.Cms.Core.HealthChecks;
using UmbracoSample.Domain.Governance;
using UmbracoSample.Governance;

namespace UmbracoSample.Flagship.Tests.Governance;

/// <summary>
/// The summary in the health check (research R13, FR-014, FR-017): per site, one status per finding with its count, the
/// two top-ten lists, the set-up errors, success or nothing to check, every status under the site's name, never more than
/// twenty names per site, so it fits on one screen at any size (SC-007), and a link to the list (spec US3 scenario 4).
/// The link is in the message, because 17.9.0's back office renders a status's ReadMoreLink as a button labelled only
/// "Read more" (target="_blank"), and renders the message as HTML (health-check-group.element.ts; research R13).
/// Checked in the 17.9.0 back office: the back office's router cancels a click on a plain same-origin link and only
/// changes its own address, so the list never downloads; a link with target="_blank" is left to the browser.
/// </summary>
public sealed class GovernanceReportTests
{
    private static readonly NodeRef SiteA = new(Guid.NewGuid(), "Site A");

    private const string ListLink = "Site A: the list of published pages, with each page's owner, section and due date, is at "
        + "<a href=\"/umbraco/governance/pages.csv\" target=\"_blank\" rel=\"noopener\">/umbraco/governance/pages.csv</a>.";

    [Fact]
    public void A_site_with_no_finding_is_one_success_and_the_link_to_the_list()
    {
        var statuses = GovernanceReport.Summarise([Summary(pages: 12)]).ToList();

        statuses.Select(s => (s.ResultType, s.Message)).ShouldBe(
        [
            (StatusResultType.Success, "Site A: all 12 published pages have an active owner, and none is overdue or due for review within 30 days."),
            (StatusResultType.Info, ListLink),
        ]);
    }

    [Fact]
    public void A_site_of_one_page_with_no_finding_is_one_success() =>
        GovernanceReport.Summarise([Summary(pages: 1)]).First().Message
            .ShouldBe("Site A: its one published page has an active owner and is not overdue or due for review within 30 days.");

    [Fact]
    public void A_site_with_no_pages_has_nothing_to_check_and_is_not_reported_as_in_order()
    {
        var statuses = GovernanceReport.Summarise([Summary(pages: 0)]).ToList();

        statuses.Select(s => (s.ResultType, s.Message)).ShouldBe(
        [
            (StatusResultType.Info, "Site A: no published pages to check."),
            (StatusResultType.Info, ListLink),
        ]);
    }

    [Theory]
    [InlineData(0, 0, GovernanceError.None)]
    [InlineData(5, 0, GovernanceError.None)]
    [InlineData(5, 3, GovernanceError.None)]
    [InlineData(5, 5, GovernanceError.HomePageNoOwner | GovernanceError.StartDateUnset)]
    public void Every_site_in_any_state_ends_with_one_link_to_the_list(int pages, int noOwner, GovernanceError errors)
    {
        var statuses = GovernanceReport.Summarise([Summary(pages, noOwner: noOwner, errors: errors)]).ToList();

        statuses[^1].ResultType.ShouldBe(StatusResultType.Info);
        statuses[^1].Message.ShouldBe(ListLink);
        statuses.Count(s => s.Message.Contains("pages.csv", StringComparison.Ordinal)).ShouldBe(1);
    }

    [Fact]
    public void The_link_opens_in_a_new_tab_so_the_back_office_s_router_leaves_it_to_the_browser() =>
        GovernanceReport.ListMessage("Site A").ShouldContain("target=\"_blank\" rel=\"noopener\"");

    [Fact]
    public void The_link_is_to_the_list_s_own_address_and_names_the_site_encoded()
    {
        GovernanceReport.ListMessage("Site A").ShouldContain($"href=\"{GovernanceExportEndpoint.Path}\"");
        GovernanceReport.ListMessage("<i>Site</i>").ShouldStartWith("&lt;i&gt;Site&lt;/i&gt;: the list");
    }

    [Fact]
    public void Each_finding_is_one_status_with_its_count_and_result_type()
    {
        var statuses = GovernanceReport.Summarise([Summary(pages: 40, noOwner: 3, overdue: 1, dueSoon: 7)]).ToList();

        statuses.Take(3).Select(s => (s.ResultType, s.Message)).ShouldBe(
        [
            (StatusResultType.Error, "Site A: 3 published pages have no active owner."),
            (StatusResultType.Error, "Site A: 1 published page is overdue for review."),
            (StatusResultType.Warning, "Site A: 7 published pages are due for review within 30 days."),
        ]);
    }

    [Fact]
    public void A_finding_no_page_has_is_left_out()
    {
        var statuses = GovernanceReport.Summarise([Summary(pages: 40, dueSoon: 2)]).ToList();

        statuses.ShouldNotContain(s => s.Message.Contains("no active owner", StringComparison.Ordinal));
        statuses.ShouldNotContain(s => s.Message.Contains("overdue", StringComparison.Ordinal));
        statuses.ShouldNotContain(s => s.ResultType == StatusResultType.Success);
    }

    [Fact]
    public void The_top_sections_and_owners_are_named_with_their_counts()
    {
        var statuses = GovernanceReport.Summarise(
        [
            Summary(pages: 40, overdue: 9, sections: [new("Services", 6), new("About", 3)], owners: [new("Ada Lovelace", 5), new("Grace Hopper", 4)]),
        ]).ToList();

        statuses.ShouldContain(s => s.ResultType == StatusResultType.Info && s.Message == "Site A: the sections with the most pages to look at: Services (6), About (3).");
        statuses.ShouldContain(s => s.ResultType == StatusResultType.Info && s.Message == "Site A: the owners with the most pages to look at: Ada Lovelace (5), Grace Hopper (4).");
    }

    [Fact]
    public void An_empty_top_list_is_left_out()
    {
        var statuses = GovernanceReport.Summarise([Summary(pages: 4, noOwner: 4, sections: [new("Home", 4)])]).ToList();

        statuses.ShouldNotContain(s => s.Message.Contains("owners with the most", StringComparison.Ordinal));
    }

    [Fact]
    public void A_home_page_with_no_owner_is_an_error()
    {
        var statuses = GovernanceReport.Summarise([Summary(pages: 4, noOwner: 4, errors: GovernanceError.HomePageNoOwner)]).ToList();

        statuses[0].ResultType.ShouldBe(StatusResultType.Error);
        statuses[0].Message.ShouldBe("Site A: the home page has no active owner, so every page that sets none of its own has none either. Set an owner on the home page.");
    }

    [Fact]
    public void An_unset_start_date_is_an_error_even_on_a_site_with_no_pages()
    {
        var statuses = GovernanceReport.Summarise([Summary(pages: 0, errors: GovernanceError.StartDateUnset)]).ToList();

        statuses.Select(s => s.ResultType).ShouldBe([StatusResultType.Error, StatusResultType.Info, StatusResultType.Info]);
        statuses[0].Message.ShouldBe("Site A: the governance start date (Governance:StartDate) is not set, so no page has a due date. Set it for this environment.");
    }

    [Fact]
    public void Every_status_is_under_its_site_and_sites_keep_their_order()
    {
        var siteB = new NodeRef(Guid.NewGuid(), "Site B");
        var statuses = GovernanceReport.Summarise([Summary(pages: 2, noOwner: 1, sections: [new("Home", 1)]), Summary(pages: 3) with { Site = siteB }]).ToList();

        statuses.Select(s => s.Message[..s.Message.IndexOf(':', StringComparison.Ordinal)]).ShouldBe(["Site A", "Site A", "Site A", "Site B", "Site B"]);
    }

    [Fact]
    public void Names_are_encoded_because_the_back_office_shows_the_message_as_html()
    {
        var statuses = GovernanceReport.Summarise(
        [
            Summary(pages: 2, overdue: 1, sections: [new("<img src=x onerror=alert(1)>", 1)], owners: [new("<b>Ada</b>", 1)]) with { Site = new NodeRef(Guid.NewGuid(), "<i>Site</i>") },
        ]).ToList();

        // Only the link to the list, whose markup is the report's own, holds a tag.
        statuses.SkipLast(1).ShouldAllBe(s => !s.Message.Contains('<'));
        statuses[^1].Message.ShouldBe(GovernanceReport.ListMessage("<i>Site</i>"));
        statuses.ShouldContain(s => s.Message.Contains("&lt;img src=x onerror=alert(1)&gt; (1)", StringComparison.Ordinal));
    }

    [Fact]
    public void At_most_twenty_names_per_site()
    {
        // More names than the report shows, so the cut to the top ten is its own.
        var many = Enumerable.Range(1, SiteSummary.Top + 5).Select(i => new RankedName($"Name {i}", i)).ToList();
        var statuses = GovernanceReport.Summarise([Summary(pages: 500, overdue: 400, sections: many, owners: many)]);

        statuses.Sum(s => s.Message.Split("Name ").Length - 1).ShouldBe(2 * SiteSummary.Top);
    }

    private static SiteSummary Summary(
        int pages,
        int noOwner = 0,
        int overdue = 0,
        int dueSoon = 0,
        IReadOnlyList<RankedName>? sections = null,
        IReadOnlyList<RankedName>? owners = null,
        GovernanceError errors = GovernanceError.None) =>
        new(SiteA, pages, noOwner, overdue, dueSoon, sections ?? [], owners ?? [], errors);
}
