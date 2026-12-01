namespace UmbracoSample.Security;

/// <summary>An approved third-party origin, what it is for, and the resource kinds it may serve.</summary>
/// <param name="Origin">An exact https origin, such as https://cdn.example.com.</param>
/// <param name="Purpose">Why the site loads from it; required.</param>
/// <param name="Kinds">The resource kinds it may serve; it goes only into those directives.</param>
/// <param name="Sites">
/// The sites it applies to, by site name (the first label of the site's hostname, such as <c>site-a</c>; ADR 0026), so
/// that one site's tag never widens another site's policy in a shared instance (ADR 0020). Null applies it to every
/// site; an empty set is rejected, so "every site" has one spelling.
/// </param>
public sealed record ThirdPartyOrigin(string Origin, string Purpose, IReadOnlySet<ResourceKind> Kinds, IReadOnlySet<string>? Sites = null)
{
    /// <summary>True if the entry applies to pages of <paramref name="site"/>; a null site matches only unscoped entries.</summary>
    public bool AppliesTo(string? site) =>
        Sites is null || (site is not null && Sites.Contains(site, StringComparer.OrdinalIgnoreCase));
}

/// <summary>The kinds of resource a page loads, one per content security policy fetch directive.</summary>
public enum ResourceKind
{
    Script,
    Style,
    Image,
    Font,
    Connect,
    Frame,
}
