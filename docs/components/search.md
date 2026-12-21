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
Each client may search 30 times a minute, on both hosts (`SearchRateLimiter` in `UmbracoSample.Hosting`).
The settings are `Search:PermitLimit` (default 30) and `Search:Window` (default one minute); a limit below one or a window that is not positive stops the site at startup.
The AppHost raises the limit to 600 for `make run` and the test stacks, whose searches all come from one machine; deployed environments keep the default.

- **What counts.** Only a request that would search: Umbraco has resolved it to the search results template (`SearchResults`, whose view runs the search), and its query is one that view would search for. The query is read as the view reads it (`SearchParameters`: the first value of each key, keys without case), and it counts when `SearchQuery.CanSearch` is true. So `?q=word`, `?Q=word` and `?q=word&q=` count; `?q=&q=word`, `?q=*` and the bare search page do not. The template decides, not the page's type: Umbraco's default routing settings let `?altTemplate=` render any page with any template, so another page with `?altTemplate=SearchResults&q=word` counts, and the search page with another template does not. No other request is ever limited, with or without `q`.
- **Where it runs.** Right after Umbraco's routing, as a step of Umbraco's own pipeline that `AddSearchRateLimit` adds; the hosts never call `UseRateLimiter` themselves. That is before Umbraco's website output cache, so if that cache is ever enabled, a cached results page is still never served to a client over its limit.
- **Over the limit.** The search gets 429 with `Cache-Control: no-store` and an empty body, at once: the limiter has no queue. A styled page is not provided.
- **The client.** Counted as the lead form counts it (`ClientIdentity`, settings under `Leads:Edge`; threat model 0002, T11): the connection address by default; the edge's client header only on a request with this deployment's Front Door ID; on a stack with no edge, the last `X-Forwarded-For` entry, which the ingress adds. A forged header changes nothing. An IPv6 client counts as its /64. The address is a partition key only and is never logged or stored.
- **Where counts live.** In memory, on each replica, reset with each window: N replicas allow up to N times the limit. A client's searches on every site of a host count together.
- **What the limiter keeps.** One small fixed-window limiter per client that has searched, in ASP.NET Core's partitioned limiter, which removes it about ten seconds after the client's window refills. Nothing caps how many a replica holds at once: a flood from many addresses grows them with its rate. The ledger records this as DEV-031, for the owner to choose a bound.

The fast `SearchRateLimitTests` (`tests/UmbracoSample.Flagship.Tests/Hosting`) cover each rule above; the integration `SearchRateLimitTests` check it through Umbraco's real content route on both hosts, including that a page rendered with the search template runs the search and counts, and that the search page rendered with the content page template is still rendered over the limit.
There is no edge rate limit in front of the site yet (DEV-010).

### Diagnosing and verifying after a deployment

This is the plan for a deployed revision. The issue that built the limit ran none of it (its evidence is the fast and integration tests), so no step below has been seen working on a deployed site yet.

- **Signals that exist.** The shared service defaults add ASP.NET Core's metrics instrumentation, which includes ASP.NET Core's rate-limiting meter (`Microsoft.AspNetCore.RateLimiting`); deployed apps export metrics to Application Insights and `make run` to the Aspire dashboard. Its `aspnetcore.rate_limiting.requests` counter carries `aspnetcore.rate_limiting.result`: site search is the only global limiter, so `global_limiter` counts refused searches, while the lead form's refusals are `endpoint_limiter` with policy `lead-form`. Refused searches also show as status 429 in `http.server.request.duration`. No log line is written for a refusal, and the client's address appears in no signal.
- **After each deployment.** The deploy's smoke test (`scripts/smoke.sh`) runs no search, so it shows only that the site serves. The check of the limit itself is by hand, from one machine against the deployed address: 30 searches with `q` inside a minute get 200, the 31st gets 429 with `Cache-Control: no-store`, the bare `/search/` still gets 200, and a search from another network at the same time gets 200. It refuses only that machine's searches, and only until the window ends.
- **Healthy.** Refused searches are rare and stop when the window ends, and searches from other visitors are served meanwhile.
- **Unexpected refusals.** Refusals that grow with the site's whole search traffic, rather than with one visitor's, mean that visitors share one client key. Check the app's settings (`az containerapp show`): on a stack with no edge, `Leads__Edge__TrustIngressForwardedFor` must be `true` (the infrastructure's mock test keeps it so); behind an edge (none is built yet, DEV-010), `Leads__Edge__FrontDoorId` must be that deployment's Front Door ID; and `Search__PermitLimit` and `Search__Window` must be unset or the intended values. A stack whose client is wrong is put right by redeploying it from the infrastructure, or by reverting the change.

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
