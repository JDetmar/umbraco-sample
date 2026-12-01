# Themes

A theme decides how a site looks: its colours, its heading font, and a few rules that are more than values, such as the mark before the wordmark.
The markup and the shared stylesheets are the same for every theme.
Each hostname gets its theme from the host's configuration, so two sites in one Umbraco instance can look different (ADR 0020, ADR 0024).
Editors cannot change it: a theme is brand identity, chosen at deploy time.

This implements ADR 0020's theme mechanism: a theme is a set of token files, and the contrast tests run per theme.
ADR 0007's build now emits one stylesheet per theme, `dist/site-<name>.css` (see its "Revisited 2026-11-30 (themes)" note).

There are two themes:

| Theme | Look | Used by |
|---|---|---|
| `plain` | Neutral greys, a blue accent and headings in the body sans. The default. | Any host with no theme configured |
| `spruce` | "Spruce and copper": spruce and sand, copper buttons, brass on dark bands, serif headings from fonts already on the device | Development, CI and the dev environment, by configuration |

## How a theme is built

| Path | Contents |
|---|---|
| `frontend/tokens/base/` | Tokens every theme shares: spacing, sizes, measures, radii, focus ring size, motion, the type scale and the body font |
| `frontend/tokens/themes/<name>/` | The theme's tokens: every colour, the heading font family, weight and h1 tracking, and any sizes only its own rules use (spruce: the wordmark mark) |
| `frontend/src/shared.css` | The shared stylesheets: base styles, the site chrome and one file per component. They use only custom properties |
| `frontend/src/themes/<name>/site.css` | The theme's bundle entry: its tokens, then `shared.css`, then its `theme.css` |
| `frontend/src/themes/<name>/theme.css` | Rules only this theme has: site chrome only, at most 1.5 KB gzipped (see below) |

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

## How a site gets its theme

The host reads `Site:Themes` from configuration:

```json
"Site": {
  "Themes": {
    "Default": "spruce",
    "Hosts": { "www.example.test": "plain" }
  }
}
```

- A request's hostname picks its entry in `Hosts`, written as browsers send it: lower-case, punycode, no port.
- A host without an entry gets `Default`.
- With no `Default`, every such host gets `plain`. That is the only fallback.
- A theme name the host does not build, or a host written so it could never match, **stops the site at startup** (`SiteThemeOptionsValidator`). A typo in configuration fails fast instead of quietly rendering plain.

`SiteTheme` (`src/UmbracoSample.Web/Themes/SiteTheme.cs`) resolves the theme, and the layout links `SiteTheme.StylesheetPathFor(host)`.
That method is the only place that names a bundle's path.
The shared libraries hold no theme name (ADR 0020).

Where each environment sets it:

| Environment | Setting |
|---|---|
| Development (`make run`) and the integration tests | `appsettings.Development.json`: `Site:Themes:Default` is `spruce` |
| The dev Container App | The stack's `theme` setting (`infra/UmbracoSample.Infra/Pulumi.dev.yaml`: `spruce`), passed as `Site__Themes__Default` |
| Anything else, including the CI container smoke test | Nothing configured: `plain` |

Per-host entries come with hostnames (ADR 0024), which stay out of committed files, so they are set where the hostnames are.

## Adding a theme

1. Add `frontend/tokens/themes/<name>/` with every colour token the shared stylesheets use, and the heading font tokens. Copy an existing theme's files as a start.
2. Add `frontend/src/themes/<name>/site.css` and `theme.css`.
3. Add the theme's own contrast pairs to `themePairs` in `frontend/test/tokens.test.mjs`.
4. Add the name to `SiteTheme.Known`.
5. Set it for a host in configuration.

`SiteThemeTests` fails until the host and the token folders name the same themes.

## What theme.css may contain

A theme varies components only through tokens.
Its `theme.css` may style the site chrome and nothing else: rules whose selectors use only the `c-header`, `c-nav`, `c-search-form`, `c-notice`, `c-footer` and `c-breadcrumbs` blocks, their elements and modifiers (the wordmark and its mark are `c-header__brand`).
Each `theme.css` is at most 1.5 KB gzipped; spruce's was 556 bytes when the cap was set.
`frontend/test/theme-css.test.mjs` enforces both and keeps the list of chrome blocks.

Why: in multi-site instances, per-brand layers tend to grow until each is a copy of the others' stylesheets, and a fix to a component then has to be made once per brand.
Keeping components shared and token-driven means one fix serves every site.

To raise the cap or widen the list, open a pull request that explains why the theme needs more than tokens and chrome rules; it is reviewed like any other change.

## Fonts

Both themes use only fonts already on the device, and the bundles hold no `@font-face`. A theme may ship web fonts under this policy:

- **Self-hosted only.** Font files live in the theme's own folder and the site serves them. No font CDN and no third-party host (ADR 0008).
- **woff2 only,** with `font-display: swap`, a fallback stack whose metrics match the font, and `preload` only for the one or two faces used above the fold.
- **A budget per theme:** at most 2 font files and 100 KB of woff2 in total. The Lighthouse font-count budget then becomes per theme instead of the blanket 0.
- **Enforced when the first font ships.** The budget and its policy test are added with the first theme that ships a font. Until then plain and spruce stay at zero fonts, and the existing "no `@font-face`" check stays as it is.
- **Recorded.** A third-party font needs an entry in `docs/dependencies.md` with its licence (for example OFL), and the conformance ledger records the first one.

## Decisions

These three decisions were made by the owner on 2026-12-01, following an outside review of the first themes pull request:

| Decision | Choice |
|---|---|
| Who picks the theme | The host's configuration, per hostname. Editors cannot change it, and an unknown theme stops the site at startup. |
| Web fonts | Self-hosted woff2 only, within a per-theme budget, as set out under "Fonts". |
| What theme.css may contain | Site chrome selectors only, at most 1.5 KB gzipped, as set out under "What theme.css may contain". |

## How themes are tested

| Check | Covers | Where |
|---|---|---|
| Contrast | Every pair the shared stylesheets use, plus each theme's own pairs, for every theme | `frontend/test/tokens.test.mjs` |
| Raw colours | No colour outside the tokens in any theme's bundle | `frontend/test/tokens.test.mjs`, `frontend/scripts/colour-policy.mjs` |
| Coverage | Every colour a bundle uses as text or background is in one of its pairs, and every colour used as text has a 4.5:1 text pair | `frontend/test/tokens.test.mjs` |
| Motion | Every transition and animation sits inside `prefers-reduced-motion: no-preference` | `frontend/test/tokens.test.mjs` |
| Fonts | No `@font-face`; heading stacks end in a generic family | `frontend/test/tokens.test.mjs`, and Lighthouse's font count of 0 |
| Size | Each bundle is under 10 KB gzipped | `frontend/scripts/check-bundle-size.mjs` |
| Selection | A host's theme links its bundle; a host without one gets the default, then plain; an unknown theme or malformed host stops startup | `SiteThemeTests`; Development links spruce in `WalkingSkeletonTests` (integration); the dev stack's theme reaches the app (`infra` mock tests) |
| theme.css | Chrome selectors only, at most 1.5 KB gzipped | `frontend/test/theme-css.test.mjs` |
| Look | Visual baselines, axe and Lighthouse on every seeded page | `e2e/` |

Development and CI configure spruce for every host, so the visual baselines, axe scans and Lighthouse runs all cover `spruce` only.
`plain` is covered by its contrast, colour-policy, size and selection tests, but not by screenshots, axe or Lighthouse.
That gap is recorded in the conformance ledger (DEV-023) and closes when a second host renders `plain` in the e2e suite.
