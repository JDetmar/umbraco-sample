# Themes

A theme decides how a site looks: its colours, its heading font, and a few rules that are more than values, such as the mark before the wordmark.
The markup and the shared stylesheets are the same for every theme.
Each hostname gets its theme from the host's configuration, so two sites in one Umbraco instance can look different (ADR 0020, ADR 0024).
Editors cannot change it: a theme is brand identity, chosen at deploy time.

This implements ADR 0020's theme mechanism: a theme is a set of token files, and the contrast tests run per theme.
ADR 0007's build now emits one stylesheet per theme, `dist/site-<name>.css` (see its "Revisited 2026-11-30 (themes)" note).

There are four themes:

| Theme | Look | Used by |
|---|---|---|
| `plain` | Neutral greys, a blue accent and headings in the body sans. The default. | Any host with no theme configured |
| `spruce` | "Spruce and copper": spruce and sand, copper buttons, brass on dark bands, serif headings from fonts already on the device | The flagship: development, CI and the dev environment, by configuration |
| `heather` | "Heather and moss": plum and warm cream, moss buttons, a moss leaf before the wordmark, plum notice and footer bands, book-serif headings from fonts already on the device | site-a on the multi-site host |
| `harbour` | "Harbour and signal": navy and white, signal-orange buttons, a wheel before the wordmark, orange and navy striped rules on the header and footer, navy bands, and condensed sans headings in Barlow Condensed, the one theme with a web font | site-b on the multi-site host |

## How a theme is built

| Path | Contents |
|---|---|
| `frontend/tokens/base/` | Tokens every theme shares: spacing, sizes, measures, focus ring size, motion and the type scale. A theme never redefines one; `tokens.test.mjs` fails if it does, because the build would let it win without a warning |
| `frontend/tokens/themes/<name>/` | The theme's tokens: every colour (`color.on-image` and `color.scrim` included), the strength of the overlay under text on an image (`scrim.json`, see "Text on an image"), its shape (corner radii, the call to action's side inset and the least height of form fields, `shape.json`), the body and heading font families, the heading weight, the family, weight and case of the page's `h1` (`font.*.display`) and its tracking, the case and tracking of headings, buttons and the key-figure labels, the sizes of `h1` to `h3`, the size and weight of button text, and the size and weight of form labels (`type.json`), the card hover shadow, and any sizes only its own rules use (spruce: the wordmark mark). Every theme sets the same tokens apart from `mark.*`, which only themes with a mark need, and `chrome.*`, lengths that only the theme's own `theme.css` uses, such as header or footer padding or a navigation offset. Each `chrome.*` token is a `dimension`, no shared stylesheet uses one, and the theme's `theme.css` uses each one it defines through `var()`; `tokens.test.mjs` checks all of this |
| `frontend/src/shared.css` | The shared stylesheets: base styles, the shared patterns (`patterns.css`: buttons, eyebrows, drawn link underlines, cards and bands), the site chrome and one file per component. They use only custom properties |
| `frontend/src/themes/<name>/site.css` | The theme's bundle entry: its tokens, then `shared.css`, then its `theme.css` |
| `frontend/src/themes/<name>/theme.css` | Rules only this theme has: site chrome only, at most 1.5 KB gzipped (see below) |
| `frontend/src/themes/<name>/icon.svg` | The theme's tab icon, its colours named as tokens (see "The tab icon") |
| `frontend/src/themes/<name>/fonts.css`, `fonts/` | Only in a theme that ships a web font (harbour): its `@font-face` rules, the woff2 files and their licence (see "Fonts") |

`make frontend` builds the tokens once per theme (`frontend/scripts/build-tokens.mjs`) and then one stylesheet and one tab icon per theme, `dist/site-<name>.css` and `dist/icon-<name>.svg`.
A page loads exactly one stylesheet and the one shared module, `dist/site.js`.

A theme supplies every colour the shared stylesheets use.
The names describe a role, not a hue, so each theme can fill them:

| Token | Role | Spruce |
|---|---|---|
| `color.text`, `color.text-muted` | Body and secondary text | Ink, muted ink |
| `color.background`, `color.paper`, `color.surface` | Page; the paper band (steps); the surface band (hero), cards, filters and forms | White, paper, sand |
| `color.border` | Field and card edges, at least 3:1 | |
| `color.line` | Decorative dividers only, never the only cue | |
| `color.link` | Links | Teal |
| `color.brand` | Headings, the wordmark, outline buttons and the current page in pagination | Spruce |
| `color.accent`, `color.on-accent` | Primary buttons, with their text in on-accent; accent rules and chevrons | Copper, white |
| `color.cta.band`, `color.cta.text`, `color.cta.heading`, `color.cta.button`, `color.cta.on-button` | The call to action: its band, its text and focus ring, its heading, and its button and the button's text. The four themes alias them to an accent band with a light button (accent, on-accent, on-accent, on-accent, brand); a theme may instead make it a section in the page colour with its primary button | Copper band, white text, white button with spruce text |
| `color.figures.band`, `color.figures.text`, `color.figures.focus`, `color.figures.label`, `color.figures.rule` | The key figures: their band, the heading and figures, the focus ring, the labels, and the rule above each figure. The four themes alias them to the inverse band (inverse, on-inverse, focus-inverse, on-inverse-muted, inverse-accent); a theme may instead make the band light or the page colour. The rule is decoration and has no contrast pair | Spruce band, white text, brass ring and rule, pale spruce labels |
| `color.contact.band`, `color.contact.text`, `color.contact.muted`, `color.contact.link`, `color.contact.focus` | The contact panel: its band, its headings, the contact's name and other text, the contact's role and the text paragraph, its links, and its focus ring. The four themes alias them to the inverse band (inverse, on-inverse, on-inverse-muted, on-inverse, focus-inverse); a theme may instead make the panel a light section. The contact directory and key contacts sit on light cards and do not use them | Spruce band, white text and links, pale spruce muted text, brass ring |
| `color.accent-ink` | Eyebrow labels and navigation group headings | Copper ink |
| `color.inverse`, `color.on-inverse`, `color.on-inverse-muted` | The header call-to-action pill, a theme's dark bands, and the text on them | Spruce, white, pale spruce |
| `color.inverse-accent` | Eyebrows on inverse bands, and spruce's notice link; other links on inverse bands use `color.on-inverse` | Brass |
| `color.inverse-line` | Dividers on dark bands | Brand-strong spruce |
| `color.focus`, `color.focus-inverse` | Focus ring on light and on dark bands | Copper, brass |
| `color.error` | Form error text, the error summary edge and invalid field borders | Copper ink |
| `color.callout.*` | Callout edges | |
| `color.on-image`, `color.scrim` | Text and its focus ring on a photograph, and the overlay between them (see "Text on an image") | White, black |

## Text on an image

The page header can set its text on a photograph, under an overlay ([page-header.md](components/page-header.md)).
The photograph is the editor's, so a theme cannot know its colours; the overlay is what keeps the text readable.
Four tokens set it, and every theme sets all four:

| Token | Type | Role | The four themes |
|---|---|---|---|
| `color.on-image` | Colour, opaque `#rrggbb` | Every piece of text on the image, and its focus ring | `#ffffff` |
| `color.scrim` | Colour, opaque `#rrggbb` | The overlay's colour, and the banner's until its image arrives | `#000000` |
| `scrim.title` | Number, 0 to 1 | The overlay's opacity when the title, large text, is the only text on the image | `0.42` |
| `scrim.text` | Number, 0 to 1 | The overlay's opacity when other text is on the image too | `0.54` |

The colours stay opaque, as every colour token does, so their contrast is computed on the real colour; the opacity is its own token.
A theme may set a stronger overlay, or tint it, for example with its `color.inverse`, but it cannot set a weaker one, because the contrast test fails.
The theme's inverse colours are not used on the image: over a white photograph under the 54% overlay, `color.focus-inverse` and `color.inverse-accent` reach only 2.0:1 to 3.3:1 in the four themes.

### The composite pair

`tokens.test.mjs` checks a third kind of pair besides a text pair and a non-text pair: text over an overlay of one colour at one opacity, over any photograph at all.
Browsers blend the overlay in gamma-encoded sRGB, channel by channel: shown = opacity × overlay + (1 − opacity) × photograph.
Each shown channel rises with the photograph's, so every photograph composites to a luminance between those of an all-black and an all-white one.
The test computes that range.
If the text's luminance lies inside it, some photograph matches the text exactly and the ratio is 1:1, so the pair fails; otherwise the pair is measured against the end nearer the text.

| Pair | Minimum | Why |
|---|---|---|
| `color.on-image` over `color.scrim` at `scrim.text` | 4.5:1 | The eyebrow, the intro and the link, and the focus ring, which the 4.5:1 also covers at 3:1 |
| `color.on-image` over `color.scrim` at `scrim.title` | 3:1 | The title alone: large text at the theme's `font.size.h1`, kept at 24 px or more (18.66 px bold) by a token test |

White text on black needs an opacity of at least 0.53468 for 4.5:1 and 0.41617 for 3:1, so the four themes' 0.54 and 0.42 give 4.59:1 and 3.04:1; at 0.53 the test fails, naming the theme and 4.42:1.
A tinted overlay needs more; with each theme's `color.inverse` as the overlay and white text, the least opacities, rounded up, are:

| Theme | `color.inverse` | For 4.5:1 | For 3:1 |
|---|---|---|---|
| plain | `#1b1b1f` | 0.599 | 0.467 |
| spruce | `#0e3b36` | 0.666 | 0.518 |
| heather | `#4b1f40` | 0.647 | 0.502 |
| harbour | `#0b2545` | 0.619 | 0.481 |

The coverage checks count `color.on-image` and `color.scrim` as covered by these pairs, with `color.on-image` at the 4.5:1 text minimum.
The token test proves the values; `e2e/tests/page-header.spec.mjs` proves the page uses them, reading the colour the browser paints over the all-white photograph against the title's colour in every theme.
This extends ADR 0007's rule that every colour pair is contrast-tested to a composite pair; it relaxes nothing.

## Shape and type

Beyond colours, a theme sets how its components are shaped and how its headings, buttons and form fields read, through tokens only:

| Token | Role | The four themes |
|---|---|---|
| `radius.m`, `radius.card`, `radius.band`, `radius.pill` | Corners of fields, cards and bands; `radius.pill` rounds every pill (buttons, the header call to action and menu control, the search field, the pagination pages) | 0.5rem, 1rem, 1.5rem, a pill |
| `inset.cta` | The call to action's inner padding at the sides; 0 aligns a call to action in the page colour with the text around it | `space.l` |
| `font.case.heading`, `font.letter-spacing.heading` | Case and tracking of `h2` and `h3`. The hero title uses heading case and display tracking. | none, normal |
| `font.family.display`, `font.weight.display`, `font.case.display`, `font.letter-spacing.display` | Face, weight and case of the page's one `h1`, including the page header title. The hero title is an `h2` and keeps the heading family, weight and case. The `h1` and the hero title use `font.line-height.display` and `font.letter-spacing.display`. `font.weight.display` is at least 400 because any theme can put the page title on an image. `tokens.test.mjs` checks the minimum. A light and a bold face of one self-hosted family are two font files (see "Fonts"). | Aliases of the heading family, weight and case. Tracking is `0` in plain, `-0.02em` in spruce, `-0.01em` in heather and `0.005em` in harbour. |
| `font.size.h1`, `font.size.h2`, `font.size.h3` | Sizes of `h1` to `h3`. The hero title takes the `h1` size. The title of one item in a component (such as a card, step, tab panel or search result), a callout's heading and a page's side headings (such as an article's disclaimer) take the `h3` size; any other component's own heading, the contact panel's included, takes the `h2` size; text that is not a heading keeps the base scale. Each is `<n>rem` or `clamp(<n>rem, <n>rem + <n>vw, <n>rem)`, spaced as written, with a `rem` amount above zero in the fixed size and in the clamp's middle term, so text zooms; the smallest `h1` is at least 24 px, or 18.66 px at a display weight (`font.weight.display`) of 700 or more, because the title on an image is held to 3:1 as large text (see "Text on an image"). `tokens.test.mjs` checks both in the built tokens | `font.size.xxl`, `font.size.xl`, `font.size.l` (38 to 60, 30 to 40 and 21 to 24 px) |
| `font.case.button`, `font.letter-spacing.button`, `font.size.button`, `font.weight.button` | Case, tracking, size and weight of the button pattern in `patterns.css`: the hero and call-to-action links and the form and filter submits. The header's call to action and menu control and the search submit keep their own type | none, normal, 1em, the heading weight |
| `font.case.figure-label`, `font.letter-spacing.figure-label` | Case and tracking of the key-figure labels | none, normal |
| `font.size.label`, `font.weight.label` | Size and weight of the lead form's field labels (`.c-form__label`). The consent box's label stays at body size and weight, and the search field and the filter bar keep their own type | 1em, the heading weight |
| `size.field` | Least height of the lead form's fields and message box (`.c-form__input`). A theme may make fields taller, never lower than `size.target` (44 px), the shared minimum for buttons, pills and the search field. `tokens.test.mjs` checks it in the built tokens, in rem | `size.target` (44 px) |

The values the four themes use are the ones these roles had before the tokens existed.

## How a site gets its theme

The host reads `Site:Themes` from configuration:

```json
"Site": {
  "Themes": {
    "Default": "spruce",
    "Sites": { "site-a": "plain" }
  }
}
```

- A request's site picks its entry in `Sites`. The site name is the first label of the hostname, such as `site-a`, and only a hostname listed in `Site:Hostnames` names a site (ADR 0026).
- A site without an entry, or a host that is not a configured hostname, gets `Default`.
- With no `Default` configured at all, every such host gets `plain`. That is the only fallback; an empty `Default` is refused like an unknown name.
- A theme name the host does not build, or a site name that is not a lower-case DNS label, **stops the site at startup** (`SiteThemeOptionsValidator`). A typo in configuration fails fast instead of quietly rendering plain.

`SiteTheme` (`src/UmbracoSample.Components/Themes/SiteTheme.cs`) resolves the theme, and the layout links `SiteTheme.StylesheetPathFor(host)` and `SiteTheme.IconPathFor(host)`.
Those two methods are the only places that name the path of a theme's stylesheet or icon.
The shared libraries hold no theme name (ADR 0020).

Where each environment sets it:

| Environment | Setting |
|---|---|
| Development (`make run`) and the integration tests | The flagship's `appsettings.Development.json`: `Site:Themes:Default` is `spruce`; the AppHost adds one `*.localhost` hostname per other theme (see "Every component in every theme"). The multi-site host's `appsettings.json`: `site-a` is `heather` and `site-b` is `harbour`, in every environment |
| The dev Container App | The stack's `theme` setting (`infra/UmbracoSample.Infra/Pulumi.dev.yaml`: `spruce`), passed as `Site__Themes__Default` |
| Anything else, including the CI container smoke test | Nothing configured: `plain` |

Per-site entries are keyed by site name, not hostname (ADR 0026), so they can be committed in a host's `appsettings.json` without naming the domain.

## Adding a theme

1. Add `frontend/tokens/themes/<name>/` with every colour token the shared stylesheets use, the body and heading font tokens, and the shape and type tokens. Copy an existing theme's files as a start: every theme sets the same tokens (apart from `mark.*` and `chrome.*`), and `tokens.test.mjs` fails until it does.
2. Add `frontend/src/themes/<name>/site.css`, `theme.css` and `icon.svg` (see "The tab icon"); `icons.test.mjs` fails until the icon is there.
3. Add the theme's own contrast pairs to `themePairs` in `frontend/test/tokens.test.mjs`.
4. Add the name to `SiteTheme.Known`.
5. Set it for a site in configuration.
6. Add it to `otherThemes` in `src/UmbracoSample.AppHost/AppHost.cs` and `e2e/tests/pages.mjs`, and approve its baselines with `make e2e-update-snapshots` (see "Every component in every theme").

`SiteThemeTests` fails until the host, the token folders, the AppHost and the e2e suite name the same themes.
The pull request template `.github/PULL_REQUEST_TEMPLATE/new-theme.md` lists every step, with the test that enforces it where there is one and the manual steps marked; open it by adding `?quick_pull=1&template=new-theme.md` to the compare URL.

## The tab icon

Each theme provides its tab icon, `frontend/src/themes/<name>/icon.svg`, so every site's browser tab carries its own brand.
The icon is the theme's wordmark mark, drawn on a 32-unit grid so it stays readable at 16 pixels:

| Theme | Icon |
|---|---|
| `plain` | A square turned 45 degrees, in the accent |
| `spruce` | A spruce tile with a copper chevron |
| `heather` | A moss leaf |
| `harbour` | An orange hub in a navy rim |

The source names its colours as tokens, as a stylesheet does: `fill="var(--color-brand)"`.
A browser draws a tab icon as an image, which the page's custom properties do not reach, so the build (`frontend/scripts/theme-icons.mjs`) writes `dist/icon-<name>.svg` with each token replaced by the theme's value.
A token the theme does not define stops the build.

The layout links the icon of the request's theme with `<link rel="icon" type="image/svg+xml">`, versioned like the stylesheet.
Both hosts answer `/favicon.ico` with a redirect to the same icon, for clients that ask for it without reading the page (`SiteFileEndpoints`).
The icon is a file from `'self'`, so the content security policy is unchanged.

An icon source holds only shapes, checked against allow-lists in `frontend/scripts/theme-icons.mjs`:

- the elements are `svg`, `g` and the basic shapes (`path`, `rect`, `circle`, `ellipse`, `line`, `polyline`, `polygon`), so there is no script, style, image, gradient, filter, animation or link;
- the attributes are geometry, `transform` and painting (`fill`, `stroke` and their widths, caps, joins and opacities), each written as `name="value"`, and none refers to anything else;
- `fill` and `stroke` are a `var(--color-*)` token or `none`;
- the root is an `<svg>` in the SVG namespace, with a `viewBox`, and there is nothing between the tags but comments and white space.

Anything not on the lists is refused, so an icon can neither load nor run anything, nor set a colour around the tokens.

`frontend/test/icons.test.mjs` checks that every theme has an icon, that each follows these rules, that the build serves it with the theme's values, and that no two themes share one.
`frontend/scripts/check-bundle-size.mjs` keeps each built icon under 512 bytes; the site sends it uncompressed.
`scripts/smoke.sh` checks after each deployment that the home page links an SVG icon and that `/favicon.ico` redirects to it.

## What theme.css may contain

A theme varies components only through tokens.
Its `theme.css` may style the site chrome and nothing else.
The chrome is the `c-header`, `c-nav`, `c-search-form`, `c-notice`, `c-footer` and `c-breadcrumbs` blocks, with their elements and modifiers; the wordmark and its mark are `c-header__brand`.
Every selector, nested ones included, must start in a chrome block.
`:is()` and `:where()` start in one only when every choice does, and a class inside `:not()` does not count.
After that it may go down only to more chrome classes or to bare elements, through descendant or child combinators.
Sibling combinators (`~`, `+`), `:has()`, id and attribute selectors are refused, because each can reach outside the block.
`@import` and every other statement at-rule except `@charset` are refused, and the only block at-rules allowed are `@media`, `@supports`, `@container` and `@keyframes`.
The current top-level navigation item carries `c-nav__item--current` on its list item, and the shared stylesheet draws the mark through it, so a theme restyles or removes the mark with `.c-nav__item--current > .c-nav__toggle` and `.c-nav__item--current > .c-nav__link > a`, at the same weight as the shared rules, rather than through `aria-current`, which it may not select.
A theme that changes the mark must keep a cue other than colour that survives forced colours, as the shared 2px underline does: an underline or a border, for example, not a background or a colour alone.
No test checks that cue, so the review of the theme does.
Each `theme.css` is at most 1.5 KB gzipped; spruce's was 556 bytes, comments included, when the cap was set.
Comments do not count: the size test strips them before it compresses the file, as the built stylesheet does, so a comment that explains a rule never uses up the budget.
`frontend/test/theme-css.test.mjs` checks the selectors, the at-rules and the size, keeps the list of chrome blocks, and tests each way round the rule that review found.

The reasons are under "Decisions" below.

To raise the cap or widen the list, open a pull request that explains why the theme needs more than tokens and chrome rules; it is reviewed like any other change.

## Fonts

`plain`, `spruce` and `heather` use only fonts already on the device, and their bundles hold no `@font-face`.
`harbour` ships one: Barlow Condensed Bold, Latin subset, 22 KB of woff2, under the SIL Open Font License 1.1 (`frontend/src/themes/harbour/fonts/OFL.txt`, `docs/dependencies.md`).
A theme may ship web fonts under this policy:

- **Self-hosted only.** Font files live in the theme's own folder and the site serves them. No font CDN and no third-party host (ADR 0008).
- **woff2 only,** with `font-display: swap`, a fallback stack whose metrics match the font, and `preload` only for the one or two faces used above the fold.
- **A budget per theme:** at most 2 font files and 100 KB of woff2 in total. The Lighthouse font-count budget then becomes per theme instead of the blanket 0.
- **Enforced.** `frontend/test/fonts.test.mjs` checks every theme:
  - each face its built stylesheet downloads is a same-origin woff2 (never a `data:` URL or another host) with `font-display: swap`, and the bundle has no `@import` left to fetch anything at run time;
  - the theme stays within 2 files and 100 KB (100,000 bytes);
  - only the themes the test lists download a font at all (today, harbour), and only those have a `fonts.css`, which may hold nothing but `@font-face` rules;
  - each `site.css` imports exactly its tokens, its `fonts.css` if it has one, the shared styles and `theme.css`, so no rule reaches a bundle around the chrome-only check;
  - Lighthouse (`e2e/lighthouserc.cjs`) allows 2 font files and 100,000 bytes on the pages of the sites listed in its `fontSites` (today, site-b), and none elsewhere; the test fails unless that list names exactly the sites whose configured theme ships fonts.
  The content security policy (`font-src 'self'`) and the integration tests remain the backstop for anything a stylesheet test cannot see.
- **Recorded.** A third-party font needs an entry in `docs/dependencies.md` with its licence (for example OFL), and the conformance ledger records the first one.

### How harbour's font is built

- `frontend/src/themes/harbour/fonts.css` declares the face, and `site.css` imports it before the shared styles. It is not in `theme.css`, which may hold only chrome rules.
- The build writes it to `dist/fonts/<name>-<hash>.woff2` and the stylesheet names it relative to itself, so it is served from `/dist/fonts/` by the site. The hash changes with the file, since the layout versions only the stylesheet.
- Assets are never inlined (`assetsInlineLimit: 0` in `frontend/vite.config.mjs`), because a `data:` font would need the content security policy widened.
- Until the font arrives, headings show `Barlow Condensed Fallback`: a local bold Arial (or Liberation Sans) scaled by the ratio of the two faces' average glyph widths (`size-adjust: 89%`, from their OS/2 tables) and given the font's ascent and descent. It is an approximation, not a per-glyph match; the evidence that the swap moves the page little enough is Lighthouse's layout-shift budget on site-b's pages. Nothing is downloaded for it, and a device without either font uses `Arial Narrow` or the generic sans.
- No `preload`: the layout stays the same for every theme, and with `swap` and the matched fallback the page passes the layout-shift budget without it. A theme whose first screen needs it can add one later through `SiteTheme`.

## Print

`frontend/src/print.css` holds the print rules, and `shared.css` imports it last, so every theme's bundle has them.
Every rule is inside `@media print`, so no screen style changes.
`!important` is allowed in that file only, where a more specific screen rule would win otherwise (an open menu, a tab panel that is not selected).

- **Hidden on paper:** the skip link, the notice, the utility links, the Menu control, the main navigation, the search form, the breadcrumbs, the in-page navigation, the tab list, the lead form and the filter forms. The wordmark, the footer and the content print.
- **Dark bands print as body text on the page background.** A `:root` rule inside `@media print` points the band tokens (`color.inverse`, `color.cta-band`, `color.figures.band`, `color.contact.band`) at `color.background`, and their text tokens (`color.on-inverse`, `color.on-inverse-muted`, `color.inverse-accent`, `color.cta-text`, `color.cta-heading`, `color.cta-button`, `color.figures.text`, `color.figures.label`, `color.figures.rule`, `color.contact.text`, `color.contact.muted`, `color.contact.link`) at `color.text`; `color.figures.focus` and `color.contact.focus` take `color.focus`, the ring for a light ground.
  It changes tokens, not selectors, because each theme's `theme.css` loads after the shared styles and sets its notice and footer bands from these tokens; a selector here would lose to it.
  Dark bands use colour tokens that the print rule maps to the page background and body text.
- **Buttons** and a listing's current page print as body text on the page background, with their border.
- **A page header with its title on an image** prints its photograph and scrim (`print-color-adjust: exact`), so the title stays readable on the colours tested for screen.
- **Breaks:** none right after a heading, or inside a table row or a card.
- **Everything that is folded prints:** every accordion item (through `::details-content`; a browser without it prints closed items closed) and every tab panel, each under its own heading.
- **A wide table fits the printed column:** it stops scrolling, takes the column's width, its caption and cells wrap, long words included, and its cells keep at most `space.xs` of padding on each side, so a pasted spreadsheet with many columns still fits.
  Where the browser has `sibling-count()`, a table with many columns also shrinks its cells' text and padding until the widest letter fits each column's share of the width; a region, 52 weeks and a total print at about 9 px.
  A browser without it keeps `space.xs` and the body text size, so the widest spreadsheets can still lose their right-hand columns there.

`e2e/tests/print.spec.mjs` emulates print media on the maximal fixture and checks what hides and shows, that every link in the contact panel is underlined on screen, the computed colours of the key figures band, the contact panel, the footer and a button against the resolved tokens, and that a wide table's last column and caption fit at A4's printable width: the seeded table, then the same table with an unbroken caption and as 26-column and 54-column spreadsheets, with no cell's text reaching past its cell.

## Decisions

The owner made the first three decisions on 2026-12-01, following an outside review of the first themes pull request.
The fourth, the tab icon, was made on 2026-12-12 under the agent delegation envelope in `CLAUDE.md`, in pull request #173 for issue #170; the owner may revisit it like any other.
They are plan-level choices within ADR 0020, so they are recorded here instead of in new ADRs.

### The theme comes from the host's configuration, per site

**Context.** The first version let editors pick a theme with a dropdown on each site's `siteSettings` node.
A theme is brand identity: the colours, type and mark a site is known by.
It changes when a brand changes, which is a deploy-time event, not an editorial one.

**Alternatives considered.**
1. *An editor setting now* (the first version). Every site's look sits one save away from any editor, and a mistyped or removed value silently falls back to plain.
2. *An editor setting now, moving to configuration later.* This ships a content property only to delete it later. Its uSync deletion would then have to reach every environment that imported it.
3. *Configuration now (chosen).* The theme sits in the host's configuration, keyed by site name, beside the hostnames that ADR 0024 reads from configuration (ADR 0026).

**Decision.** The host reads `Site:Themes`, as described above.

**Consequences.**
- The theme follows the request's `Host` header, as the content security policy and the redirect map do.
- An edge that rewrites `Host` to the origin's own name, as some CDNs do, needs entries for that origin hostname too, or the site renders the default.
- Editors can no longer reskin a site. Changing a site's look is a reviewed configuration change, deployed like code.
- A typo in a theme name or a host fails startup instead of rendering plain. A deploy with a bad value never becomes ready, and the previous revision keeps serving.
- Per-site entries are keyed by site name, so they are committed without naming the domain (ADR 0026). A host without hostnames configured uses `Default`.

### Web fonts: self-hosted, within a per-theme budget

**Why.** Fonts are often the heaviest part of a brand. They are also a common way third parties creep onto a site, and a common cause of layout shift.
The budget keeps a theme's fonts to what its first screen needs.
Self-hosting keeps the content security policy unchanged (ADR 0008).

**Alternatives considered.**
- *No web fonts ever.* This is simplest, but it rules out a brand whose typeface is not on visitors' devices.
- *A font CDN.* This needs a third-party host in the allowlist and sends every visitor's IP address to that host.
- *Self-hosted fonts with no budget.* Font weight grows one style at a time.

**Decision.** As set out under "Fonts". It was enforced when the first font shipped (harbour, 2026-12-01).

### theme.css styles the site chrome only, within a size cap

**Why.** In multi-site instances, per-brand stylesheets tend to grow until each is a copy of the others. A component fix then has to be made once per brand.
Keeping components shared and driven by tokens means one fix serves every site.
The chrome is where brands legitimately differ in shape, such as the wordmark's mark or a dark footer, and not only in values.

**Alternatives considered.**
- *Tokens only, with no theme.css.* This is too strict: the wordmark mark and dark chrome bands are shapes, not values.
- *A size cap alone.* A small file can still restyle a component.
- *Review only.* That is the drift this rule exists to stop.

**Decision.** As set out under "What theme.css may contain", which says what `frontend/test/theme-css.test.mjs` checks and what is left to review.

### The tab icon comes from the theme

**Context.** The multi-site host had no favicon, so every page logged a 404 and lost Lighthouse best-practices points; the flagship had one shared `favicon.ico` (issue #170).

**Alternatives considered.**
- *One `favicon.ico` per host.* This removes the 404, but every site on a host would share one icon, though each wears its own brand.
- *An optional media field on each site's `siteSettings` node.* This lets two sites that share a theme differ, but no real site needs that yet, and the shared schema gains an extension point only when one does (ADR 0020).
- *An icon per theme (chosen).* The icon stays with the rest of the brand, needs no editor action, and is checked like the theme's other files.

**Decision.** As set out under "The tab icon".

**Consequences.**
- Two sites that wear the same theme show the same icon. When a real site needs its own, a site-level setting can be added then.
- The icon is SVG only. Chrome, Edge and Firefox draw an SVG tab icon; a browser that does not shows its own default icon, as every site did before.

## How themes are tested

| Check | Covers | Where |
|---|---|---|
| Contrast | Every pair the shared stylesheets use, plus each theme's own pairs, for every theme; text on an image over every photograph from black to white ("Text on an image"), and as painted over a white photograph and a white video | `frontend/test/tokens.test.mjs`; `e2e/tests/page-header.spec.mjs`, `e2e/tests/page-header-video.spec.mjs` |
| Tokens in use | Every custom property a bundle reads without a fallback is defined in that bundle | `frontend/test/tokens.test.mjs` |
| Raw colours | No colour outside the tokens in any theme's bundle | `frontend/test/tokens.test.mjs`, `frontend/scripts/colour-policy.mjs` |
| Coverage | Every colour a bundle uses as text or background is in one of its pairs, and every colour used as text has a 4.5:1 text pair | `frontend/test/tokens.test.mjs` |
| Motion | Every transition and animation, and every `@view-transition` and `::view-transition-*` rule, sits inside `prefers-reduced-motion: no-preference` | `frontend/test/tokens.test.mjs` |
| Fonts | Self-hosted woff2 with `swap` within 2 files and 100 KB, only in the themes listed; heading and display stacks end in a generic family | `frontend/test/fonts.test.mjs`, and Lighthouse's per-theme font budget |
| Size | Each bundle is under 10 KB gzipped | `frontend/scripts/check-bundle-size.mjs` |
| Selection | A host's theme links its bundle; a site without one, or an unconfigured host, gets the default, then plain; an unknown theme or malformed site name stops startup | `SiteThemeTests`; Development links spruce in `WalkingSkeletonTests` (integration); the dev stack's theme reaches the app (`infra` mock tests) |
| theme.css | Chrome selectors only, at most 1.5 KB gzipped | `frontend/test/theme-css.test.mjs` |
| Tab icon | Every theme has one, its colours are tokens, it holds only shapes, the build resolves it, and no two themes share one; each site's home page links its theme's icon, which answers as an SVG image, and `/favicon.ico` redirects to it, on both hosts | `frontend/test/icons.test.mjs`; `TabIconTests` (integration); `themes.spec.mjs` |
| Look | Visual baselines, axe and Lighthouse on every seeded page | `e2e/` |
| Every component in every theme | axe on one page of every template and on the form in each theme; a visual baseline of the fixture with every page block and of the form, and of the states a reader opens (an open accordion item, a selected tab, the open navigation panel and small-screen menu, a form with errors), in each theme | `e2e/tests/pages.mjs`, `e2e/tests/accessibility.spec.mjs`, `e2e/tests/visual.spec.mjs`, `e2e/tests/visual-states.spec.mjs` |
| Focus rings | By keyboard, a link shows the theme's focus outline, a heading on a dark band the inverse one, and a card the ring round the whole card, in each theme | `e2e/tests/journeys.spec.mjs` |
| Reflow | At 320 pixels wide the home page, the fixture with every page block and the form do not scroll sideways (WCAG 1.4.10), in each theme; a theme's heading font, tracking and chrome rules change how wide a line is. Checked with the seeded content and the image's fonts, which are fallbacks for every theme but harbour; headings break a long word (`overflow-wrap`) so a wider device font cannot push the page sideways | `e2e/tests/reflow.spec.mjs` |
| Type | On the flagship's fixture with every page block, its form (and, on desktop, the form with errors) and one page of every other template, every element that holds text, list marker and generated `::before` or `::after` text has its computed weight, family stack, size, line height, letter spacing, style and case recorded and approved, in each theme at both viewport sizes. The values come from the stylesheets, so they are exact whatever fonts the image has | `e2e/tests/type-styles.spec.mjs` and its committed `type-<theme>-<viewport>-linux.json` records |
| Rendered themes | The AppHost, the e2e suite and `SiteTheme.Known` name the same themes; each themed page links its theme's stylesheet | `SiteThemeTests.Every_theme_is_rendered_by_the_e2e_suite`; `expectTheme` in `e2e/tests/fixtures.mjs`, `e2e/tests/themes.spec.mjs` |

### Every component in every theme

The flagship wears spruce on `localhost`.
Under `make run`, and in CI, which starts the same AppHost, the flagship also answers on one `*.localhost` hostname per other theme: `plain.localhost`, `heather.localhost` and `harbour.localhost`.
Each hostname names a site of the same name in `Site:Hostnames`, and `Site:Themes:Sites` gives that site its theme, so the page comes through the same theme selection as a real site.
Browsers resolve `*.localhost` to this machine, so there is nothing to set up.
The Aspire dashboard links each of them on the `web` row, labelled `plain theme`, `heather theme` and `harbour theme`, next to the `localhost` link.
The integration tests (`DashboardLinkTests`) check that every hostname the AppHost configures has a link and that each link opens its site in its theme.
The hostnames exist only in the AppHost (`src/UmbracoSample.AppHost/AppHost.cs`); deployed sites set their own hostnames in `infra/`.
Because of them, the flagship runs locally and in CI with `Site:Hostnames` configured, so any per-site setting it gains (a `redirects.<site>.csv`, an allowlist entry's `Sites`, a `Site:Themes:Sites` entry) must name a site the AppHost also gives a hostname, or the flagship stops at startup there (ADR 0026).

In each of those themes the e2e suite:

- scans and screenshots `/fixture-maximal/`, which holds every page block, `/fixture-form/` and the page header's title-on-image fixtures, whose overlay and text colours are the theme's, at both viewport sizes;
- checks the page header's text against the colour painted over a white photograph, its title's size, its hidden title and its link's focus ring (`page-header.spec.mjs`), and the same text and the video's control over a playing video (`page-header-video.spec.mjs`);
- repeats each state baseline (`visual-states.spec.mjs`), because a theme changes the colours of open items, focus rings and errors;
- scans one page of every other template, without a baseline: home, the minimal fixture, the not-found page, the article listing (plain and filtered), an article, leadership, a bio, the office finder, an office, a landing, service and industry page, and search with and without results. These hold the components that are not page blocks, such as listing filters and paging, people, offices and search results.

Spruce keeps the original baseline names; another theme's baselines start with its name, such as `harbour-fixture-maximal-desktop-linux.png`.
Every test that renders a page in a theme first checks that it links that theme's stylesheet (`expectTheme`), so a hostname the running AppHost does not map, which would fall back to spruce, fails the test instead of being scanned, or approved as a baseline, under another theme's name; `themes.spec.mjs` checks the same for each hostname by name.
Every other page is rendered in the theme its host gives it: spruce on the flagship, heather on site-a and harbour on site-b.
Page layouts vary by theme only through the same tokens and chrome rules that the baselines above already show, so they have no baseline per theme.
Lighthouse runs only on the themes real sites wear. Its accessibility category is axe, which runs in every theme above; what else differs between bundles is their size, which the build checks for every theme, and harbour's web font, which site-b's pages audit.

The screenshot comparison's per-pixel threshold, 0.015, is below the closest pair of colours any theme uses, plain's paper against white, so the comparison tells any two of a theme's colours apart. A change still has to touch more than 50 pixels of a baseline to fail it.
The e2e image renders the generic families (`system-ui`, `sans`, `sans-serif`, `serif`) in its own Liberation fonts (`e2e/fonts.conf`), which have a regular and a bold face, so a change of weight across the line between 500 and 600 changes a baseline; a test in `visual.spec.mjs` fails if bold and regular ever measure the same. A change within either side, such as 500 to 400, does not show in a screenshot, and the named fonts in the theme stacks (Charter, Georgia and the like) are not in the image, so the baselines show their fallbacks.
The type record covers both (`type-styles.spec.mjs`): it compares what the browser computes for every element that holds text, list marker and generated text (weight, family stack, size, line height, letter spacing, style and case) with the committed record for the theme and viewport, so a change to any of them fails by element name, with the old and new values, until `make e2e-update-snapshots` records it and the pull request shows the diff.
It records the stack a stylesheet names, not the face a device picks from it, so how Charter or Georgia renders on a device is still unchecked (TST-17).
It does not record hover or focus rules; today none of them sets a type property, so a rule that does would be the first and should add a state to the record.
Values from several elements under one key, such as every `.c-rich-text p`, are kept once each, so one of them moving to a value another already has is not seen.

Adding a theme adds it here too (step 6 of "Adding a theme").
