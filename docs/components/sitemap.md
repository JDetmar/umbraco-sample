# Sitemap and robots.txt

The site serves `/sitemap.xml` and `/robots.txt` for the site the request's host names (`SiteFileEndpoints`, `SiteFiles`).
The site is the root whose Umbraco domain matches the host, or the first root when none is set, as on a single-site instance (ADR 0020).
Both are built per request from the published cache, so a publish shows at once.

## Sitemap

The sitemaps.org 0.9 format, UTF-8, written by an XML writer, so every address is escaped (`SitemapXml`).
Each page has its absolute address (`loc`) and the day it last changed (`lastmod`, `yyyy-MM-dd`).
One sitemap holds at most 50,000 addresses, the protocol's limit; a site past it would need a sitemap index.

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
The sitemap's address uses the request's scheme and host, so each host names its own sitemap.
