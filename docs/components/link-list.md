# Link list

A heading over a list of links, such as a set of areas or services.
Element type `linkListBlock`, view `Views/Partials/Components/LinkList.cshtml`, model `LinkListModel`.

| Property | Alias | Type | Required | Notes |
|---|---|---|---|---|
| Heading | `heading` | Textstring | Yes | Rendered as `h2` |
| Intro | `intro` | Textarea | No | |
| Links | `links` | Multi URL picker | Yes | In the editor's order; unsafe URLs are dropped |

**Not rendered when** the heading is empty or no link is safe.

**Fixtures:** the minimal fixture has one link. The maximal fixture adds an intro, three links (one opens a new tab) and an unsafe link, which is dropped.
