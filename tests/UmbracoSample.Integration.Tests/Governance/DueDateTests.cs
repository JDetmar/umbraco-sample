using Shouldly;
using static UmbracoSample.Integration.Tests.Governance.GovernanceSession;

namespace UmbracoSample.Integration.Tests.Governance;

/// <summary>
/// Spec US2 scenarios 1, 3, 4, 5 and 6 (FR-008 to FR-013), through the summary on the flagship host. The pages are the
/// test's own, with last-reviewed dates relative to today, so the result does not depend on the day the stack runs. Exact
/// day boundaries, the anchor for pages created before governance started, and the spread of first due dates are proven
/// with a fixed clock in the domain tests (DueDateTests, SiteSummaryTests), because the hosts run out of process (ES-003).
/// </summary>
[Trait("Category", "Integration")]
[Collection(GovernanceSequence.Name)]
public sealed class DueDateTests(SiteFixture site)
{
    private static readonly CancellationToken Cancel = TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_reviewed_page_is_due_one_cycle_after_its_review_and_reviewing_it_again_clears_its_finding()
    {
        using var session = await SignInAsync(site.Web, site, Cancel);
        var owner = Unique("Owner");
        var a = await session.CreateEditorAsync(owner, Cancel);
        var section = await session.CreatePageAsync(Seeded.Home, Unique("Section"), new Dictionary<string, object?>
        {
            ["contentOwner"] = a.ToString(),
            ["lastReviewed"] = Date(Today.AddMonths(-1)),
        }, Cancel);
        try
        {
            var before = await session.SummaryAsync(Seeded.Site, Cancel);

            // On the default 12-month cycle: a year and a day ago is overdue; eleven months and a week ago is due in about
            // three weeks; a month ago is neither.
            var overdue = await session.CreatePageAsync(section, "Overdue", Reviewed(Today.AddYears(-1).AddDays(-1)), Cancel);
            await session.CreatePageAsync(section, "Due soon", Reviewed(Today.AddMonths(-11).AddDays(-7)), Cancel);
            await session.CreatePageAsync(section, "Current", Reviewed(Today.AddMonths(-1)), Cancel);
            var after = await session.SummaryAsync(Seeded.Site, Cancel);

            after.Overdue.ShouldBe(before.Overdue + 1);
            after.DueSoon.ShouldBe(before.DueSoon + 1);
            after.Owners[owner].ShouldBe(2);

            // FR-012: the owner reviews the page, sets Last reviewed to today and publishes it.
            await session.SetAsync(overdue, Reviewed(Today), Cancel);
            var reviewed = await session.SummaryAsync(Seeded.Site, Cancel);

            reviewed.Overdue.ShouldBe(before.Overdue);
            reviewed.Owners[owner].ShouldBe(1, "only the page due soon");
        }
        finally
        {
            await session.TrashAsync(section, Cancel);
        }
    }

    [Fact]
    public async Task A_section_s_cycle_applies_to_its_pages()
    {
        using var session = await SignInAsync(site.Web, site, Cancel);
        var owner = Unique("Owner");
        var a = await session.CreateEditorAsync(owner, Cancel);
        var section = await session.CreatePageAsync(Seeded.Home, Unique("Section"), new Dictionary<string, object?>
        {
            ["contentOwner"] = a.ToString(),
            ["reviewCycle"] = Cycle(3),
            ["lastReviewed"] = Date(Today.AddDays(-1)),
        }, Cancel);
        try
        {
            // Four months ago: overdue on the section's 3-month cycle, current on the 12-month default.
            await session.CreatePageAsync(section, "Inherits three months", Reviewed(Today.AddMonths(-4)), Cancel);
            await session.CreatePageAsync(section, "Sets twelve months", new Dictionary<string, object?>
            {
                ["reviewCycle"] = Cycle(12),
                ["lastReviewed"] = Date(Today.AddMonths(-4)),
            }, Cancel);

            (await session.SummaryAsync(Seeded.Site, Cancel)).Owners[owner].ShouldBe(1);
        }
        finally
        {
            await session.TrashAsync(section, Cancel);
        }
    }

    [Fact]
    public async Task Two_runs_over_the_same_site_give_the_same_findings()
    {
        using var session = await SignInAsync(site.Web, site, Cancel);

        var first = await session.SummaryAsync(Cancel);
        var second = await session.SummaryAsync(Cancel);

        second.Values.SelectMany(summary => summary.Messages).ShouldBe(first.Values.SelectMany(summary => summary.Messages));
    }

    private static Dictionary<string, object?> Reviewed(DateOnly date) => new() { ["lastReviewed"] = Date(date) };
}
