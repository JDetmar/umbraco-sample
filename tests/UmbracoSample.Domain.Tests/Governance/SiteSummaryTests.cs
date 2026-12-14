using CsCheck;
using Shouldly;
using UmbracoSample.Domain.Governance;
using static UmbracoSample.Domain.Tests.Governance.TestTrees;

namespace UmbracoSample.Domain.Tests.Governance;

public sealed class SiteSummaryTests
{
    private static readonly DateOnly Today = new(2026, 12, 14);
    private static readonly DateOnly Start = new(2026, 1, 1);

    private static readonly Dictionary<OwnerId, Owner> Owners = new()
    {
        [Owner("1")] = new Owner(Owner("1"), "Ada Example", active: true),
        [Owner("2")] = new Owner(Owner("2"), "Bo Example", active: true),
        [Owner("3")] = new Owner(Owner("3"), "Cy Example", active: false),
        [Owner("4")] = new Owner(Owner("4"), "di@example.test", active: true),
    };

    // Findings (FR-013)

    [Theory]
    [InlineData(-400, Finding.Overdue)]
    [InlineData(-1, Finding.Overdue)]
    [InlineData(0, Finding.DueSoon)]
    [InlineData(1, Finding.DueSoon)]
    [InlineData(30, Finding.DueSoon)]
    [InlineData(31, Finding.None)]
    [InlineData(400, Finding.None)]
    public void A_due_date_is_judged_against_today(int daysFromToday, Finding expected)
    {
        Findings.For(hasOwner: true, Today.AddDays(daysFromToday), Today).ShouldBe(expected);
        Findings.For(hasOwner: false, Today.AddDays(daysFromToday), Today).ShouldBe(expected | Finding.NoOwner);
    }

    [Fact]
    public void Without_a_due_date_only_the_owner_is_judged()
    {
        Findings.For(hasOwner: true, due: null, Today).ShouldBe(Finding.None);
        Findings.For(hasOwner: false, due: null, Today).ShouldBe(Finding.NoOwner);
    }

    [Fact]
    public void Overdue_and_due_soon_never_appear_together_and_never_go_back_as_days_pass() =>
        Gen.Select(Gen.Bool, Gen.Int[-800, 800], Gen.Int[0, 800]).Sample((hasOwner, offset, later) =>
        {
            var due = Today.AddDays(offset);
            var now = Findings.For(hasOwner, due, Today);
            var afterwards = Findings.For(hasOwner, due, Today.AddDays(later));

            (now.HasFlag(Finding.Overdue) && now.HasFlag(Finding.DueSoon)).ShouldBeFalse();
            if (now.HasFlag(Finding.Overdue))
            {
                afterwards.HasFlag(Finding.Overdue).ShouldBeTrue();
            }

            if (now.HasFlag(Finding.DueSoon))
            {
                (afterwards.HasFlag(Finding.DueSoon) || afterwards.HasFlag(Finding.Overdue)).ShouldBeTrue();
            }

            afterwards.HasFlag(Finding.NoOwner).ShouldBe(!hasOwner);
        });

    // Page rows

    [Fact]
    public void Only_pages_become_rows()
    {
        var result = Evaluate(
            Page(0, null, Owner("1")),
            Folder(1, 0),
            Other(2, 0),
            Page(3, 1),
            Page(4, 2));

        result.Rows.Select(row => row.Key).ShouldBe([Key(0), Key(3), Key(4)]);
    }

    [Fact]
    public void A_row_carries_the_page_its_site_section_owner_cycle_and_dates()
    {
        var reviewed = new DateOnly(2026, 3, 10);
        var result = Evaluate(
            Page(0, null, Owner("1"), name: "Home"),
            Page(1, 0, Owner("2"), Cycle(6), name: "Services"),
            Page(2, 1, lastReviewed: reviewed, name: "Audit"));

        var row = result.Rows.Single(row => row.Key == Key(2));

        row.Site.ShouldBe(new NodeRef(Key(0), "Home"));
        row.Page.ShouldBe("Audit");
        row.Address.ShouldBe("https://site.test/2/");
        row.Section.ShouldBe(new NodeRef(Key(1), "Services"));
        row.Owner.ShouldBe(Owners[Owner("2")]);
        row.OwnerSetOn.ShouldBe(new NodeRef(Key(1), "Services"));
        row.Cycle.ShouldBe(Cycle(6));
        row.CycleSetOn.ShouldBe(new NodeRef(Key(1), "Services"));
        row.LastReviewed.ShouldBe(reviewed);
        row.Due.ShouldBe(new DateOnly(2026, 9, 10));
        row.Findings.ShouldBe(Finding.Overdue);
    }

    [Fact]
    public void A_row_with_the_default_cycle_names_no_source()
    {
        var row = Evaluate(Page(0, null, Owner("1"))).Rows.Single();

        row.Cycle.ShouldBe(ReviewCycle.Default);
        row.CycleSetOn.ShouldBeNull();
    }

    [Fact]
    public void A_disabled_or_deleted_owner_is_no_owner_and_nothing_falls_back()
    {
        // FR-005, SC-005: the page above has an active owner, and the page still has none.
        var result = Evaluate(
            Page(0, null, Owner("1")),
            Page(1, 0, Owner("3"), name: "Disabled owner's section"),
            Page(2, 1),
            Page(3, 0, Owner("99"), name: "Deleted owner's section"),
            Page(4, 3));

        foreach (var key in new[] { Key(1), Key(2), Key(3), Key(4) })
        {
            var row = result.Rows.Single(row => row.Key == key);
            row.Owner.ShouldBeNull();
            row.Findings.HasFlag(Finding.NoOwner).ShouldBeTrue();
        }

        // The row still says where the owner was set, so an editor can find the page to fix.
        result.Rows.Single(row => row.Key == Key(2)).OwnerSetOn.ShouldBe(new NodeRef(Key(1), "Disabled owner's section"));
        result.Sites.Single().NoOwner.ShouldBe(4);
    }

    [Fact]
    public void Without_a_start_date_no_row_has_a_due_date_or_a_due_finding()
    {
        var result = GovernanceEvaluation.Evaluate(
            [Page(0, null, Owner("1")), Page(1, 0, lastReviewed: new DateOnly(2020, 1, 1)), Page(2, 0)],
            Owners,
            startDate: null,
            Today);

        result.Rows.ShouldAllBe(row => row.Due == null && (row.Findings & (Finding.Overdue | Finding.DueSoon)) == Finding.None);
    }

    // Site summary

    [Fact]
    public void A_site_counts_its_pages_by_finding()
    {
        var result = Evaluate(
            Page(0, null, Owner("1"), lastReviewed: Today),
            Page(1, 0, lastReviewed: Today.AddMonths(-12).AddDays(-1)),
            Page(2, 0, lastReviewed: Today.AddMonths(-12).AddDays(10)),
            Page(3, 0, Owner("3"), lastReviewed: Today.AddMonths(-12).AddDays(-5)),
            Page(4, 0, lastReviewed: Today));

        var site = result.Sites.Single();

        site.Pages.ShouldBe(5);
        site.NoOwner.ShouldBe(1);
        site.Overdue.ShouldBe(2);
        site.DueSoon.ShouldBe(1);
        site.Errors.ShouldBe(GovernanceError.None);
        site.State.ShouldBe(SiteState.Findings);
    }

    [Fact]
    public void A_site_where_every_page_is_owned_and_current_is_a_success()
    {
        var site = Evaluate(Page(0, null, Owner("1"), lastReviewed: Today), Page(1, 0, lastReviewed: Today)).Sites.Single();

        (site.NoOwner, site.Overdue, site.DueSoon).ShouldBe((0, 0, 0));
        site.TopSections.ShouldBeEmpty();
        site.TopOwners.ShouldBeEmpty();
        site.State.ShouldBe(SiteState.Success);
    }

    [Fact]
    public void A_site_with_no_pages_has_nothing_to_check()
    {
        var site = Evaluate(Folder(0, null, Owner("1")), Other(1, 0)).Sites.Single();

        site.Pages.ShouldBe(0);
        site.State.ShouldBe(SiteState.NothingToCheck);
    }

    [Fact]
    public void No_nodes_give_no_sites_and_no_rows()
    {
        var result = GovernanceEvaluation.Evaluate([], Owners, Start, Today);

        result.Rows.ShouldBeEmpty();
        result.Sites.ShouldBeEmpty();
    }

    [Fact]
    public void A_home_page_without_an_active_owner_is_an_error_and_its_ownerless_pages_are_counted()
    {
        // US1 scenario 4, FR-006.
        foreach (var homeOwner in new OwnerId?[] { null, Owner("3"), Owner("99") })
        {
            var site = Evaluate(Page(0, null, homeOwner, lastReviewed: Today), Page(1, 0, lastReviewed: Today), Page(2, 0, Owner("1"), lastReviewed: Today)).Sites.Single();

            site.Errors.ShouldBe(GovernanceError.HomePageNoOwner);
            site.NoOwner.ShouldBe(2);
            site.State.ShouldBe(SiteState.Findings);
        }
    }

    [Fact]
    public void An_unset_start_date_is_an_error_for_every_site()
    {
        var result = GovernanceEvaluation.Evaluate(
            [Page(0, null, Owner("1")), Page(1, null, Owner("2"))],
            Owners,
            startDate: null,
            Today);

        result.Sites.Count.ShouldBe(2);
        result.Sites.ShouldAllBe(site => site.Errors == GovernanceError.StartDateUnset && site.State == SiteState.Findings);
    }

    [Fact]
    public void An_unset_start_date_on_an_empty_site_still_says_nothing_to_check_but_keeps_the_error()
    {
        var site = GovernanceEvaluation.Evaluate([Folder(0, null)], Owners, startDate: null, Today).Sites.Single();

        site.State.ShouldBe(SiteState.NothingToCheck);
        site.Errors.ShouldBe(GovernanceError.StartDateUnset | GovernanceError.HomePageNoOwner);
    }

    [Fact]
    public void Each_site_is_summarised_on_its_own_under_its_name()
    {
        // US3 scenario 6.
        var result = Evaluate(
            Page(0, null, Owner("1"), lastReviewed: Today, name: "Site A"),
            Page(1, 0, lastReviewed: Today.AddYears(-3)),
            Page(2, null, lastReviewed: Today, name: "Site B"),
            Page(3, 2, Owner("2"), lastReviewed: Today));

        result.Sites.Select(site => site.Site.Name).ShouldBe(["Site A", "Site B"]);
        (result.Sites[0].NoOwner, result.Sites[0].Overdue, result.Sites[0].Errors).ShouldBe((0, 1, GovernanceError.None));
        (result.Sites[1].NoOwner, result.Sites[1].Overdue, result.Sites[1].Errors).ShouldBe((1, 0, GovernanceError.HomePageNoOwner));
    }

    [Fact]
    public void The_top_sections_and_owners_are_the_ten_with_most_pages_with_any_finding_ties_by_name()
    {
        // Twelve sections under the home page; section i holds i overdue pages, owned by owner 1 or 2 alternately.
        var nodes = new List<GovernanceNode> { Page(0, null, Owner("1"), lastReviewed: Today, name: "Home") };
        var next = 100;
        for (var section = 1; section <= 12; section++)
        {
            nodes.Add(Page(section, 0, section % 2 == 0 ? Owner("2") : Owner("1"), lastReviewed: Today, name: $"Section {section:00}"));
            for (var page = 0; page < section; page++)
            {
                nodes.Add(Page(next++, section, lastReviewed: Today.AddYears(-2)));
            }
        }

        // Two more sections tie on three pages with "Section 03", and one of them has a page with two findings, counted once.
        nodes.Add(Page(13, 0, Owner("1"), lastReviewed: Today, name: "Section 00b"));
        nodes.AddRange(Enumerable.Range(0, 3).Select(_ => Page(next++, 13, lastReviewed: Today.AddYears(-2))));
        nodes.Add(Page(14, 0, Owner("1"), lastReviewed: Today, name: "section 00a"));
        nodes.AddRange(Enumerable.Range(0, 2).Select(_ => Page(next++, 14, lastReviewed: Today.AddYears(-2))));
        nodes.Add(Page(next++, 14, Owner("3"), lastReviewed: Today.AddYears(-2)));

        var site = Evaluate([.. nodes]).Sites.Single();

        site.TopSections.ShouldBe(
        [
            new RankedName("Section 12", 12),
            new RankedName("Section 11", 11),
            new RankedName("Section 10", 10),
            new RankedName("Section 09", 9),
            new RankedName("Section 08", 8),
            new RankedName("Section 07", 7),
            new RankedName("Section 06", 6),
            new RankedName("Section 05", 5),
            new RankedName("Section 04", 4),
            new RankedName("section 00a", 3),
        ]);

        // Owner 1 has the odd sections (1+3+5+7+9+11 = 36) plus 3 + 2 more; owner 2 the even ones (2+4+...+12 = 42).
        // The page whose owner is disabled is counted as no owner, not under anyone's name.
        site.TopOwners.ShouldBe([new RankedName("Bo Example", 42), new RankedName("Ada Example", 41)]);
        site.NoOwner.ShouldBe(1);
    }

    [Fact]
    public void Owners_with_the_same_name_are_ranked_apart_and_never_by_email()
    {
        var owners = new Dictionary<OwnerId, Owner>
        {
            [Owner("1")] = new Owner(Owner("1"), "Sam", active: true),
            [Owner("2")] = new Owner(Owner("2"), "Sam", active: true),
            [Owner("4")] = new Owner(Owner("4"), "di@example.test", active: true),
        };

        var site = GovernanceEvaluation.Evaluate(
            [
                Page(0, null, Owner("1"), lastReviewed: Today.AddYears(-2)),
                Page(1, 0, Owner("2"), lastReviewed: Today.AddYears(-2)),
                Page(2, 0, Owner("2"), lastReviewed: Today.AddYears(-2)),
                Page(3, 0, Owner("4"), lastReviewed: Today.AddYears(-2)),
            ],
            owners,
            Start,
            Today).Sites.Single();

        site.TopOwners.ShouldBe([new RankedName("Sam", 2), new RankedName("Sam", 1), new RankedName("User 4", 1)]);
    }

    [Fact]
    public void Names_that_differ_only_in_case_are_ranked_in_a_fixed_order()
    {
        var site = Evaluate(
            Page(0, null, Owner("1"), lastReviewed: Today, name: "Home"),
            Page(1, 0, lastReviewed: Today.AddYears(-2), name: "alpha"),
            Page(2, 0, lastReviewed: Today.AddYears(-2), name: "Alpha")).Sites.Single();

        site.TopSections.ShouldBe([new RankedName("Alpha", 1), new RankedName("alpha", 1)]);
    }

    [Fact]
    public void No_owner_lookup_is_refused() =>
        Should.Throw<ArgumentNullException>(() => GovernanceEvaluation.Evaluate([], null!, Start, Today));

    [Fact]
    public void The_top_lists_never_name_more_than_ten() =>
        Forest.Sample(nodes =>
        {
            foreach (var site in GovernanceEvaluation.Evaluate(nodes, Owners, Start, Today).Sites)
            {
                site.TopSections.Count.ShouldBeLessThanOrEqualTo(10);
                site.TopOwners.Count.ShouldBeLessThanOrEqualTo(10);
                site.TopSections.ShouldAllBe(entry => entry.Pages > 0);
                site.TopOwners.ShouldAllBe(entry => entry.Pages > 0 && !entry.Name.Contains('@'));
            }
        });

    [Fact]
    public void Counts_add_up_to_the_rows_of_each_site() =>
        Forest.Sample(nodes =>
        {
            var result = GovernanceEvaluation.Evaluate(nodes, Owners, Start, Today);

            result.Sites.Sum(site => site.Pages).ShouldBe(result.Rows.Count);
            foreach (var site in result.Sites)
            {
                var rows = result.Rows.Where(row => row.Site == site.Site).ToList();
                site.Pages.ShouldBe(rows.Count);
                site.NoOwner.ShouldBe(rows.Count(row => row.Findings.HasFlag(Finding.NoOwner)));
                site.Overdue.ShouldBe(rows.Count(row => row.Findings.HasFlag(Finding.Overdue)));
                site.DueSoon.ShouldBe(rows.Count(row => row.Findings.HasFlag(Finding.DueSoon)));

                // State is pinned by the examples above; here only its two one-way consequences.
                if (site.State == SiteState.Success)
                {
                    rows.ShouldNotBeEmpty();
                    rows.ShouldAllBe(row => row.Findings == Finding.None);
                    site.Errors.ShouldBe(GovernanceError.None);
                }

                if (rows.Count == 0)
                {
                    site.State.ShouldBe(SiteState.NothingToCheck);
                }
            }
        });

    [Fact]
    public void No_owner_name_in_a_row_or_summary_holds_an_at_sign() =>
        // Owners named anything at all, emails included: the rows and summaries name them without an '@' (FR-017).
        Gen.Select(Forest, Gen.String.Array[OwnerIds.Length], Gen.Bool.Array[OwnerIds.Length]).Sample((nodes, names, active) =>
        {
            var owners = OwnerIds.Select((id, i) => new Owner(id, i % 2 == 0 ? $"{names[i]}@example.test" : names[i], active[i])).ToDictionary(owner => owner.Id);
            var result = GovernanceEvaluation.Evaluate(nodes, owners, Start, Today);

            result.Rows.ShouldAllBe(row => row.Owner == null || !row.Owner.DisplayName.Contains('@'));
            result.Sites.SelectMany(site => site.TopOwners).ShouldAllBe(entry => !entry.Name.Contains('@'));
        });

    [Fact]
    public void Every_page_has_a_due_date_once_the_start_date_is_set() =>
        // The old "no review date" finding is gone: a page always has a due date once the start date is set.
        Forest.Sample(nodes => GovernanceEvaluation.Evaluate(nodes, Owners, Start, Today).Rows.ShouldAllBe(row => row.Due != null));

    private static GovernanceResult Evaluate(params GovernanceNode[] nodes) => GovernanceEvaluation.Evaluate(nodes, Owners, Start, Today);
}
