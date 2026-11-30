# 0023. One first-party script module, for progressive enhancement only

- Status: Proposed
- Date: 2026-11-30
- Decider: owner
- Clauses: ES-019, ES-026, ES-035, ES-047; framework CMP-01, TST-03, TST-10, TST-14
- Amends: ADR 0007 (the front-end build now also emits one script module)

## Context

Until now the site served no script at all: Lighthouse allowed zero scripts per page, and ADR 0007 named "the site needs JavaScript bundles" as a reason to revisit it.
The primary navigation needs a mega-menu (docs/components/site-chrome.md).
An accessible mega-menu is the disclosure pattern: buttons with `aria-expanded` and `aria-controls`, Escape to close and return focus, one panel open at a time.
HTML alone cannot keep `aria-expanded` true to what is on screen, return focus on Escape, or close one panel when another opens.

## Alternatives considered

- **`details` and `summary`, no script.** Works without script and announces its state, but it is not the button-and-`aria-controls` pattern, Escape does not close it, several panels can be open at once, and a click outside leaves it open.
- **CSS only (`:hover`, `:focus-within`, `:target`).** No script, but hover-only menus fail keyboard and touch users, and nothing exposes the open state to assistive technology.
- **A third-party menu library.** Needs a new dependency and either a third-party host or vendored code for a few dozen lines of behaviour (ES-015, ADR 0008).
- **One small first-party module (chosen).**

## Decision

- `frontend/src/site.js` is a plain ES module with no dependencies, bundled by the existing Vite build into `wwwroot/dist/site.js` and loaded by the layout as `<script type="module">` from the site's own origin.
  The content security policy is unchanged: `script-src 'self'` already allows it, and inline script, `style` attributes and event-handler attributes stay forbidden.
- The module only enhances.
  The server renders every destination as a link and each panel toggle as a link to its panel, which the stylesheet opens as the fragment target; the module swaps those links for buttons.
  If the module fails or is blocked, the navigation still works.
- Budgets: 3 KB gzipped in the bundle-size check, and in Lighthouse at most one script per page and 5,000 bytes of script.
  A second module, or growth past the budgets, is a reviewed change to these numbers.

## Consequences

- The no-script and scripted paths are both tested: integration tests check the server markup has no buttons and no `aria-expanded`, and Playwright runs the journeys with and without script.
- Swapping a link for a button could shift the layout; the two share their styles, and Lighthouse fails the build on cumulative layout shift above 0.1.
- Revisit if a second behaviour needs script: decide then whether it joins this module or gets its own, and whether the budgets still hold.
