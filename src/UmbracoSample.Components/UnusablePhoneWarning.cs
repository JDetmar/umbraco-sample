using System.Globalization;
using System.Text;
using System.Text.Json;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Events;
using Umbraco.Cms.Core.Notifications;
using Umbraco.Cms.Core.Services;
using UmbracoSample.Components.Offices;
using UmbracoSample.Components.People;

namespace UmbracoSample.Components;

/// <summary>
/// Warns the editor who publishes a page with a phone number the site leaves off, because <see cref="ContactModel.PhoneLink"/>
/// refuses it, without blocking the publish (docs/components/contact-panel.md). It reads the four places that method
/// serves: a contact panel's <c>contactPhone</c> and a contact card's <c>phone</c>, at any depth in a block value, and
/// <c>phone</c> on a person or an office page. The back office shows the warning from the publish response's
/// <c>Umb-Notifications</c> header. Like <c>MissingOwnerWarning</c>, publishing with descendants is skipped, and so is a
/// page re-published only because an ancestor was. Only Block List values are walked, chosen by their property editor at
/// every level, so a block pasted as JSON into a text field is not read. The number can be personal data, so this class logs nothing and
/// writes the number only into the warning, which goes to the user who published.
/// </summary>
public sealed class UnusablePhoneWarning(IContentTypeService types) : INotificationHandler<ContentPublishedNotification>
{
    /// <summary>The notification's category, which the back office shows as its heading.</summary>
    public const string Category = "Phone number";

    /// <summary>A longer number is quoted cut to this many characters, ending in an ellipsis.</summary>
    public const int QuotedLength = 40;

    /// <summary>At most this many numbers in the one message; the count is always exact.</summary>
    public const int ListedNumbers = 5;

    /// <summary>
    /// The deepest the walk goes into a block value, counted across nested values stored as JSON strings: the same as
    /// <see cref="JsonDocument"/>'s default, which also caps each parse (ES-047).
    /// </summary>
    public const int MaxDepth = 64;

    private const string PagePhone = "phone";
    private const string PanelPhone = "contactPhone";
    private const string CardPhone = "phone";
    private const string BlockList = Constants.PropertyEditors.Aliases.BlockList;

    public void Handle(ContentPublishedNotification notification)
    {
        ArgumentNullException.ThrowIfNull(notification);

        // Without culture information Umbraco cannot say which pages the editor published, so nothing is checked.
        if (notification.IncludeDescendants || notification.PublishedCultures is not { } published)
        {
            return;
        }

        var explicitly = notification.PublishedEntities.Where(content => published.ContainsKey(content.Key)).ToList();
        if (explicitly.Count == 0)
        {
            return;
        }

        var panelKey = types.Get(ComponentMapper.ContactPanelAlias)?.Key;
        var cardKey = types.Get(ComponentMapper.ContactCardAlias)?.Key;
        var editors = new Dictionary<(Guid Type, string Alias), string?>();
        string? Editor(Guid type, string alias)
        {
            if (!editors.TryGetValue((type, alias), out var editor))
            {
                editor = types.Get(type)?.CompositionPropertyTypes.FirstOrDefault(property => property.Alias == alias)?.PropertyEditorAlias;
                editors[(type, alias)] = editor;
            }

            return editor;
        }

        var refused = new List<(string Page, string Number)>();
        foreach (var content in explicitly)
        {
            var page = string.IsNullOrEmpty(content.Name) ? content.Key.ToString() : content.Name;
            var values = content.Properties.SelectMany(property =>
                property.Values.Select(value => (property.Alias, property.PropertyType.PropertyEditorAlias, value.PublishedValue)));
            refused.AddRange(RefusedNumbers(content.ContentType.Alias, values, panelKey, cardKey, Editor).Select(number => (page, number)));
        }

        if (Message(refused) is { } message)
        {
            notification.Messages.Add(new EventMessage(Category, message, EventMessageType.Warning));
        }
    }

    /// <summary>
    /// Whether the site leaves this number off the page: it is not blank, and <see cref="ContactModel.PhoneLink"/> makes
    /// no link of it, so the warning and the page always agree.
    /// </summary>
    public static bool Refused(string? phone) => !string.IsNullOrWhiteSpace(phone) && ContactModel.PhoneLink(phone) is null;

    /// <summary>
    /// The refused numbers among one page's published values, as saved, in document order and without duplicates. A page
    /// of type <c>person</c> or <c>office</c> has its <c>phone</c> read. Every value whose property editor is the Block
    /// List is walked at any depth for blocks whose <c>contentTypeKey</c> is <paramref name="panelKey"/> (read
    /// <c>contactPhone</c>) or <paramref name="cardKey"/> (read <c>phone</c>). A block's own value is walked as a nested
    /// Block List, stored as an object or as a JSON string (the form an editor's save gives it), only when
    /// <paramref name="editor"/> says that property of that element type is a Block List, so JSON in a text field is never
    /// read. A value that does not parse gives nothing and throws nothing; the others are still read.
    /// </summary>
    /// <param name="editor">The property editor alias of a property on an element type, by the type's key and the property's alias; null when unknown.</param>
    public static IReadOnlyList<string> RefusedNumbers(
        string contentTypeAlias,
        IEnumerable<(string Alias, string EditorAlias, object? Value)> publishedValues,
        Guid? panelKey,
        Guid? cardKey,
        Func<Guid, string, string?> editor)
    {
        ArgumentNullException.ThrowIfNull(publishedValues);
        ArgumentNullException.ThrowIfNull(editor);
        var found = new Found(panelKey, cardKey, editor);
        var page = contentTypeAlias is PeopleFields.PersonAlias or OfficeFields.OfficeAlias;
        foreach (var (alias, editorAlias, value) in publishedValues)
        {
            if (value is not string text)
            {
                continue;
            }

            if (page && string.Equals(alias, PagePhone, StringComparison.Ordinal))
            {
                found.Add(text);
            }
            else if ((panelKey is not null || cardKey is not null) && editorAlias == BlockList && IsObjectText(text))
            {
                found.Walk(text, depth: 0);
            }
        }

        return found.Numbers;
    }

    /// <summary>The warning for the refused numbers just published, or null when there are none.</summary>
    public static string? Message(IReadOnlyCollection<(string Page, string Number)> refused)
    {
        ArgumentNullException.ThrowIfNull(refused);
        if (refused.Count == 0)
        {
            return null;
        }

        const string Advice = "Enter the number alone, with at most one extension, such as 202 555 0132 ext. 2.";
        if (refused.Count == 1)
        {
            var (page, number) = refused.First();
            return $"The phone number {Quote(number)} on {page} is left off the page because it cannot be dialled. The page is published. {Advice}";
        }

        var listed = string.Join(", ", refused.Take(ListedNumbers).Select(item => $"{Quote(item.Number)} on {item.Page}"));
        var more = refused.Count > ListedNumbers
            ? $" and {(refused.Count - ListedNumbers).ToString(CultureInfo.InvariantCulture)} more"
            : string.Empty;
        var onePage = refused.Select(item => item.Page).Distinct(StringComparer.Ordinal).Count() == 1;
        var count = refused.Count.ToString(CultureInfo.InvariantCulture);
        return onePage
            ? $"{count} phone numbers are left off the page because they cannot be dialled: {listed}{more}. The page is published. {Advice}"
            : $"{count} phone numbers are left off their pages because they cannot be dialled: {listed}{more}. The pages are published. {Advice}";
    }

    /// <summary>The number as saved, in quotes, cut to <see cref="QuotedLength"/> characters without splitting a surrogate pair.</summary>
    private static string Quote(string number)
    {
        if (number.Length <= QuotedLength)
        {
            return $"\"{number}\"";
        }

        var cut = char.IsHighSurrogate(number[QuotedLength - 1]) ? QuotedLength - 1 : QuotedLength;
        return $"\"{number[..cut]}…\"";
    }

    private static bool IsObjectText(string text) => text.AsSpan().TrimStart().StartsWith("{", StringComparison.Ordinal);

    /// <summary>
    /// A JSON string's text, or null when it cannot be read as text: a lone surrogate escape such as <c>\uD800</c>, which
    /// System.Text.Json refuses with <see cref="InvalidOperationException"/>. That is a value that does not parse, which
    /// gives no warning and does not stop the publish.
    /// </summary>
    private static string? Text(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        try
        {
            return element.GetString();
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>The numbers found on one page so far, and the walk over its block values.</summary>
    private sealed class Found(Guid? panelKey, Guid? cardKey, Func<Guid, string, string?> editor)
    {
        private readonly HashSet<string> _seen = new(StringComparer.Ordinal);

        public List<string> Numbers { get; } = [];

        public void Add(string? number)
        {
            if (Refused(number) && _seen.Add(number!))
            {
                Numbers.Add(number!);
            }
        }

        /// <summary>
        /// Parses one stored value and walks it. The text is encoded to UTF-8 first, with a lone surrogate replaced, so
        /// the only failure a parse can raise is <see cref="JsonException"/>: a value that does not parse.
        /// </summary>
        public void Walk(string text, int depth)
        {
            JsonDocument document;
            try
            {
                document = JsonDocument.Parse(Encoding.UTF8.GetBytes(text));
            }
            catch (JsonException)
            {
                return;
            }

            using (document)
            {
                Visit(document.RootElement, depth);
            }
        }

        /// <summary>Visits each object and array once, at most <see cref="MaxDepth"/> levels down.</summary>
        private void Visit(JsonElement element, int depth)
        {
            if (depth >= MaxDepth)
            {
                return;
            }

            if (element.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in element.EnumerateArray())
                {
                    Visit(item, depth + 1);
                }

                return;
            }

            if (element.ValueKind != JsonValueKind.Object)
            {
                return;
            }

            var type = BlockType(element);
            var phone = type == panelKey ? PanelPhone : type == cardKey ? CardPhone : null;
            foreach (var property in element.EnumerateObject())
            {
                if (!property.NameEquals("values"))
                {
                    Visit(property.Value, depth + 1);
                }
                else if (type is { } key && property.Value.ValueKind == JsonValueKind.Array)
                {
                    foreach (var entry in property.Value.EnumerateArray())
                    {
                        Entry(entry, key, phone, depth + 2);
                    }
                }
            }
        }

        /// <summary>
        /// One entry of a block's <c>values</c>: the phone when its alias is the one this block's type is read for, else,
        /// when that property of the block's type is a Block List, the nested value, walked as an object or parsed from a
        /// JSON string. Any other value, such as JSON pasted into a text field, is not read.
        /// </summary>
        private void Entry(JsonElement entry, Guid type, string? phone, int depth)
        {
            if (entry.ValueKind != JsonValueKind.Object
                || !entry.TryGetProperty("value", out var value)
                || !entry.TryGetProperty("alias", out var name)
                || Text(name) is not { } alias)
            {
                return;
            }

            if (phone is not null && string.Equals(alias, phone, StringComparison.Ordinal))
            {
                Add(Text(value));
            }
            else if (editor(type, alias) != BlockList)
            {
                return;
            }
            else if (value.ValueKind == JsonValueKind.Object)
            {
                Visit(value, depth + 1);
            }
            else if (Text(value) is { } text && IsObjectText(text))
            {
                Walk(text, depth);
            }
        }

        /// <summary>The element type of a block, or null when the object names none.</summary>
        private static Guid? BlockType(JsonElement block) =>
            block.TryGetProperty("contentTypeKey", out var type) && Guid.TryParse(Text(type), out var key) ? key : null;
    }
}
