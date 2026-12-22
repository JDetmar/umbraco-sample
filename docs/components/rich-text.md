# Rich text

Formatted editor text. Element type `richTextBlock`, view `Views/Partials/Components/RichText.cshtml`, model `RichTextModel`.

| Property | Alias | Type | Required | Notes |
|---|---|---|---|---|
| Text | `text` | Rich text (components) | Yes | Headings `h2` and `h3`, bold, italic, lists, quotes, links |

The data type leaves out images, source editing, inline styles and classes, so editors cannot break layout or add images without alt text.

The editor saves an empty paragraph after a list or quotation that ends the text, so the mapper drops empty paragraphs at either end; one between two paragraphs stays.
A paragraph that holds only spaces, `&nbsp;` or a line break counts as empty.
Every rich text field follows the same rule through `ComponentMapper.VisibleHtml`: this block, the callout, media and text, accordion items, tabs and the person's full bio.

**Not rendered when** the text is empty or only whitespace.

**Fixtures:** the minimal fixture has one paragraph. The maximal fixture has `h2`, `h3`, emphasis, a link, both list types and a quotation, followed by the empty paragraph the editor leaves after a quotation that ends the text.
