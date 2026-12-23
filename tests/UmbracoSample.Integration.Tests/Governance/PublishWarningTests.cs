using System.Net;
using System.Text.Json.Nodes;
using Shouldly;
using static UmbracoSample.Integration.Tests.Governance.GovernanceSession;

namespace UmbracoSample.Integration.Tests.Governance;

/// <summary>
/// Spec US1 scenarios 11 and 12 and SC-009 (FR-020, research R10): publishing one page with no active effective owner
/// succeeds and the response carries one warning naming it in <c>Umb-Notifications</c>, the header the back office shows
/// as a notification; a page with an active owner, a draft saved, or a page that comes back only because its section was
/// published again gets none; Publish with descendants still succeeds.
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

            using (var published = await session.BackOffice.SendAsync(HttpMethod.Put, $"/document/{key}/publish", new { publishSchedules = new[] { new PublishSchedule() } }, Cancel))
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
        var section = await session.CreateSectionAsync(Unique("Section"), new Dictionary<string, object?> { ["contentOwner"] = owner.ToString() }, Cancel);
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
                variants = new[] { new DocumentVariant(name) },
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
    public async Task A_page_published_again_with_its_section_is_not_named()
    {
        using var session = await SignInAsync(site.Web, site, Cancel);
        var owner = await session.CreateEditorAsync(Unique("Owner"), Cancel);
        var disabled = await session.CreateEditorAsync(Unique("Disabled owner"), Cancel);
        var section = await session.CreateSectionAsync(Unique("Owner section"), new Dictionary<string, object?> { ["contentOwner"] = owner.ToString() }, Cancel);
        try
        {
            // The child names a disabled account, so it has no active owner while its section has one.
            await session.DisableAsync(disabled, Cancel);
            var child = Guid.NewGuid();
            var childName = Unique("Ownerless child");
            using (var created = await session.BackOffice.SendAsync(HttpMethod.Post, "/document/create-and-publish", Page(child, section, childName, disabled), Cancel))
            {
                created.StatusCode.ShouldBe(HttpStatusCode.Created);
                Warning(created).ShouldContain(childName, Case.Sensitive, "the child itself was published");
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
            await session.EnableAsync(disabled, Cancel);
            await session.TrashAsync(section, Cancel);
        }
    }

    [Fact]
    public async Task A_page_that_names_its_own_active_owner_does_not_warn_under_an_ownerless_section()
    {
        using var session = await SignInAsync(site.Web, site, Cancel);
        var owner = await session.CreateEditorAsync(Unique("Owner"), Cancel);
        var key = Guid.NewGuid();
        try
        {
            // Careers names an owner whose account does not exist; the page's own owner is read as it is published.
            using var created = await session.BackOffice.SendAsync(HttpMethod.Post, "/document/create-and-publish", Page(key, Seeded.Careers, Unique("Own owner"), owner), Cancel);

            created.StatusCode.ShouldBe(HttpStatusCode.Created);
            Warnings(created).ShouldBeEmpty("a page's own active owner is an owner");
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
        var before = await session.SummaryAsync(Seeded.Site, Cancel);

        // Careers and its pages have no active owner. Umbraco runs this publish in the background and the back office
        // gets the outcome from a later GET, which carries no messages (research R10), so this path only has to succeed.
        // The test waits for the background task, so it proves the publish completed and leaves nothing running.
        var started = await session.BackOffice.CallAsync(HttpMethod.Put, $"/document/{Seeded.Careers}/publish-with-descendants",
            new { cultures = Array.Empty<string>(), includeUnpublishedDescendants = false }, Cancel);
        var task = (Guid)started!["taskId"]!;

        var deadline = DateTime.UtcNow.AddMinutes(1);
        while (true)
        {
            var result = await session.BackOffice.CallAsync(HttpMethod.Get, $"/document/{Seeded.Careers}/publish-with-descendants/result/{task}", null, Cancel);
            if ((bool)result!["isComplete"]!)
            {
                break;
            }

            DateTime.UtcNow.ShouldBeLessThan(deadline, "the publish with descendants did not complete within a minute");
            await Task.Delay(TimeSpan.FromMilliseconds(250), Cancel);
        }

        var after = await session.SummaryAsync(Seeded.Site, Cancel);
        after.NoOwner.ShouldBe(before.NoOwner, "Careers and its pages are still published and still have no owner");
        after.Sections["Careers"].ShouldBe(Seeded.CareersPages);
    }

    private static object Page(Guid key, Guid parent, string name, Guid? owner = null) => new
    {
        id = key,
        parent = new { id = parent },
        documentType = new { id = Seeded.ContentPageType },
        template = new { id = Seeded.ContentPageTemplate },
        values = owner is { } id
            ? [.. Values(name), new DocumentValue("contentOwner", id.ToString())]
            : Values(name),
        variants = new[] { new DocumentVariant(name) },
        culturesToPublish = Array.Empty<string>(),
    };

    private static DocumentValue[] Values(string name) =>
    [
        new DocumentValue("title", name),
        new DocumentValue("hideFromSearch", true),
        new DocumentValue("hideFromSitemap", true),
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
