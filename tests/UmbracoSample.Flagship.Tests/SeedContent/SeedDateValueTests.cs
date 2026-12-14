using System.Globalization;
using System.Text.Json;
using System.Xml.Linq;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using Umbraco.Cms.Core.PropertyEditors.ValueConverters;
using Umbraco.Cms.Infrastructure.Serialization;

namespace UmbracoSample.Flagship.Tests.SeedContent;

/// <summary>
/// Every date in the seeded uSync content must parse for the editor its property uses. The three date editors store
/// different shapes: <c>Umbraco.DateTime</c> a plain ISO date, <c>Umbraco.DateTimeWithTimeZone</c> a JSON object with a
/// date and a time zone, and <c>Umbraco.DateOnly</c> a JSON object with a date at midnight and no time zone. A plain
/// date under either JSON editor imports without complaint, then logs a parse error on every index pass and reads back
/// as empty, so the site silently ignores it.
/// </summary>
public sealed class SeedDateValueTests
{
    private const string DateTimeEditor = "Umbraco.DateTime";
    private const string DateTimeWithTimeZoneEditor = "Umbraco.DateTimeWithTimeZone";
    private const string DateOnlyEditor = "Umbraco.DateOnly";

    private static readonly string[] CheckedEditors = [DateTimeEditor, DateTimeWithTimeZoneEditor, DateOnlyEditor];

    private static readonly Lazy<Schema> Seed = new(Schema.Load);

    public static TheoryData<string> DateEditors => [.. CheckedEditors];

    [Fact]
    public void Every_date_or_time_editor_in_the_schema_is_one_this_test_checks()
    {
        // Umbraco also has TimeOnly and DateTimeUnspecified editors, each with its own stored shape.
        // A property on one of them must extend this test before its seed values can be trusted.
        Seed.Value.Properties()
            .Where(property => property.Editor.Contains("Date", StringComparison.Ordinal) || property.Editor.Contains("Time", StringComparison.Ordinal))
            .Where(property => !CheckedEditors.Contains(property.Editor))
            .Select(property => property.ToString())
            .ShouldBeEmpty();
    }

    [Fact]
    public void No_element_type_has_a_date_property()
    {
        // Seeded values are read from document properties only. A date on an element type would sit inside block
        // values, which this test does not walk: extend it to read block items before adding one.
        Seed.Value.Properties()
            .Where(property => property.OnElementType && CheckedEditors.Contains(property.Editor))
            .Select(property => property.ToString())
            .ShouldBeEmpty();
    }

    [Theory]
    [MemberData(nameof(DateEditors))]
    public void The_seed_holds_values_for_each_date_editor(string editor) =>
        Seed.Value.DateValues().Where(value => value.Editor == editor).ShouldNotBeEmpty(
            $"no seeded value uses {editor}, so this test would pass without checking anything");

    [Fact]
    public void Plain_date_values_parse()
    {
        var failures = Seed.Value.DateValues()
            .Where(value => value.Editor == DateTimeEditor)
            .Where(value => !DateTime.TryParse(value.Value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out _))
            .Select(value => value.ToString());

        failures.ShouldBeEmpty();
    }

    [Fact]
    public void Date_with_time_zone_values_parse_with_the_editors_own_converter()
    {
        var converter = new DateTimeWithTimeZoneValueConverter(new SystemTextJsonSerializer(new DefaultJsonSerializerEncoderFactory()), NullLogger<DateTimeWithTimeZoneValueConverter>.Instance);

        var failures = Seed.Value.DateValues()
            .Where(value => value.Editor == DateTimeWithTimeZoneEditor)
            .Where(value => converter.ConvertSourceToIntermediate(null!, null!, value.Value, preview: false) is null || !HasDateAndKnownTimeZone(value.Value))
            .Select(value => value.ToString());

        failures.ShouldBeEmpty("store {\"date\": \"<ISO date with offset>\", \"timeZone\": \"<IANA id>\"}, not a plain date");
    }

    [Fact]
    public void Date_only_values_parse_with_the_editors_own_converter()
    {
        var converter = new DateOnlyValueConverter(new SystemTextJsonSerializer(new DefaultJsonSerializerEncoderFactory()), NullLogger<DateOnlyValueConverter>.Instance);

        var failures = Seed.Value.DateValues()
            .Where(value => value.Editor == DateOnlyEditor)
            .Where(value => converter.ConvertSourceToIntermediate(null!, null!, value.Value, preview: false) is null || !IsDateAtMidnightWithNoTimeZone(value.Value))
            .Select(value => value.ToString());

        failures.ShouldBeEmpty("store {\"date\": \"<ISO date>T00:00:00+00:00\", \"timeZone\": null}, not a plain date");
    }

    /// <summary>
    /// As for the time-zone editor, <c>{}</c> would pass the converter with a default date. A date-only value is the
    /// day at midnight UTC, with no time zone, as the back office saves it.
    /// </summary>
    private static bool IsDateAtMidnightWithNoTimeZone(string value)
    {
        using var json = JsonDocument.Parse(value);
        var root = json.RootElement;
        return root.TryGetProperty("date", out var date)
            && date.ValueKind == JsonValueKind.String
            && DateTimeOffset.TryParseExact(date.GetString(), "yyyy-MM-dd'T'HH:mm:ssK", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed)
            && parsed.Offset == TimeSpan.Zero
            && parsed.TimeOfDay == TimeSpan.Zero
            && (!root.TryGetProperty("timeZone", out var zone) || zone.ValueKind == JsonValueKind.Null);
    }

    /// <summary>
    /// The converter accepts any JSON object, so <c>{}</c> would pass it with a default date, which reads as long
    /// expired. The date must be there with an offset, and the time zone must be one the runtime knows.
    /// </summary>
    private static bool HasDateAndKnownTimeZone(string value)
    {
        using var json = JsonDocument.Parse(value);
        var root = json.RootElement;
        return root.TryGetProperty("date", out var date)
            && date.ValueKind == JsonValueKind.String
            && DateTimeOffset.TryParseExact(date.GetString(), "yyyy-MM-dd'T'HH:mm:ssK", CultureInfo.InvariantCulture, DateTimeStyles.None, out _)
            && root.TryGetProperty("timeZone", out var zone)
            && zone.ValueKind == JsonValueKind.String
            && TimeZoneInfo.TryFindSystemTimeZoneById(zone.GetString()!, out _);
    }

    private sealed record DateValue(string File, string Property, string Editor, string Value)
    {
        public override string ToString() => $"{File}: {Property} ({Editor}) = {Value}";
    }

    private sealed record Property(string ContentType, string Alias, string Editor, bool OnElementType)
    {
        public override string ToString() => $"{ContentType}.{Alias} ({Editor})";
    }

    /// <summary>
    /// The content types and seeded content from every uSync folder under <c>src</c>, wherever a host keeps them. Types
    /// are matched across folders, because a host's content can use types from a shared schema folder.
    /// </summary>
    private sealed class Schema
    {
        private readonly List<XElement> _types;
        private readonly Dictionary<string, XElement> _typesByAlias;
        private readonly Dictionary<Guid, XElement> _typesByKey;
        private readonly List<FileInfo> _content;

        private Schema(List<XElement> types, List<FileInfo> content)
        {
            _types = types;

            // A host may carry a copy of a shared type; the copies agree, so the first one serves.
            _typesByAlias = types.GroupBy(type => (string)type.Attribute("Alias")!, StringComparer.OrdinalIgnoreCase).ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);
            _typesByKey = types.GroupBy(type => (Guid)type.Attribute("Key")!).ToDictionary(group => group.Key, group => group.First());
            _content = content;
        }

        public static Schema Load()
        {
            var roots = new DirectoryInfo(Path.Join(RepositoryRoot(), "src"))
                .EnumerateDirectories("uSync", SearchOption.AllDirectories)
                .Where(root => !root.FullName.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
                .ToList();

            IEnumerable<FileInfo> Files(string folder) => roots
                .SelectMany(root => root.EnumerateDirectories(folder, SearchOption.AllDirectories))
                .SelectMany(directory => directory.EnumerateFiles("*.config"));

            var types = Files("ContentTypes").Select(file => XDocument.Load(file.FullName).Root!).ToList();
            types.ShouldNotBeEmpty("no uSync content types found under src");
            return new Schema(types, [.. Files("Content")]);
        }

        public IEnumerable<Property> Properties() =>
            _types.SelectMany(type => type.Descendants("GenericProperty").Select(property => new Property(
                (string)type.Attribute("Alias")!,
                property.Element("Alias")!.Value,
                property.Element("Type")!.Value,
                type.Element("Info")!.Element("IsElement")!.Value.Equals("true", StringComparison.OrdinalIgnoreCase))));

        public IEnumerable<DateValue> DateValues()
        {
            foreach (var file in _content)
            {
                var node = XDocument.Load(file.FullName).Root!;
                var type = _typesByAlias[node.Element("Info")!.Element("ContentType")!.Value];

                foreach (var property in node.Element("Properties")?.Elements() ?? [])
                {
                    var alias = property.Name.LocalName;
                    if (Editor(type, alias) is not { } editor || !CheckedEditors.Contains(editor))
                    {
                        continue;
                    }

                    foreach (var value in property.Elements("Value").Select(v => v.Value).Where(v => !string.IsNullOrWhiteSpace(v)))
                    {
                        yield return new DateValue(file.Name, alias, editor, value);
                    }
                }
            }
        }

        /// <summary>The editor of a property on a content type or any of its compositions.</summary>
        private string? Editor(XElement type, string alias)
        {
            var own = type.Descendants("GenericProperty").FirstOrDefault(p => p.Element("Alias")!.Value == alias);
            if (own is not null)
            {
                return own.Element("Type")!.Value;
            }

            return type.Element("Info")!.Element("Compositions")?.Elements("Composition")
                .Select(composition => Editor(_typesByKey[Guid.Parse((string)composition.Attribute("Key")!)], alias))
                .FirstOrDefault(editor => editor is not null);
        }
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
