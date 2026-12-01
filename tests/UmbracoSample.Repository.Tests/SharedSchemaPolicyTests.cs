using System.Text.RegularExpressions;
using System.Xml.Linq;
using Shouldly;

namespace UmbracoSample.Repository.Tests;

/// <summary>
/// The document, element, media and data types and the templates live once, in src/UmbracoSample.Schema, and every host
/// imports them before its own uSync folder (ADR 0025, ES-018). These rules keep that schema shared: a host keeps only
/// its content, the shared folder reaches the published site and its image, and nothing in the shared schema belongs
/// to one site.
/// </summary>
public sealed partial class SharedSchemaPolicyTests
{
    private const string SchemaProject = "UmbracoSample.Schema";

    /// <summary>What a host's uSync folder may hold: its own content and media, and uSync's marker file.</summary>
    private static readonly string[] HostEntries = ["Content", "Media", "usync.config"];

    /// <summary>What the shared schema holds: the settings uSync imports, never content or media.</summary>
    private static readonly string[] SchemaFolders =
        ["ContentTypes", "DataTypes", "Languages", "MediaTypes", "MemberTypes", "RelationTypes", "Templates"];

    /// <summary>Umbraco's colour pickers. A colour on a component is a named variant drawn from the design tokens.</summary>
    private static readonly string[] ColourPickerEditors = ["Umbraco.ColorPicker", "Umbraco.ColorPicker.EyeDropper"];

    /// <summary>The shared types whose properties an editor fills in.</summary>
    private static readonly string[] TypeFolders = ["ContentTypes", "MediaTypes", "MemberTypes"];

    /// <summary>Prefixes that would tie a shared alias to one host.</summary>
    private static readonly string[] HostPrefixes = ["flagship", "multiSite"];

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
    public void A_host_keeps_only_content_and_media_in_its_own_uSync_folder(string host)
    {
        foreach (var folder in Directory.EnumerateDirectories(Path.Join(Src, host, "uSync")))
        {
            Entries(folder).ShouldBeSubsetOf(HostEntries,
                $"{Path.GetRelativePath(Src, folder)} holds schema. A schema change goes in the shared folder through `make schema`; " +
                "a type saved under `make run` lands here as a host override instead (ADR 0025).");
        }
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
    public void No_shared_alias_names_a_host()
    {
        var aliases = Directory.EnumerateFiles(SharedSchema, "*.config", SearchOption.AllDirectories)
            .Select(file => XDocument.Load(file).Root!)
            .SelectMany(root => root.DescendantsAndSelf()
                .SelectMany(element => element.Attributes("Alias").Select(attribute => attribute.Value)
                    .Concat(element.Name.LocalName == "Alias" ? [element.Value] : [])));

        aliases.Where(alias => HostPrefixes.Any(prefix => alias.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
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

    private static string? Normalise(string? path) => path?.Replace('\\', '/');

    [GeneratedRegex("ViewName\\s*=>\\s*\"([^\"]+)\"")]
    private static partial Regex ViewNamePattern();

    [GeneratedRegex("Partial(?:Async)?\\(\"Components/([^\"]+)\"")]
    private static partial Regex NamedPartialPattern();
}
