using Umbraco.Cms.Core.Models.PublishedContent;
using UmbracoSample.Components.Articles;

namespace UmbracoSample.Components.Offerings;

/// <summary>
/// Schema aliases for landing, service and industry pages (docs/components/landing.md, service-and-industry.md).
/// Aliases name the schema in uSync, as the block aliases do; no site content or values live here.
/// </summary>
public static class OfferingFields
{
    public const string LandingAlias = "landing";
    public const string ServiceAlias = "service";
    public const string IndustryAlias = "industry";

    /// <summary>How many related insights a service or industry page shows: the newest that pick it.</summary>
    public const int InsightCount = 3;

    /// <summary>True for a service or industry page, which articles can pick.</summary>
    public static bool IsOffering(IPublishedContent page)
    {
        ArgumentNullException.ThrowIfNull(page);
        return page.ContentType.Alias is ServiceAlias or IndustryAlias;
    }
}

/// <summary>A page as a tile shows it: its title as the one link, then its summary and image when it has them.</summary>
public sealed record PageCard(Guid Key, string Title, string Url, string? Summary, ImageModel? Image);

/// <summary>
/// A grid of page tiles: a landing page's child pages, or a service or industry page's related pages. Tile titles sit
/// one level below the grid heading, or at level 2 when the grid has none, so the outline never skips a level (ES-035).
/// </summary>
public sealed record PageGridModel(string? Heading, IReadOnlyList<PageCard> Cards) : IComponentModel
{
    public string ViewName => "PageGrid";

    public int CardHeadingLevel => Heading is null ? 2 : 3;
}

/// <summary>A service or industry page's key contacts, with the contact directory's markup and each name linking to the person's page.</summary>
public sealed record KeyContactsModel(string Heading, IReadOnlyList<ContactModel> Contacts) : IComponentModel
{
    public string ViewName => "KeyContacts";
}

/// <summary>
/// What a service or industry page renders after the editor's blocks, always in this order and each only when it has
/// something to show: related services, related industries, key contacts, related insights
/// (docs/components/service-and-industry.md).
/// </summary>
public static class OfferingSections
{
    public const string ServicesHeading = "Related services";
    public const string IndustriesHeading = "Related industries";
    public const string ContactsHeading = "Key contacts";
    public const string InsightsHeading = "Related insights";

    public static IReadOnlyList<IComponentModel> Arrange(
        IReadOnlyList<PageCard> services,
        IReadOnlyList<PageCard> industries,
        IReadOnlyList<ContactModel> contacts,
        IReadOnlyList<ArticleSummary> insights)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(industries);
        ArgumentNullException.ThrowIfNull(contacts);
        ArgumentNullException.ThrowIfNull(insights);

        var sections = new List<IComponentModel>(4);
        if (services.Count > 0)
        {
            sections.Add(new PageGridModel(ServicesHeading, services));
        }

        if (industries.Count > 0)
        {
            sections.Add(new PageGridModel(IndustriesHeading, industries));
        }

        if (contacts.Count > 0)
        {
            sections.Add(new KeyContactsModel(ContactsHeading, contacts));
        }

        if (insights.Count > 0)
        {
            sections.Add(new ContentListModel(InsightsHeading, ContentListSource.Related, [], null, null, Cards: true, insights.Count, insights));
        }

        return sections;
    }
}
