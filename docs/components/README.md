# Components

Pages are built from blocks in a Block List property called `blocks`, on both the `home` and `contentPage` document types. Each block type is a component. It has an element type in uSync, a view model, a partial view, documentation, fixtures and contract tests (ARC-01, ARC-02, TST-05).
The partial views are shared by every host and live in `src/UmbracoSample.Views` (ADR 0024); a view path on a component page is relative to that project unless the page says otherwise.
A host overrides a shared view by placing one at the same path under its own `Views` folder, and lists it in its `view-overrides.txt`; `ViewOverridePolicyTests` checks the list and caps it at five.

| Component | Element type | Doc |
|---|---|---|
| Hero | `heroBlock` | [hero.md](hero.md) |
| Rich text | `richTextBlock` | [rich-text.md](rich-text.md) |
| Card grid | `cardGridBlock` (cards: `cardBlock`) | [card-grid.md](card-grid.md) |
| Call to action | `ctaBlock` | [call-to-action.md](call-to-action.md) |
| Form | `formBlock` | [form.md](form.md) |
| Page header | `pageHeaderBlock` | [page-header.md](page-header.md) |
| Media and text | `mediaTextBlock` | [media-and-text.md](media-and-text.md) |
| Image | `imageBlock` | [image.md](image.md) |
| Quote | `quoteBlock` | [quote.md](quote.md) |
| Key figures | `keyFiguresBlock` (figures: `keyFigureItem`) | [key-figures.md](key-figures.md) |
| Callout | `calloutBlock` | [callout.md](callout.md) |
| Link list | `linkListBlock` | [link-list.md](link-list.md) |
| Feature list | `featureListBlock` (items: `featureItem`) | [feature-list.md](feature-list.md) |
| Steps | `stepsBlock` (steps: `stepItem`) | [steps.md](steps.md) |
| Downloads | `downloadsBlock` | [downloads.md](downloads.md) |
| Data table | `dataTableBlock` | [data-table.md](data-table.md) |
| Contact panel | `contactPanelBlock` | [contact-panel.md](contact-panel.md) |
| Contact directory | `contactDirectoryBlock` (`contactGroup`, `contactCard`) | [contact-directory.md](contact-directory.md) |
| Logo strip | `logoStripBlock` (logos: `logoItem`) | [logo-strip.md](logo-strip.md) |
| Accordion | `accordionBlock` (items: `accordionItem`) | [accordion.md](accordion.md) |
| Tabs | `tabsBlock` (tabs: `tabItem`) | [tabs.md](tabs.md) |
| In-page navigation | `inPageNavBlock` | [in-page-navigation.md](in-page-navigation.md) |
| Content list | `contentListBlock` | [content-list.md](content-list.md) |
| Articles and taxonomy: page types, not blocks | `article`, `articleListing`, `taxonomy`, `topic` | [articles.md](articles.md), [article-listing.md](article-listing.md) |
| People and leadership: page types | `peopleFolder`, `person`, `leadership` (`peopleGroup`) | [people.md](people.md), [leadership.md](leadership.md) |
| Offices and the office finder: page types | `office`, `officeFinder`, `region` | [office-finder.md](office-finder.md) |
| Landing pages: page type | `landing` | [landing.md](landing.md) |
| Services and industries: page types | `service`, `industry` | [service-and-industry.md](service-and-industry.md) |
| Site search: page type and header form | `searchResults` | [search.md](search.md) |
| Sitemap and robots.txt: endpoints | `hideFromSitemap` on every page | [sitemap.md](sitemap.md) |
| Site chrome: header, navigation, breadcrumbs, footer, notice | `siteSettings` node (`navItem`, `navGroup`), not a block | [site-chrome.md](site-chrome.md) |

## Content model

These choices shape every component and content type.

1. **Pages stay on Block List.**
   Layout is owned by the components, not by editors, so there is no Block Grid: an editor picks and orders components, and each component decides its own layout.
2. **Taxonomy is content, not tags.**
   Topics are content nodes in a `taxonomy` folder under each site root, chosen with content pickers ([articles.md](articles.md)); regions sit beside them for offices ([office-finder.md](office-finder.md)), and services and industries will be real pages picked directly.
   A node can carry its own fields and page, is renamed in one place, and belongs to one site; tags have none of that.
3. **The sample site is seed content.**
   The future sample site will be synthetic uSync content that ships in the image, as `home`, `contact` and `site-settings` do today, and is imported only where content import is on.
   That is local development and CI (`FirstBootGroup: All` in `appsettings.Development.json`, and the CI container smoke test) and the deployed dev environment (`ImportAtStartup: All`, `UsyncImportGroup` in `infra/`).
   Production imports settings only (`appsettings.json`, and `UsyncImportGroup` for any other stack), so seed content never overwrites what editors write there.
   The fixture pages are kept out of the image altogether.

## How a block becomes HTML

1. `PageComponents.For(page)` reads the `blocks` property.
2. `ComponentMapper.Map` turns each block into a view model (`src/UmbracoSample.Components/ComponentModels.cs`). It reads values through `IBlockSource`, which `PublishedBlockSource` implements over Umbraco content.
3. `Views/Partials/Components/Page.cshtml` (in `src/UmbracoSample.Views`) renders the page `h1`, inside a page header when the first block is one ([page-header.md](page-header.md)), then each model's partial view.

A block with missing required values maps to `null` and is skipped with a warning log naming the block key and type, never content. Required values are also mandatory in the back office, so this only catches content that predates a rule change, or a type without a renderer.

## Styles and themes

Each component has one stylesheet in `frontend/src/components`, shared by every theme and using only design-token custom properties.
Patterns that several components share live in `frontend/src/patterns.css`: the primary button, the eyebrow label, links whose underline draws in on hover, the card (a rounded surface whose title link covers it, lifting on hover), and the surface, paper and inverse bands.
Each pattern lists the component selectors that use it, so no markup carries a utility class and nothing ships unused.
Motion is CSS only and sits inside `prefers-reduced-motion: no-preference`: cards lift 4px with the hover shadow, buttons rise 1px, link underlines draw in, the accordion chevron turns, and where the browser supports cross-document view transitions one page fades into the next (`frontend/src/base.css`).
A site's theme supplies the values: see [themes.md](../themes.md) for how themes are built, configured per site and tested.
`/fixture-maximal/`, `/fixture-form/` and the page header's title-on-image fixtures are scanned by axe and compared with visual baselines in every theme, and one page of every other template is scanned by axe in every theme, so a new block is checked in every theme once it is on the fixture (themes.md, "Every component in every theme").

## Rules every component follows

- **One `h1` per page, and no skipped heading levels in component markup.** The page title is the only `h1`. Component headings are `h2`. Card titles are `h3` under a grid heading, or `h2` when the grid has none. The rich-text toolbar offers only `h2` and `h3`; rich text inside a block with its own `h2` (media and text, callout) uses `Rich text (nested)`, which offers only `h3`. The integration test `Every_page_has_one_h1_and_never_skips_a_heading_level` checks every fixture. Headings inside rich text are not yet enforced server-side (ledger DEV-007).
- **No image without alt text.** The `Image` media type has an `altText` property. `ImageModel.TryCreate` returns null when alt text is empty, so the image is not rendered. Alt text is not mandatory in the schema, because Umbraco's upload flow creates media before an editor can type. Decorative images belong in CSS.
- **Only safe links in link fields.** `LinkModel.TryCreate` keeps http, https, mailto and tel URLs and paths that stay on this site, and drops everything else (`javascript:`, `data:`, protocol-relative, and URLs containing backslashes, whitespace or control characters). Links inside rich text are not checked yet (ledger DEV-007). Links that open a new tab get `rel="noopener noreferrer"` and a visually hidden "(opens in a new tab)".
- **No layout or media in rich text, by editor configuration.** The `Rich text (components)` data type has no image, source-editing, style or class tools. That limits what the editor offers, not what can be stored: server-side sanitizing is ledger DEV-007, proposed for owner approval.
- **Text is encoded.** Every text field is HTML-encoded by Razor; `Text_fields_are_html_encoded` checks script and quotes in the maximal fixture.
- **Every image has a width and height.** `ImageModel` carries the pixel size the media item records (`umbracoWidth`, `umbracoHeight`, which Umbraco fills on upload), scaled to the width the image is requested at, and every `<img>` renders it. Each image stylesheet sets a width with `height: auto`, or a height with `width: auto` (logos), so the attributes give the aspect ratio, the browser reserves the space before the image loads, and the page does not shift (Lighthouse CLS budget).
- **Every photograph goes through `Picture.cshtml`.** A view passes its image, class and `sizes` to the shared partial (`PictureView`), which offers a JPEG as WebP too ([image.md](image.md#webp)). Logos keep a plain `img`.
- **Nothing on screen moves while the page arrives.** The browser paints a page before all of its HTML has arrived, so a box must never be placed by content that comes after it in the source: a row that shares its width out between the items in it, an item centred on taller siblings that follow, or `order` that moves an item past others.
  Columns come from the available width, as `repeat(auto-fill, …)` does; a row is as tall as its tallest control from the start; an item moves sideways by its grid column, not by `order`.
  The page keeps the scrollbar's room from the first paint (`scrollbar-gutter: stable`), so a page that grows past the window does not move sideways.
  `e2e/tests/layout-stability.spec.mjs` takes every seeded page back to each point where an element has just started or just ended, at 1280 and 1024 px with classic scrollbars and on a phone, and fails if anything in the window stands anywhere but where it ends up.
  The text of the hero and of media and text, key figures and the footer on a short page still move, and are listed in that test as known limits (traceability TST-14).
  So does the page tile, whose image is drawn above the title that comes before it; no seeded tile is in the first window, so the test does not see it.
- **Dropped values are logged.** A skipped block, an image without alt text and a rejected link each log a warning with keys and aliases only (ES-025).
- **Block labels use Umbraco Flavored Markdown.** A block's label in the back office names a property as `{=heading}`. The `{{heading}}` form from Umbraco 13 and earlier shows literally to editors. `scripts/test/block-labels.test.mjs` rejects it and checks that every `{=alias}` is a property of the block's element type.

## Fixtures

Synthetic seed content, imported only in Development and CI (`uSync/v17/Content/fixture-*` and `uSync/v17/Media/fixture-*`, images and files, ES-027). The project file keeps these fixture files out of the publish output, so they are not in the production image:

| Page | State |
|---|---|
| `/fixture-empty/` | No blocks |
| `/fixture-minimal/` | Every component with required fields only, except the in-page navigation and the form (reasons in `tests/Shared/PageComponents.cs`); its page header, whose fields are all optional, holds the title alone |
| `/fixture-maximal/` | Every component except the form, with every field (the in-page navigation keeps its default title), long text, new-tab links, a hero image with alt text, a hero whose image has none, and an encoding check |
| `/fixture-form/` | The lead form (`form.md`) |
| `/fixture-page-header-on-image/` | The page header centred on the all-white photograph, with every field and the longest intro ([page-header.md](page-header.md)) |
| `/fixture-page-header-title-only/` | The page header with only its title, at the start, on the all-white photograph |
| `/fixture-page-header-hidden-title/` | The page header with a hidden title and no other text, on a patterned photograph |
| `/fixture-page-header-video/` | The page header with a background video over a patterned photograph, with every field |
| `/fixture-page-header-video-white/` | The same on the all-white photograph and video, with the longest intro |
| `/fixture-page-header-video-title-only/` | The page header with only its title, at the start, on the all-white photograph and video |
| `/fixture-image-jpeg/` | One image block on the JPEG seed photograph, offered as WebP in front of its JPEG ([image.md](image.md)) |

uSync carries media metadata, not files; seed media puts the fixture images and videos at their paths ([seed-media.md](../seed-media.md)). The visual baselines mask images, apart from the page header's, whose text is drawn on it. These pages are the targets for the Phase 3 end-to-end, accessibility and visual-regression tests.

## Tests

- `tests/UmbracoSample.Flagship.Tests/Components`: contract tests for empty, minimal and maximal content per component, plus the link and image rules. They are fast and need no containers.
- `tests/UmbracoSample.Flagship.Tests/Components/ComponentFixtureCoverageTests.cs`: fails when a block in the `Page blocks` data type is missing from `tests/Shared/PageComponents.cs`, or from the fixture pages listed there, or when its view lacks the listed root class. It reads the uSync files, so it is fast. A component is on both `/fixture-minimal/` and `/fixture-maximal/`, and on no page of its own, unless its entry gives a reason; the test also fails when that reason is stale.
- `tests/UmbracoSample.Integration.Tests/ComponentFixtureTests.cs`: renders the fixtures through the real stack and checks that each component listed in `PageComponents` for `/fixture-minimal/` or `/fixture-maximal/` renders its root element there. The form on `/fixture-form/` is rendered by `LeadFormTests` and the end-to-end suites.
- `ContentComponentFixtureTests`, `ListAndContactComponentFixtureTests` and `InteractiveComponentFixtureTests` in the same project: what each component shows on the fixtures, field by field. `RenderedPage` parses the page with AngleSharp, and `main.Component("c-callout", "Note callout")` returns the one callout with that heading inside it (`Only` when the page has one of that kind). A check that something is shown reads inside its component and asserts what the reader gets, such as an element's tag, its text or an attribute, not markup strings, so it survives attribute order and white space and cannot pass on a neighbouring block. A check that something must not appear anywhere stays page-wide.

The fast tests' coverage report counts the mappers but not the views, which only run when a page is rendered. To see which lines of a component's view no test reaches, read the integration job's summary (`make test-integration` prints the same table): it lists every view with the lines no integration test ran. The end-to-end job's summary does the same for the site module (`frontend/src/*.js`).

The list in `tests/Shared/PageComponents.cs` is keyed to this host's `Page blocks` data type. The component views already live in `src/UmbracoSample.Views`; when the shared schema moves to a shared home too (ADR 0024), the list and its coverage test move with it, so both hosts are held to the same fixtures instead of each keeping a copy.

## Adding a component

1. In the local back office under `make schema`, create the element type and add it to the `Page blocks` data type. uSync exports the files on save into the shared schema, `src/UmbracoSample.Schema` (ADR 0025).
2. Add a view model and a mapping in `ComponentMapper`, then a partial view in `src/UmbracoSample.Views/Views/Partials/Components`.
3. Add empty, minimal and maximal contract tests.
4. Restart under `make run`, add the block to `/fixture-minimal/` (required fields only) and `/fixture-maximal/` (every field) in the back office, and commit the uSync export.
5. Add an entry to `tests/Shared/PageComponents.cs` with the element type alias, the view name, the class on the view's root element and its fixture pages. Leave a default fixture out only with a reason in the entry.
6. Add integration checks for what the minimal and maximal blocks show, read inside the component (see Tests above).
7. Re-approve the visual baselines for the changed fixture pages, in every theme (`make e2e-update-snapshots`), and say why in the pull request.
8. Write `docs/components/<name>.md`.

`make test` fails at steps 4 and 5 if either is skipped (`ComponentFixtureCoverageTests`), so a new block cannot reach `main` without fixtures that the integration, axe and visual suites render.
