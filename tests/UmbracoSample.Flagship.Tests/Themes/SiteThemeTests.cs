using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Shouldly;
using UmbracoSample.Components.Themes;

namespace UmbracoSample.Flagship.Tests.Themes;

/// <summary>
/// Each hostname's theme comes from configuration; a host without one gets the default, and with none configured,
/// plain. A theme this host does not build stops the site at startup (docs/themes.md).
/// </summary>
public sealed class SiteThemeTests
{
    [Theory]
    [InlineData("sample.example.test", "spruce")]
    [InlineData("SAMPLE.example.test", "spruce")]
    [InlineData("other.example.test", "plain")]
    [InlineData("localhost", "plain")]
    [InlineData(null, "plain")]
    public void A_host_gets_its_own_theme_and_any_other_host_the_default(string? host, string expected) =>
        Theme(("Site:Themes:Default", "plain"), ("Site:Themes:Hosts:sample.example.test", "spruce")).For(host).ShouldBe(expected);

    [Fact]
    public void With_nothing_configured_every_host_is_plain() =>
        Theme().For("sample.example.test").ShouldBe(SiteTheme.Plain);

    [Fact]
    public void A_configured_default_applies_to_every_host_without_its_own() =>
        Theme(("Site:Themes:Default", " Spruce ")).For("any.example.test").ShouldBe("spruce");

    [Fact]
    public void The_stylesheet_is_the_theme_bundle() =>
        Theme(("Site:Themes:Default", "spruce")).StylesheetPathFor("any.example.test").ShouldBe("~/dist/site-spruce.css");

    [Theory]
    [InlineData("Site:Themes:Default", "neon", "Default is 'neon'")]
    [InlineData("Site:Themes:Default", "../secrets", "Default is '../secrets'")]
    [InlineData("Site:Themes:Default", "", "Default is ''")]
    [InlineData("Site:Themes:Default", "   ", "Default is '   '")]
    [InlineData("Site:Themes:Hosts:sample.example.test", "neon", "Hosts:sample.example.test is 'neon'")]
    [InlineData("Site:Themes:Hosts:localhost", "spruce", "Hosts has 'localhost'")]
    [InlineData("Site:Themes:Hosts:Sample.Example.test", "spruce", "Hosts has 'Sample.Example.test'")]
    public void A_theme_the_site_does_not_build_or_a_host_that_never_matches_stops_startup(string key, string value, string message) =>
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
