# 0023. Component library and a sample site built from it

- Status: Proposed
- Date: 2026-11-30
- Decider: owner
- Clauses: ES-001, ES-015, ES-018, ES-019, ES-027, ES-035, ES-037; framework ARC-01, ARC-02, TST-05

## Context

The site has five components (Hero, Rich text, Card grid, Call to action, Form) in one Block List, `blocks`, on two document types. The layout has a brand link and a bare footer. There is no navigation, breadcrumb, listing, taxonomy or search.

The site this sample stands in for is a large corporate site of about 1,500 pages. It has business-line sections with industry and service pages, articles of several types, a leadership page, an office finder, a media centre, a contact page and site search. A reference implementation that proves its quality gates on five blocks and three fixture pages has not shown that they hold for a site of that shape.

Constraints:
- The repository is public. The sample site's content, names, images and colours are invented. Only the structure is modelled, and the modelled site is not named.
- Every component follows the existing recipe: an element type in uSync, a view model and mapper in `UmbracoSample.Components`, a partial view in the host, contract tests for empty, minimal and maximal content, fixture coverage, axe and visual tests, and a page in `docs/components/` (TST-05).
- No new dependency or third-party host (ES-015, ADR 0008).
- Shared libraries hold no content and no site-specific values (ADR 0020).
- Development and CI use synthetic content only (ES-027).
- The page title is the only `h1`, and component markup never skips a heading level (ES-035).

## Alternatives considered

### Page layout

1. **Block Grid.** Editors arrange blocks in rows and columns. This is flexible, but every combination of block, column and area has to render accessibly and be tested. Editors can also build layouts the design never intended, which works against consistency across 1,500 pages.
2. **Block List with layout owned by components (chosen).** A component such as Media and text, Card grid or Key figures owns its internal layout, and pages stack components vertically. Fewer combinations means every one can be tested, and editors cannot break the layout. The cost is that a new layout needs a new component, not an editor's choice.

### Taxonomy

1. **Umbraco tags.** These are free text, so they drift: typos and near-duplicates appear, and there is nowhere to store a description or a landing page for a tag.
2. **Taxonomy as content nodes (chosen).** Topics, Services, Industries and Regions are nodes under a settings folder, chosen with content pickers. Each term has one ID, can carry a description, and is checked for references by Umbraco.

### Listings and search

1. **An external search service.** It is powerful, but it adds a dependency, a cost and a third-party host.
2. **Querying the content tree in views.** This is simple, but it does not scale to hundreds of articles with filters and paging.
3. **Examine, which ships with Umbraco (chosen).** Listings (articles, offices) and site search both query the external index, with server-side filtering and paging through plain GET forms. They need no JavaScript and no new dependency.

### Carousels

The modelled site uses a rotating hero carousel. A carousel must offer pause and must not auto-advance without control (WCAG 2.2.2), and carousels are a known cause of missed content. A static "featured" row of cards is used instead. An accessible carousel can be a later component if the owner wants one.

### Where the sample site's content lives

1. **Extend the `fixture-*` pages.** This mixes edge-case test pages with a realistic site, and the fixtures are kept out of the image.
2. **A separate synthetic seed in uSync (chosen).** The sample site's pages and taxonomy are uSync content files, beside the existing `home` and `contact` pages. They ship in the image, as `home` and `contact` do, and are imported where content import is on (local, CI and dev). Production imports settings only and never receives them. The fixtures stay as they are, for edge cases.

## Decision

- **Component library.** It adds site chrome (header with mega-menu, mobile navigation, breadcrumbs, footer, site-wide notice) and about 17 content blocks. It also adds the page types Landing, Section hub, Service, Industry, Article, Leadership, Office, Offices index, Media centre and Search results. `docs/components/README.md` lists each component as it lands.
- **Global settings.** Navigation, footer and notice content live on a `siteSettings` node under each site root. Content never lives in shared libraries (ADR 0020), so a second site gets its own settings.
- **No new dependencies.** Interactive components (Accordion, Tabs, mega-menu, mobile navigation) are progressive enhancements. Their markup works without JavaScript, and a small first-party module from the existing Vite build adds the behaviour. The content security policy needs no change.
- **Structured data.** `BreadcrumbList`, `Article`, `FAQPage`, `Person` and `LocalBusiness` structured data comes only from fields the page renders.
- **A sample site of about 60 to 80 synthetic pages.** The end-to-end journeys, axe scans, visual baselines (one per page type) and Lighthouse budgets run against it.
- **Order of work.** The plan is delivered as separate pull requests, each green and revertible on its own:
  1. this ADR
  2. site chrome
  3. static blocks
  4. interactive blocks
  5. taxonomy and articles
  6. leadership and offices
  7. landing, service and industry pages
  8. search
  9. the sample site
  10. an optional dev-only seed of about 1,500 generated pages to test listings, search and governance (ADR 0018) at scale

## Consequences

- **Gates at a realistic size.** The quality gates run on a realistic site, and the components become the starting point for the flagship and the shared multi-site instance (ADR 0020).
- **Accepted constraints.** Editors get a fixed set of layouts. Asking for a new layout means asking for a new component, which is intended.
- **Longer runs.** More components and page types make the end-to-end, axe and visual suites longer. Watch the CI time and keep one visual baseline per page type rather than one per page.
- **Content import in dev.** Seeded content in the image means a dev deploy imports it. Editors' changes on dev can be overwritten by a later import, which is acceptable for synthetic content. Production imports settings only, so it is unaffected.
- **Seed images.** uSync carries media metadata, not files. The sample site needs real placeholder images. How they reach the media store (generated at seed time, or committed and uploaded at first boot) is decided in the pull request that adds the sample site, without a new dependency.
- **Contact page.** The `/contact/` page and its form markup stay unchanged. The dev smoke test and an integration test post a lead there (ADR 0022).
- **Revisit** this decision if editors need layouts that components cannot express, or if Examine cannot meet the listing or search performance budgets at about 1,500 pages.
