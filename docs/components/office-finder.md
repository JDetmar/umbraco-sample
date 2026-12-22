# Offices and the office finder

Offices are pages of their own type, listed by an office finder and shown in contact panels and on bio pages.

| Document type | Alias | Template | Allowed under |
|---|---|---|---|
| Region | `region` | None: it answers 404 | `taxonomy`, beside the topics |
| Office | `office` | `Office` | `officeFinder` |
| Office finder | `officeFinder` | `OfficeFinder` | `home` |

## Office

| Property | Alias | Type | Required | Notes |
|---|---|---|---|---|
| Name | `title` | Textstring | Yes | The page's one `h1` |
| Meta description | `metaDescription` | Textarea | No | |
| Region | `region` | Region picker (one) | No | From this site's taxonomy; offices without one are listed last |
| Address lines | `addressLines` | Textarea | Yes | One line per row, before the city |
| City | `city` | Textstring | Yes | |
| State or province | `stateProvince` | Textstring | No | |
| Postal code | `postalCode` | Textstring | No | |
| Country | `country` | Textstring | Yes | |
| Phone | `phone` | Textstring | No | A `tel:` link, by [the contact panel's phone rule](contact-panel.md#email-and-phone) |
| Email | `email` | Textstring | No | A `mailto:` link only for a plain address |
| Opening hours | `openingHours` | Textarea | No | Plain text, one line per row |
| Directions link | `directionsLink` | Single link | No | A plain link out through `LinkModel`; no map is embedded and no third-party script loads |

The address is an `address` element.
The postal code in it is wrapped in `c-office-address__postcode`, so it never breaks across lines.
The page adds a `LocalBusiness` node with a `PostalAddress` to the JSON-LD, built only from what it shows.
An office missing its address lines, city or country is left out of every list and logged by key (`OfficeCatalog`).
Its own page still renders what it has, for the editor to see, with `noindex` and no `LocalBusiness` node.
The page's model is built once per request, for the page and its structured data.

A **contact panel** block can pick one office; it then shows the office's name, address, phone and email, with its other fields unchanged ([contact-panel.md](contact-panel.md)).

## Office finder

| Property | Alias | Type | Required |
|---|---|---|---|
| Title | `title` | Textstring | Yes |
| Meta description | `metaDescription` | Textarea | No |
| Intro | `intro` | Textarea | No |

It lists every office below it, grouped by region in the taxonomy's order, offices without a region last under "Other offices", and sorted by name within a group.
Region headings are `h2`, office names `h3` links.
There is no paging: a finder is expected to hold up to about 150 offices, and the query reads at most 500 (`OfficeFields.MaxOffices`).
A search that matches more logs a warning with the total, because past the cap offices would silently go missing and the finder would need paging.

### Filters

A `GET` form named "Find an office" with a region `select` and a "City or postal code" text field, both optional, and a submit button; it works without script and keeps its state in the address.
The result count reads "12 offices"; with nothing to show, an empty state links back to every office.

`OfficeFinderQuery` (in `UmbracoSample.Domain`) reads the query:

| Parameter | Rule |
|---|---|
| `region` | A region slug the finder offers; anything else is ignored |
| `q` | Untrusted free text: control characters and unpaired surrogates removed, white space collapsed, cut to 100 characters; shown back in the field, encoded |

The text is never put into a query as written.
It is broken into tokens of lower-case ASCII letters and digits (at most five tokens of at most 40 characters, no repeats); every other character, quotes, wildcards, brackets, `~`, `^`, `:`, `\`, `&&`, `||` and the rest, only separates tokens.
Accents are removed by Unicode decomposition, and letters that do not decompose are folded first: `ł` to `l`, `ø` to `o`, `ß` to `ss`, `æ` to `ae`, `œ` to `oe`, `đ` and `ð` to `d`, `þ` to `th`, `ı` to `i`; so "Łódź" searches for "lodz" and "Straße" for "strasse".
The rule is `SearchText` in `UmbracoSample.Domain`, shared with [site search](search.md).
Each token must match the start of a word of the office's city or postal code, or of the postal code without spaces: "nb1" finds "NB1 2AA", and "ex12ab" finds "EX1 2AB".
All tokens must match.
Text with no usable letters or digits, such as `*` or `")[{`, matches no office and shows the empty state, which asks for letters or digits; it never falls back to every office.
`ExamineOfficeSearch.IsSafe` checks every token again before the query is built.
The domain tests prove with properties that parsing never throws and only ever yields such tokens; the integration tests send quotes, wildcards, boolean operators, fuzzy and field syntax, a malformed escape and 5,000 characters.

### Indexing

The unfiltered finder is indexed and is its own canonical address.
A filtered address (any region or text) adds `noindex,follow` and names the unfiltered finder as canonical, the same rule as the article listing's filters.

### Index fields

`ContentIndexFields.TransformOffice` adds these to each office in the external index, beside the ancestors field articles use ([articles.md](articles.md)):

| Field | Type | Value |
|---|---|---|
| `sampleRegion` | Raw | The region's key, 32 hex digits |
| `samplePlace` | Raw, one value per token | The city's and postal code's tokens, and the postal code without spaces |
| `sampleAncestor` | Raw | Every ancestor's id, so a finder finds its descendants |

**Fixtures:** `/fixture-offices/` with twelve synthetic offices in four regions of fictional places in "Exampleland" (`uSync/v17/Content/fixture-office-*`; the regions are sample content, `sample-region-*`), with `example.com` email addresses and phone numbers reserved for fiction: the UK drama range (`+44 20 7946 0xxx`) and the North American `555 01xx` range (`+1 202 555 01xx`).
