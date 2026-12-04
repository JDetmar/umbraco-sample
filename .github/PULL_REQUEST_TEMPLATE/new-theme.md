<!--
  Pull request template for adding a theme (docs/themes.md, "Adding a theme").
  Open it with ?template=new-theme.md on the compare URL, for example:
  https://github.com/<owner>/<repo>/compare/main...<branch>?template=new-theme.md
  The tests named below fail until each step is done, so a step left out cannot reach main.
-->

## What and why

<!-- The theme's name, its look in one line, and the site that will wear it. -->

## New theme checklist

Tokens and stylesheets

- [ ] `frontend/tokens/themes/<name>/`: every colour token the shared stylesheets use, and the heading font tokens (copy an existing theme's files as a start)
- [ ] `frontend/src/themes/<name>/site.css` and `theme.css`; `theme.css` styles only the site chrome and stays under 1.5 KB gzipped (`frontend/test/theme-css.test.mjs`)
- [ ] The theme's own contrast pairs in `themePairs` in `frontend/test/tokens.test.mjs` (`make frontend-test` fails on a missing pair)
- [ ] If the theme ships a web font: self-hosted woff2 within the font budget, a `docs/dependencies.md` entry approved by the owner (ES-015), the theme in `themesWithFonts` in `frontend/test/fonts.test.mjs`, and its site in `fontSites` in `e2e/lighthouserc.cjs` (docs/themes.md, "Fonts")

Host and configuration

- [ ] The name in `SiteTheme.Known` (`SiteThemeTests` fails until it matches the token folders)
- [ ] The theme set for its site in configuration (`Site:Themes`), keyed by site name (ADR 0026)

Tests in every theme

- [ ] The name in `otherThemes` in `src/UmbracoSample.AppHost/AppHost.cs` and in `e2e/tests/pages.mjs` (`SiteThemeTests.Every_theme_is_rendered_by_the_e2e_suite` fails until both match)
- [ ] `make run`, then `make e2e-update-snapshots`: the new `<name>-*` baselines are written; every one has been looked at, and no other baseline changed
- [ ] `make e2e` passes: axe, focus rings and reflow in the new theme as in the others
- [ ] `make validate` passes

## Baselines

<!-- List the new baselines and what you checked in them: colours, the wordmark mark, heading font and weight, focus rings, error colours. Say why if any existing baseline changed. -->

## Standard and framework

| Clause or ID | Evidence or ledger entry |
|---|---|
| ES-036, TST-13 | axe, focus rings and reflow run in the new theme (`e2e/tests/pages.mjs`, `journeys.spec.mjs`, `reflow.spec.mjs`) |
| ES-001, TST-11 | Visual baselines of every page block, the form and the open states in the new theme |
| CMP-01 | Contrast pairs for the theme in `frontend/test/tokens.test.mjs` |
| TST-03 | The theme's bundle within the 10 KB size check (`frontend/scripts/check-bundle-size.mjs`) |

## Definition of done (ES-037)

- [ ] Intended behaviour works, with meaningful tests for new or changed logic (or a recorded reason there are none)
- [ ] `make validate` passes locally and every CI check is green
- [ ] No secrets introduced; no production data used
- [ ] New dependencies are approved in `docs/dependencies.md`
- [ ] Docs, ADRs and the conformance ledger are updated where affected (the theme's row in `docs/themes.md`)
- [ ] UI changes pass automated accessibility checks
- [ ] Final review done by the owner, or by a separate reviewer context under the CLAUDE.md envelope
