<!--
  Pull request template for adding a theme (docs/themes.md, "Adding a theme").
  Open it with ?quick_pull=1&template=new-theme.md on the compare URL, for example:
  https://github.com/<owner>/<repo>/compare/main...<branch>?quick_pull=1&template=new-theme.md
  Most steps have a test that fails until they are done; the rest are marked (manual) and rest on the review.
-->

## What and why

<!-- The theme's name, its look in one line, and the site that will wear it. -->

## New theme checklist

Tokens and stylesheets

- [ ] `frontend/tokens/themes/<name>/`: `color.json`, `font.json`, `mark.json`, `scrim.json`, `shadow.json`, `shape.json` and `type.json`: every token the shared stylesheets use (copy an existing theme's files as a start; `make frontend-test` fails if the theme sets a different set of tokens from the others apart from `mark.*` and `chrome.*`, defines one twice, or redefines a base token)
- [ ] `frontend/src/themes/<name>/site.css` and `theme.css`; `theme.css` styles only the site chrome and stays under 1.5 KB gzipped (`frontend/test/theme-css.test.mjs`)
- [ ] `frontend/src/themes/<name>/icon.svg`: the theme's tab icon, its wordmark mark with colours named as tokens, distinct from every other theme's and readable at 16 pixels (`frontend/test/icons.test.mjs` fails until it is there and follows docs/themes.md, "The tab icon"; how it looks is manual)
- [ ] The theme's own contrast pairs in `themePairs` in `frontend/test/tokens.test.mjs` (`make frontend-test` fails on a missing pair)
- [ ] If the theme ships a web font: `frontend/src/themes/<name>/fonts.css` and `fonts/` with the self-hosted woff2 and its licence, within the font budget; a `docs/dependencies.md` entry approved by the owner (ES-015, manual); the theme in `themesWithFonts` in `frontend/test/fonts.test.mjs`, and its site in `fontSites` in `e2e/lighthouserc.cjs` (docs/themes.md, "Fonts")

Host and configuration

- [ ] The name in `SiteTheme.Known` (`SiteThemeTests` fails until it matches the token folders)
- [ ] The theme set for its site in configuration (`Site:Themes`), keyed by site name (ADR 0026; manual, though a name no hostname matches stops startup)

Tests in every theme

- [ ] The name in `otherThemes` in `src/UmbracoSample.AppHost/AppHost.cs` and in `e2e/tests/pages.mjs` (`SiteThemeTests.Every_theme_is_rendered_by_the_e2e_suite` fails until both match)
- [ ] `make run`, then `make e2e-update-snapshots`: the new `<name>-*` baselines and the `type-<name>-*` records are written; every one has been looked at, and no other baseline changed (manual)
- [ ] `make e2e` passes: axe, focus rings and reflow in the new theme as in the others
- [ ] `make validate` passes

Docs

- [ ] The theme's row in the themes table in `docs/themes.md` (manual)

## Baselines

<!-- List the new baselines and what you checked in them: colours, the wordmark mark, heading font and weight, focus rings, error colours. Check the new type records name the theme's heading stack and weights. Say why if any existing baseline or record changed. -->

## Standard and framework

| Clause or ID | Evidence or ledger entry |
|---|---|
| ES-036, TST-13 | axe, focus rings and reflow run in the new theme (`e2e/tests/pages.mjs`, `journeys.spec.mjs`, `reflow.spec.mjs`) |
| ES-001, TST-11 | Visual baselines of every page block, the form and the open states in the new theme |
| ES-001, TST-11 | The type record of every template in the new theme (`e2e/tests/type-styles.spec.mjs`) |
| CMP-01 | Contrast pairs for the theme in `frontend/test/tokens.test.mjs` |
| TST-03 | The theme's bundle within the 10 KB size check (`frontend/scripts/check-bundle-size.mjs`) |

## Definition of done (ES-037)

- [ ] Intended behaviour works, with meaningful tests for new or changed logic (or a recorded reason there are none)
- [ ] `make validate` passes locally and every CI check is green
- [ ] No secrets introduced; no production data used
- [ ] New dependencies are approved in `docs/dependencies.md`
- [ ] Docs, ADRs and the conformance ledger are updated where affected
- [ ] Runtime changes include how they are diagnosed and verified after deployment
- [ ] UI changes pass automated accessibility checks
- [ ] Final review done by the owner, or by a separate reviewer context under the CLAUDE.md envelope
