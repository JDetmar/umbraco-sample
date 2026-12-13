using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using UmbracoSample.Security;

namespace UmbracoSample.Components.Themes;

/// <summary>
/// Which theme a request's site wears, and the one stylesheet and tab icon its pages link (docs/themes.md). A theme is brand
/// identity, chosen per site in configuration at deploy time, never by editors: <c>Site:Themes</c> holds a
/// <see cref="SiteThemeOptions.Default"/> and a <see cref="SiteThemeOptions.Sites"/> map keyed by site name (the first
/// label of the site's hostname, ADR 0026). A site with no entry gets the default, and when no default is configured at
/// all, <see cref="Plain"/>. A name this host does not build, including
/// an empty one, stops the site at startup instead of falling back (<see cref="SiteThemeOptionsValidator"/>).
/// This is the only place that names the path of a theme's stylesheet or icon, so moving them means changing this file
/// alone.
/// </summary>
public sealed class SiteTheme(IOptions<SiteThemeOptions> options, SiteNames sites)
{
    /// <summary>The theme of a site that configures none.</summary>
    public const string Plain = "plain";

    /// <summary>
    /// Every theme the front-end build emits a bundle for: one folder each under <c>frontend/tokens/themes</c>. A test
    /// keeps the two lists the same.
    /// </summary>
    public static IReadOnlyList<string> Known { get; } = [Plain, "spruce", "heather", "harbour"];

    /// <summary>The theme for a request host: its site's own entry, else the configured default, else plain.</summary>
    public string For(string? host)
    {
        var configured = options.Value;
        var site = sites.For(host?.Trim().ToLowerInvariant());
        return site is not null && configured.Sites.TryGetValue(site, out var own) ? Normalise(own)
            : configured.Default is { } fallback ? Normalise(fallback)
            : Plain;
    }

    /// <summary>The app-relative path of the stylesheet for a request host, for the layout's <c>link</c>.</summary>
    public string StylesheetPathFor(string? host) => $"~/dist/site-{For(host)}.css";

    /// <summary>
    /// The app-relative path of the tab icon for a request host: its theme's mark, built beside the stylesheet, for the
    /// layout's <c>link rel="icon"</c> and the host's <c>/favicon.ico</c>.
    /// </summary>
    public string IconPathFor(string? host) => $"~/dist/icon-{For(host)}.svg";

    /// <summary>A configured name as the build spells it; the validator has already refused any other name.</summary>
    internal static string Normalise(string theme) => theme.Trim().ToLowerInvariant();
}

/// <summary>The <c>Site:Themes</c> configuration section (docs/themes.md).</summary>
public sealed class SiteThemeOptions
{
    public const string Section = "Site:Themes";

    /// <summary>
    /// The theme of every site without an entry in <see cref="Sites"/>. Leave it out for plain; an empty value is refused,
    /// because it means a setting meant to name a theme names none.
    /// </summary>
    public string? Default { get; set; }

    /// <summary>Theme per site, by site name: the first label of the site's hostname, such as <c>site-a</c> (ADR 0026).</summary>
    public Dictionary<string, string> Sites { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

/// <summary>
/// Refuses a theme this host does not build, or a site name written so that it would never match a request, so a typo in
/// configuration stops the site at startup instead of quietly rendering plain (ES-021).
/// </summary>
public sealed class SiteThemeOptionsValidator(SiteNames sites) : IValidateOptions<SiteThemeOptions>
{
    public ValidateOptionsResult Validate(string? name, SiteThemeOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var failures = new List<string>();
        if (options.Default is { } fallback && !IsKnown(fallback))
        {
            failures.Add($"{SiteThemeOptions.Section}:Default is '{fallback}', which this site does not build; known themes: {string.Join(", ", SiteTheme.Known)}.");
        }

        foreach (var (site, theme) in options.Sites)
        {
            if (!SiteName.IsValid(site))
            {
                failures.Add($"{SiteThemeOptions.Section}:Sites has '{site}', which is not a site name (the first label of the site's hostname, lower-case, ADR 0026).");
            }

            if (!IsKnown(theme))
            {
                failures.Add($"{SiteThemeOptions.Section}:Sites:{site} is '{theme}', which this site does not build; known themes: {string.Join(", ", SiteTheme.Known)}.");
            }
        }

        try
        {
            sites.RequireKnown(options.Sites.Keys, $"{SiteThemeOptions.Section}:Sites");
        }
        catch (InvalidOperationException exception)
        {
            failures.Add(exception.Message);
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    private static bool IsKnown(string theme) => SiteTheme.Known.Contains(SiteTheme.Normalise(theme));
}

public static class SiteThemeServiceCollectionExtensions
{
    /// <summary>Binds and validates <c>Site:Themes</c> at startup, and registers <see cref="SiteTheme"/>.</summary>
    public static IServiceCollection AddSiteThemes(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<SiteThemeOptions>().Bind(configuration.GetSection(SiteThemeOptions.Section)).ValidateOnStart();
        services.AddSingleton<IValidateOptions<SiteThemeOptions>, SiteThemeOptionsValidator>();
        services.AddSiteNames(configuration);
        services.AddSingleton<SiteTheme>();
        return services;
    }
}
