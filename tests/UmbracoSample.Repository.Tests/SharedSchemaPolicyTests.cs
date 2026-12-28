using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Shouldly;

namespace UmbracoSample.Repository.Tests;

/// <summary>
/// The document, element, media and data types and the templates live once, in src/UmbracoSample.Schema, and every host
/// imports them before its own uSync folder (ADR 0025, ES-018). These rules keep that schema shared: a host never
/// overrides a shared item (its own extra types are allowed, ADR 0024), the shared folder reaches the published site
/// and its image, every host can render the shared templates, and nothing in the shared schema belongs to one site.
/// </summary>
public sealed partial class SharedSchemaPolicyTests
{
    private const string SchemaProject = "UmbracoSample.Schema";

    /// <summary>What the shared schema holds: the settings uSync imports, never content or media.</summary>
    private static readonly string[] SchemaFolders =
        ["ContentTypes", "DataTypes", "Languages", "MediaTypes", "MemberTypes", "RelationTypes", "Templates"];

    /// <summary>Umbraco's colour pickers. A colour on a component is a named variant drawn from the design tokens.</summary>
    private static readonly string[] ColourPickerEditors = ["Umbraco.ColorPicker", "Umbraco.ColorPicker.EyeDropper"];

    /// <summary>The shared types whose properties an editor fills in.</summary>
    private static readonly string[] TypeFolders = ["ContentTypes", "MediaTypes", "MemberTypes"];

    private static readonly string Src = Path.Join(RepositoryRoot.Find().FullName, "src");

    private static readonly string SharedSchema = Path.Join(Src, SchemaProject, "uSync", "Root");

    /// <summary>Every site host: a project under src with a uSync folder, other than the shared schema itself.</summary>
    public static TheoryData<string> Hosts => [.. HostNames()];

    [Fact]
    public void The_shared_schema_holds_only_schema_folders()
    {
        Entries(SharedSchema).ShouldBe(SchemaFolders, ignoreOrder: true,
            $"src/{SchemaProject}/uSync/Root holds the settings every host imports; content and media stay in each host.");
        HostNames().ShouldContain("UmbracoSample.Flagship");
    }

    [Theory]
    [MemberData(nameof(Hosts))]
    public void A_host_never_overrides_a_shared_item(string host)
    {
        // uSync merges the folders with the last one winning, property by property, so a host file with a shared item's
        // key or alias silently forks it. A host's own extra types (different key and alias) are allowed (ADR 0024).
        var overrides = new List<string>();
        foreach (var folder in SchemaFolders)
        {
            var shared = Configs(folder).ToList();
            var keys = shared.Select(item => (string?)item.Attribute("Key")).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
            var aliases = shared.Select(item => (string?)item.Attribute("Alias")).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);

            foreach (var hostFolder in Directory.EnumerateDirectories(Path.Join(Src, host, "uSync")).Select(version => Path.Join(version, folder)).Where(Directory.Exists))
            {
                overrides.AddRange(Directory.EnumerateFiles(hostFolder, "*.config", SearchOption.AllDirectories)
                    .Where(file => XDocument.Load(file).Root is { } item
                        && (keys.Contains((string?)item.Attribute("Key") ?? string.Empty) || aliases.Contains((string?)item.Attribute("Alias") ?? string.Empty)))
                    .Select(file => Path.GetRelativePath(Src, file).Replace('\\', '/')));
            }
        }

        overrides.ShouldBeEmpty(
            "These host files override shared schema items. Change a shared item in the shared folder through `make schema` (ADR 0025).");
    }

    [Fact]
    public void Only_the_host_the_upgrade_check_covers_has_types_of_its_own()
    {
        // CI upgrades an earlier image's database with the flagship's image alone (scripts/upgrade-check.sh, ledger DEV-031),
        // because every other host imports the same shared schema and nothing more.
        HostNames()
            .Where(host => host != "UmbracoSample.Flagship")
            .SelectMany(host => Directory.EnumerateDirectories(Path.Join(Src, host, "uSync")).SelectMany(version => SchemaFolders.Select(folder => Path.Join(version, folder))))
            .Where(Directory.Exists)
            .Select(folder => Path.GetRelativePath(Src, folder).Replace('\\', '/'))
            .ShouldBeEmpty("This host now has types of its own, which no check imports into an existing database: run the upgrade check for it too, in ci.yml's image-host job, before adding them.");
    }

    [Theory]
    [MemberData(nameof(Hosts))]
    public void A_host_imports_the_shared_schema_first(string host)
    {
        FirstFolder(Path.Join(Src, host, "appsettings.json")).ShouldBe("uSync/Root/",
            $"{host} must import the published shared schema before its own folder (ADR 0025).");
        FirstFolder(Path.Join(Src, host, "appsettings.Development.json")).ShouldBe($"../{SchemaProject}/uSync/Root/",
            $"{host} must read the shared schema in place under `dotnet run` (ADR 0025).");
    }

    [Theory]
    [MemberData(nameof(Hosts))]
    public void A_host_renders_every_shared_template(string host)
    {
        var sharedViews = Path.Join(Src, "UmbracoSample.Views", "Views");
        var hostViews = Path.Join(Src, host, "Views");
        Configs("Templates")
            .Select(template => (string)template.Attribute("Alias")!)
            .Where(alias => !File.Exists(Path.Join(hostViews, $"{alias}.cshtml")) && !File.Exists(Path.Join(sharedViews, $"{alias}.cshtml")))
            .ShouldBeEmpty($"{host} imports these shared templates but has no view for them, so its pages would fail at runtime.");

        // uSync creates a template only when its view is a file in the host, unless told the views are compiled Razor
        // views; without this, a template whose view is in UmbracoSample.Views is never created and its pages answer 404.
        using var json = JsonDocument.Parse(File.ReadAllText(Path.Join(Src, host, "appsettings.json")), new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        var setting = json.RootElement;
        string[] path = ["uSync", "Sets", "Default", "Handlers", "TemplateHandler", "Settings", "UsingRazorViews"];
        foreach (var key in path)
        {
            setting = setting.ValueKind == JsonValueKind.Object && setting.TryGetProperty(key, out var next) ? next : default;
        }

        (setting.ValueKind == JsonValueKind.String ? setting.GetString() : null).ShouldBe("true", $"{host} must set uSync's TemplateHandler UsingRazorViews, because the shared templates' views are compiled into UmbracoSample.Views.");
    }

    [Theory]
    [MemberData(nameof(Hosts))]
    public void A_host_publishes_the_shared_schema_as_its_first_uSync_folder(string host)
    {
        var project = XDocument.Load(Path.Join(Src, host, $"{host}.csproj"));
        project.Descendants("Content")
            .Where(item => Normalise((string?)item.Attribute("Include")) == $"../{SchemaProject}/uSync/Root/**")
            .ShouldHaveSingleItem($"{host}.csproj must publish the shared schema (ADR 0025).")
            .ShouldSatisfyAllConditions(
                item => Normalise((string?)item.Attribute("LinkBase")).ShouldBe("uSync/Root"),
                item => ((string?)item.Attribute("CopyToPublishDirectory")).ShouldBe("PreserveNewest"));

        var dockerfile = Path.Join(Src, host, "Dockerfile");
        if (File.Exists(dockerfile))
        {
            File.ReadAllLines(dockerfile).ShouldContain($"COPY src/{SchemaProject}/ src/{SchemaProject}/",
                $"{host}'s image build must copy the shared schema, or the publish link matches nothing and the image ships without a schema.");
        }
    }

    [Fact]
    public void No_shared_type_offers_a_colour_picker()
    {
        var pickers = Configs("DataTypes")
            .Where(type => ColourPickerEditors.Contains(type.Element("Info")?.Element("EditorAlias")?.Value, StringComparer.Ordinal))
            .ToDictionary(type => (string)type.Attribute("Key")!, type => (string)type.Attribute("Alias")!, StringComparer.OrdinalIgnoreCase);

        var offending = TypeFolders
            .SelectMany(Configs)
            .SelectMany(type => type.Descendants("GenericProperty").Select(property => (Type: (string)type.Attribute("Alias")!, Property: property)))
            .Where(item => pickers.ContainsKey(item.Property.Element("Definition")?.Value ?? string.Empty))
            .Select(item => $"{item.Type}.{item.Property.Element("Alias")!.Value} ({pickers[item.Property.Element("Definition")!.Value]})");

        offending.ShouldBeEmpty("Colours come from named variants mapped to design tokens, so every colour pair stays contrast-tested.");
    }

    [Fact]
    public void No_two_properties_in_one_tab_share_a_sort_order()
    {
        // Two branches that each add a property can merge without a conflict into a file that gives both the same sort
        // order. uSync imports it, then reports the type as changed on every start, so /health/schema shows drift that no
        // editor caused. The sort order is compared as the number uSync reads, so "0" and "00" are the same order.
        var repeated = TypeFolders
            .SelectMany(Configs)
            .SelectMany(type => type.Descendants("GenericProperty")
                .GroupBy(property => ((string?)property.Element("Tab")?.Attribute("Alias"), SortOrder(property)))
                .Where(group => group.Count() > 1)
                .Select(group => $"{(string?)type.Attribute("Alias")}, tab '{group.Key.Item1}', sort order {group.Key.Item2}: {string.Join(", ", group.Select(property => (string?)property.Element("Alias")))}"));

        repeated.ShouldBeEmpty("Give each property in a tab its own sort order: open the type under `make schema`, put the properties in order and save it (ADR 0025).");
    }

    [Fact]
    public void No_shared_alias_names_a_host()
    {
        var aliases = Directory.EnumerateFiles(SharedSchema, "*.config", SearchOption.AllDirectories)
            .Select(file => XDocument.Load(file).Root!)
            .SelectMany(root => root.DescendantsAndSelf()
                .SelectMany(element => element.Attributes("Alias").Select(attribute => attribute.Value)
                    .Concat(element.Name.LocalName == "Alias" ? [element.Value] : [])));

        // A host's prefix is its project name without the shared namespace, such as "Flagship".
        var hostPrefixes = HostNames().Select(name => name[(name.LastIndexOf('.') + 1)..]).ToList();
        aliases.Where(alias => hostPrefixes.Any(prefix => alias.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
            .ShouldBeEmpty("A shared alias names no host; a type only one site needs is that host's own (ADR 0020).");
    }

    [Fact]
    public void Every_component_view_is_rendered_and_every_component_has_a_view()
    {
        // Blocks map to views through IComponentModel.ViewName (Page.cshtml renders "Components/{ViewName}"); helper
        // partials are rendered by name from another view. The block-to-view direction for page blocks is also checked
        // against the Page blocks data type in ComponentFixtureCoverageTests.
        var componentViews = Path.Join(Src, "UmbracoSample.Views", "Views", "Partials", "Components");
        var shared = Directory.EnumerateFiles(componentViews, "*.cshtml").Select(Path.GetFileNameWithoutExtension).OfType<string>().ToHashSet(StringComparer.Ordinal);

        var viewNames = Directory.EnumerateFiles(Path.Join(Src, "UmbracoSample.Components"), "*.cs", SearchOption.AllDirectories)
            .SelectMany(file => ViewNamePattern().Matches(File.ReadAllText(file)).Select(match => match.Groups[1].Value))
            .ToHashSet(StringComparer.Ordinal);
        var partials = Directory.EnumerateFiles(Src, "*.cshtml", SearchOption.AllDirectories)
            .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .SelectMany(file => NamedPartialPattern().Matches(File.ReadAllText(file)).Select(match => match.Groups[1].Value))
            .ToHashSet(StringComparer.Ordinal);

        shared.Where(view => !viewNames.Contains(view) && !partials.Contains(view)).ShouldBeEmpty(
            "A shared component view that no component model names and no view renders is dead; delete it or give it a model.");

        foreach (var host in HostNames())
        {
            var hostViews = Path.Join(Src, host, "Views", "Partials", "Components");
            viewNames.Where(view => !shared.Contains(view) && !File.Exists(Path.Join(hostViews, $"{view}.cshtml"))).ShouldBeEmpty(
                $"Every component model's view must exist, shared or (for the form, which posts to the host) in {host}.");
        }
    }

    /// <summary>
    /// A property's sort order as uSync imports it: the element's text read as an invariant integer, and 0 when the
    /// element is missing or holds no integer (uSync.Core's <c>ValueOrDefault(0)</c>).
    /// </summary>
    private static int SortOrder(XElement property) =>
        int.TryParse(property.Element("SortOrder")?.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var order) ? order : 0;

    private static IEnumerable<string> HostNames() =>
        Directory.EnumerateDirectories(Src)
            .Where(project => Directory.Exists(Path.Join(project, "uSync")))
            .Select(Path.GetFileName)
            .OfType<string>()
            .Where(name => name != SchemaProject)
            .Order(StringComparer.Ordinal);

    private static IEnumerable<XElement> Configs(string folder) =>
        Directory.EnumerateFiles(Path.Join(SharedSchema, folder), "*.config").Select(file => XDocument.Load(file).Root!);

    private static List<string> Entries(string folder) =>
        [.. Directory.EnumerateFileSystemEntries(folder).Select(Path.GetFileName).OfType<string>().Where(name => name != ".DS_Store")];

    private static string? FirstFolder(string appsettings)
    {
        using var json = JsonDocument.Parse(File.ReadAllText(appsettings), new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        return json.RootElement.GetProperty("uSync").GetProperty("Settings").GetProperty("Folders")[0].GetString();
    }

    private static string? Normalise(string? path) => path?.Replace('\\', '/');

    [GeneratedRegex("ViewName\\s*=>\\s*\"([^\"]+)\"")]
    private static partial Regex ViewNamePattern();

    [GeneratedRegex("Partial(?:Async)?\\(\"Components/([^\"]+)\"")]
    private static partial Regex NamedPartialPattern();
}
