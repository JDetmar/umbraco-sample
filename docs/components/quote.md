# Quote

A quotation and who said it.
Element type `quoteBlock`, view `Views/Partials/Components/Quote.cshtml`, model `QuoteModel`.

| Property | Alias | Type | Required | Notes |
|---|---|---|---|---|
| Quote | `quote` | Textarea | Yes | Without quotation marks; each line is a paragraph |
| Name | `name` | Textstring | Yes | |
| Role | `role` | Textstring | No | Their role or organisation |

The markup is a `figure` holding a `blockquote` and a `figcaption`, so the attribution belongs to the quotation without being part of what was said.

**Not rendered when** the quote or the name is empty.

**Fixtures:** the minimal fixture has quote and name. The maximal fixture adds the role and a quotation long enough to wrap.
