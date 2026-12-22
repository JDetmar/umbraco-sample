# Articles and taxonomy

Articles are pages of their own type, listed by an [article listing](article-listing.md) and shown in [content lists](content-list.md).
Their topics come from a taxonomy under each site root.

## Taxonomy

| Document type | Alias | Template | Allowed under | Properties |
|---|---|---|---|---|
| Taxonomy | `taxonomy` | None | `home`, once | None: it holds topics |
| Topic | `topic` | None | `taxonomy` | `description` (Textarea, optional, for editors) |

Neither has a template, so neither is ever served as a page: both answer 404, as the `siteSettings` node does.
Content governance counts only pages, which have a template, so topics need no owner or review cycle; the taxonomy passes its section's values through.
`OnePerSiteRoot` refuses a second `taxonomy` (or `siteSettings`) under the same parent on save, copy or move.
A topic's slug, used by the listing filter, is its name in lower-case ASCII words joined by hyphens, made unique within the site.

Regions come with offices later; services and industries will be real pages picked directly, so neither is a topic.

## Article (`article`, template `Article`)

| Property | Alias | Type | Required | Notes |
|---|---|---|---|---|
| Title | `title` | Textstring | Yes | The page's one `h1` |
| Article type | `articleType` | Dropdown (`Article type`): Insight, News release, Newsletter, Podcast, Webinar, Case study, Video | Yes | Shown as a label on the page and on cards |
| Publish date | `publishDate` | Date picker | Yes | Lists sort by it, newest first |
| Summary | `summary` | Textarea | Yes | Used on cards and as the meta description |
| Listing image | `listingImage` | Image media picker | No | On cards and at the top of the article; needs alt text (`ImageModel`); requested at 800 px wide, never wider than the file |
| Author | `author` | Person picker (one) | No | The byline links to their bio page ([people.md](people.md)) |
| Author line | `authorLine` | Textstring | No | Plain text, used when no author is picked |
| Topics | `topics` | Topic picker | No | Starts at this site's taxonomy; only topics from this site's taxonomy are shown, whatever the picker holds |
| Services | `services` | Services picker | No | The article is a related insight on these [service pages](service-and-industry.md) |
| Industries | `industries` | Industries picker | No | The article is a related insight on these [industry pages](service-and-industry.md) |
| Media link | `mediaLink` | Single link | No | For videos, podcasts and webinars: a link out; nothing is embedded |
| Blocks | `blocks` | Page blocks | No | The same components as any page; a page header block is not shown on an article, whose header is its own |
| Disclaimer | `disclaimer` | Textarea | No | Falls back to `defaultDisclaimer` on the site's `siteSettings` node |

An article composes the content governance properties, as every page does.
An article missing its type, summary or publish date is left out of every list and logged by key.

The page shows the type label, the title, the date (`time datetime`), the author line, the summary, the topics as links to the listing filtered by each one, the image, the media link, the body, the disclaimer and share links.
The listing image is requested at 800 px and offers the browser a `srcset` at 400 px, if that is strictly below the smaller of 800 px and the file's own width, then at that smaller width; a file 400 px wide or narrower offers none, and its `src` asks for its own width.
On a card its `sizes` is `(min-width: 76rem) 24rem, (min-width: 42rem) 50vw, 100vw`, one card in a grid of 18rem columns (`articles.css`); at the top of the article it is `(min-width: 50rem) 50rem, 100vw`, at most the text measure.
No width above the file's own is ever offered or requested, and `width` and `height` give the size served.
The share links are plain links, an email (`mailto:` with the title and address) and one social share address, with no script, widget or third-party request until a visitor follows one.

### Structured data

An article adds an `Article` node to the page's JSON-LD (`PageStructuredData`), built only from what the page shows: the headline, `datePublished`, the picked author as a `Person` with their bio `url`, or the author line as a `Person` name, the site's title as the publishing `Organization`, and the image's absolute address when there is one.

## Index fields

Listings and content lists query Umbraco's external Examine index, which holds published content only, through `IArticleSearch` (`ExamineArticleSearch`).
`ContentIndexFields` adds these fields to every article as it is indexed, from the values Umbraco indexes, so a re-index always rebuilds them; `ContentIndexOptions` declares their types:

| Field | Type | Value |
|---|---|---|
| `sampleArticleType` | Raw (exact) | The type's slug, such as `news-release`; every query asks for one of the known slugs, so an article with a type the list does not know is never counted |
| `sampleArticleTopic` | Raw, one value per topic | Each topic's key, 32 hex digits |
| `sampleArticleDate` | Long, sortable | The publish date as ticks; lists sort on it, newest first |
| `sampleArticleYear` | Raw | The publish year, four digits |
| `sampleArticlePage` | Raw, one value per page | The key of each service and industry page the article picks, 32 hex digits: a service or industry page finds the articles about it |
| `sampleAncestor` | Raw, one value per ancestor | Every ancestor's id, from the content path: a listing finds its descendants, a content list the articles in its site |

The year filter's options read only the year field back from the index (`SelectField`), never whole documents.
Every value in a query is one the site chose (an id, a known slug, a topic key or a year), never request text.
The index is filled in the background after content is published or imported, so lists are eventually complete; tests wait for that state rather than for a fixed time (`ArticleTests`, `e2e/global-setup.mjs`).
Cards are then built from each article's published content, not from the index, so a card never shows more than the article does.

## Tests

| What | Where |
|---|---|
| Query string parsing, clamping, page numbers (examples and properties) | `tests/UmbracoSample.Domain.Tests/Articles/ListingQueryTests.cs` |
| Content list mapping, article types, index fields | `ArticleContractTests` |
| Listing paging, filters, malformed parameters, canonical and robots, article page, structured data, related articles, content lists, taxonomy 404 | `tests/UmbracoSample.Integration.Tests/ArticleTests.cs` |
| Filter by type then topic, paging, article to topic, no-script form | `e2e/tests/articles.spec.mjs` |
| axe and visual baselines for the listing, a filtered listing and an article | `e2e/tests/pages.mjs` |

**Fixtures:** a taxonomy with four topics, the `/fixture-articles/` listing and fifteen synthetic articles across every type, all four topics and two years (`uSync/v17/Content/fixture-*`, not in the image).
