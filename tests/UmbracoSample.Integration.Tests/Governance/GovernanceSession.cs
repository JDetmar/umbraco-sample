using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace UmbracoSample.Integration.Tests.Governance;

/// <summary>
/// The governance tests change the shared stack's content and read the summary's counts, so they run one at a time in
/// this collection, and each restores what it changes. Test pages are hidden from search and the sitemap, so the other
/// tests, which run alongside, never see them.
/// Every test that signs in as the admin runs here too, because the sites refuse concurrent logins
/// (<c>Umbraco:CMS:Security:AllowConcurrentLogins</c>): each sign-in ends the admin's other sessions.
/// </summary>
[CollectionDefinition(Name)]
public sealed class GovernanceSequence
{
    public const string Name = "Governance";
}

/// <summary>One site's governance summary, parsed from the health check's statuses (research R13).</summary>
internal sealed record SiteGovernance(
    string Site,
    int NoOwner,
    int Overdue,
    int DueSoon,
    IReadOnlyDictionary<string, int> Sections,
    IReadOnlyDictionary<string, int> Owners,
    IReadOnlyList<string> Errors,
    bool Success,
    IReadOnlyList<string> Messages);

/// <summary>
/// A signed-in administrator's view of one host for the governance tests: the summary, and the content and user
/// changes the scenarios need, through the Management API as the back office makes them.
/// </summary>
internal sealed partial class GovernanceSession(BackOffice backOffice) : IDisposable
{
    /// <summary>The seeded flagship content and schema the tests build on (scripts/sample-content.mjs, src/UmbracoSample.Schema).</summary>
    public static class Seeded
    {
        public static readonly Guid Home = Guid.Parse("0bf3d636-27bd-4add-884a-f93b31a1e223");
        public static readonly Guid Careers = Guid.Parse("8bfbb973-e5d6-5abd-bbef-e805679ca496");
        public static readonly Guid People = Guid.Parse("fb852937-ca98-401b-9ca3-4827688ddfb3");
        public static readonly Guid ContentPageType = Guid.Parse("8d78d502-038c-48ed-b9e4-e0701263265b");
        public static readonly Guid ContentPageTemplate = Guid.Parse("ecd5d985-976c-4966-bcf2-d42a024bd9f7");
        public static readonly Guid LandingType = Guid.Parse("d898dfdd-a5bd-4f4b-8f34-dec4abfdbe85");
        public static readonly Guid LandingTemplate = Guid.Parse("cbf57f85-bee9-4716-9ceb-fde59e7c8bdc");
        public static readonly Guid HomeType = Guid.Parse("9a963fbc-3f8e-46ca-8812-0e22cb93b82f");
        public static readonly Guid HomeTemplate = Guid.Parse("381829ba-eb27-4974-b37f-f9a552d27e49");
        public static readonly Guid EditorGroup = Guid.Parse("44dc260e-b4d4-4dd9-9081-eec5598f1641");

        /// <summary>Umbraco's built-in Translators group: the Translation section only, no Content.</summary>
        public static readonly Guid TranslatorGroup = Guid.Parse("f2012e4c-d232-4bd1-8eae-4384032d97d8");

        /// <summary>The unattended administrator's name, the seeded owner of every flagship page outside Careers.</summary>
        public const string AdminName = "Local Admin";

        /// <summary>The flagship's site name in the summary: its home page.</summary>
        public const string Site = "Home";

        /// <summary>The person pages under People (scripts/sample-content.mjs, PEOPLE_DATA).</summary>
        public const int PersonPages = 12;

        /// <summary>Careers and its three pages: Careers names an owner whose account does not exist.</summary>
        public const int CareersPages = 4;

        /// <summary>
        /// The flagship's published pages: the published items in src/UmbracoSample.Flagship/uSync/v17/Content whose type
        /// has the page composition (37 offices, 35 articles, 26 content pages, 15 services, 12 people, 9 industries,
        /// 4 landing pages, 3 leadership pages, 2 office finders, 2 article listings, search and home).
        /// </summary>
        public const int PublishedPages = 147;
    }

    private const string HealthCheckGroup = "/health-check-group/Content/check";

    public BackOffice BackOffice { get; } = backOffice;

    public static async Task<GovernanceSession> SignInAsync(HttpClient host, SiteFixture site, CancellationToken cancellationToken) =>
        new(await BackOffice.SignInAsync(host, SiteFixture.AdminEmail, site.AdminPassword, cancellationToken));

    /// <summary>Every site's summary from the governance health check.</summary>
    public async Task<IReadOnlyDictionary<string, SiteGovernance>> SummaryAsync(CancellationToken cancellationToken)
    {
        var result = await BackOffice.CallAsync(HttpMethod.Post, HealthCheckGroup, null, cancellationToken);
        var statuses = result!["checks"]!.AsArray()
            .Single(check => (string?)check!["id"] == "4f1c2a7e-8d3b-4c55-9a61-2e7f0b9d3c18")!["results"]!.AsArray()
            .Select(status => ((string)status!["resultType"]!, WebUtility.HtmlDecode((string)status["message"]!)))
            .ToList();
        return statuses
            .GroupBy(status => status.Item2[..status.Item2.IndexOf(": ", StringComparison.Ordinal)])
            .ToDictionary(site => site.Key, site => Parse(site.Key, [.. site]));
    }

    public async Task<SiteGovernance> SummaryAsync(string site, CancellationToken cancellationToken) =>
        (await SummaryAsync(cancellationToken))[site];

    /// <summary>Creates and publishes a content page, hidden from search and the sitemap; returns its key.</summary>
    public Task<Guid> CreatePageAsync(Guid parent, string name, IReadOnlyDictionary<string, object?> values, CancellationToken cancellationToken) =>
        CreateAsync(Seeded.ContentPageType, Seeded.ContentPageTemplate, parent, name, values, cancellationToken);

    /// <summary>
    /// Creates and publishes a section under the home page: a landing page, the type that holds content pages (a content
    /// page holds none), hidden from search and the sitemap; returns its key.
    /// </summary>
    public Task<Guid> CreateSectionAsync(string name, IReadOnlyDictionary<string, object?> values, CancellationToken cancellationToken) =>
        CreateAsync(Seeded.LandingType, Seeded.LandingTemplate, Seeded.Home, name, values, cancellationToken);

    /// <summary>
    /// Creates and publishes a document of any type with the given template under <paramref name="parent"/>, hidden from
    /// search and the sitemap; returns its key.
    /// </summary>
    public async Task<Guid> CreateAsync(Guid type, Guid template, Guid parent, string name, IReadOnlyDictionary<string, object?> values, CancellationToken cancellationToken)
    {
        var key = Guid.NewGuid();
        var all = new Dictionary<string, object?>(values) { ["title"] = name, ["hideFromSearch"] = true, ["hideFromSitemap"] = true };
        await BackOffice.CallAsync(HttpMethod.Post, "/document/create-and-publish", new
        {
            id = key,
            parent = new { id = parent },
            documentType = new { id = type },
            template = new { id = template },
            values = Values(all),
            variants = new[] { new DocumentVariant(name) },
            culturesToPublish = Array.Empty<string>(),
        }, cancellationToken);
        return key;
    }

    /// <summary>Sets some values on a page or folder, keeping the others, and publishes it, as Save and publish does.</summary>
    public async Task<HttpResponseMessage> UpdateAndPublishAsync(Guid key, IReadOnlyDictionary<string, object?> changes, CancellationToken cancellationToken)
    {
        var document = await BackOffice.CallAsync(HttpMethod.Get, $"/document/{key}", null, cancellationToken);
        var values = document!["values"]!.AsArray()
            .Where(value => !changes.ContainsKey((string)value!["alias"]!))
            .Select(value => new DocumentValue((string)value!["alias"]!, value["value"]?.DeepClone()))
            .Concat(Values(changes))
            .ToList();
        var variant = document["variants"]!.AsArray().Single()!;
        return await BackOffice.SendAsync(HttpMethod.Put, $"/document/{key}/update-and-publish", new
        {
            values,
            variants = new[] { new DocumentVariant((string)variant["name"]!) },
            template = document["template"] is { } template ? new { id = (Guid)template["id"]! } : null,
            culturesToPublish = Array.Empty<string>(),
        }, cancellationToken);
    }

    public async Task SetAsync(Guid key, IReadOnlyDictionary<string, object?> changes, CancellationToken cancellationToken)
    {
        using var response = await UpdateAndPublishAsync(key, changes, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public Task MoveAsync(Guid key, Guid target, CancellationToken cancellationToken) =>
        BackOffice.CallAsync(HttpMethod.Put, $"/document/{key}/move", new { target = new { id = target } }, cancellationToken);

    public Task UnpublishAsync(Guid key, CancellationToken cancellationToken) =>
        BackOffice.CallAsync(HttpMethod.Put, $"/document/{key}/unpublish", new UnpublishRequest(), cancellationToken);

    public Task PublishAsync(Guid key, CancellationToken cancellationToken) =>
        BackOffice.CallAsync(HttpMethod.Put, $"/document/{key}/publish", new { publishSchedules = new[] { new PublishSchedule() } }, cancellationToken);

    /// <summary>Moves a page and everything under it to the recycle bin.</summary>
    public Task TrashAsync(Guid key, CancellationToken cancellationToken) =>
        BackOffice.CallAsync(HttpMethod.Put, $"/document/{key}/move-to-recycle-bin", null, cancellationToken);

    /// <summary>Creates a back-office editor with the given name; returns its key, which the owner picker stores.</summary>
    public async Task<Guid> CreateEditorAsync(string name, CancellationToken cancellationToken)
    {
        var key = Guid.NewGuid();
        var email = $"{key:N}@example.com";
        await BackOffice.CallAsync(HttpMethod.Post, "/user", new
        {
            id = key,
            email,
            userName = email,
            name,
            userGroupIds = new[] { new { id = Seeded.EditorGroup } },
            kind = "Default",
        }, cancellationToken);
        return key;
    }

    /// <summary>
    /// Creates a back-office user in the given groups with a generated password, for a test that signs in as them; returns
    /// its key and the password. Umbraco refuses to delete a user who has signed in, so the test disables it afterwards.
    /// </summary>
    public async Task<(Guid Key, string Email, string Password)> CreateUserAsync(string name, IEnumerable<Guid> groups, CancellationToken cancellationToken)
    {
        var key = Guid.NewGuid();
        var email = $"{key:N}@example.com";
        var password = $"It-{Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(16))}!";
        await BackOffice.CallAsync(HttpMethod.Post, "/user", new
        {
            id = key,
            email,
            userName = email,
            name,
            userGroupIds = groups.Select(group => new Reference(group)).ToArray(),
            kind = "Default",
        }, cancellationToken);
        await BackOffice.CallAsync(HttpMethod.Post, $"/user/{key}/change-password", new { newPassword = password }, cancellationToken);
        return (key, email, password);
    }

    /// <summary>The key of the user group with the given alias, such as a multi-site editor group (ADR 0027).</summary>
    public async Task<Guid> GroupAsync(string alias, CancellationToken cancellationToken)
    {
        var groups = await BackOffice.CallAsync(HttpMethod.Get, "/user-group?skip=0&take=100", null, cancellationToken);
        return (Guid)groups!["items"]!.AsArray().Single(group => (string?)group!["alias"] == alias)!["id"]!;
    }

    /// <summary>The audit entries on a document, newest first.</summary>
    public async Task<IReadOnlyList<(Guid User, string Type, string? Comment, string? Parameters)>> AuditAsync(Guid document, CancellationToken cancellationToken)
    {
        var log = await BackOffice.CallAsync(HttpMethod.Get, $"/document/{document}/audit-log?orderDirection=Descending&skip=0&take=50", null, cancellationToken);
        return [.. log!["items"]!.AsArray().Select(item => ((Guid)item!["user"]!["id"]!, (string)item["logType"]!, (string?)item["comment"], (string?)item["parameters"]))];
    }

    public Task DisableAsync(Guid user, CancellationToken cancellationToken) =>
        BackOffice.CallAsync(HttpMethod.Post, "/user/disable", new { userIds = new[] { new { id = user } } }, cancellationToken);

    public Task EnableAsync(Guid user, CancellationToken cancellationToken) =>
        BackOffice.CallAsync(HttpMethod.Post, "/user/enable", new { userIds = new[] { new { id = user } } }, cancellationToken);

    /// <summary>The stored value of one property, as the Management API gives it.</summary>
    public async Task<JsonNode?> ValueAsync(Guid key, string alias, CancellationToken cancellationToken)
    {
        var document = await BackOffice.CallAsync(HttpMethod.Get, $"/document/{key}", null, cancellationToken);
        return document!["values"]!.AsArray().FirstOrDefault(value => (string)value!["alias"]! == alias)?["value"]?.DeepClone();
    }

    /// <summary>The editor value of a date-only field.</summary>
    public static DateOnlyValue Date(DateOnly date) => new(date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));

    /// <summary>The editor value of a review cycle.</summary>
    public static object Cycle(int months) => new[] { $"{months} months" };

    /// <summary>Today in UTC, as the site works it out.</summary>
    public static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);

    /// <summary>A unique name for a test's own pages and users.</summary>
    public static string Unique(string what) => $"{what} {Guid.NewGuid().ToString("N")[..8]}";

    public void Dispose() => BackOffice.Dispose();

    private static IEnumerable<DocumentValue> Values(IReadOnlyDictionary<string, object?> values) =>
        values.Select(pair => new DocumentValue(pair.Key, pair.Value));

    private static SiteGovernance Parse(string site, List<(string Result, string Message)> statuses)
    {
        int Count(Regex pattern) =>
            statuses.Select(status => pattern.Match(status.Message)).Where(match => match.Success)
                .Select(match => int.Parse(match.Groups["count"].Value, CultureInfo.InvariantCulture)).SingleOrDefault();

        IReadOnlyDictionary<string, int> Ranked(string list) =>
            statuses.Where(status => status.Message.StartsWith($"{site}: the {list} with the most pages to look at: ", StringComparison.Ordinal))
                .SelectMany(status => RankedName().Matches(status.Message[(status.Message.IndexOf("look at: ", StringComparison.Ordinal) + 9)..]))
                .ToDictionary(match => match.Groups["name"].Value, match => int.Parse(match.Groups["count"].Value, CultureInfo.InvariantCulture));

        return new SiteGovernance(
            site,
            Count(NoOwnerCount()),
            Count(OverdueCount()),
            Count(DueSoonCount()),
            Ranked("sections"),
            Ranked("owners"),
            [.. statuses.Where(status => status.Result == "Error" && !NoOwnerCount().IsMatch(status.Message) && !OverdueCount().IsMatch(status.Message)).Select(status => status.Message)],
            statuses.Any(status => status.Result == "Success"),
            [.. statuses.Select(status => status.Message)]);
    }

    [GeneratedRegex(@": (?<count>\d+) published pages? (?:have|has) no active owner\.$")]
    private static partial Regex NoOwnerCount();

    [GeneratedRegex(@": (?<count>\d+) published pages? (?:are|is) overdue for review\.$")]
    private static partial Regex OverdueCount();

    [GeneratedRegex(@": (?<count>\d+) published pages? (?:are|is) due for review within 30 days\.$")]
    private static partial Regex DueSoonCount();

    [GeneratedRegex(@"(?<name>.+?) \((?<count>\d+)\)(?:, |\.$)")]
    private static partial Regex RankedName();
}
