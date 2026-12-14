using System.Globalization;
using System.Text;

namespace UmbracoSample.Domain.Governance;

/// <summary>
/// The governance list as CSV (FR-015; contracts/governance-export.md, "Response (200)" and "Encoding rules"): RFC 4180,
/// CRLF line ends, a heading row, then one row per page. A cell that starts with a character a spreadsheet would read
/// as the start of a formula gets a leading apostrophe, so it is shown as text and never run (spec US4 scenario 6).
/// The domain does no I/O (ES-020), so the file comes as text, its first piece led by a byte-order mark; the caller
/// writes the pieces in order as UTF-8 without a preamble of its own.
/// </summary>
public static class GovernanceCsv
{
    /// <summary>The byte-order mark, so common spreadsheet programs read the file as UTF-8 and show accents correctly.</summary>
    public const char ByteOrderMark = '﻿';

    /// <summary>The heading row, in column order.</summary>
    public static IReadOnlyList<string> Columns { get; } =
    [
        "Site", "Page", "Address", "Section", "Owner", "Owner set on", "Review cycle (months)", "Cycle set on", "Last reviewed", "Due", "Findings",
    ];

    /// <summary>Shown in "Cycle set on" when no page or folder sets the cycle and the default applies.</summary>
    public const string DefaultCycleSource = "(default)";

    private const string LineEnd = "\r\n";
    private const string DateFormat = "yyyy-MM-dd";

    /// <summary>
    /// The whole file in pieces: the byte-order mark and the heading row, then one line per row, in the order given.
    /// Rows are produced as they are read, so a caller can stop part way.
    /// </summary>
    public static IEnumerable<string> Lines(IEnumerable<PageRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        return Write(rows);

        static IEnumerable<string> Write(IEnumerable<PageRow> rows)
        {
            yield return ByteOrderMark + Line(Columns);
            foreach (var row in rows)
            {
                yield return Line(Cells(row));
            }
        }
    }

    /// <summary>One record: each field guarded and quoted as needed, separated by commas, ending with CRLF.</summary>
    public static string Line(IEnumerable<string> fields)
    {
        ArgumentNullException.ThrowIfNull(fields);
        return string.Join(',', fields.Select(Field)) + LineEnd;
    }

    /// <summary>A page's eleven values, in column order, before encoding (contracts/governance-export.md, the column table).</summary>
    public static IReadOnlyList<string> Cells(PageRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return
        [
            row.Site.Name,
            row.Page,
            row.Address ?? string.Empty,
            row.Section.Name,
            row.Owner?.DisplayName ?? string.Empty,
            row.OwnerSetOn?.Name ?? string.Empty,
            row.Cycle.Months.ToString(CultureInfo.InvariantCulture),
            row.CycleSetOn?.Name ?? DefaultCycleSource,
            Date(row.LastReviewed),
            Date(row.Due),
            Words(row.Findings),
        ];
    }

    /// <summary>
    /// The formula guard comes first, so a guarded cell that also needs quoting is quoted with its apostrophe inside.
    /// Quoting follows RFC 4180: a field with a comma, quote, CR or LF is quoted, and each quote inside is doubled.
    /// </summary>
    private static string Field(string value)
    {
        var text = value.Length > 0 && value[0] is '=' or '+' or '-' or '@' or '\t' or '\r' ? "'" + value : value;
        return text.AsSpan().IndexOfAny(",\"\r\n") < 0 ? text : $"\"{text.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";
    }

    private static string Date(DateOnly? date) =>
        date?.ToString(DateFormat, CultureInfo.InvariantCulture) ?? string.Empty;

    private static string Words(Finding findings)
    {
        var words = new StringBuilder();
        Append(Finding.NoOwner, "no owner");
        Append(Finding.Overdue, "overdue");
        Append(Finding.DueSoon, "due soon");
        return words.ToString();

        void Append(Finding finding, string word)
        {
            if (findings.HasFlag(finding))
            {
                words.Append(words.Length == 0 ? word : "; " + word);
            }
        }
    }
}
