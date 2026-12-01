using System.Net;
using System.Text.RegularExpressions;
using Shouldly;

namespace UmbracoSample.Integration.Tests;

/// <summary>
/// The stylesheet a page links: its site's theme bundle (docs/themes.md). Tests ask the rendered page for it, so only the
/// host's <c>SiteTheme</c> names a bundle path.
/// </summary>
internal static partial class LinkedStylesheet
{
    /// <summary>The stylesheet's address as the page links it, with its content hash, ready to request.</summary>
    public static async Task<string> OfAsync(HttpClient web, string page = "/")
    {
        var html = await web.GetStringAsync(page, TestContext.Current.CancellationToken);
        var href = Link().Match(html).Groups["href"].Value;
        href.ShouldNotBeNullOrEmpty($"{page} links one stylesheet");
        return WebUtility.HtmlDecode(href);
    }

    [GeneratedRegex("<link rel=\"stylesheet\" href=\"(?<href>[^\"]+)\"")]
    private static partial Regex Link();
}
