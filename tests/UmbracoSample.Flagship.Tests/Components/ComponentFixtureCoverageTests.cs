using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Shouldly;
using UmbracoSample.Tests.Support;

namespace UmbracoSample.Flagship.Tests.Components;

/// <summary>
/// Fails when a block editors can add to a page has no fixture (TST-05, ES-035). Reads the <c>Page blocks</c> data type
/// and the seeded fixture pages from uSync, so a component added in the back office but left off the fixtures, or off
/// <see cref="PageComponents"/>, breaks the fast build instead of going untested by the integration, axe and visual
/// suites that render those pages.
/// </summary>
public sealed class ComponentFixtureCoverageTests
{
    private const string PageBlocksAlias = "Page blocks";

    private static readonly string Root = RepositoryRoot();

    /// <summary>The shared schema (ADR 0025): element types and the Page blocks data type.</summary>
    private static readonly string SharedSchema = Path.Join(Root, "src", "UmbracoSample.Schema", "uSync", "Root");

    /// <summary>The flagship's own uSync folder: the fixture pages.</summary>
    private static readonly string HostUSync = Path.Join(Root, "src", "UmbracoSample.Flagship", "uSync", "v17");

    /// <summary>Where a component view can live, the host first because its view wins over the shared one (ADR 0024).</summary>
    private static readonly string[] ViewProjects = ["UmbracoSample.Flagship", "UmbracoSample.Views"];

    private static readonly Dictionary<string, string> ElementTypeAliasByKey =
        Directory.EnumerateFiles(Path.Join(SharedSchema, "ContentTypes"), "*.config")
            .Select(file => XDocument.Load(file).Root!)
            .ToDictionary(type => (string)type.Attribute("Key")!, type => (string)type.Attribute("Alias")!, StringComparer.OrdinalIgnoreCase);

    public static TheoryData<string> Components => [.. PageComponents.All.Select(component => component.Alias)];

    [Fact]
    public void Every_block_allowed_on_a_page_is_listed_with_its_fixtures()
    {
        var allowed = AllowedPageBlocks();

        allowed.Except(PageComponents.All.Select(c => c.Alias)).ShouldBeEmpty(
            "add each new block to tests/Shared/PageComponents.cs with its view, root class and fixture pages, and add it to those fixtures");
        PageComponents.All.Select(c => c.Alias).Except(allowed).ShouldBeEmpty(
            "a block removed from the Page blocks data type must also leave tests/Shared/PageComponents.cs");
        PageComponents.All.Select(c => c.Alias).ShouldBeUnique();
    }

    [Theory]
    [MemberData(nameof(Components))]
    public void Each_component_is_on_its_fixture_pages(string alias)
    {
        var component = PageComponents.All.Single(c => c.Alias == alias);

        component.FixturePages.ShouldNotBeEmpty();
        foreach (var page in component.FixturePages)
        {
            TopLevelBlocks(page).ShouldContain(alias, $"{alias} is missing from /{page}/: add it in the back office and commit the uSync export");
        }
    }

    [Theory]
    [MemberData(nameof(Components))]
    public void A_component_off_a_default_fixture_or_on_pages_of_its_own_says_why(string alias)
    {
        var component = PageComponents.All.Single(c => c.Alias == alias);
        string[] defaults = [PageComponents.Minimal, PageComponents.Maximal];
        var skipped = defaults.Except(component.FixturePages).ToList();
        var others = component.FixturePages.Except(defaults).ToList();

        if (skipped.Count == 0 && others.Count == 0)
        {
            component.Reason.ShouldBeNull("a component exactly on both default fixtures needs no reason");
            return;
        }

        component.Reason.ShouldNotBeNullOrWhiteSpace(skipped.Count > 0
            ? $"{alias} is not on /{string.Join("/, /", skipped)}/: give the reason"
            : $"{alias} has pages of its own, /{string.Join("/, /", others)}/: give the reason");
        foreach (var page in skipped)
        {
            TopLevelBlocks(page).ShouldNotContain(alias, $"{alias} is now on /{page}/: list that page and drop the stale reason");
        }
    }

    [Theory]
    [MemberData(nameof(Components))]
    public void Each_component_view_has_the_listed_root_class(string alias)
    {
        // The integration test looks for this class on the rendered fixtures, so it must be the one the view emits.
        var component = PageComponents.All.Single(c => c.Alias == alias);
        var relative = Path.Join("Views", "Partials", "Components", $"{component.View}.cshtml");
        var view = ViewProjects
            .Select(project => Path.Join(Root, "src", project, relative))
            .FirstOrDefault(File.Exists);

        view.ShouldNotBeNull($"{alias}: no view at {relative} in the host or in UmbracoSample.Views");
        // The class ends at the quote, a space before a modifier, or a Razor expression that adds one.
        File.ReadAllText(view).ShouldMatch(
            $"class=\"{Regex.Escape(component.Root)}[\"\\s@]",
            $"{component.View}.cshtml has no element whose class starts with {component.Root}");
    }

    private static List<string> AllowedPageBlocks()
    {
        var dataType = Directory.EnumerateFiles(Path.Join(SharedSchema, "DataTypes"), "*.config")
            .Select(file => XDocument.Load(file).Root!)
            .Single(type => (string?)type.Attribute("Alias") == PageBlocksAlias);
        using var config = JsonDocument.Parse(dataType.Element("Config")!.Value);

        return [.. config.RootElement.GetProperty("blocks").EnumerateArray()
            .Select(block => ElementTypeAliasByKey[block.GetProperty("contentElementTypeKey").GetString()!])];
    }

    private static List<string> TopLevelBlocks(string fixturePage)
    {
        var content = XDocument.Load(Path.Join(HostUSync, "Content", $"{fixturePage}.config")).Root!;
        var value = content.Element("Properties")?.Element("blocks")?.Element("Value")?.Value;
        if (string.IsNullOrWhiteSpace(value))
        {
            return [];
        }

        // The layout decides what renders; a block left in contentData but not in the layout is an orphan.
        using var blocks = JsonDocument.Parse(value);
        var typeByContentKey = blocks.RootElement.GetProperty("contentData").EnumerateArray()
            .ToDictionary(block => block.GetProperty("key").GetString()!, block => block.GetProperty("contentTypeKey").GetString()!, StringComparer.OrdinalIgnoreCase);
        return [.. blocks.RootElement.GetProperty("layout").GetProperty("Umbraco.BlockList").EnumerateArray()
            .Select(item => ElementTypeAliasByKey[typeByContentKey[item.GetProperty("contentKey").GetString()!]])];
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
