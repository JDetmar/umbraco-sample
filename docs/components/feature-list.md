# Feature list

Two to twelve items, each with a heading, short text and an optional link.
The stacked layout covers lists of solutions or programmes; the grid layout covers a tile grid of offerings.
Element type `featureListBlock` (items: `featureItem`), view `Views/Partials/Components/FeatureList.cshtml`, model `FeatureListModel`.

| Property | Alias | Type | Required | Notes |
|---|---|---|---|---|
| Heading | `heading` | Textstring | No | Rendered as `h2` |
| Intro | `intro` | Textarea | No | |
| Layout | `layout` | Dropdown: Stacked, Grid (`Feature list layout`) | No | Stacked when empty or unknown |
| Items | `items` | Block List of `featureItem`, 2 to 12 (`Feature list items`) | Yes | The back office enforces the range |

Each item:

| Property | Alias | Type | Required | Notes |
|---|---|---|---|---|
| Heading | `heading` | Textstring | Yes | `h3` under a list heading, `h2` when the list has none |
| Text | `text` | Textarea | No | |
| Link | `link` | Single link | No | Unsafe URLs are dropped |

Both layouts use the same markup, a list of items; only the stylesheet arranges the grid, so the reading order is the same.

**Not rendered when** no item has a heading. An item without a heading is skipped.

**Fixtures:** the minimal fixture has two items with headings only, so their headings are `h2`. The maximal fixture has a stacked list with heading, intro, text and links (one opens a new tab) and a grid of four tiles.
