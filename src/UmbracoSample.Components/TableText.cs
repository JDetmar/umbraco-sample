using System.Text;

namespace UmbracoSample.Components;

/// <summary>A parsed plain-text table: one header row and at least one data row, every row as wide as the header.</summary>
public sealed record TableText(IReadOnlyList<string> Header, IReadOnlyList<IReadOnlyList<string>> Rows)
{
    /// <summary>
    /// Parses the editor's text: one row per line, cells separated by <c>|</c>, the first line the header row.
    /// Leading and trailing bars are optional, as in Markdown, and a Markdown separator line (<c>|---|---|</c>) right
    /// after the header is ignored; anywhere else a line of dashes is data. <c>\|</c> is a bar inside a cell and
    /// <c>\\</c> a backslash. Blank lines are ignored, and cells are trimmed. A data row with fewer cells than the header
    /// is padded with empty cells. Returns null when there is no header, no data row, an empty header cell, or a row
    /// wider than the header, because such a table cannot be read correctly.
    /// </summary>
    public static TableText? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var lines = text.Split('\n')
            .Select(line => line.Trim())
            .Where(line => line.Length > 0)
            .Select(Cells)
            .ToList();

        if (lines.Count > 1 && IsSeparator(lines[1]))
        {
            lines.RemoveAt(1);
        }

        if (lines.Count < 2)
        {
            return null;
        }

        // A separator line first means the header row is missing.
        var header = lines[0];
        if (header.Any(string.IsNullOrEmpty) || IsSeparator(header))
        {
            return null;
        }

        var rows = new List<IReadOnlyList<string>>(lines.Count - 1);
        foreach (var cells in lines.Skip(1))
        {
            if (cells.Count > header.Count)
            {
                return null;
            }

            rows.Add([.. cells, .. Enumerable.Repeat(string.Empty, header.Count - cells.Count)]);
        }

        return new TableText(header, rows);
    }

    private static List<string> Cells(string line)
    {
        var cells = new List<string>();
        var cell = new StringBuilder();
        var endsWithDelimiter = false;
        for (var i = 0; i < line.Length; i++)
        {
            var c = line[i];
            endsWithDelimiter = false;
            if (c == '\\' && i + 1 < line.Length && line[i + 1] is '|' or '\\')
            {
                cell.Append(line[++i]);
            }
            else if (c == '|')
            {
                cells.Add(cell.ToString().Trim());
                cell.Clear();
                endsWithDelimiter = true;
            }
            else
            {
                cell.Append(c);
            }
        }

        cells.Add(cell.ToString().Trim());

        // A bar at either end of the line opens or closes the row; it does not add an empty cell. Only a real
        // delimiter counts: an escaped bar at the end is text in the last cell.
        if (line.StartsWith('|'))
        {
            cells.RemoveAt(0);
        }

        if (endsWithDelimiter && cells.Count > 0)
        {
            cells.RemoveAt(cells.Count - 1);
        }

        return cells;
    }

    private static bool IsSeparator(List<string> cells) =>
        cells.Count > 0 && cells.All(cell => cell.Length >= 3 && cell.Trim(':').Length > 0 && cell.Trim(':').All(c => c == '-'));
}
