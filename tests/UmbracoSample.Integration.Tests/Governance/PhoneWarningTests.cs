using System.Net;
using System.Text.Json.Nodes;
using Shouldly;
using static UmbracoSample.Integration.Tests.Governance.GovernanceSession;

namespace UmbracoSample.Integration.Tests.Governance;

/// <summary>
/// Issue 250 (docs/components/contact-panel.md): publishing a page with a phone number the site leaves off succeeds, and
/// the response carries one warning in <c>Umb-Notifications</c> that names the page and quotes the number as written,
/// for a contact panel, a contact directory's card, a person and an office. An empty field, or a number that links, gives
/// none, and so does a page re-published only because its section was, which still comes back. The site's logs never hold
/// the number. The test pages are published and count in the
/// governance summary while they exist, so the tests run in the governance collection and move them to the recycle bin.
/// </summary>
[Trait("Category", "Integration")]
[Collection(GovernanceSequence.Name)]
public sealed class PhoneWarningTests(SiteFixture site)
{
    private static readonly CancellationToken Cancel = TestContext.Current.CancellationToken;

    // The shared schema (src/UmbracoSample.Schema/uSync/Root).
    private static readonly Guid ContactPanelType = Guid.Parse("ebfa9776-0f49-4188-a5cc-61ee75bb1bbe");
    private static readonly Guid ContactDirectoryType = Guid.Parse("3f647284-2f26-4200-a924-768a7d9c9a21");
    private static readonly Guid ContactGroupType = Guid.Parse("3e1c691d-26f3-42e4-8fed-e3cbf28302ae");
    private static readonly Guid ContactCardType = Guid.Parse("126c5a9e-871c-4257-a96e-4c54130c213e");
    private static readonly Guid PersonType = Guid.Parse("6ebff0f4-175d-495d-8e16-e43526051ec0");
    private static readonly Guid PersonTemplate = Guid.Parse("5d00dabe-cdc2-4c02-8443-0839a66756fc");
    private static readonly Guid OfficeType = Guid.Parse("e9471fd2-491f-4366-92b5-823ded61c56a");
    private static readonly Guid OfficeTemplate = Guid.Parse("ddbae8f6-f327-4b6b-9187-9b280ba39d0e");

    // The sample site's office finder (src/UmbracoSample.Flagship/uSync/v17/Content/sample-offices.config).
    private static readonly Guid Offices = Guid.Parse("c29aa77c-df2f-5f38-99c3-cf4af2e5d484");

    [Fact]
    public async Task A_contact_panel_and_a_directory_card_with_refused_numbers_give_one_warning_publish_and_are_not_logged()
    {
        using var session = await SignInAsync(site.Web, site, Cancel);
        var name = Unique("Refused contact numbers");
        var key = Guid.NewGuid();

        // A synthetic number no other test writes, so its absence from the logs is this publish's.
        var marker = $"Call {Guid.NewGuid().ToString("N")[..16]}";
        await using var siteLogs = new SiteLogs(site);
        try
        {
            // The card has a name because the schema requires one; a card without a name is the fast tests' case.
            var blocks = Blocks(
                Block(ContactPanelType, ("heading", "Talk to us"), ("contactName", "Ada Example"), ("contactPhone", " Phone: 202 555 0132")),
                Directory(Block(ContactCardType, ("name", "Grace Example"), ("phone", marker))));
            using (var created = await session.BackOffice.SendAsync(HttpMethod.Post, "/document/create-and-publish", ContentPage(key, Seeded.Home, name, blocks), Cancel))
            {
                created.StatusCode.ShouldBe(HttpStatusCode.Created);
                var warning = Warnings(created).ShouldHaveSingleItem();
                warning.ShouldContain($"on {name}");
                warning.ShouldContain("\" Phone: 202 555 0132\"");
                warning.ShouldContain($"\"{marker}\"");
            }

            // The governance list logs a line when it is sent, with the request's trace ID. Once this request's line,
            // written after the publish, is captured, anything the publish logged is captured too. The trace ID is new,
            // so a replayed line from an earlier download cannot end the wait.
            var traceId = Guid.NewGuid().ToString("N");
            var rows = (await GovernanceList.DownloadAsync(site.Web, session.BackOffice.ExposedCookie, null, $"00-{traceId}-{Guid.NewGuid().ToString("N")[..16]}-01", Cancel)).Rows;
            rows.ShouldContain(row => row["Page"] == name);
            await siteLogs.UntilLineAsync(
                line => line.Contains("Governance list sent:", StringComparison.Ordinal) && line.Contains(traceId, StringComparison.Ordinal),
                $"the governance list's line for trace {traceId}");
            siteLogs.Text.ShouldNotContain(marker, Case.Sensitive, "the site's logs never hold the number");
        }
        finally
        {
            await session.TrashAsync(key, Cancel);
        }
    }

    [Theory]
    [InlineData("person")]
    [InlineData("office")]
    public async Task A_person_or_an_office_with_a_refused_number_gives_one_warning_and_publishes(string type)
    {
        using var session = await SignInAsync(site.Web, site, Cancel);
        var name = Unique($"Refused {type} number");
        var key = Guid.NewGuid();
        try
        {
            using var created = await session.BackOffice.SendAsync(HttpMethod.Post, "/document/create-and-publish", Page(type, key, name, "Phone: 202 555 0132"), Cancel);

            created.StatusCode.ShouldBe(HttpStatusCode.Created);
            Warnings(created).ShouldHaveSingleItem().ShouldBe(
                $"The phone number \"Phone: 202 555 0132\" on {name} is left off the page because it cannot be dialled. The page is published. "
                + "Enter the number alone, with at most one extension, such as 202 555 0132 ext. 2.");
        }
        finally
        {
            await session.TrashAsync(key, Cancel);
        }
    }

    [Fact]
    public async Task An_empty_field_and_numbers_that_link_give_no_warning()
    {
        using var session = await SignInAsync(site.Web, site, Cancel);
        var page = Guid.NewGuid();
        var person = Guid.NewGuid();
        try
        {
            var blocks = Blocks(
                Block(ContactPanelType, ("heading", "Talk to us"), ("contactName", "Ada Example"), ("contactPhone", "")),
                Directory(Block(ContactCardType, ("name", "Grace Example"), ("phone", "202 555 0132 ext. 2"))));
            using (var created = await session.BackOffice.SendAsync(HttpMethod.Post, "/document/create-and-publish", ContentPage(page, Seeded.Home, Unique("Dialable contacts"), blocks), Cancel))
            {
                created.StatusCode.ShouldBe(HttpStatusCode.Created);
                Warnings(created).ShouldBeEmpty();
            }

            using var published = await session.BackOffice.SendAsync(HttpMethod.Post, "/document/create-and-publish", Page("person", person, Unique("Dialable person"), "202 555 0132"), Cancel);
            published.StatusCode.ShouldBe(HttpStatusCode.Created);
            Warnings(published).ShouldBeEmpty();
        }
        finally
        {
            await session.TrashAsync(page, Cancel);
            await session.TrashAsync(person, Cancel);
        }
    }

    [Fact]
    public async Task A_page_re_published_because_its_section_was_gives_no_warning()
    {
        using var session = await SignInAsync(site.Web, site, Cancel);
        var section = await session.CreateSectionAsync(Unique("Phone section"), new Dictionary<string, object?>(), Cancel);
        try
        {
            var child = Guid.NewGuid();
            var childName = Unique("Refused child");
            var blocks = Blocks(Block(ContactPanelType, ("heading", "Talk to us"), ("contactName", "Ada Example"), ("contactPhone", "Phone: 202 555 0132")));
            using (var created = await session.BackOffice.SendAsync(HttpMethod.Post, "/document/create-and-publish", ContentPage(child, section, childName, blocks), Cancel))
            {
                created.StatusCode.ShouldBe(HttpStatusCode.Created);
                Warnings(created).ShouldHaveSingleItem("the child itself was published");
            }

            await session.UnpublishAsync(section, Cancel);
            using var republished = await session.BackOffice.SendAsync(HttpMethod.Put, $"/document/{section}/publish", new { publishSchedules = new[] { new PublishSchedule() } }, Cancel);

            republished.StatusCode.ShouldBe(HttpStatusCode.OK);
            Warnings(republished).ShouldBeEmpty("the child comes back only because its section was published");
            (await GovernanceList.DownloadAsync(site.Web, session.BackOffice.ExposedCookie, null, Cancel)).Rows
                .ShouldContain(row => row["Page"] == childName, "the child is back on the published site");
        }
        finally
        {
            await session.TrashAsync(section, Cancel);
        }
    }

    private static object ContentPage(Guid key, Guid parent, string name, object blocks) => new
    {
        id = key,
        parent = new { id = parent },
        documentType = new { id = Seeded.ContentPageType },
        template = new { id = Seeded.ContentPageTemplate },
        values = new[]
        {
            new DocumentValue("title", name),
            new DocumentValue("hideFromSearch", true),
            new DocumentValue("hideFromSitemap", true),
            new DocumentValue("blocks", blocks),
        },
        variants = new[] { new DocumentVariant(name) },
        culturesToPublish = Array.Empty<string>(),
    };

    /// <summary>A person under People, or an office under the sample office finder, with the fields the schema requires.</summary>
    private static object Page(string type, Guid key, string name, string phone)
    {
        var (documentType, template, parent, required) = type == "person"
            ? (PersonType, PersonTemplate, Seeded.People, new[] { new DocumentValue("jobTitle", "Synthetic role"), new DocumentValue("shortBio", "A synthetic person made by a test.") })
            : (OfficeType, OfficeTemplate, Offices, new[] { new DocumentValue("addressLines", "1 Example Street"), new DocumentValue("city", "Example City"), new DocumentValue("country", "Exampleland") });
        return new
        {
            id = key,
            parent = new { id = parent },
            documentType = new { id = documentType },
            template = new { id = template },
            values = new[]
            {
                new DocumentValue("title", name),
                new DocumentValue("hideFromSearch", true),
                new DocumentValue("hideFromSitemap", true),
                new DocumentValue("phone", phone),
            }.Concat(required).ToArray(),
            variants = new[] { new DocumentVariant(name) },
            culturesToPublish = Array.Empty<string>(),
        };
    }

    /// <summary>A contact directory with one group holding the given card, its nested Block Lists as the back office sends them.</summary>
    private static (Guid Key, object Data) Directory((Guid Key, object Data) card) =>
        Block(ContactDirectoryType, ("heading", "Our people"), ("groups", Blocks(Block(ContactGroupType, ("heading", "Team"), ("contacts", Blocks(card))))));

    /// <summary>One block's content data and its key.</summary>
    private static (Guid Key, object Data) Block(Guid type, params (string Alias, object Value)[] values)
    {
        var key = Guid.NewGuid();
        return (key, new
        {
            contentTypeKey = type,
            key,
            values = values.Select(value => new DocumentValue(value.Alias, value.Value)).ToArray(),
        });
    }

    /// <summary>A Block List editor value holding the given blocks, in order, as the back office saves it.</summary>
    private static object Blocks(params (Guid Key, object Data)[] blocks) => new
    {
        contentData = blocks.Select(block => block.Data).ToArray(),
        settingsData = Array.Empty<object>(),
        expose = blocks.Select(block => new BlockExpose(block.Key)).ToArray(),
        layout = new Dictionary<string, object>
        {
            ["Umbraco.BlockList"] = blocks.Select(block => new { contentKey = block.Key }).ToArray(),
        },
    };

    /// <summary>The phone warnings in the response's <c>Umb-Notifications</c> header, each checked to be a warning.</summary>
    private static List<string> Warnings(HttpResponseMessage response)
    {
        var messages = response.Headers.TryGetValues("Umb-Notifications", out var headers)
            ? headers.SelectMany(header => JsonNode.Parse(header)!.AsArray()).Where(message => (string?)message!["category"] == "Phone number").ToList()
            : [];
        messages.ShouldAllBe(message => (string?)message!["type"] == "Warning");
        return [.. messages.Select(message => (string)message!["message"]!)];
    }
}
