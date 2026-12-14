using System.Net;
using System.Text.Json.Nodes;
using Shouldly;
using static UmbracoSample.Integration.Tests.Governance.GovernanceSession;

namespace UmbracoSample.Integration.Tests.Governance;

/// <summary>
/// Spec US1 scenarios 11 and 12 and SC-009 (FR-020, research R10): publishing one page with no active effective owner
/// succeeds and the response carries one warning naming it in <c>Umb-Notifications</c>, the header the back office shows
/// as a notification; a page with an active owner, or a draft saved, gets none; Publish with descendants still succeeds.
/// </summary>
[Trait("Category", "Integration")]
[Collection(GovernanceSequence.Name)]
public sealed class PublishWarningTests(SiteFixture site)
{
    private static readonly CancellationToken Cancel = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Each_way_of_publishing_one_ownerless_page_warns_and_still_publishes()
    {
        using var session = await SignInAsync(site.Web, site, Cancel);
        var name = Unique("Ownerless");
        var key = Guid.NewGuid();
        try
        {
            // Under Careers, whose owner's account does not exist.
            using (var created = await session.BackOffice.SendAsync(HttpMethod.Post, "/document/create-and-publish", Page(key, Seeded.Careers, name), Cancel))
            {
                created.StatusCode.ShouldBe(HttpStatusCode.Created);
                Warning(created).ShouldContain(name);
            }

            using (var updated = await session.UpdateAndPublishAsync(key, new Dictionary<string, object?> { ["metaDescription"] = "Changed." }, Cancel))
            {
                updated.StatusCode.ShouldBe(HttpStatusCode.OK);
                Warning(updated).ShouldContain(name);
            }

            using (var published = await session.BackOffice.SendAsync(HttpMethod.Put, $"/document/{key}/publish", new { publishSchedules = new[] { new { culture = (string?)null } } }, Cancel))
            {
                published.StatusCode.ShouldBe(HttpStatusCode.OK);
                Warning(published).ShouldContain(name);
            }
        }
        finally
        {
            await session.TrashAsync(key, Cancel);
        }
    }

    [Fact]
    public async Task A_disabled_owner_warns_and_an_active_one_does_not()
    {
        using var session = await SignInAsync(site.Web, site, Cancel);
        var owner = await session.CreateEditorAsync(Unique("Owner"), Cancel);
        var section = await session.CreatePageAsync(Seeded.Home, Unique("Section"), new Dictionary<string, object?> { ["contentOwner"] = owner.ToString() }, Cancel);
        var page = await session.CreatePageAsync(section, Unique("Inherits"), new Dictionary<string, object?>(), Cancel);
        try
        {
            using (var owned = await session.UpdateAndPublishAsync(page, new Dictionary<string, object?> { ["metaDescription"] = "Owned." }, Cancel))
            {
                owned.StatusCode.ShouldBe(HttpStatusCode.OK);
                Warnings(owned).ShouldBeEmpty("an inherited active owner is an owner");
            }

            await session.DisableAsync(owner, Cancel);
            using var disabled = await session.UpdateAndPublishAsync(page, new Dictionary<string, object?> { ["metaDescription"] = "Disabled owner." }, Cancel);

            disabled.StatusCode.ShouldBe(HttpStatusCode.OK);
            Warnings(disabled).ShouldHaveSingleItem();
        }
        finally
        {
            await session.EnableAsync(owner, Cancel);
            await session.TrashAsync(section, Cancel);
        }
    }

    [Fact]
    public async Task Saving_a_draft_does_not_warn()
    {
        using var session = await SignInAsync(site.Web, site, Cancel);
        var name = Unique("Draft");
        var key = Guid.NewGuid();
        await session.BackOffice.CallAsync(HttpMethod.Post, "/document", Page(key, Seeded.Careers, name), Cancel);
        try
        {
            using var saved = await session.BackOffice.SendAsync(HttpMethod.Put, $"/document/{key}", new
            {
                values = Values(name),
                variants = new[] { new { culture = (string?)null, segment = (string?)null, name } },
                template = new { id = Seeded.ContentPageTemplate },
            }, Cancel);

            saved.StatusCode.ShouldBe(HttpStatusCode.OK);
            Warnings(saved).ShouldBeEmpty();
        }
        finally
        {
            await session.TrashAsync(key, Cancel);
        }
    }

    [Fact]
    public async Task Publishing_a_section_with_its_descendants_still_succeeds()
    {
        using var session = await SignInAsync(site.Web, site, Cancel);

        // Careers and its pages have no active owner. The back office gets the outcome from a later GET, which carries no
        // messages (research R10), so this path only has to succeed.
        using var response = await session.BackOffice.SendAsync(HttpMethod.Put, $"/document/{Seeded.Careers}/publish-with-descendants",
            new { cultures = Array.Empty<string>(), includeUnpublishedDescendants = false }, Cancel);

        response.IsSuccessStatusCode.ShouldBeTrue(await response.Content.ReadAsStringAsync(Cancel));
    }

    private static object Page(Guid key, Guid parent, string name) => new
    {
        id = key,
        parent = new { id = parent },
        documentType = new { id = Seeded.ContentPageType },
        template = new { id = Seeded.ContentPageTemplate },
        values = Values(name),
        variants = new[] { new { culture = (string?)null, segment = (string?)null, name } },
        culturesToPublish = Array.Empty<string>(),
    };

    private static object[] Values(string name) =>
    [
        new { culture = (string?)null, segment = (string?)null, alias = "title", value = (object)name },
        new { culture = (string?)null, segment = (string?)null, alias = "hideFromSearch", value = (object)true },
        new { culture = (string?)null, segment = (string?)null, alias = "hideFromSitemap", value = (object)true },
    ];

    /// <summary>The missing-owner warnings in the response's <c>Umb-Notifications</c> header.</summary>
    private static List<string> Warnings(HttpResponseMessage response) =>
        response.Headers.TryGetValues("Umb-Notifications", out var headers)
            ? [.. headers.SelectMany(header => JsonNode.Parse(header)!.AsArray())
                .Where(message => (string?)message!["category"] == "Content owner" && (string?)message["type"] == "Warning")
                .Select(message => (string)message!["message"]!)]
            : [];

    private static string Warning(HttpResponseMessage response) => Warnings(response).ShouldHaveSingleItem();
}
