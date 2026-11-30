using UmbracoSample.Domain.Offices;

namespace UmbracoSample.Components.Offices;

/// <summary>Schema aliases and the extra Examine fields for offices (docs/components/office-finder.md, "Index fields").</summary>
public static class OfficeFields
{
    public const string OfficeAlias = "office";
    public const string FinderAlias = "officeFinder";
    public const string RegionAlias = "region";

    /// <summary>The region's key, as 32 hex digits: an exact field.</summary>
    public const string RegionField = "sampleRegion";

    /// <summary>The city and postal code as search tokens (<see cref="OfficeFinderQuery.Tokenise"/>), plus the postal code without spaces.</summary>
    public const string PlaceField = "samplePlace";

    /// <summary>The most offices a finder lists; it has no paging (docs/components/office-finder.md).</summary>
    public const int MaxOffices = 500;
}

/// <summary>A region from a site's taxonomy: its key, its name, and the slug the finder filter uses.</summary>
public sealed record RegionModel(Guid Key, string Name, string Slug);

/// <summary>An office as its page, the finder and a contact panel show it, built only from its published fields.</summary>
public sealed record OfficeModel(
    int Id,
    Guid Key,
    string Name,
    string Url,
    RegionModel? Region,
    IReadOnlyList<string> AddressLines,
    string City,
    string? StateProvince,
    string? PostalCode,
    string Country,
    LinkModel? Phone,
    LinkModel? Email,
    IReadOnlyList<string> OpeningHours,
    LinkModel? Directions);

/// <summary>The offices of one region in the finder; <see cref="Region"/> is null for offices without a region.</summary>
public sealed record OfficeGroup(RegionModel? Region, IReadOnlyList<OfficeModel> Offices);

/// <summary>An office finder page (docs/components/office-finder.md).</summary>
public sealed record OfficeFinderModel(OfficeFinderQuery Query, IReadOnlyList<Articles.FilterOption> Regions, IReadOnlyList<OfficeGroup> Groups)
{
    public int Total => Groups.Sum(group => group.Offices.Count);
}

/// <summary>Finds offices. Implemented over Umbraco's external Examine index and by fakes in tests.</summary>
public interface IOfficeSearch
{
    /// <summary>
    /// The ids of the offices below <paramref name="ancestorId"/>, optionally in one region and matching every token as
    /// the start of a word of the city or postal code. At most <see cref="OfficeFields.MaxOffices"/>.
    /// </summary>
    IReadOnlyList<int> Search(int ancestorId, Guid? region, IReadOnlyList<string> tokens);
}
