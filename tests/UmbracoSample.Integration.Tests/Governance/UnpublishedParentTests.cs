using Shouldly;
using static UmbracoSample.Integration.Tests.Governance.GovernanceSession;

namespace UmbracoSample.Integration.Tests.Governance;

/// <summary>
/// Research R3: unpublishing a section leaves its children marked published but unreachable, and the published cache
/// never returns them, so they leave the counts; publishing the section again brings them back.
/// </summary>
[Trait("Category", "Integration")]
[Collection(GovernanceSequence.Name)]
public sealed class UnpublishedParentTests(SiteFixture site)
{
    private static readonly CancellationToken Cancel = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Pages_under_an_unpublished_section_leave_the_counts_and_come_back_when_it_is_published()
    {
        using var session = await SignInAsync(site.Web, site, Cancel);
        var before = await session.SummaryAsync(Seeded.Site, Cancel);
        before.Sections["Careers"].ShouldBe(Seeded.CareersPages, "the seeded Careers section names an owner whose account does not exist");

        try
        {
            await session.UnpublishAsync(Seeded.Careers, Cancel);
            var unpublished = await session.SummaryAsync(Seeded.Site, Cancel);

            unpublished.NoOwner.ShouldBe(before.NoOwner - Seeded.CareersPages);
            unpublished.Sections.ShouldNotContainKey("Careers");
        }
        finally
        {
            await session.PublishAsync(Seeded.Careers, Cancel);
        }

        var republished = await session.SummaryAsync(Seeded.Site, Cancel);
        republished.NoOwner.ShouldBe(before.NoOwner);
        republished.Sections["Careers"].ShouldBe(Seeded.CareersPages);
    }
}
