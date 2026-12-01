# Themes

A theme decides how a site looks: its colours, its heading font, and a few rules that are more than values, such as the mark before the wordmark.
The markup and the shared stylesheets are the same for every theme.
Each site root picks its own theme, so two sites in one Umbraco instance can look different (ADR 0020).

This implements ADR 0020's theme mechanism: a theme is a set of token files, and the contrast tests run per theme.
ADR 0007's build now emits one stylesheet per theme, `dist/site-<name>.css` (see its "Revisited 2026-11-30 (themes)" note).

There are two themes:

| Theme | Look | Used by |
|---|---|---|
| `plain` | Neutral greys, a blue accent and headings in the body sans. The default. | Any site that picks no theme |
| `spruce` | "Spruce and copper": spruce and sand, copper buttons, brass on dark bands, serif headings from fonts already on the device | The seeded sample site |

## How a theme is built

| Path | Contents |
|---|---|
| `frontend/tokens/base/` | Tokens every theme shares: spacing, sizes, measures, radii, focus ring size, motion, the type scale and the body font |
| `frontend/tokens/themes/<name>/` | The theme's tokens: every colour, the heading font family, weight and h1 tracking, and any sizes only its own rules use (spruce: the wordmark mark) |
| `frontend/src/shared.css` | The shared stylesheets: base styles, the site chrome and one file per component. They use only custom properties |
| `frontend/src/themes/<name>/site.css` | The theme's bundle entry: its tokens, then `shared.css`, then its `theme.css` |
| `frontend/src/themes/<name>/theme.css` | Rules only this theme has, kept small |

`make frontend` builds the tokens once per theme (`frontend/scripts/build-tokens.mjs`) and then one stylesheet per theme, `dist/site-<name>.css`.
A page loads exactly one stylesheet and the one shared module, `dist/site.js`.

A theme supplies every colour the shared stylesheets use.
The names describe a role, not a hue, so each theme can fill them:

| Token | Role | Spruce |
|---|---|---|
| `color.text`, `color.text-muted` | Body and secondary text | Ink, muted ink |
| `color.background`, `color.paper`, `color.surface` | Page, alternate bands, cards and calls to action | White, paper, sand |
| `color.border` | Field and card edges, at least 3:1 | |
| `color.line` | Decorative dividers only, never the only cue | |
| `color.link` | Links | Teal |
| `color.brand` | Headings, the wordmark, secondary buttons | Spruce |
| `color.accent`, `color.on-accent` | Primary buttons and accent edges, and the text on them | Copper, white |
| `color.accent-ink` | Eyebrow labels and navigation group headings | Copper ink |
| `color.inverse`, `color.on-inverse`, `color.on-inverse-muted` | The header call-to-action pill, a theme's dark bands, and the text on them | Spruce, white, pale spruce |
| `color.inverse-accent` | Links on dark bands | Brass |
| `color.inverse-line` | Dividers on dark bands | Brand-strong spruce |
| `color.focus`, `color.focus-inverse` | Focus ring on light and on dark bands | Copper, brass |
| `color.error` | Form error text, the error summary edge and invalid field borders | Copper ink |
| `color.callout.*` | Callout edges | |

## How a site picks its theme

The `siteSettings` node under each site root has a **Theme** dropdown (data type `Site theme`) offering Plain and Spruce.
`SiteChromeMapper` passes the picked value through `SiteChromeModel.Theme`, trimmed of surrounding spaces and otherwise as stored; the shared library knows no theme names.
The host's `SiteTheme` (`src/UmbracoSample.Web/Themes/SiteTheme.cs`) resolves it, and the layout links `SiteTheme.StylesheetPath(chrome.Theme)`.
That helper is the only place that names a bundle's path.
A site with no settings node, no theme picked, or a value the host does not build gets `plain`.

The sample site picks Spruce through `scripts/sample-content.mjs`.

## Adding a theme

1. Add `frontend/tokens/themes/<name>/` with every colour token the shared stylesheets use, and the heading font tokens. Copy an existing theme's files as a start.
2. Add `frontend/src/themes/<name>/site.css` and `theme.css`.
3. Add the theme's own contrast pairs to `themePairs` in `frontend/test/tokens.test.mjs`.
4. Add the name to `SiteTheme.Known` and to the `Site theme` data type in the back office, so uSync exports it.

`SiteThemeTests` fails until the host, the token folders and the dropdown name the same themes.

## How themes are tested

| Check | Covers | Where |
|---|---|---|
| Contrast | Every pair the shared stylesheets use, plus each theme's own pairs, for every theme | `frontend/test/tokens.test.mjs` |
| Raw colours | No colour outside the tokens in any theme's bundle | `frontend/test/tokens.test.mjs`, `frontend/scripts/colour-policy.mjs` |
| Coverage | Every colour a bundle uses as text or background is in one of its pairs | `frontend/test/tokens.test.mjs` |
| Motion | Every transition and animation sits inside `prefers-reduced-motion: no-preference` | `frontend/test/tokens.test.mjs` |
| Fonts | No `@font-face`; heading stacks end in a generic family | `frontend/test/tokens.test.mjs`, and Lighthouse's font count of 0 |
| Size | Each bundle is under 10 KB gzipped | `frontend/scripts/check-bundle-size.mjs` |
| Selection | A picked theme links its bundle; none or unknown links plain | `SiteThemeTests`; the seeded root links spruce in `WalkingSkeletonTests` (integration) |
| Look | Visual baselines, axe and Lighthouse on every seeded page | `e2e/` |

The seeded fixtures and the sample site share one root, which picks Spruce, so the visual baselines, axe scans and Lighthouse runs all cover `spruce` only.
`plain` is covered by its contrast, colour-policy, size and selection tests, but not by screenshots, axe or Lighthouse.
That gap is recorded in the conformance ledger and closes when a second seeded site root uses `plain`.
