# Page header

A lighter banner for interior pages: an optional label above the page title, an introduction and an optional link.
Element type `pageHeaderBlock`, view `Views/Partials/Components/PageHeader.cshtml`, model `PageHeaderModel`.

| Property | Alias | Type | Required | Notes |
|---|---|---|---|---|
| Eyebrow | `eyebrow` | Textstring | No | A short label above the title, such as the section the page belongs to |
| Intro | `intro` | Textarea | Yes | |
| Link | `link` | Single link | No | Unsafe URLs are dropped |

## How it sits around the page title

The page title is the page's only `h1`, and `Page.cshtml` renders it.
When the first block is a page header, `PageComponents.BodyFor` takes it out of the list (`PageBody.Arrange`), and `Page.cshtml` renders the banner with the `h1` inside it, in place of the bare `h1`.
The title reaches the view in a typed `PageHeaderView`, and the eyebrow and the `h1` are grouped in an `hgroup`, so the label is read with the title and is not a heading of its own.
Without a page header, the bare `h1` renders as before.

A page header that is not the editor's first block is left out, and a warning names the page key and how many were skipped.
The position is the editor's, not the rendered one: a page header second in the list stays out even when the first block does not render.
Block List cannot pin a block to the first position, so this is the rule that keeps one title, at the top.

**Not rendered when** the intro is empty, or the block is not first.

**Fixtures:** the minimal fixture opens with an intro only. The maximal fixture adds the eyebrow and a new-tab link, and has a second page header further down that is not shown.
