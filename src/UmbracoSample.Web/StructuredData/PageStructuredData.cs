using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace UmbracoSample.Web.StructuredData;

/// <summary>A page as structured data sees it: its own name, address and place in the site.</summary>
/// <param name="Name">The page title.</param>
/// <param name="Description">The meta description, if the page has one.</param>
/// <param name="Url">The page's absolute canonical URL.</param>
/// <param name="Modified">When the published version was last updated.</param>
/// <param name="Trail">Every page from the site root down to this one, this one last.</param>
/// <param name="Faq">The questions and answers the page shows in FAQ mode; empty for most pages.</param>
/// <param name="Article">What an article page shows about itself; null for other pages.</param>
public sealed record PageFacts(string Name, string? Description, Uri Url, DateTimeOffset Modified, IReadOnlyList<(string Name, Uri Url)> Trail, IReadOnlyList<(string Question, string Answer)>? Faq = null, ArticleFacts? Article = null);

/// <summary>An article as its page shows it: headline, publish date, author line, the site that publishes it, and its image.</summary>
public sealed record ArticleFacts(string Headline, DateOnly DatePublished, string? Author, string Publisher, Uri? Image);

/// <summary>
/// Schema.org JSON-LD for a page (ARC-08): a WebPage inside its WebSite, with a breadcrumb trail, so search engines
/// and AI readers get the title, summary, address and hierarchy without parsing markup. The output is embedded in a
/// <c>&lt;script type="application/ld+json"&gt;</c> block, which browsers never execute; the content security policy
/// is unchanged (ADR 0008).
/// </summary>
public static class PageStructuredData
{
    // The default encoder escapes <, >, & and quotes as \u sequences, so editor text can never close the script
    // block or open markup, whatever it contains.
    private static readonly JsonSerializerOptions Options = new() { Encoder = JavaScriptEncoder.Default };

    /// <summary>
    /// Builds the JSON-LD from URLs as Umbraco renders them, or returns null if the page itself has no absolute URL
    /// (Umbraco renders "#" for content it cannot route). Unroutable ancestors are left out of the breadcrumb. Never
    /// throws for such content, so structured data can never take a page down.
    /// </summary>
    public static string? TryBuild(string name, string? description, string pageUrl, DateTimeOffset modified, IEnumerable<(string Name, string Url)> rootToPage, IReadOnlyList<(string Question, string Answer)>? faq = null, ArticleFacts? article = null)
    {
        if (!Uri.TryCreate(pageUrl, UriKind.Absolute, out var url))
        {
            return null;
        }

        var trail = new List<(string Name, Uri Url)>();
        foreach (var (itemName, itemUrl) in rootToPage)
        {
            if (Uri.TryCreate(itemUrl, UriKind.Absolute, out var item) && item != url)
            {
                trail.Add((itemName, item));
            }
        }

        trail.Add((name, url));
        return Build(new PageFacts(name, description, url, modified, trail, faq, article));
    }

    public static string Build(PageFacts page)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (page.Trail.Count == 0 || page.Trail[^1].Url != page.Url)
        {
            throw new ArgumentException("The trail must end with the page itself.", nameof(page));
        }

        var site = page.Trail[0];
        var webPage = new JsonObject
        {
            ["@type"] = "WebPage",
            ["@id"] = page.Url.AbsoluteUri,
            ["url"] = page.Url.AbsoluteUri,
            ["name"] = page.Name,
            ["inLanguage"] = "en",
            ["dateModified"] = page.Modified.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ", System.Globalization.CultureInfo.InvariantCulture),
            ["isPartOf"] = new JsonObject { ["@id"] = SiteId(site.Url) },
        };
        if (!string.IsNullOrWhiteSpace(page.Description))
        {
            webPage["description"] = page.Description;
        }

        // An accordion in FAQ mode makes the page an FAQPage too, built only from the questions and answers it shows
        // (docs/components/accordion.md).
        var faq = (page.Faq ?? []).Where(item => !string.IsNullOrWhiteSpace(item.Question) && !string.IsNullOrWhiteSpace(item.Answer)).ToList();
        if (faq.Count > 0)
        {
            webPage["@type"] = new JsonArray("WebPage", "FAQPage");
            var questions = new JsonArray();
            foreach (var (question, answer) in faq)
            {
                questions.Add(new JsonObject
                {
                    ["@type"] = "Question",
                    ["name"] = question,
                    ["acceptedAnswer"] = new JsonObject { ["@type"] = "Answer", ["text"] = answer },
                });
            }

            webPage["mainEntity"] = questions;
        }

        var graph = new JsonArray
        {
            new JsonObject
            {
                ["@type"] = "WebSite",
                // Its own identifier, so on the home page the site and the page stay two nodes.
                ["@id"] = SiteId(site.Url),
                ["url"] = site.Url.AbsoluteUri,
                ["name"] = site.Name,
            },
            webPage,
        };

        // An article is described by its own node, built from what its page shows (docs/components/articles.md).
        if (page.Article is { } article)
        {
            var node = new JsonObject
            {
                ["@type"] = "Article",
                ["@id"] = $"{page.Url.AbsoluteUri}#article",
                ["headline"] = article.Headline,
                ["datePublished"] = article.DatePublished.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
                ["mainEntityOfPage"] = new JsonObject { ["@id"] = page.Url.AbsoluteUri },
                ["publisher"] = new JsonObject { ["@type"] = "Organization", ["name"] = article.Publisher },
            };
            if (!string.IsNullOrWhiteSpace(article.Author))
            {
                node["author"] = new JsonObject { ["@type"] = "Person", ["name"] = article.Author };
            }

            if (article.Image is { } image)
            {
                node["image"] = image.AbsoluteUri;
            }

            graph.Add(node);
        }

        if (page.Trail.Count > 1)
        {
            var items = new JsonArray();
            for (var i = 0; i < page.Trail.Count; i++)
            {
                items.Add(new JsonObject
                {
                    ["@type"] = "ListItem",
                    ["position"] = i + 1,
                    ["name"] = page.Trail[i].Name,
                    ["item"] = page.Trail[i].Url.AbsoluteUri,
                });
            }

            webPage["breadcrumb"] = new JsonObject { ["@type"] = "BreadcrumbList", ["itemListElement"] = items };
        }

        return new JsonObject { ["@context"] = "https://schema.org", ["@graph"] = graph }.ToJsonString(Options);
    }

    private static string SiteId(Uri root) => $"{root.AbsoluteUri}#website";
}
