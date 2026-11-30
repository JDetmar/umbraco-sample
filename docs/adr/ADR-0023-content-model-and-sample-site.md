# 0023. Content model for the component library and a seeded sample site

- Status: Proposed
- Date: 2026-11-30
- Decider: owner
- Clauses: ES-001, ES-019, ES-027, ES-035; framework ARC-01, ARC-02

## Context

The site is growing from five components to a full library, and from three fixture pages to a synthetic sample site of about 60 to 80 pages. That site has business-line sections, industry and service pages, articles, a leadership page and an office finder, and the target is a site of about 1,500 pages.

Three choices made now are expensive to change once there is content at that scale. Each is recorded here. The rest of the plan (which components, in what order) is not a durable decision and lives in `docs/components/` as components land.

## Alternatives considered

### 1. Page layout

- **Block Grid.** Editors arrange blocks in rows and columns. This is flexible, but every combination of block, column and area has to render accessibly and be tested. Editors can also build layouts the design never intended.
- **Block List with layout owned by components (chosen).** A component such as Media and text, Card grid or Key figures owns its internal layout, and pages stack components vertically. Fewer combinations means every one can be tested (ES-001, ES-035), and editors cannot break the layout. A new layout needs a new component, not an editor's choice. Switching to Block Grid later means migrating every page's `blocks` value.

### 2. Taxonomy

- **Umbraco tags.** These are free text, so they drift: typos and near-duplicates appear, and a term has nowhere to hold a description or a landing page.
- **Content nodes (chosen).** Topics, Services, Industries and Regions are nodes in a settings folder under each site root, chosen with content pickers. Each term has one ID and can carry a description, and Umbraco tracks references to it. Articles, people and offices all point at these IDs, so changing the approach later means re-tagging everything.

### 3. Where the sample site's content lives

- **Extend the `fixture-*` pages.** This mixes edge-case test pages with a realistic site, and the fixtures are kept out of the image.
- **A separate synthetic seed in uSync (chosen).** The sample site's pages and taxonomy are uSync content files, beside the existing `home` and `contact` pages. They ship in the image, as those two do, and are imported where content import is on (local, CI and dev). Production imports settings only and never receives them (ES-027). The fixtures stay as they are.

## Decision

The site uses Block List with layout owned by components, taxonomy as content nodes per site root, and the sample site as a synthetic uSync seed that ships in the image and is imported only where content import is on.

## Consequences

- **What it makes possible.** Every page type and component combination can be covered by contract, axe and visual tests, and the library can serve the flagship and a shared multi-site instance (ADR 0020), because taxonomy and settings sit per site root.
- **Fixed layouts.** Editors get a fixed set of layouts. Asking for a new one means asking for a new component.
- **Dev deploys overwrite content.** A dev deploy imports the seed, so edits made in dev's back office to seeded pages can be overwritten. That is acceptable for synthetic content. Production is unaffected.
- **Seed images.** uSync carries media metadata, not files, so the seed's placeholder images need a way into the media store without a new dependency. That is decided in the pull request that adds the sample site.
- **Contact page.** The `/contact/` page and its form markup stay unchanged, because the dev smoke test and an integration test post a lead there (ADR 0022).
- **Revisit** this decision if editors need layouts that components cannot express, or if the seed grows past what a dev import can load in reasonable time.
