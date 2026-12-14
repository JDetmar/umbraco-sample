using System.Xml.Linq;
using Shouldly;
using UmbracoSample.Governance;

namespace UmbracoSample.Flagship.Tests.Governance;

/// <summary>
/// Keeps the uSync schema and the governance reader in step (ADR 0018, research R5 and R6): every page type carries the
/// page composition, every folder that holds pages carries the folder composition, no type carries both, and the
/// properties the reader reads exist with the editors whose stored values it parses.
/// </summary>
public sealed class GovernanceSchemaTests
{
    private static readonly DirectoryInfo ContentTypes = new(Path.Join(RepositoryRoot(), "src", "UmbracoSample.Schema", "uSync", "Root", "ContentTypes"));

    private static readonly IReadOnlyList<XElement> Types =
        [.. ContentTypes.EnumerateFiles("*.config").Select(file => XDocument.Load(file.FullName).Root!)];

    private static string Alias(XElement type) => (string)type.Attribute("Alias")!;

    private static XElement Info(XElement type) => type.Element("Info")!;

    private static bool IsDocument(XElement type) => Info(type).Element("IsElement")!.Value == "false";

    private static bool HasTemplate(XElement type) => Info(type).Element("AllowedTemplates")!.HasElements;

    private static bool IsPageType(XElement type) => IsDocument(type) && HasTemplate(type);

    private static IEnumerable<string> AllowedChildren(XElement type) =>
        type.Element("Structure")?.Elements("ContentType").Select(child => child.Value) ?? [];

    private static bool Composes(XElement type, string composition) =>
        Info(type).Element("Compositions")!.Elements("Composition").Any(c => c.Value == composition);

    private static XElement Type(string alias) => Types.Single(type => Alias(type) == alias);

    [Fact]
    public void Every_page_type_composes_content_governance()
    {
        var pageTypes = Types.Where(IsPageType).ToList();

        pageTypes.ShouldNotBeEmpty();
        pageTypes.Where(type => !Composes(type, GovernanceAliases.PageComposition)).Select(Alias)
            .ShouldBeEmpty("A page type without the composition escapes the governance summary.");
    }

    [Fact]
    public void Every_folder_that_holds_pages_composes_folder_governance()
    {
        var pageTypes = Types.Where(IsPageType).Select(Alias).ToHashSet(StringComparer.Ordinal);
        var folders = Types
            .Where(type => IsDocument(type) && !HasTemplate(type) && AllowedChildren(type).Any(pageTypes.Contains))
            .ToList();

        folders.Select(Alias).ShouldContain("peopleFolder");
        folders.Where(type => !Composes(type, GovernanceAliases.FolderComposition)).Select(Alias)
            .ShouldBeEmpty("A folder that holds pages without the folder composition cannot pass an owner down to them.");
    }

    [Fact]
    public void Only_folders_that_hold_pages_compose_folder_governance()
    {
        var pageTypes = Types.Where(IsPageType).Select(Alias).ToHashSet(StringComparer.Ordinal);

        Types.Where(type => Composes(type, GovernanceAliases.FolderComposition))
            .Where(type => HasTemplate(type) || !AllowedChildren(type).Any(pageTypes.Contains))
            .Select(Alias)
            .ShouldBeEmpty("The reader treats a type that composes the folder composition as a folder of pages.");
    }

    [Fact]
    public void No_type_composes_both() =>
        Types.Where(type => Composes(type, GovernanceAliases.PageComposition) && Composes(type, GovernanceAliases.FolderComposition))
            .Select(Alias).ShouldBeEmpty();

    [Theory]
    [InlineData(GovernanceAliases.PageComposition, GovernanceAliases.Owner, "Umbraco.UserPicker")]
    [InlineData(GovernanceAliases.PageComposition, GovernanceAliases.Cycle, "Umbraco.DropDown.Flexible")]
    [InlineData(GovernanceAliases.PageComposition, GovernanceAliases.LastReviewed, "Umbraco.DateOnly")]
    [InlineData(GovernanceAliases.FolderComposition, GovernanceAliases.Owner, "Umbraco.UserPicker")]
    [InlineData(GovernanceAliases.FolderComposition, GovernanceAliases.Cycle, "Umbraco.DropDown.Flexible")]
    public void The_reader_reads_properties_that_exist_with_the_expected_editor(string composition, string alias, string editor)
    {
        var property = Property(composition, alias);

        property.ShouldNotBeNull($"{alias} is on the {composition} composition");
        property.Element("Type")!.Value.ShouldBe(editor);
    }

    [Theory]
    [InlineData(GovernanceAliases.Owner)]
    [InlineData(GovernanceAliases.Cycle)]
    public void Pages_and_folders_share_one_data_type_per_field(string alias) =>
        Property(GovernanceAliases.FolderComposition, alias)!.Element("Definition")!.Value
            .ShouldBe(Property(GovernanceAliases.PageComposition, alias)!.Element("Definition")!.Value);

    [Fact]
    public void The_review_cycle_offers_exactly_the_four_cycles_as_a_single_choice()
    {
        var definition = Property(GovernanceAliases.PageComposition, GovernanceAliases.Cycle)!.Element("Definition")!.Value;
        var dataType = new DirectoryInfo(Path.Join(ContentTypes.Parent!.FullName, "DataTypes")).EnumerateFiles("*.config")
            .Select(file => XDocument.Load(file.FullName).Root!)
            .Single(type => (string?)type.Attribute("Key") == definition);
        using var config = System.Text.Json.JsonDocument.Parse(dataType.Element("Config")!.Value);

        config.RootElement.GetProperty("items").EnumerateArray().Select(item => item.GetString())
            .ShouldBe(["3 months", "6 months", "12 months", "24 months"]);
        config.RootElement.GetProperty("multiple").GetBoolean().ShouldBeFalse();
    }

    // Review date is retired in two steps (FR-007, FR-022, research R14): until it is removed, it keeps the key, alias and
    // editor it had, so ADR 0031 sees no removal, rename or reshape.
    [Fact]
    public void Review_date_keeps_its_key_alias_and_editor()
    {
        var property = Property(GovernanceAliases.PageComposition, "reviewDate");

        property.ShouldNotBeNull();
        property.Element("Key")!.Value.ShouldBe("0ed3f935-7f65-49f3-90cb-db57ef62a167");
        property.Element("Definition")!.Value.ShouldBe("5046194e-4237-453c-a547-15db3a07c4e1");
        property.Element("Type")!.Value.ShouldBe("Umbraco.DateTime");
        property.Element("Name")!.Value.ShouldBe("Review date (no longer used)");
    }

    private static XElement? Property(string composition, string alias) =>
        Type(composition).Descendants("GenericProperty").SingleOrDefault(p => p.Element("Alias")!.Value == alias);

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
