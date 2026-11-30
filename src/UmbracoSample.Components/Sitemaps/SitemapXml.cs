using System.Globalization;
using System.Text;
using System.Xml;

namespace UmbracoSample.Components.Sitemaps;

/// <summary>One page in a sitemap: its absolute address and the day it last changed.</summary>
public sealed record SitemapEntry(Uri Location, DateOnly LastModified);

/// <summary>
/// Writes a sitemap in the sitemaps.org 0.9 format (docs/components/sitemap.md). Pure, so the shape, the encoding and
/// the cap are unit-tested (<c>SitemapContractTests</c>); the XML writer escapes every value.
/// </summary>
public static class SitemapXml
{
    public const string Namespace = "http://www.sitemaps.org/schemas/sitemap/0.9";

    /// <summary>The most addresses one sitemap may hold under the protocol; a site past it needs a sitemap index.</summary>
    public const int MaxEntries = 50_000;

    public static string Write(IEnumerable<SitemapEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);

        var builder = new StringBuilder();
        using (var writer = XmlWriter.Create(builder, new XmlWriterSettings { Indent = true, Encoding = Encoding.UTF8, OmitXmlDeclaration = false }))
        {
            writer.WriteStartDocument();
            writer.WriteStartElement("urlset", Namespace);
            foreach (var entry in entries.Take(MaxEntries))
            {
                if (!entry.Location.IsAbsoluteUri)
                {
                    continue;
                }

                writer.WriteStartElement("url", Namespace);
                writer.WriteElementString("loc", Namespace, entry.Location.AbsoluteUri);
                writer.WriteElementString("lastmod", Namespace, entry.LastModified.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
                writer.WriteEndElement();
            }

            writer.WriteEndElement();
            writer.WriteEndDocument();
        }

        // StringBuilder output declares UTF-16; the response is UTF-8, so the declaration says so.
        return builder.ToString().Replace("encoding=\"utf-16\"", "encoding=\"utf-8\"", StringComparison.Ordinal);
    }

    /// <summary>The robots.txt for a site: every page may be crawled, and the sitemap is at <paramref name="sitemap"/>.</summary>
    public static string Robots(Uri sitemap)
    {
        ArgumentNullException.ThrowIfNull(sitemap);
        return $"User-agent: *\nDisallow:\n\nSitemap: {sitemap.AbsoluteUri}\n";
    }
}
