# Article listing

Lists the articles below it, newest first, twelve to a page, with filters by type, topic and year.
Document type `articleListing`, template `ArticleListing` (`Views/ArticleListing.cshtml`), model `ListingModel` built by `ArticleCatalog.Listing`.

| Property | Alias | Type | Required |
|---|---|---|---|
| Title | `title` | Textstring | Yes |
| Meta description | `metaDescription` | Textarea | No |
| Intro | `intro` | Textarea | No |

It allows `article` children and composes the content governance properties.
Articles are found in the external index by ancestor, so articles in folders further down are listed too ([articles.md](articles.md), "Index fields").

## The query string

| Parameter | Values | Otherwise |
|---|---|---|
| `type` | An article type's slug, such as `news-release` | Ignored |
| `topic` | A topic slug from this site's taxonomy | Ignored |
| `year` | A four-digit year that has articles below this listing | Ignored |
| `page` | 1 to 9 ASCII digits, at least 1 | Page 1; a page past the end shows the last page |

`ListingQuery` (in `UmbracoSample.Domain`) reads the first value of each parameter, compares values exactly after trimming, and ignores anything the listing does not offer, so a crafted address can only produce a valid page.
Parameter names are not case sensitive; values are.

## Markup and behaviour

- **Filters** are a `GET` form named "Filter articles", with a labelled `select` per filter and a submit button, so they work without script and the state lives in the address. "Clear filters" returns to the unfiltered page.
- **The result count** reads "15 articles, page 1 of 2"; with nothing to show, an empty state links back to every article.
- **Cards** are `article` elements with the title as an `h2` link and the only link on the card.
- **Pagination** is a `nav` named "Pagination" with Previous and Next links and page numbers (the ends, the current page and its neighbours, with gaps marked); the current page has `aria-current="page"`.
- **Indexing:** each unfiltered page is indexed and is its own canonical address, page parameter included (`/fixture-articles/?page=2`), so search engines reach every article through the pages. The canonical names the page actually shown, so `?page=99` or `?page=abc` canonicalises to the clamped page. An address with any filter (type, topic or year) adds `<meta name="robots" content="noindex,follow">` and names the unfiltered first page as its canonical. A sitemap comes later, with the sample site.

**Fixtures:** `/fixture-articles/` with fifteen articles: two pages, every type, four topics and two years.
