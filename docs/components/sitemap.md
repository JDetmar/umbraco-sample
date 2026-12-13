# Sitemap and robots.txt

The site serves `/sitemap.xml` and `/robots.txt` for the site the request's host names (`SiteFileEndpoints`, `SiteFiles`).
The site is the root whose Umbraco domain matches the host, or the first root when none is set, as on a single-site instance (ADR 0020).
Both are built per request from the published cache and sent with `Cache-Control: public, max-age=300`, so a publish shows within five minutes.
The site is the node its Umbraco domain is assigned to; with no matching domain, the first root, which is logged when there is more than one.
Absolute addresses use the site's domain when it has one; without one, they use the request's host, which is gap DEV-022 until every deployed root has a domain.
A domain carries no port; on the multi-site host in Development, the addresses take the request's port instead, and robots.txt's `Sitemap` line is built from the site root's absolute address, so it matches the entries (`docs/multi-site.md`, Links).

## Sitemap

The sitemaps.org 0.9 format, UTF-8, written by an XML writer, so every address is escaped (`SitemapXml`).
Each page has its absolute address (`loc`) and the day it last changed (`lastmod`, `yyyy-MM-dd`).
One sitemap holds at most 50,000 addresses, the protocol's limit; past it a warning is logged, and the site would need a sitemap index.

A page is listed when all of these hold:

- Site search may return it ([search.md](search.md), "What is searched"): published, with a template, not a search page or the not-found page, not hidden from site search, and not an incomplete bio or office, which are `noindex`.
- Its editor has not set **Leave out of the sitemap** (`hideFromSitemap`, true/false), in the Governance group of every page type through the content governance composition.

**Every fixture page sets Leave out of the sitemap.**
That is the rule for fixtures: they exist only in Development and CI, and they never reach search engines.
They stay in site search, which its tests need.

## robots.txt

```
User-agent: *
Disallow:

Sitemap: https://<host>/sitemap.xml
```

Every page may be crawled; pages that should not be indexed say so themselves with `noindex`.
`SitemapContractTests` covers the XML shape, escaping, the UTF-8 declaration, the cap and robots.txt; `SiteFilesTests` (integration) covers the listed pages through the real stack.
The sitemap's address is on the site's domain when it has one, and on the request's scheme and host otherwise (DEV-022).
