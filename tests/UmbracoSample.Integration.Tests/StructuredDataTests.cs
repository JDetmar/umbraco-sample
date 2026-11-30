using System.Text.Json;
using System.Text.RegularExpressions;
using Shouldly;

namespace UmbracoSample.Integration.Tests;

/// <summary>Every page carries one JSON-LD block that describes it at its real address (ARC-08).</summary>
[Trait("Category", "Integration")]
public sealed partial class StructuredDataTests(SiteFixture site)
{
    public static TheoryData<string> Pages => ["/", "/fixture-empty/", "/fixture-minimal/", "/fixture-maximal/", "/fixture-articles/", "/fixture-articles/designing-forms-everyone-can-finish/", "/fixture-leadership/", "/people/alex-example/", "/fixture-offices/", "/fixture-offices/northbridge-office/", "/fixture-expertise/", "/fixture-expertise/manufacturing/", "/fixture-expertise/risk-advisory/", "/search/", "/enterprise-advisory/financial-services/", "/media-centre/", "/news-and-insights/five-questions-to-ask-before-a-transformation/"];

    [Theory]
    [MemberData(nameof(Pages))]
    public async Task Each_page_describes_itself_as_a_web_page_in_the_site(string path)
    {
        var html = await site.Web.GetStringAsync(path, TestContext.Current.CancellationToken);

        var block = JsonLd().Matches(html).ShouldHaveSingleItem();
        using var json = JsonDocument.Parse(block.Groups["json"].Value);
        var graph = json.RootElement.GetProperty("@graph").EnumerateArray().ToList();
        var page = graph.Single(node => IsType(node, "WebPage"));
        var webSite = graph.Single(node => IsType(node, "WebSite"));

        new Uri(page.GetProperty("url").GetString()!).AbsolutePath.ShouldBe(path);
        page.GetProperty("name").GetString().ShouldNotBeNullOrWhiteSpace();
        page.GetProperty("isPartOf").GetProperty("@id").GetString().ShouldBe(webSite.GetProperty("@id").GetString());
        new Uri(webSite.GetProperty("url").GetString()!).AbsolutePath.ShouldBe("/");

        page.GetProperty("@id").GetString().ShouldNotBe(webSite.GetProperty("@id").GetString());
        var modified = page.GetProperty("dateModified").GetString()!;
        modified.ShouldEndWith("Z");
        DateTimeOffset.Parse(modified, System.Globalization.CultureInfo.InvariantCulture).ShouldBeLessThanOrEqualTo(DateTimeOffset.UtcNow.AddMinutes(5));

        if (path == "/")
        {
            page.TryGetProperty("breadcrumb", out _).ShouldBeFalse();
        }
        else
        {
            var trail = page.GetProperty("breadcrumb").GetProperty("itemListElement").EnumerateArray().ToList();
            trail.Select(item => item.GetProperty("position").GetInt32()).ShouldBe(Enumerable.Range(1, trail.Count));
            trail[0].GetProperty("item").GetString().ShouldBe(webSite.GetProperty("url").GetString());
            trail[^1].GetProperty("item").GetString().ShouldBe(page.GetProperty("url").GetString());
        }
    }

    /// <summary>True when the node's @type is this type, written alone or in a list (a page can be a WebPage and an FAQPage).</summary>
    internal static bool IsType(JsonElement node, string type)
    {
        var value = node.GetProperty("@type");
        return value.ValueKind == JsonValueKind.Array
            ? value.EnumerateArray().Any(item => item.GetString() == type)
            : value.GetString() == type;
    }

    [GeneratedRegex("<script type=\"application/ld\\+json\">(?<json>.*?)</script>", RegexOptions.Singleline)]
    private static partial Regex JsonLd();
}
