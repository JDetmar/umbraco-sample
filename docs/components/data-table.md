# Data table

A table of plain text: a caption, a header row and data rows.
Element type `dataTableBlock`, view `Views/Partials/Components/DataTable.cshtml`, model `DataTableModel`.

| Property | Alias | Type | Required | Notes |
|---|---|---|---|---|
| Caption | `caption` | Textstring | Yes | Rendered as the table's `caption` |
| Rows | `rows` | Textarea | Yes | One row per line, cells separated by `\|` |

## Editor model

The rows are one textarea, parsed by `TableText.Parse`, because it is the simplest model that works inside Block List.
A nested Block List of rows, each with a Block List of cells, would need two levels of blocks for every cell and would make a 6-by-10 table take 60 blocks.
A table editor package would be a new dependency.
The text format is the one people already know from Markdown, and a table pasted from a spreadsheet as tab-separated text can be turned into it with one find-and-replace.

The rules, each covered by `TableTextTests`:

- One row per line; blank lines are ignored, and Windows line endings work.
- Cells are separated by `|` and trimmed. Bars at the start and end of a line are optional, and a Markdown separator line such as `|---|:---:|` right after the header is ignored; anywhere else, a line of dashes is data. In a separator every cell is dashes, with any number of colons at either end, and at least three characters long (`---` or `:-:`); a cell such as `--`, `:::` or `-a-` makes the line a data row, and a line holding only `|` is an empty row.
- `\|` is a bar inside a cell, and `\\` a backslash; any other backslash stays as it is. Only an unescaped bar closes a row.
- The first line is the header row, every header cell must have text, and it cannot be a separator line.
- A data row with fewer cells than the header is padded with empty cells.
- A data row with more cells than the header rejects the table, because there is no column to put the extra cell in.
- Cells are plain text: markup is shown as text, never as HTML.

## Markup

The header cells are `th scope="col"`, and the caption is the table's `caption`.
The table sits in a horizontally scrollable wrapper that is focusable (`tabindex="0"`) and is a region named by the caption, so keyboard users can scroll a wide table and screen readers announce what the region holds.

On paper the table fits the printed column and its caption and cells wrap, long words included, instead of scrolling; a table with many columns prints its cells smaller ([themes.md](../themes.md#print)).

**Not rendered when** the caption is empty or the rows do not make a table under the rules above. The block is then skipped with a warning.

**Fixtures:** the minimal fixture has a two-column table. The maximal fixture has a six-column table in Markdown style, with an escaped bar and a short row, and a table whose row is wider than its header, which is not shown.
