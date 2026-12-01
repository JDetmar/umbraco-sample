using System.Globalization;
using System.Text.Json;
using System.Xml.Linq;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using Umbraco.Cms.Core.PropertyEditors.ValueConverters;
using Umbraco.Cms.Infrastructure.Serialization;

namespace UmbracoSample.Flagship.Tests.SeedContent;

/// <summary>
/// Every date in the seeded uSync content must parse for the editor its property uses. The two date editors store
/// different shapes: <c>Umbraco.DateTime</c> a plain ISO date, <c>Umbraco.DateTimeWithTimeZone</c> a JSON object with a
/// date and a time zone. A plain date under the second editor imports without complaint, then logs a parse error on
/// every index pass and reads back as empty, so the site silently ignores it.
/// </summary>
public sealed class SeedDateValueTests
{
    private const string DateTimeEditor = "Umbraco.DateTime";
    private const string DateTimeWithTimeZoneEditor = "Umbraco.DateTimeWithTimeZone";

    private static readonly Lazy<Schema> Seed = new(Schema.Load);

    public static TheoryData<string> DateEditors => [DateTimeEditor, DateTimeWithTimeZoneEditor];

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
            .Where(value => converter.ConvertSourceToIntermediate(null!, null!, value.Value, preview: false) is null)
            .Select(value => value.ToString());

        failures.ShouldBeEmpty("store {\"date\": \"<ISO date with offset>\", \"timeZone\": \"<IANA id>\"}, not a plain date");
    }

    private sealed record DateValue(string File, string Property, string Editor, string Value)
    {
        public override string ToString() => $"{File}: {Property} ({Editor}) = {Value}";
    }

    /// <summary>The content types and seeded content from every uSync folder under <c>src</c>, wherever a host keeps it.</summary>
    private sealed class Schema
    {
        private readonly Dictionary<string, XElement> _typesByAlias;
        private readonly Dictionary<Guid, XElement> _typesByKey;
        private readonly List<FileInfo> _content;

        private Schema(List<XElement> types, List<FileInfo> content)
        {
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

        public IEnumerable<DateValue> DateValues()
        {
            foreach (var file in _content)
            {
                var node = XDocument.Load(file.FullName).Root!;
                var type = _typesByAlias[node.Element("Info")!.Element("ContentType")!.Value];

                foreach (var property in node.Element("Properties")?.Elements() ?? [])
                {
                    foreach (var value in property.Elements("Value").Select(v => v.Value).Where(v => !string.IsNullOrWhiteSpace(v)))
                    {
                        foreach (var date in Values(file.Name, type, property.Name.LocalName, value))
                        {
                            yield return date;
                        }
                    }
                }
            }
        }

        /// <summary>The date values in one property value, including those inside block items, however deep.</summary>
        private IEnumerable<DateValue> Values(string file, XElement type, string alias, string value)
        {
            var editor = Editor(type, alias);
            if (editor is DateTimeEditor or DateTimeWithTimeZoneEditor)
            {
                yield return new DateValue(file, alias, editor, value);
                yield break;
            }

            if (editor is not ("Umbraco.BlockList" or "Umbraco.BlockGrid"))
            {
                yield break;
            }

            using var json = JsonDocument.Parse(value);
            foreach (var date in BlockValues(file, json.RootElement))
            {
                yield return date;
            }
        }

        private IEnumerable<DateValue> BlockValues(string file, JsonElement blocks)
        {
            foreach (var list in new[] { "contentData", "settingsData" })
            {
                if (!blocks.TryGetProperty(list, out var items))
                {
                    continue;
                }

                foreach (var item in items.EnumerateArray())
                {
                    var type = _typesByKey[item.GetProperty("contentTypeKey").GetGuid()];
                    if (!item.TryGetProperty("values", out var values))
                    {
                        continue;
                    }

                    foreach (var entry in values.EnumerateArray())
                    {
                        var raw = entry.GetProperty("value");
                        var text = raw.ValueKind == JsonValueKind.String ? raw.GetString()! : raw.GetRawText();
                        if (raw.ValueKind is JsonValueKind.Null || string.IsNullOrWhiteSpace(text))
                        {
                            continue;
                        }

                        foreach (var date in Values(file, type, entry.GetProperty("alias").GetString()!, text))
                        {
                            yield return date;
                        }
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
