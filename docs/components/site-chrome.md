# Site chrome

The header, primary navigation, breadcrumbs, footer and site-wide notice around every page.
They are not blocks: editors fill them in once per site, on a `siteSettings` node under the site root.

| Part | View | Model |
|---|---|---|
| Header and primary navigation | `Views/Partials/Chrome/Header.cshtml` | `HeaderModel`, `NavItemModel`, `NavPanelModel`, `NavGroupModel` |
| Notice | `Views/Partials/Chrome/Notice.cshtml` (inside the header) | `NoticeModel` |
| Breadcrumbs | `Views/Partials/Chrome/Breadcrumbs.cshtml` | `BreadcrumbsModel` |
| Footer | `Views/Partials/Chrome/Footer.cshtml` | `FooterModel` |

`_Layout.cshtml` asks `SiteChrome` (in `src/UmbracoSample.Components`) for the models.
`SiteChrome.For(page)` walks to the page's root and takes its first `siteSettings` child, so each site root in a shared instance has its own settings (ADR 0020).
`SiteChromeMapper` turns the settings into models with the same rules as the components: safe links only (`LinkModel.TryCreate`), and a half-filled entry is dropped, never rendered broken.

## Content

### Site settings (`siteSettings`)

A document type with no template, allowed only under `home`, so it is never served as a page.
`OnePerSiteRoot` refuses to save, copy or move a second one beside it, because Umbraco can restrict which child types a node allows but not how many.
Content governance counts only pages, which have a template, so the settings node needs no owner or review cycle.

| Property | Alias | Type | Notes |
|---|---|---|---|
| Primary navigation | `primaryNavigation` | Block List of `navItem`, at most 8 | |
| Utility links | `utilityLinks` | Multi URL picker | Small links above the main menu |
| Footer links | `footerLinks` | Multi URL picker | |
| Social links | `socialLinks` | Multi URL picker | Plain text links: no icons, so no third-party host (ADR 0008) |
| Copyright line | `copyright` | Textstring | |
| Notice text | `noticeText` | Textarea | No notice when empty |
| Notice link | `noticeLink` | Single link | |
| Notice expires | `noticeExpires` | Date and time with time zone | Hidden from this moment on; shown until removed when empty. Stored as `{"date": "<ISO date with offset>", "timeZone": "<IANA id>"}`, not a plain date: a plain date reads back as empty, so the notice never expires (`SeedDateValueTests`) |
| Default disclaimer | `defaultDisclaimer` | Textarea | Shown at the end of articles without a disclaimer of their own ([articles.md](articles.md)) |

Every property is optional.
With no settings node, or an empty one, a page shows the site's name and no navigation, footer or notice.

### Navigation item (`navItem`)

| Property | Alias | Type | Required | Notes |
|---|---|---|---|---|
| Label | `label` | Textstring | Yes | The text in the navigation bar |
| Link | `link` | Single link | No | Without groups, where the label goes; with groups, the panel's overview link, with its own text |
| Panel intro | `panelIntro` | Textarea | No | |
| Panel link | `panelLink` | Single link | No | At the foot of the panel |
| Groups | `groups` | Block List of `navGroup`, at most 4 | No | With at least one usable group, the item opens a panel |

**Not rendered when** the label is empty, or the item has neither a usable group nor a safe link.

### Navigation group (`navGroup`)

| Property | Alias | Type | Required | Notes |
|---|---|---|---|---|
| Heading | `heading` | Textstring | Yes | Rendered as text, not a heading element; the list is labelled by it |
| Links | `links` | Multi URL picker | Yes | |

**Not rendered when** the heading is empty or no link is safe.

## Behaviour

The site's name, its root page's title ("Example Advisory Group" in the seed), is the header's wordmark: styled text in the theme's heading font and brand colour, never an image, so it is always its own accessible name.
Each theme draws its own decorative mark before it in CSS: plain a small turned square in the accent colour, spruce a spruce tile with a copper chevron ([themes.md](../themes.md)).

The last utility link is the header's call to action ("Contact" in the seed), shown as a pill in the inverse colours, on a full-width row of its own below 48rem; any others are plain small links.

When the site has a [search page](search.md), the header adds a plain `GET` search form at the end of the navigation row; on small screens it is inside the menu.

- **The mega-menu is the disclosure pattern.** An item with a panel is a `button` with `aria-expanded` and `aria-controls`, opened by click, Enter or Space, never by hover alone.
  One panel is open at a time.
  Escape closes the open panel wherever focus is, and returns focus to its button when focus was in the header.
  A panel covers the page below it on wide screens, so it also closes when keyboard focus or a click leaves the navigation (WCAG 2.4.11, focus not obscured).
- **One navigation for every viewport.** Below 48rem the navigation is hidden behind a Menu button that controls the same `nav`; there is no second copy of the links.
  Escape closes an open panel first, then the menu.
- **Without script, every destination is a plain link.** The server renders each panel toggle and the Menu control as a link to the element it opens (`#nav-panel-1`, `#site-nav`), which the stylesheet shows as the fragment target.
  Each panel ends with a "Close" link back to `#site-nav`, so a panel opened this way can be put away; the stylesheet hides it once the module runs.
  The first-party module `frontend/src/site.js`, served from `/dist/site.js`, swaps those links for buttons and only then marks the header `data-enhanced`.
  The links and buttons share their styles, so the swap moves nothing (cumulative layout shift is budgeted in Lighthouse).
- **The navigation says where the visitor is.** `SiteChromeMapper.MarkCurrent` marks the first item that holds the page: a plain item whose link is the page gets `aria-current="page"`; an item whose own link or panel overview is the page or one of its ancestors (the site root aside), or whose panel lists the page, gets `aria-current="true"`.
  The module keeps the attribute when it turns a panel link into a button.
  The marked item's list item also gets the class `c-nav__item--current`; links inside a panel never do.
  The marked item, an open panel's button and a hovered item get a 2px underline in the accent colour, so the current item is not shown by colour alone and the cue survives forced colours.
  The shared stylesheet draws the current item's mark through `c-nav__item--current`, so a theme may restyle it within the rule in [themes.md](../themes.md#what-themecss-may-contain).
- **The page outline is unchanged.** The chrome has no heading elements, so the page title stays the only `h1` and the heading levels never skip.
- **Landmarks are named.** The header is the banner and holds the notice; the navigations are labelled Utility, Main, Breadcrumb, Footer and Social media; the footer is the content information landmark and is left out when it would be empty.
- **Breadcrumbs** appear on every page except the site root and the not-found page, which answers for addresses outside the site.
  They are a `nav` labelled Breadcrumb with an ordered list, and the last item, the current page, has `aria-current="page"`.
  The trail uses the same titles as the page's `h1` and the same ancestors as the `BreadcrumbList` in the structured data; an integration test checks they match.
- **The notice expires on its own.** The expiry is compared with the current moment on each render, as an absolute time, so the editor's time zone does not matter.

On paper the skip link, the notice, the utility links, the Menu control, the navigation, the search form and the breadcrumbs are hidden; the wordmark and the footer print, the footer as body text on white ([themes.md](../themes.md#print)).

## Look

The chrome's look comes from the site's theme ([themes.md](../themes.md)); the markup is the same for every theme.

- **Header:** a white bar with a decorative bottom line, the wordmark, the utility links and the call-to-action pill, then the main navigation row with the search form at its end.
  Nothing in it moves while the page arrives: the wordmark is at least as tall as the controls that follow it, the navigation list is as tall as the search form, and the search form has a fixed width (components [README](README.md), "Nothing on screen moves while the page arrives").
  Top-level items are text with the accent underline described above; panel group headings are small uppercase labels in `color.accent-ink`.
  On wide screens a panel hangs below the navigation with a brand-coloured top edge and rounded lower corners, and fades in over 150 ms.
  Below 48rem the Menu control is an outlined pill.
- **Search form:** a rounded field and an outlined pill button, both 44px tall.
- **Notice and footer:** in plain, a surface band with a border and a white footer with a top border; in spruce, both are spruce bands with white text, a brass notice link, white footer links, muted small print and the brass focus ring.
  On a page shorter than the window, the footer meets the bottom of the window, so it rises as its own content arrives: a known limit (components [README](README.md), "Nothing on screen moves while the page arrives").
- **Scrollbar room:** the page keeps room for a classic scrollbar from the first paint (`scrollbar-gutter: stable` in `base.css`), so a page that grows past the window does not move sideways as it loads.
  The cost: where scrollbars take room (Windows, most desktop Linux), a page shorter than the window shows an empty strip about 15 px wide at its right edge, and the full-width notice and footer bands stop short of it.
  Headless Chromium keeps that room but hides the scrollbar, so the desktop visual baselines show the strip on every page, long ones too.
  Overlay scrollbars (macOS by default, phones) take no room and show no strip.
- **Breadcrumbs:** small muted text with link-coloured ancestors and the current page in muted text.
- **Motion:** link underlines, the nav underline, button lifts and the panel fade are CSS only, and every one sits inside `prefers-reduced-motion: no-preference`; with reduced motion everything still changes, without moving.

## Budgets

The module has a 3 KB gzipped budget, and each theme's stylesheet 10 KB, in `frontend/scripts/check-bundle-size.mjs`.
Lighthouse allows exactly one script per page, at most 5,000 bytes, and still no third-party requests (`e2e/lighthouserc.cjs`).
The content security policy is unchanged: `script-src 'self'` already allows a module from the site, and the integration tests reject inline script.

## Seed content and tests

The `Site settings` node under `Home` (`uSync/v17/Content/site-settings.config`) is synthetic seed content, imported where content import is on (see "Content model" in [README.md](README.md)).
Its navigation points at the seeded pages through document links, so a page missing from an environment, such as the fixtures in the deployed dev site, simply drops out of the menu.

| State | Covered by |
|---|---|
| Empty: no settings node, or one with nothing filled in | `SiteChromeContractTests` |
| Minimal: one plain navigation link and a notice with text only | `SiteChromeContractTests` |
| Maximal: two panels with intro, overview, groups and closing link, a plain link, utility, footer and social links, copyright, notice with link and expiry | `SiteChromeContractTests`; the seed has all of it except the expiry, rendered through the real stack by `SiteChromeTests` (integration) |
| Notice expiry, dropped items, breadcrumbs without usable URLs, one settings node per site | `SiteChromeContractTests` |
| The current item: page, section, panel group, first match only, the site root, unusable URLs, queries | `SiteChromeContractTests`; on seeded pages `SiteChromeTests` (integration), and kept through the link-to-button swap in `e2e/tests/navigation.spec.mjs`; both check that the current item's list item, and no other, has `c-nav__item--current`, the end-to-end test with and without script |
| The host's configured theme picks the stylesheet; none is plain, unknown stops startup ([themes.md](../themes.md)) | `SiteThemeTests`, `WalkingSkeletonTests` (integration) |
| Reading Umbraco's values: dates with a time zone, plain dates, link lists with unsafe entries | `PublishedBlockSourceTests` |
| Keyboard, pointer, small-screen and no-script journeys, focus leaving an open panel, and axe with a panel and the small-screen menu open | `e2e/tests/navigation.spec.mjs` |
| One settings node per site on save, copy and move | `OnePerSiteRootTests` |
| Accessibility and visual baselines on every seeded page | `e2e/tests/accessibility.spec.mjs`, `e2e/tests/visual.spec.mjs` |
| Visual baselines of the open navigation panel (wide screens) and the open small-screen menu | `e2e/tests/visual-states.spec.mjs` |
