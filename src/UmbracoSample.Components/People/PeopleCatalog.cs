using Microsoft.AspNetCore.Html;
using Microsoft.Extensions.Logging;
using Umbraco.Cms.Core.Models.PublishedContent;
using Umbraco.Cms.Core.Web;
using Umbraco.Extensions;
using UmbracoSample.Components.Offices;

namespace UmbracoSample.Components.People;

/// <summary>
/// Builds bio pages, leadership pages and article authors from published content (docs/components/people.md). A person
/// missing a required field, or outside this page's site, is left out of every list.
/// </summary>
public sealed partial class PeopleCatalog(OfficeCatalog offices, IUmbracoContextAccessor contexts, ILogger<PeopleCatalog> logger, Microsoft.AspNetCore.Http.IHttpContextAccessor httpContextAccessor)
{
    /// <summary>
    /// The bio page's model, with the person's offices, or null when they are not a complete person. The page and its
    /// structured data both need it, so it is built once per request.
    /// </summary>
    public PersonModel? Person(IPublishedContent person)
    {
        ArgumentNullException.ThrowIfNull(person);
        return RequestCache.GetOrAdd(httpContextAccessor, $"{nameof(PeopleCatalog)}:{person.Key:N}", () => Build(person, withOffices: true));
    }

    /// <summary>
    /// A person as cards and bylines show them, or null when they are not a complete person. Cards never show offices,
    /// so these are left empty rather than resolved for every card.
    /// </summary>
    public PersonModel? Card(IPublishedContent person)
    {
        ArgumentNullException.ThrowIfNull(person);
        return Build(person, withOffices: false);
    }

    /// <summary>True when the person has what every list needs: a job title and a short bio. Logs nothing.</summary>
    public static bool IsComplete(IPublishedContent person)
    {
        ArgumentNullException.ThrowIfNull(person);
        return person.ContentType.Alias == PeopleFields.PersonAlias
            && Text(person.Value<string>("jobTitle")) is not null
            && Text(person.Value<string>("shortBio")) is not null;
    }

    /// <summary>
    /// The person's full bio as the bio page renders it, by the rule every rich text field follows, or null when it has no
    /// visible text. Separate from <see cref="Build"/> so it can be tested without a published content tree.
    /// </summary>
    public static IHtmlContent? FullBio(IBlockSource person) => ComponentMapper.VisibleHtml(person, "fullBio");

    private PersonModel? Build(IPublishedContent person, bool withOffices)
    {

        if (person.ContentType.Alias != PeopleFields.PersonAlias)
        {
            return null;
        }

        var source = new PublishedBlockSource(person, logger);
        var jobTitle = Text(source.Text("jobTitle"));
        var shortBio = Text(source.Text("shortBio"));
        if (jobTitle is null || shortBio is null)
        {
            LogIncompletePerson(logger, person.Key);
            return null;
        }

        var fullBio = FullBio(source);

        return new PersonModel(
            person.Id,
            person.Key,
            Text(person.Value<string>("title")) ?? person.Name,
            person.Url(),
            jobTitle,
            source.Image("photo", PeopleFields.PhotoWidth, ImageModel.CandidateWidths),
            shortBio,
            fullBio,
            ContactModel.EmailLink(source.Text("email")),
            ContactModel.PhoneLink(source.Text("phone")),
            withOffices ? offices.Offices(source.Contents("offices"), person) : []);
    }

    /// <summary>
    /// People by key, as cards show them, in the given order, skipping any that are not complete people in this page's site.
    /// </summary>
    public IReadOnlyList<PersonModel> People(IEnumerable<Guid> keys, IPublishedContent page)
    {
        ArgumentNullException.ThrowIfNull(keys);
        ArgumentNullException.ThrowIfNull(page);

        var root = page.Root().Key;
        return [.. keys
            .Select(key => contexts.TryGetUmbracoContext(out var context) ? context.Content?.GetById(key) : null)
            .OfType<IPublishedContent>()
            .Where(content => content.Root().Key == root)
            .Select(Card)
            .OfType<PersonModel>()];
    }

    /// <summary>The leadership page's groups; a group without a label or anyone to show is left out.</summary>
    public LeadershipModel Leadership(IPublishedContent page)
    {
        ArgumentNullException.ThrowIfNull(page);

        var source = new PublishedBlockSource(page, logger);
        var groups = source.Blocks("groups")
            .Where(group => group.ContentTypeAlias == PeopleFields.GroupAlias)
            .Select(group => Text(group.Text("label")) is { } label ? new PeopleGroupModel(label, People(group.Contents("people"), page)) : null)
            .OfType<PeopleGroupModel>()
            .Where(group => group.People.Count > 0)
            .ToList();

        return new LeadershipModel(page.Key, Text(source.Text("intro")), groups);
    }

    private static string? Text(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    // Keys only, never content (ES-025).
    [LoggerMessage(Level = LogLevel.Warning, Message = "Left person {PersonKey} out of lists: their job title or short bio is missing.")]
    private static partial void LogIncompletePerson(ILogger logger, Guid personKey);
}
