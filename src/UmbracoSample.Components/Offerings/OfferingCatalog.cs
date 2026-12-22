using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Umbraco.Cms.Core.Models.PublishedContent;
using Umbraco.Cms.Core.Web;
using Umbraco.Extensions;
using UmbracoSample.Components.Articles;
using UmbracoSample.Components.People;

namespace UmbracoSample.Components.Offerings;

/// <summary>
/// Builds a landing page's child grid and the sections a service or industry page renders after its blocks
/// (docs/components/landing.md, service-and-industry.md). Every page shown is published, in this page's site, and a
/// page with a template; anything else is left out.
/// </summary>
public sealed class OfferingCatalog(ArticleCatalog articles, PeopleCatalog people, IUmbracoContextAccessor contexts, ILogger<OfferingCatalog> logger, IHttpContextAccessor httpContextAccessor)
{
    /// <summary>A page as a tile shows it, or null when it is not a page (it has no template).</summary>
    public PageCard? Card(IPublishedContent page)
    {
        ArgumentNullException.ThrowIfNull(page);

        if (page.TemplateId is not > 0)
        {
            return null;
        }

        var source = new PublishedBlockSource(page, logger);
        return new PageCard(
            page.Key,
            Text(page.Value<string>("title")) ?? page.Name,
            page.Url(),
            Text(source.Text("summary")),
            source.Image("listingImage", ArticleCatalog.CardImageWidth, ImageModel.CandidateWidths));
    }

    /// <summary>The landing page's child grid, or null when it is switched off or there is no child page to show.</summary>
    public PageGridModel? ChildGrid(IPublishedContent landing)
    {
        ArgumentNullException.ThrowIfNull(landing);

        var source = new PublishedBlockSource(landing, logger);
        if (!source.Flag("showChildren"))
        {
            return null;
        }

        // The published cache holds published children only, in the editor's order.
        var cards = landing.Children().Select(Card).OfType<PageCard>().ToList();
        return cards.Count == 0 ? null : new PageGridModel(Text(source.Text("childrenHeading")), cards);
    }

    /// <summary>The sections after a service or industry page's blocks, in their fixed order. Built once per request.</summary>
    public IReadOnlyList<IComponentModel> Sections(IPublishedContent page)
    {
        ArgumentNullException.ThrowIfNull(page);

        return RequestCache.GetOrAdd(httpContextAccessor, $"{nameof(OfferingCatalog)}:{page.Key:N}", () =>
        {
            var source = new PublishedBlockSource(page, logger);
            return OfferingSections.Arrange(
                Related(source.Contents("relatedServices"), OfferingFields.ServiceAlias, page),
                Related(source.Contents("relatedIndustries"), OfferingFields.IndustryAlias, page),
                [.. people.People(source.Contents("keyContacts"), page).Select(person => new ContactModel(person.Name, person.JobTitle, person.Email, person.Phone, person.Url))],
                articles.PickedBy(page, OfferingFields.InsightCount));
        });
    }

    /// <summary>Picked pages of one type, in the editor's order, from this page's site only, never the page itself.</summary>
    private List<PageCard> Related(IEnumerable<Guid> keys, string alias, IPublishedContent page)
    {
        var root = page.Root().Key;
        return [.. keys
            .Where(key => key != page.Key)
            .Select(key => contexts.TryGetUmbracoContext(out var context) ? context.Content?.GetById(key) : null)
            .OfType<IPublishedContent>()
            .Where(content => content.ContentType.Alias == alias && content.Root().Key == root)
            .Select(Card)
            .OfType<PageCard>()];
    }

    private static string? Text(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
