using Shouldly;

namespace UmbracoSample.Integration.Tests;

[Trait("Category", "Integration")]
public sealed class WalkingSkeletonTests(SiteFixture site)
{
    [Fact]
    public async Task Home_page_renders_seed_content_imported_from_uSync()
    {
        var html = await site.Web.GetStringAsync("/", TestContext.Current.CancellationToken);

        html.ShouldContain("<h1>Example Advisory Group</h1>");
        html.ShouldContain("<html lang=\"en\">");
    }

    [Fact]
    public async Task Every_page_is_branded_with_its_site_root_title()
    {
        // ADR 0020: the header names the site from its root node, so each root in a shared instance names its own site.
        var html = await site.Web.GetStringAsync("/fixture-minimal/", TestContext.Current.CancellationToken);

        html.ShouldContain("<a class=\"c-header__brand\" href=\"/\">Example Advisory Group</a>");
    }

    [Theory]
    [InlineData("/health/ready")]
    [InlineData("/health/live")]
    [InlineData("/health/index")] // ADR 0023: the fixture waited for it, so it reports the finished start-up rebuild.
    public async Task Health_probes_report_healthy_without_details(string path)
    {
        using var response = await site.Web.GetAsync(path, TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        response.IsSuccessStatusCode.ShouldBeTrue();
        body.ShouldBe("Healthy");
    }

    [Fact]
    public void Readiness_does_not_wait_for_the_startup_index_rebuild() =>
        // ADR 0023: the fixture saw /health/index pending while /health/ready was already healthy.
        site.IndexWasPendingWhileReady.ShouldBeTrue();

    [Fact]
    public async Task Schema_matches_the_uSync_files_after_first_boot()
    {
        using var response = await site.Web.GetAsync("/health/schema", TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        body.ShouldBe("Healthy", "ENV-06: the database schema must match the uSync files in source control.");
    }

    [Fact]
    public async Task Stylesheet_built_from_design_tokens_is_served()
    {
        // The seeded site root selects the spruce theme (docs/themes.md); the layout links that bundle, with a content hash.
        var html = await site.Web.GetStringAsync("/", TestContext.Current.CancellationToken);
        var href = System.Text.RegularExpressions.Regex.Match(html, "<link rel=\"stylesheet\" href=\"(?<href>[^\"]+)\"").Groups["href"].Value;
        href.ShouldStartWith("/dist/site-spruce.css?v=");

        using var response = await site.Web.GetAsync(System.Net.WebUtility.HtmlDecode(href), TestContext.Current.CancellationToken);
        var css = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        response.IsSuccessStatusCode.ShouldBeTrue("run make frontend before the integration tests");
        response.Content.Headers.ContentType?.MediaType.ShouldBe("text/css");
        css.ShouldContain("--color-text:");
    }

    [Fact]
    public async Task Navigation_module_is_served_from_the_site_itself()
    {
        using var response = await site.Web.GetAsync("/dist/site.js", TestContext.Current.CancellationToken);
        var script = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        response.IsSuccessStatusCode.ShouldBeTrue("run make frontend before the integration tests");
        response.Content.Headers.ContentType?.MediaType.ShouldBe("text/javascript");
        script.ShouldContain("aria-expanded");
    }

    [Fact]
    public async Task Back_office_is_served()
    {
        using var response = await site.Web.GetAsync("/umbraco", TestContext.Current.CancellationToken);

        response.IsSuccessStatusCode.ShouldBeTrue();
    }
}
