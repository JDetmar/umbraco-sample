using Shouldly;
using static UmbracoSample.Integration.Tests.Governance.GovernanceSession;

namespace UmbracoSample.Integration.Tests.Governance;

/// <summary>
/// SC-003: an owner finds every page that is theirs, directly or by inheritance, in one download and one filter on the
/// Owner column. The expected pages come from the tree each test builds or the seeded state, never from the list itself.
/// </summary>
[Trait("Category", "Integration")]
[Collection(GovernanceSequence.Name)]
public sealed class ExportFilterTests(SiteFixture site)
{
    private static readonly CancellationToken Cancel = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Filtering_by_a_section_owner_gives_the_section_and_every_page_under_it_that_sets_no_owner_of_its_own()
    {
        using var admin = await SignInAsync(site.Web, site, Cancel);
        var sectionOwnerName = Unique("Section owner");
        var pageOwnerName = Unique("Page owner");
        var sectionOwner = await admin.CreateEditorAsync(sectionOwnerName, Cancel);
        var pageOwner = await admin.CreateEditorAsync(pageOwnerName, Cancel);
        var sectionName = Unique("Owned section");
        var section = await admin.CreateSectionAsync(sectionName, new Dictionary<string, object?> { ["contentOwner"] = sectionOwner.ToString() }, Cancel);
        try
        {
            var inherited = new[] { Unique("Inherits A"), Unique("Inherits B") };
            foreach (var page in inherited)
            {
                await admin.CreatePageAsync(section, page, new Dictionary<string, object?>(), Cancel);
            }

            var ownPage = Unique("Own owner");
            await admin.CreatePageAsync(section, ownPage, new Dictionary<string, object?> { ["contentOwner"] = pageOwner.ToString() }, Cancel);

            var rows = (await GovernanceList.DownloadAsync(site.Web, admin.BackOffice.ExposedCookie, null, Cancel)).Rows;

            var sectionOwners = rows.Where(row => row["Owner"] == sectionOwnerName).ToList();
            sectionOwners.Select(row => row["Page"]).ShouldBe([sectionName, .. inherited], ignoreOrder: true);
            sectionOwners.ShouldAllBe(row => row["Owner set on"] == sectionName);

            var pageOwners = rows.Where(row => row["Owner"] == pageOwnerName).ShouldHaveSingleItem();
            pageOwners["Page"].ShouldBe(ownPage);
            pageOwners["Owner set on"].ShouldBe(ownPage);
            pageOwners["Section"].ShouldBe(sectionName);
        }
        finally
        {
            await admin.TrashAsync(section, Cancel);
            await admin.DisableAsync(sectionOwner, Cancel);
            await admin.DisableAsync(pageOwner, Cancel);
        }
    }

    [Fact]
    public async Task Filtering_the_seeded_site_by_its_administrator_gives_every_page_outside_careers()
    {
        // Seeded: the home page and People name the administrator; Careers names an account that does not exist.
        using var admin = await SignInAsync(site.Web, site, Cancel);

        var rows = (await GovernanceList.DownloadAsync(site.Web, admin.BackOffice.ExposedCookie, null, Cancel)).Rows;

        rows.Count.ShouldBe(Seeded.PublishedPages);
        rows.Count(row => row["Owner"] == Seeded.AdminName).ShouldBe(Seeded.PublishedPages - Seeded.CareersPages);
        rows.Where(row => row["Owner"] == Seeded.AdminName).Select(row => row["Page"])
            .ShouldBe(rows.Where(row => row["Section"] != "Careers").Select(row => row["Page"]));
        rows.Count(row => row["Section"] == "Careers").ShouldBe(Seeded.CareersPages);
    }
}
