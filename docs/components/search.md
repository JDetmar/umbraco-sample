# Site search

Visitors search every page of the site they are on, through Umbraco's own Examine index.
There is no third-party search, no autocomplete and no analytics.

| Document type | Alias | Template | Allowed under |
|---|---|---|---|
| Search results | `searchResults` | `SearchResults` | `home`, once per site root (`OnePerSiteRoot`) |

| Property | Alias | Type | Required | Notes |
|---|---|---|---|---|
| Title | `title` | Textstring | Yes | The page's one `h1` |
| Intro | `intro` | Textarea | No | Shown before anyone searches |

Every page type also has **Hide from site search** (`hideFromSearch`, true/false) in its Governance group, through the content governance composition.
It leaves the page out of site search only; search engines still index it.

## Header search

When the site has a search page, the header holds a search form (`role="search"`, named "Site").
It is a plain `GET` form to the search page with one field, `q`, labelled "Search this site" for assistive technology, and a "Search" button.
It works without script.
On wide screens it sits at the end of the navigation row; on small screens it is inside the menu, so it shows when the menu opens.
On wide screens the form has a fixed width, the field's 14rem, the gap and the width of spruce's button as the CI image's fonts draw it (`--search-form-button-size`), and the field takes what the button leaves, so it is about 14rem wide, not exactly: a form as wide as its content would grow leftwards as its field and button arrive, moving them while the page loads.
The search page is found per site root, as the site settings are (`SiteSearch.SearchPageFor`), so nothing is hard-coded.

## Search page

The page has its own search form (`role="search"`, named "New search"), with the field labelled "Search for" and the visitor's text shown back, encoded.

`SearchQuery` (in `UmbracoSample.Domain`) reads the query:

| Parameter | Rule |
|---|---|
| `q` | Untrusted free text: control characters and unpaired surrogates removed, white space collapsed, cut to 100 characters |
| `page` | One to nine ASCII digits and at least 1; anything else is page 1. A page past the end shows the last page. |

The text is never put into a query as written.
`SearchText` (in `UmbracoSample.Domain`, shared with the [office finder](office-finder.md)) breaks it into at most eight words of lower-case ASCII letters and digits.
Accents are removed, and the same letters as in the office finder are folded first, so "Łódź" searches for "lodz" and "Café" for "cafe".
Every other character, quotes, wildcards, brackets, operators and the rest, only separates words.
`ExamineSiteSearch` checks every word again (`SearchText.IsWord`) before it builds the query.

Every word must begin a word of the page's title, summary or body.

| State | What the page shows |
|---|---|
| Nothing typed | "Enter a word or two to search this site." |
| Text without usable letters or digits, such as `*` | "Enter a word to search for, using letters or digits." It never lists every page. |
| Results | "Showing 1–10 of 41 results for “synthetic”", then up to ten results and pagination |
| No results | "No results for “…”.", then suggestions: check the spelling, try fewer or more general words, and browse a section (the primary navigation's own links) |

Each result is a list item with the page's type ("Insight" and the other article types, "Service", "Industry", "Office", "Person", or "Page"), its title as an `h2` link, the date for an article, and its summary.
A page without a summary shows the start of its body text, cut at a word, up to 200 characters.

Pagination is the article listing's: previous and next links and page numbers, with `aria-current="page"` on the current one, in a navigation landmark named "Pagination".

Every search page, with or without a query, is `noindex,follow` and names the bare search page as its canonical address.

## Ranking

A search reads at most 5,000 matching pages (`SearchFields.MaxCandidates`), more than a large site holds, so every match is ranked and counted; it logs a warning when more match, because the ranking and total are then partial.
The result count is the number of matches read; a match the published cache no longer holds is left out of its page, so a page can show fewer than ten.
`SearchRanking` (in `UmbracoSample.Domain`) orders them:

1. More search words that begin a word of the title.
2. More search words that begin a word of the summary.
3. The rest are equals, since every match holds every word somewhere: they keep a stable order, by title, then by node id.

Prefix matches are constant-score in Lucene, so the index's own order carries no relevance and is not used.

## Limits

The query is bounded: 100 characters, eight words, 5,000 matches ranked, ten results built per page.

Both hosts also limit how often one client searches (`SearchRateLimiter`, ES-026, ES-045):

- A request counts when Umbraco routes it to the `SearchResults` template, an alternative template included, and its query has a word to search for, read as the page reads it: the first value of each key, keys in any case (`SiteSearch.Parameters`). So `?q=word&q=` and `?Q=word` count, while the bare search page, `?q=&q=word`, `?q=*` and every other page never do.
- Each client gets `Search:RateLimit:PermitLimit` searches per `Search:RateLimit:Window`: 30 a minute by default. Counts are in memory on each replica and reset with each window, so N replicas allow up to N×30.
- A search over the limit gets 429 with `Cache-Control: no-store` at once; nothing is queued. A styled page for it is not built yet.
- The client is the one the lead form counts (`ClientIdentity`, in `UmbracoSample.Security`): the connection address, the edge's client address only with this deployment's Front Door ID, or, on a stack without an edge, the address the ingress appended to `X-Forwarded-For` (`Leads:Edge`, threat model 0002, T11). An IPv6 client counts as its /64. A forged header does not change the client, and the address is never logged.
- The AppHost raises the limit to 1,000 for local runs and the test stacks, which search often from one address; the integration tests set their own limit to prove it. Deployed environments keep the default.
- `SearchRateLimitTests` checks the limit on a real server; the integration test `Searches_past_the_limit_from_one_client_are_refused` checks it on both hosts' search pages.

There is no edge rate limit in front of the site yet (DEV-010).

## The startup rebuild

On a cold boot Umbraco rebuilds every Examine index about a minute after it starts, which empties it for a few seconds; during that time search, listings and the office finder show nothing.
The test suites wait past it (`e2e/global-setup.mjs`, `SiteFixture`).

## What is searched

`SearchDocuments` decides which pages site search may return.
A page is searchable when all of these hold:

- It is published (the external index holds published content only) and in the search page's site (`sampleAncestor`).
- It has a template. So site settings, the taxonomy and its topics and regions, and the people folder are never results.
- It is not a search page, and not a configured not-found page (`Umbraco:CMS:Content:Error404Collection`).
- Its editor has not set **Hide from site search**. The empty fixture sets it.
- A bio or office page is complete. An incomplete one is `noindex` ([people.md](people.md), [office-finder.md](office-finder.md)), so search leaves it out too.

### Indexed text

`ContentIndexFields` adds these fields to every searchable page as Umbraco indexes it, through Examine's `TransformingIndexValues`, so publishing a page re-indexes it as usual.
The text is read from the published cache, which is current by the time Umbraco indexes a page.
A page whose text cannot be read (a broken block, say) is logged by node id and indexed without the search fields, so it still appears in listings and the office finder.
The tests cover indexing on the first-boot import; re-indexing on publish is Umbraco's own and is not tested here.

| Field | Type | Value |
|---|---|---|
| `sampleSearch` | Raw | `1`: the page is searchable |
| `sampleSearchTitle` | Raw, one value per word | The words of the title (or the node name) |
| `sampleSearchSummary` | Raw, one value per word | The words of the first of the summary, short bio or meta description |
| `sampleSearchText` | Raw, one value per word | The words of the body text, read from at most 20,000 characters, at most 3,000 distinct words |

The body text (`PageText`) is, in order:

- the page's own intro and full bio;
- for each block, the fields `eyebrow`, `heading`, `title`, `label`, `summary`, `intro`, `text`, `quote` and `caption`, plain or rich text, with rich text stripped to its words;
- the same fields of nested items: accordion items, cards, tabs, key figures, steps and features (`items`, `cards`, `tabs`, `figures`, `steps`).

Link addresses and link text, contact names, emails and phone numbers, file names, data tables, form settings and every other setting are never indexed.

**Fixtures:** `/search/` (`uSync/v17/Content/search.config`), which ships in the image.
Two fixture pages: `/fixture-search-title/` holds the search word in its title, and `/fixture-search-body/` holds it in a rich text block beside an accordion, tabs and a card grid with their own words, and accented text.
