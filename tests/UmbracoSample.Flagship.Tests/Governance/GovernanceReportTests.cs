using Shouldly;
using Umbraco.Cms.Core.HealthChecks;
using UmbracoSample.Domain.Governance;
using UmbracoSample.Governance;

namespace UmbracoSample.Flagship.Tests.Governance;

/// <summary>
/// The summary in the health check (research R13, FR-014, FR-017): per site, one status per finding with its count, the
/// two top-ten lists, the set-up errors, success or nothing to check, every status under the site's name, and never more
/// than twenty names per site, so it fits on one screen at any size (SC-007).
/// </summary>
public sealed class GovernanceReportTests
{
    private static readonly NodeRef SiteA = new(Guid.NewGuid(), "Site A");

    [Fact]
    public void A_site_with_no_finding_is_one_success()
    {
        var status = GovernanceReport.Summarise([Summary(pages: 12)]).ShouldHaveSingleItem();

        status.ResultType.ShouldBe(StatusResultType.Success);
        status.Message.ShouldBe("Site A: all 12 published pages have an active owner, and none is overdue or due for review within 30 days.");
    }

    [Fact]
    public void A_site_of_one_page_with_no_finding_is_one_success() =>
        GovernanceReport.Summarise([Summary(pages: 1)]).ShouldHaveSingleItem().Message
            .ShouldBe("Site A: its one published page has an active owner and is not overdue or due for review within 30 days.");

    [Fact]
    public void A_site_with_no_pages_has_nothing_to_check_and_is_not_reported_as_in_order()
    {
        var status = GovernanceReport.Summarise([Summary(pages: 0)]).ShouldHaveSingleItem();

        status.ResultType.ShouldBe(StatusResultType.Info);
        status.Message.ShouldBe("Site A: no published pages to check.");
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

        statuses.Select(s => s.ResultType).ShouldBe([StatusResultType.Error, StatusResultType.Info]);
        statuses[0].Message.ShouldBe("Site A: the governance start date (Governance:StartDate) is not set, so no page has a due date. Set it for this environment.");
    }

    [Fact]
    public void Every_status_is_under_its_site_and_sites_keep_their_order()
    {
        var siteB = new NodeRef(Guid.NewGuid(), "Site B");
        var statuses = GovernanceReport.Summarise([Summary(pages: 2, noOwner: 1, sections: [new("Home", 1)]), Summary(pages: 3) with { Site = siteB }]).ToList();

        statuses.Select(s => s.Message[..s.Message.IndexOf(':', StringComparison.Ordinal)]).ShouldBe(["Site A", "Site A", "Site B"]);
    }

    [Fact]
    public void Names_are_encoded_because_the_back_office_shows_the_message_as_html()
    {
        var statuses = GovernanceReport.Summarise(
        [
            Summary(pages: 2, overdue: 1, sections: [new("<img src=x onerror=alert(1)>", 1)], owners: [new("<b>Ada</b>", 1)]) with { Site = new NodeRef(Guid.NewGuid(), "<i>Site</i>") },
        ]).ToList();

        statuses.ShouldAllBe(s => !s.Message.Contains('<'));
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
