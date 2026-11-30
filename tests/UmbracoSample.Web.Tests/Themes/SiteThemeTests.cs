using System.Text.Json;
using System.Xml.Linq;
using Shouldly;
using UmbracoSample.Web.Themes;

namespace UmbracoSample.Web.Tests.Themes;

/// <summary>A site root's theme picks its stylesheet; anything unknown, or nothing, gets the plain one (docs/themes.md).</summary>
public sealed class SiteThemeTests
{
    [Theory]
    [InlineData("Spruce", "~/dist/site-spruce.css")]
    [InlineData(" spruce ", "~/dist/site-spruce.css")]
    [InlineData("Plain", "~/dist/site-plain.css")]
    [InlineData(null, "~/dist/site-plain.css")]
    [InlineData("", "~/dist/site-plain.css")]
    [InlineData("   ", "~/dist/site-plain.css")]
    [InlineData("neon", "~/dist/site-plain.css")]
    [InlineData("../secrets", "~/dist/site-plain.css")]
    public void A_picked_theme_links_its_bundle_and_anything_else_links_plain(string? picked, string expected) =>
        SiteTheme.StylesheetPath(picked).ShouldBe(expected);

    [Fact]
    public void The_default_is_a_theme_this_host_builds() => SiteTheme.Known.ShouldContain(SiteTheme.Default);

    [Fact]
    public void The_host_the_front_end_build_and_the_back_office_name_the_same_themes()
    {
        var root = RepositoryRoot();
        var built = Directory.GetDirectories(Path.Join(root, "frontend", "tokens", "themes")).Select(Path.GetFileName).Order().ToList();
        var config = XDocument.Load(Path.Join(root, "src", "UmbracoSample.Web", "uSync", "v17", "DataTypes", "SiteTheme.config")).Root!.Element("Config")!.Value;
        var offered = JsonDocument.Parse(config).RootElement.GetProperty("items").EnumerateArray().Select(item => item.GetString()!.ToLowerInvariant()).Order().ToList();

        SiteTheme.Known.Order().ToList().ShouldBe(built!, customMessage: "a bundle for every theme the host links, and no other");
        offered.ShouldBe([.. SiteTheme.Known.Order()], customMessage: "the back office offers exactly the themes the host renders");
    }

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Join(directory.FullName, "UmbracoSample.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }
}
