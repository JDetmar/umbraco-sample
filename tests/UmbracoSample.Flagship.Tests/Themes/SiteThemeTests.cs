using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Shouldly;
using UmbracoSample.Components.Themes;

namespace UmbracoSample.Flagship.Tests.Themes;

/// <summary>
/// Each site's theme comes from configuration, keyed by site name (ADR 0026); a site without one, or a host that is not a
/// configured hostname, gets the default, and with none configured, plain. A theme this host does not build stops the site at startup (docs/themes.md).
/// </summary>
public sealed class SiteThemeTests
{
    [Theory]
    [InlineData("sample.example.test", "spruce")]
    [InlineData("SAMPLE.example.test", "spruce")]
    [InlineData("other.example.test", "plain")]
    [InlineData("sample.attacker.test", "plain")]
    [InlineData("localhost", "plain")]
    [InlineData(null, "plain")]
    public void A_site_gets_its_own_theme_and_any_other_host_the_default(string? host, string expected) =>
        Theme(
            ("Site:Hostnames:0", "sample.example.test"),
            ("Site:Hostnames:1", "other.example.test"),
            ("Site:Themes:Default", "plain"),
            ("Site:Themes:Sites:sample", "spruce")).For(host).ShouldBe(expected);

    [Fact]
    public void A_theme_for_a_site_no_hostname_names_stops_startup() =>
        Should.Throw<OptionsValidationException>(() => Theme(("Site:Hostnames:0", "new.example.test"), ("Site:Themes:Sites:old", "spruce")).For("new.example.test"))
            .Message.ShouldContain("'old'");

    [Fact]
    public void With_nothing_configured_every_host_is_plain() =>
        Theme().For("sample.example.test").ShouldBe(SiteTheme.Plain);

    [Fact]
    public void A_configured_default_applies_to_every_host_without_its_own() =>
        Theme(("Site:Themes:Default", " Spruce ")).For("any.example.test").ShouldBe("spruce");

    [Fact]
    public void The_stylesheet_is_the_theme_bundle() =>
        Theme(("Site:Themes:Default", "spruce")).StylesheetPathFor("any.example.test").ShouldBe("~/dist/site-spruce.css");

    [Fact]
    public void The_tab_icon_is_the_sites_theme_icon() =>
        Theme(
            ("Site:Hostnames:0", "sample.example.test"),
            ("Site:Themes:Default", "spruce"),
            ("Site:Themes:Sites:sample", "heather")).IconPathFor("sample.example.test").ShouldBe("~/dist/icon-heather.svg");

    [Theory]
    [InlineData("Site:Themes:Default", "neon", "Default is 'neon'")]
    [InlineData("Site:Themes:Default", "../secrets", "Default is '../secrets'")]
    [InlineData("Site:Themes:Default", "", "Default is ''")]
    [InlineData("Site:Themes:Default", "   ", "Default is '   '")]
    [InlineData("Site:Themes:Sites:sample", "neon", "Sites:sample is 'neon'")]
    [InlineData("Site:Themes:Sites:sample.example.test", "spruce", "Sites has 'sample.example.test'")]
    [InlineData("Site:Themes:Sites:Sample", "spruce", "Sites has 'Sample'")]
    public void A_theme_the_site_does_not_build_or_a_site_name_that_never_matches_stops_startup(string key, string value, string message) =>
        Should.Throw<OptionsValidationException>(() => Theme((key, value)).For("any.example.test")).Message.ShouldContain(message);

    [Fact]
    public async Task A_host_with_an_unknown_theme_does_not_start()
    {
        // The same registration the site uses, in a minimal host: ValidateOnStart runs when the host starts.
        var builder = Host.CreateApplicationBuilder();
        builder.Configuration.AddInMemoryCollection([new KeyValuePair<string, string?>("Site:Themes:Default", "neon")]);
        builder.Services.AddSiteThemes(builder.Configuration);
        using var host = builder.Build();

        var failure = await Should.ThrowAsync<OptionsValidationException>(() => host.StartAsync(TestContext.Current.CancellationToken));
        failure.Message.ShouldContain("Default is 'neon'");
    }

    [Fact]
    public async Task A_host_with_a_known_theme_starts()
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Configuration.AddInMemoryCollection([new KeyValuePair<string, string?>("Site:Themes:Default", "spruce")]);
        builder.Services.AddSiteThemes(builder.Configuration);
        using var host = builder.Build();

        await host.StartAsync(TestContext.Current.CancellationToken);
        await host.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public void The_default_theme_is_one_this_host_builds() => SiteTheme.Known.ShouldContain(SiteTheme.Plain);

    [Fact]
    public void The_host_and_the_front_end_build_name_the_same_themes()
    {
        var built = Directory.GetDirectories(Path.Join(RepositoryRoot(), "frontend", "tokens", "themes")).Select(Path.GetFileName).Order().ToList();

        SiteTheme.Known.Order().ToList().ShouldBe(built!, customMessage: "a bundle for every theme the host links, and no other");
    }

    [Fact]
    public void Every_theme_is_rendered_by_the_e2e_suite()
    {
        // The flagship wears its development default on localhost, and the AppHost serves it in every other theme on that
        // theme's *.localhost hostname, so axe and the visual baselines see every component in every theme
        // (e2e/tests/pages.mjs). A theme added to the host without a hostname and an e2e entry would go unrendered.
        var root = RepositoryRoot();
        var appHost = File.ReadAllText(Path.Join(root, "src", "UmbracoSample.AppHost", "AppHost.cs"));
        var pages = File.ReadAllText(Path.Join(root, "e2e", "tests", "pages.mjs"));
        var development = JsonNode.Parse(File.ReadAllText(Path.Join(root, "src", "UmbracoSample.Flagship", "appsettings.Development.json")));

        var hosted = Names(Regex.Match(appHost, @"string\[\] otherThemes = \[(?<names>[^\]]*)\];"), "AppHost.cs declares otherThemes");
        var scanned = Names(Regex.Match(pages, @"export const otherThemes = \[(?<names>[^\]]*)\];"), "pages.mjs declares otherThemes");
        var flagship = Regex.Match(pages, @"export const flagshipTheme = '(?<name>[a-z]+)';").Groups["name"].Value;
        var configured = development?["Site"]?["Themes"]?["Default"]?.GetValue<string>();

        flagship.ShouldBe(configured, customMessage: "pages.mjs's flagshipTheme is the theme the flagship wears on localhost");
        hosted.ShouldBe(scanned, customMessage: "the AppHost serves each theme the e2e suite visits, in the same order");
        scanned.ShouldNotContain(flagship);
        scanned.Append(flagship).Order().ToList().ShouldBe(SiteTheme.Known.Order().ToList(), customMessage: "every theme the host builds is rendered, once");
    }

    private static List<string> Names(Match declaration, string what)
    {
        declaration.Success.ShouldBeTrue(customMessage: what);
        return Regex.Matches(declaration.Groups["names"].Value, "[\"'](?<name>[^\"']+)[\"']").Select(m => m.Groups["name"].Value).ToList();
    }

    private static SiteTheme Theme(params (string Key, string Value)[] settings)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(settings.Select(s => new KeyValuePair<string, string?>(s.Key, s.Value)))
            .Build();
        return new ServiceCollection().AddSiteThemes(configuration).BuildServiceProvider().GetRequiredService<SiteTheme>();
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
