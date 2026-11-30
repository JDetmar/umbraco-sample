using Microsoft.Extensions.Logging;
using Umbraco.Cms.Core.Models.PublishedContent;
using Umbraco.Cms.Core.Web;
using Umbraco.Extensions;
using UmbracoSample.Components.Articles;
using UmbracoSample.Domain.Offices;

namespace UmbracoSample.Components.Offices;

/// <summary>
/// Builds office pages, the office finder and the offices that contact panels and people show, from published content
/// and the office index (docs/components/office-finder.md). An office missing a required field is left out of every list.
/// </summary>
public sealed partial class OfficeCatalog(IOfficeSearch search, IUmbracoContextAccessor contexts, ILogger<OfficeCatalog> logger, Microsoft.AspNetCore.Http.IHttpContextAccessor httpContextAccessor)
{
    /// <summary>The regions in the site's taxonomy, in the editor's order, each with a unique slug.</summary>
    public static IReadOnlyList<RegionModel> RegionsFor(IPublishedContent page)
    {
        ArgumentNullException.ThrowIfNull(page);

        var taxonomy = page.Root().Children().FirstOrDefault(child => child.ContentType.Alias == ArticleFields.TaxonomyAlias);
        if (taxonomy is null)
        {
            return [];
        }

        var used = new HashSet<string>(StringComparer.Ordinal);
        return [.. taxonomy.Children()
            .Where(child => child.ContentType.Alias == OfficeFields.RegionAlias)
            .Select(region => new RegionModel(region.Key, region.Name, Anchor.Unique(Anchor.Words(region.Name), used)))];
    }

    /// <summary>True when the office has what every list needs: address lines, a city and a country. Logs nothing.</summary>
    public static bool IsComplete(IPublishedContent office)
    {
        ArgumentNullException.ThrowIfNull(office);
        return office.ContentType.Alias == OfficeFields.OfficeAlias
            && Lines(office.Value<string>("addressLines")).Count > 0
            && Text(office.Value<string>("city")) is not null
            && Text(office.Value<string>("country")) is not null;
    }

    /// <summary>An office as pages show it, or null when it is not a complete office.</summary>
    public OfficeModel? Office(IPublishedContent office, IReadOnlyList<RegionModel> regions)
    {
        ArgumentNullException.ThrowIfNull(office);
        ArgumentNullException.ThrowIfNull(regions);

        if (office.ContentType.Alias != OfficeFields.OfficeAlias)
        {
            return null;
        }

        var source = new PublishedBlockSource(office, logger);
        var lines = Lines(source.Text("addressLines"));
        var city = Text(source.Text("city"));
        var country = Text(source.Text("country"));
        if (lines.Count == 0 || city is null || country is null)
        {
            LogIncompleteOffice(logger, office.Key);
            return null;
        }

        // Only a region from this site's taxonomy counts, whatever the picker holds.
        var regionKey = source.Contents("region") is { Count: > 0 } picked ? picked[0] : (Guid?)null;

        return new OfficeModel(
            office.Id,
            office.Key,
            Text(office.Value<string>("title")) ?? office.Name,
            office.Url(),
            regions.FirstOrDefault(region => region.Key == regionKey),
            lines,
            city,
            Text(source.Text("stateProvince")),
            Text(source.Text("postalCode")),
            country,
            ContactModel.PhoneLink(source.Text("phone")),
            ContactModel.EmailLink(source.Text("email")),
            Lines(source.Text("openingHours")),
            source.Link("directionsLink"));
    }

    /// <summary>The office page's model. The page and its structured data both need it, so it is built once per request.</summary>
    public OfficeModel? Office(IPublishedContent page)
    {
        ArgumentNullException.ThrowIfNull(page);
        return RequestCache.GetOrAdd(httpContextAccessor, $"{nameof(OfficeCatalog)}:{page.Key:N}", () => Office(page, RegionsFor(page)));
    }

    /// <summary>Offices by key, in the given order, skipping any that are not complete offices in this page's site.</summary>
    public IReadOnlyList<OfficeModel> Offices(IEnumerable<Guid> keys, IPublishedContent page)
    {
        ArgumentNullException.ThrowIfNull(keys);
        ArgumentNullException.ThrowIfNull(page);

        var regions = RegionsFor(page);
        var root = page.Root().Key;
        return [.. keys
            .Select(key => Cache()?.GetById(key))
            .OfType<IPublishedContent>()
            .Where(content => content.Root().Key == root)
            .Select(content => Office(content, regions))
            .OfType<OfficeModel>()];
    }

    /// <summary>
    /// The finder's offices for the query, grouped by region in the taxonomy's order, offices without a region last;
    /// offices sorted by name within each group. The query is checked against what the finder offers.
    /// </summary>
    public OfficeFinderModel Finder(IPublishedContent finder, IReadOnlyDictionary<string, string?> parameters)
    {
        ArgumentNullException.ThrowIfNull(finder);
        ArgumentNullException.ThrowIfNull(parameters);

        var regions = RegionsFor(finder);
        var query = OfficeFinderQuery.Parse(parameters, regions.Select(region => region.Slug).ToHashSet(StringComparer.Ordinal));
        var regionKey = regions.FirstOrDefault(region => region.Slug == query.Region)?.Key;

        // Text with nothing to search for matches nothing; it never falls back to every office.
        var ids = query.HasUnusableText ? [] : search.Search(finder.Id, regionKey, query.Tokens);
        var offices = ids
            .Select(id => Cache()?.GetById(id))
            .OfType<IPublishedContent>()
            .Select(content => Office(content, regions))
            .OfType<OfficeModel>()
            .ToList();

        var groups = regions
            .Select(region => new OfficeGroup(region, Sorted(offices.Where(office => office.Region?.Key == region.Key))))
            .Append(new OfficeGroup(null, Sorted(offices.Where(office => office.Region is null))))
            .Where(group => group.Offices.Count > 0)
            .ToList();

        return new OfficeFinderModel(
            query,
            [.. regions.Select(region => new FilterOption(region.Slug, region.Name, region.Slug == query.Region))],
            groups);
    }

    private static List<OfficeModel> Sorted(IEnumerable<OfficeModel> offices) =>
        [.. offices.OrderBy(office => office.Name, StringComparer.CurrentCultureIgnoreCase)];

    private static List<string> Lines(string? text) =>
        string.IsNullOrWhiteSpace(text) ? [] : [.. text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];

    private static string? Text(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private Umbraco.Cms.Core.PublishedCache.IPublishedContentCache? Cache() =>
        contexts.TryGetUmbracoContext(out var context) ? context.Content : null;

    // Keys only, never content (ES-025).
    [LoggerMessage(Level = LogLevel.Warning, Message = "Left office {OfficeKey} out of lists: its address lines, city or country is missing.")]
    private static partial void LogIncompleteOffice(ILogger logger, Guid officeKey);
}
