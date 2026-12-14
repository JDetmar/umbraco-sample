using Shouldly;
using static UmbracoSample.Integration.Tests.Governance.GovernanceSession;

namespace UmbracoSample.Integration.Tests.Governance;

/// <summary>
/// Spec US1 scenarios 1 to 6, 8 and 9 (FR-002 to FR-006), through the governance summary on the flagship host. Each test
/// builds its own section under the home page, with pages last reviewed long ago so every one has a finding and is ranked
/// under its effective owner, and removes it afterwards.
/// </summary>
[Trait("Category", "Integration")]
[Collection(GovernanceSequence.Name)]
public sealed class InheritanceTests(SiteFixture site)
{
    private static readonly CancellationToken Cancel = TestContext.Current.CancellationToken;

    /// <summary>A year and a day ago: overdue on the default 12-month cycle, so the page is ranked under its owner.</summary>
    private static readonly object LongAgo = Date(Today.AddYears(-1).AddDays(-1));

    [Fact]
    public async Task A_section_s_owner_applies_to_its_pages_and_a_page_s_own_owner_passes_down()
    {
        using var session = await SignInAsync(site.Web, site, Cancel);
        var sectionOwner = Unique("Section owner");
        var childOwner = Unique("Child owner");
        var a = await session.CreateEditorAsync(sectionOwner, Cancel);
        var b = await session.CreateEditorAsync(childOwner, Cancel);
        var section = await session.CreatePageAsync(Seeded.Home, Unique("Section"), new Dictionary<string, object?> { ["contentOwner"] = a.ToString(), ["lastReviewed"] = LongAgo }, Cancel);
        try
        {
            await session.CreatePageAsync(section, "Inherits", Reviewed(LongAgo), Cancel);
            var child = await session.CreatePageAsync(section, "Own owner", new Dictionary<string, object?> { ["contentOwner"] = b.ToString(), ["lastReviewed"] = LongAgo }, Cancel);
            await session.CreatePageAsync(child, "Inherits the child's", Reviewed(LongAgo), Cancel);

            var summary = await session.SummaryAsync(Seeded.Site, Cancel);

            summary.Owners[sectionOwner].ShouldBe(2, "the section and the page that sets no owner");
            summary.Owners[childOwner].ShouldBe(2, "the page that sets its own owner and the page beneath it");
        }
        finally
        {
            await session.TrashAsync(section, Cancel);
        }
    }

    [Fact]
    public async Task A_page_with_no_cycle_anywhere_on_its_path_uses_twelve_months_and_has_no_finding()
    {
        using var session = await SignInAsync(site.Web, site, Cancel);
        var owner = Unique("Owner");
        var a = await session.CreateEditorAsync(owner, Cancel);
        var section = await session.CreatePageAsync(Seeded.Home, Unique("Section"), new Dictionary<string, object?> { ["contentOwner"] = a.ToString(), ["lastReviewed"] = LongAgo }, Cancel);
        try
        {
            // Seven months ago: current on the 12-month default, overdue on any shorter cycle.
            await session.CreatePageAsync(section, "Reviewed seven months ago", Reviewed(Date(Today.AddMonths(-7))), Cancel);

            (await session.SummaryAsync(Seeded.Site, Cancel)).Owners[owner].ShouldBe(1, "only the section, reviewed a year and a day ago");
        }
        finally
        {
            await session.TrashAsync(section, Cancel);
        }
    }

    [Fact]
    public async Task A_disabled_owner_leaves_its_pages_with_no_owner_and_nothing_falls_back()
    {
        using var session = await SignInAsync(site.Web, site, Cancel);
        var owner = Unique("Owner");
        var a = await session.CreateEditorAsync(owner, Cancel);
        var section = await session.CreatePageAsync(Seeded.Home, Unique("Section"), new Dictionary<string, object?> { ["contentOwner"] = a.ToString(), ["lastReviewed"] = LongAgo }, Cancel);
        try
        {
            await session.CreatePageAsync(section, "Inherits", Reviewed(LongAgo), Cancel);
            var before = await session.SummaryAsync(Seeded.Site, Cancel);

            await session.DisableAsync(a, Cancel);
            var after = await session.SummaryAsync(Seeded.Site, Cancel);

            after.NoOwner.ShouldBe(before.NoOwner + 2);
            after.Owners.ShouldNotContainKey(owner);
            after.Owners.GetValueOrDefault("Local Admin").ShouldBe(before.Owners.GetValueOrDefault("Local Admin"), "the home page's owner does not take over (FR-005)");
        }
        finally
        {
            await session.EnableAsync(a, Cancel);
            await session.TrashAsync(section, Cancel);
        }
    }

    [Fact]
    public async Task A_moved_page_takes_its_new_section_s_owner()
    {
        using var session = await SignInAsync(site.Web, site, Cancel);
        var first = Unique("First owner");
        var second = Unique("Second owner");
        var a = await session.CreateEditorAsync(first, Cancel);
        var b = await session.CreateEditorAsync(second, Cancel);
        var from = await session.CreatePageAsync(Seeded.Home, Unique("From"), new Dictionary<string, object?> { ["contentOwner"] = a.ToString(), ["lastReviewed"] = LongAgo }, Cancel);
        var to = await session.CreatePageAsync(Seeded.Home, Unique("To"), new Dictionary<string, object?> { ["contentOwner"] = b.ToString(), ["lastReviewed"] = LongAgo }, Cancel);
        try
        {
            var page = await session.CreatePageAsync(from, "Moves", Reviewed(LongAgo), Cancel);

            await session.MoveAsync(page, to, Cancel);
            var summary = await session.SummaryAsync(Seeded.Site, Cancel);

            summary.Owners[first].ShouldBe(1);
            summary.Owners[second].ShouldBe(2);
        }
        finally
        {
            await session.TrashAsync(from, Cancel);
            await session.TrashAsync(to, Cancel);
        }
    }

    [Fact]
    public async Task The_people_folder_s_owner_applies_to_person_pages_and_the_folder_is_their_section()
    {
        using var session = await SignInAsync(site.Web, site, Cancel);
        var seededOwner = await session.ValueAsync(Seeded.People, "contentOwner", Cancel);
        var owner = Unique("People owner");
        var a = await session.CreateEditorAsync(owner, Cancel);
        try
        {
            await session.SetAsync(Seeded.People, new Dictionary<string, object?> { ["contentOwner"] = a.ToString() }, Cancel);
            var before = await session.SummaryAsync(Seeded.Site, Cancel);

            // Disabling the folder's owner leaves every person page with no owner, whatever its due date.
            await session.DisableAsync(a, Cancel);
            var after = await session.SummaryAsync(Seeded.Site, Cancel);

            after.NoOwner.ShouldBe(before.NoOwner + Seeded.PersonPages);
            after.Sections["People"].ShouldBe(Seeded.PersonPages);
        }
        finally
        {
            await session.EnableAsync(a, Cancel);
            await session.SetAsync(Seeded.People, new Dictionary<string, object?> { ["contentOwner"] = seededOwner?.ToString() }, Cancel);
        }
    }

    [Fact]
    public async Task A_home_page_without_an_owner_is_an_error_and_its_pages_count_as_ownerless()
    {
        using var session = await SignInAsync(site.Web, site, Cancel);
        var seededOwner = await session.ValueAsync(Seeded.Home, "contentOwner", Cancel);
        var before = await session.SummaryAsync(Seeded.Site, Cancel);
        try
        {
            await session.SetAsync(Seeded.Home, new Dictionary<string, object?> { ["contentOwner"] = null }, Cancel);
            var after = await session.SummaryAsync(Seeded.Site, Cancel);

            after.Errors.ShouldContain(error => error.Contains("the home page has no active owner", StringComparison.Ordinal));
            after.NoOwner.ShouldBeGreaterThan(before.NoOwner, "every page that inherits from the home page now has no owner");
            after.Owners.GetValueOrDefault("Local Admin").ShouldBeLessThanOrEqualTo(Seeded.PersonPages, "only the person pages keep an owner, through People's own");
        }
        finally
        {
            await session.SetAsync(Seeded.Home, new Dictionary<string, object?> { ["contentOwner"] = seededOwner?.ToString() }, Cancel);
        }

        (await session.SummaryAsync(Seeded.Site, Cancel)).Errors.ShouldBeEmpty();
    }

    // FR-007: the retired field stays in the schema until it is removed, and nothing reads it. A page reviewed recently
    // keeps no finding however old its reviewDate is.
    [Fact]
    public async Task An_old_review_date_plays_no_part()
    {
        using var session = await SignInAsync(site.Web, site, Cancel);
        var owner = Unique("Owner");
        var a = await session.CreateEditorAsync(owner, Cancel);
        var section = await session.CreatePageAsync(Seeded.Home, Unique("Section"), new Dictionary<string, object?> { ["contentOwner"] = a.ToString(), ["lastReviewed"] = LongAgo }, Cancel);
        try
        {
            await session.CreatePageAsync(section, "Old review date", new Dictionary<string, object?>
            {
                ["lastReviewed"] = Date(Today.AddMonths(-1)),
                ["reviewDate"] = "2020-01-01 00:00:00",
            }, Cancel);

            (await session.SummaryAsync(Seeded.Site, Cancel)).Owners[owner].ShouldBe(1, "only the section");
        }
        finally
        {
            await session.TrashAsync(section, Cancel);
        }
    }

    private static Dictionary<string, object?> Reviewed(object date) => new() { ["lastReviewed"] = date };
}
