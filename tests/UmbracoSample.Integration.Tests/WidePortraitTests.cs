using AngleSharp.Dom;
using Shouldly;
using UmbracoSample.Integration.Tests.Governance;
using static UmbracoSample.Integration.Tests.Governance.GovernanceSession;

namespace UmbracoSample.Integration.Tests;

/// <summary>
/// A portrait whose file is wider than the 480 px request offers the browser a smaller width on the person card and the
/// person page (docs/components/people.md). Every seeded portrait is 240 px wide and offers none, so this test makes its
/// own person, whose photo is the seeded 1200 px image, and a leadership page that shows them, as an editor would.
/// Both are published and count in the governance summary while they exist, so the test runs in the governance
/// collection, one at a time with the tests that read its counts, and moves both to the recycle bin.
/// </summary>
[Trait("Category", "Integration")]
[Collection(GovernanceSequence.Name)]
public sealed class WidePortraitTests(SiteFixture site)
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    // Seeded media (src/UmbracoSample.Flagship/uSync/v17/Media): "Fixture image with alt text", hero-with-alt.png, 1200 px wide.
    private static readonly Guid WideImage = Guid.Parse("24d064ce-7638-41a1-afc4-b4d1e35a5210");

    // The shared schema (src/UmbracoSample.Schema/uSync/Root).
    private static readonly Guid PersonType = Guid.Parse("6ebff0f4-175d-495d-8e16-e43526051ec0");
    private static readonly Guid PersonTemplate = Guid.Parse("5d00dabe-cdc2-4c02-8443-0839a66756fc");
    private static readonly Guid LeadershipType = Guid.Parse("e105cbe8-06e1-485e-a339-c33272ae9179");
    private static readonly Guid LeadershipTemplate = Guid.Parse("2bacd4cc-ae8c-4f22-a8c3-4301104e6f6f");
    private static readonly Guid PeopleGroupType = Guid.Parse("a6a979c6-90b4-497d-8b1c-0298e645918a");

    [Fact]
    public async Task A_portrait_wider_than_its_request_offers_the_smaller_width_on_the_card_and_the_page()
    {
        using var session = await SignInAsync(site.Web, site, Cancel);
        var personName = Unique("Wide portrait person");
        var leadershipName = Unique("Wide portrait leadership");
        var person = await session.CreateAsync(PersonType, PersonTemplate, Seeded.People, personName, new Dictionary<string, object?>
        {
            ["jobTitle"] = "Synthetic role",
            ["shortBio"] = "A synthetic person made by a test.",
            ["photo"] = new[] { new MediaPick(Guid.NewGuid(), WideImage, "Image", []) },
        }, Cancel);
        Guid? leadership = null;
        try
        {
            leadership = await session.CreateAsync(LeadershipType, LeadershipTemplate, Seeded.Home, leadershipName, new Dictionary<string, object?>
            {
                ["groups"] = Groups(Guid.NewGuid(), person),
            }, Cancel);

            var page = (await MainOnceItAnswersAsync($"/people/{Slug(personName)}/")).One("img.c-person__photo");
            ShouldOfferTheSmallerWidth(page, "12rem");

            var card = (await MainOnceItAnswersAsync($"/{Slug(leadershipName)}/")).All("img.c-person-card__photo").ShouldHaveSingleItem();
            ShouldOfferTheSmallerWidth(card, "(min-width: 76rem) 18rem, (min-width: 34rem) 50vw, 100vw");
        }
        finally
        {
            if (leadership is { } key)
            {
                await session.TrashAsync(key, Cancel);
            }

            await session.TrashAsync(person, Cancel);
        }
    }

    /// <summary>
    /// The photo is requested at 480 px, below the file's 1200, so it offers 400 and 480, each its own signed crop URL,
    /// with the sizes of its view; its src asks for 480, and its size is 480 by 270, the 16:9 file's ratio.
    /// </summary>
    private static void ShouldOfferTheSmallerWidth(IElement image, string sizes)
    {
        ContentComponentFixtureTests.SrcSetWidths(image).ShouldBe([400, 480], image.OuterHtml);
        image.GetAttribute("sizes").ShouldBe(sizes);
        ContentComponentFixtureTests.RequestedWidth(image.GetAttribute("src")).ShouldBe(480);
        image.GetAttribute("width").ShouldBe("480");
        image.GetAttribute("height").ShouldBe("270");
    }

    private static string Slug(string name) => name.ToLowerInvariant().Replace(' ', '-');

    /// <summary>A page published a moment ago, once the site serves it: a bounded wait on the cache, not a sleep (ES-043).</summary>
    private async Task<IElement> MainOnceItAnswersAsync(string path)
    {
        var deadline = DateTimeOffset.UtcNow + TimeSpan.FromSeconds(30);
        while (true)
        {
            using var response = await site.Web.GetAsync(path, Cancel);
            if (response.IsSuccessStatusCode || DateTimeOffset.UtcNow > deadline)
            {
                response.EnsureSuccessStatusCode();
                return RenderedPage.MainOf(await response.Content.ReadAsStringAsync(Cancel));
            }

            await Task.Delay(TimeSpan.FromMilliseconds(250), Cancel);
        }
    }

    /// <summary>
    /// A leadership page's Block List value holding one group with this one person, as the back office saves it: the
    /// people picker's editor value is a list of entity references.
    /// </summary>
    private static object Groups(Guid block, Guid person) => new
    {
        contentData = new[]
        {
            new
            {
                contentTypeKey = PeopleGroupType,
                key = block,
                values = new[]
                {
                    new DocumentValue("label", "Wide portraits"),
                    new DocumentValue("people", new[] { new EntityReference("document", person) }),
                },
            },
        },
        settingsData = Array.Empty<object>(),
        expose = new[] { new BlockExpose(block) },
        layout = new Dictionary<string, object>
        {
            ["Umbraco.BlockList"] = new[] { new { contentKey = block } },
        },
    };

    /// <summary>One picked item in a multi-node tree picker's editor value.</summary>
    private sealed record EntityReference(string Type, Guid Unique);
}
