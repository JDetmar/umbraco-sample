# Content list

Article cards or a list: picked items, the latest articles, or articles related to the page. It covers news feeds, related articles and featured rows, and replaces a carousel.
Element type `contentListBlock`, view `Views/Partials/Components/ContentList.cshtml`, model `ContentListModel`.

| Property | Alias | Type | Required | Notes |
|---|---|---|---|---|
| Heading | `heading` | Textstring | Yes | Rendered as `h2`; card titles are `h3` |
| Source | `source` | Dropdown: Picked items, Latest articles, Related to this page | No | Latest articles when empty |
| Picked items | `items` | Article picker, up to 12 | No | In the editor's order; only articles in this site |
| Article type | `articleType` | Article type | No | Filter for Latest articles |
| Topic | `topic` | Topic filter (one topic) | No | Filter for Latest articles |
| Layout | `layout` | Dropdown: Cards, List | No | Cards when empty |
| Count | `count` | Whole number, 1 to 12 | No | When empty: every pick for Picked items, otherwise 3 |

The mapping reads the editor's choices; `PageComponents` fills in the items from the article index when the page renders (`ArticleCatalog.ContentList`):

- **Picked items:** the picked articles in order, skipping anything that is not a complete article in this site.
- **Latest articles:** the newest articles anywhere in the site, optionally of one type or topic.
- **Related to this page:** the newest articles related to the page, leaving the page out. On an article, those that share at least one topic with it; on a [service or industry page](service-and-industry.md), those that pick it. Other pages have no related articles.

A card shows the type label, the title as an `h3` link, the date, the summary and the listing image when it has one; the list layout shows the title as a link with the type and date.

**Not rendered when** the heading is empty or there is nothing to show, for example no related articles yet. An empty list is left out quietly, because "nothing related yet" is not an editor mistake.

**Fixtures:** the minimal fixture shows the latest three. The maximal fixture shows the latest two news releases as cards and two picked articles as a list, in the editor's order. The first fixture article shows related articles by topic, and the Retail and consumer page shows the article that picks it.
