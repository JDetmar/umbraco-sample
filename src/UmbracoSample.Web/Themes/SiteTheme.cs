namespace UmbracoSample.Web.Themes;

/// <summary>
/// The themes this host builds and the one stylesheet each page links (docs/themes.md). A site root picks its theme on
/// its <c>siteSettings</c> node; anything this host does not build, or nothing, falls back to <see cref="Default"/>.
/// This is the only place that names a theme bundle's path, so moving the bundles means changing this file alone.
/// </summary>
public static class SiteTheme
{
    /// <summary>The theme a site gets when it picks none, or one this host does not build.</summary>
    public const string Default = "plain";

    /// <summary>
    /// Every theme the front-end build emits a bundle for: one folder each under <c>frontend/tokens/themes</c>. A
    /// repository test keeps the two lists the same, and the back office's theme dropdown offers the same names.
    /// </summary>
    public static IReadOnlyList<string> Known { get; } = ["plain", "spruce"];

    /// <summary>The theme to render: the picked one when this host builds it (any case, trimmed), else the default.</summary>
    public static string Resolve(string? picked) =>
        Known.FirstOrDefault(theme => string.Equals(theme, picked?.Trim(), StringComparison.OrdinalIgnoreCase)) ?? Default;

    /// <summary>The app-relative path of the stylesheet for the picked theme, for the layout's <c>link</c>.</summary>
    public static string StylesheetPath(string? picked) => $"~/dist/site-{Resolve(picked)}.css";
}
