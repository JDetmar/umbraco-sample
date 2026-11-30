using Microsoft.AspNetCore.Http;

namespace UmbracoSample.Components;

/// <summary>
/// Keeps a value for the rest of the request. A page's view and the layout's structured data both need the same model,
/// so it is built once; outside a request the value is simply built each time.
/// </summary>
public static class RequestCache
{
    public static T GetOrAdd<T>(IHttpContextAccessor accessor, string key, Func<T> build)
    {
        ArgumentNullException.ThrowIfNull(accessor);
        ArgumentNullException.ThrowIfNull(build);

        var items = accessor.HttpContext?.Items;
        if (items?.TryGetValue(key, out var cached) == true)
        {
            return (T)cached!;
        }

        var value = build();
        if (items is not null)
        {
            items[key] = value;
        }

        return value;
    }
}
