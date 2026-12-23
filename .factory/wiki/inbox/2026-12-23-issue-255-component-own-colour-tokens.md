# Issue 255 gave the key-figures band its own colour and label tokens (after the call to action's `color.cta.*`), and the existing bundle-coverage tests already forced most of the new contrast pairs, so the change took one round in each step.
Kind: convention
Source: https://github.com/JDetmar/umbraco-sample/issues/255 ; frontend/tokens/themes/*/color.json and type.json, frontend/src/patterns.css, frontend/src/components/key-figures.css, frontend/src/print.css, frontend/test/tokens.test.mjs (`sharedPairs`, `coloursInUse`, test "the key figures take no inverse token and are not in the shared inverse group"), docs/themes.md, docs/components/key-figures.md; .factory/run/plan.md, critique.md, review.md

- Recipe for moving a component off a shared band group onto its own tokens:
  - Put the tokens in all four themes, never in `tokens/base`, so the parity test and the base-overlap test still pass.
  - Alias each token to the value the component uses today (here `{color.inverse}` and the rest), so screenshots and type records stay the same and need no `make e2e-update-snapshots`.
  - Take the selector out of the shared group in `patterns.css`. Move the padding and radius with the same values, and keep the heading and `:focus-visible` selectors as specific as before so they still beat `base.css`.
  - Map every new token in the `:root` rule in `print.css`.
  - Add the new pairs to `sharedPairs`.
  - List the tokens in `docs/themes.md` and on the component's page.
- The two bundle-coverage tests in `tokens.test.mjs` read the built CSS. Once the component uses its new band and text tokens, they fail until those tokens have pairs, so the pairs don't need a separate test. `coloursInUse` reads `color:` and `background`, not `border` or `outline`:
  - A focus ring needs its own 3:1 pair, added explicitly.
  - A decorative border needs no pair. The owner ruled the figures' rule decoration.
- To prove a new case or tracking token changes nothing, check the committed type records under `e2e/`. They already listed the labels with `none` and `normal`, so the critique accepted `none` and `normal` as the defaults with no Docker run.
- The structural test catches the token inside a `var()` fallback and the selector inside `:is(...)`. The plan checked it against today's files before writing code (wiki factory.md, "starting diff" bullet), and both checks failed on `main` as intended. Copy that test for the next component that leaves the inverse group.
