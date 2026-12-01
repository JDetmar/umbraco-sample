using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace UmbracoSample.Components.StructuredData;

/// <summary>A page as structured data sees it: its own name, address and place in the site.</summary>
/// <param name="Name">The page title.</param>
/// <param name="Description">The meta description, if the page has one.</param>
/// <param name="Url">The page's absolute canonical URL.</param>
/// <param name="Modified">When the published version was last updated.</param>
/// <param name="Trail">Every page from the site root down to this one, this one last.</param>
/// <param name="Faq">The questions and answers the page shows in FAQ mode; empty for most pages.</param>
/// <param name="Article">What an article page shows about itself; null for other pages.</param>
/// <param name="Person">What a bio page shows about its person; null for other pages.</param>
/// <param name="Office">What an office page shows about its office; null for other pages.</param>
public sealed record PageFacts(string Name, string? Description, Uri Url, DateTimeOffset Modified, IReadOnlyList<(string Name, Uri Url)> Trail, IReadOnlyList<(string Question, string Answer)>? Faq = null, ArticleFacts? Article = null, PersonFacts? Person = null, OfficeFacts? Office = null);

/// <summary>An article as its page shows it: headline, publish date, author (linked when a person was picked), publisher and image.</summary>
public sealed record ArticleFacts(string Headline, DateOnly DatePublished, string? Author, string Publisher, Uri? Image, Uri? AuthorUrl = null);

/// <summary>A person as their bio page shows them.</summary>
public sealed record PersonFacts(string Name, string JobTitle, string Organisation, Uri? Image, string? Email, string? Telephone);

/// <summary>An office as its page shows it: name, postal address, phone and email.</summary>
public sealed record OfficeFacts(string Name, IReadOnlyList<string> StreetLines, string City, string? Region, string? PostalCode, string Country, string? Telephone, string? Email);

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
    public static string? TryBuild(string name, string? description, string pageUrl, DateTimeOffset modified, IEnumerable<(string Name, string Url)> rootToPage, IReadOnlyList<(string Question, string Answer)>? faq = null, ArticleFacts? article = null, PersonFacts? person = null, OfficeFacts? office = null)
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
        return Build(new PageFacts(name, description, url, modified, trail, faq, article, person, office));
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
                var author = new JsonObject { ["@type"] = "Person", ["name"] = article.Author };
                if (article.AuthorUrl is { } authorUrl)
                {
                    author["url"] = authorUrl.AbsoluteUri;
                }

                node["author"] = author;
            }

            if (article.Image is { } image)
            {
                node["image"] = image.AbsoluteUri;
            }

            graph.Add(node);
        }

        // A bio page describes its person (docs/components/people.md).
        if (page.Person is { } person)
        {
            var node = new JsonObject
            {
                ["@type"] = "Person",
                ["@id"] = $"{page.Url.AbsoluteUri}#person",
                ["name"] = person.Name,
                ["jobTitle"] = person.JobTitle,
                ["url"] = page.Url.AbsoluteUri,
                ["mainEntityOfPage"] = new JsonObject { ["@id"] = page.Url.AbsoluteUri },
                ["worksFor"] = new JsonObject { ["@type"] = "Organization", ["name"] = person.Organisation },
            };
            Add(node, "image", person.Image?.AbsoluteUri);
            Add(node, "email", person.Email);
            Add(node, "telephone", person.Telephone);
            graph.Add(node);
        }

        // An office page describes its office and its postal address (docs/components/office-finder.md).
        if (page.Office is { } office)
        {
            var address = new JsonObject
            {
                ["@type"] = "PostalAddress",
                ["streetAddress"] = string.Join(", ", office.StreetLines),
                ["addressLocality"] = office.City,
                ["addressCountry"] = office.Country,
            };
            Add(address, "addressRegion", office.Region);
            Add(address, "postalCode", office.PostalCode);
            var node = new JsonObject
            {
                ["@type"] = "LocalBusiness",
                ["@id"] = $"{page.Url.AbsoluteUri}#office",
                ["name"] = office.Name,
                ["url"] = page.Url.AbsoluteUri,
                ["address"] = address,
            };
            Add(node, "telephone", office.Telephone);
            Add(node, "email", office.Email);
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

    private static void Add(JsonObject node, string name, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            node[name] = value;
        }
    }

    private static string SiteId(Uri root) => $"{root.AbsoluteUri}#website";
}
