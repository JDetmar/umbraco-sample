using Microsoft.AspNetCore.Http;

namespace UmbracoSample.Components.Search;

/// <summary>
/// The search page's query string as the page reads it (docs/components/search.md): the first value of each key, keys
/// compared without case. The search view and the search rate limit both read it here, so the limit counts exactly the
/// requests the page would search for.
/// </summary>
public static class SearchParameters
{
    public static IReadOnlyDictionary<string, string?> From(IQueryCollection query)
    {
        ArgumentNullException.ThrowIfNull(query);
        return query.ToDictionary(pair => pair.Key, pair => pair.Value.FirstOrDefault(), StringComparer.OrdinalIgnoreCase);
    }
}
