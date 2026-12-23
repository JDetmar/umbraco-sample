# The token walker in frontend/test/tokens.test.mjs skips every key that starts with `$`, including DTCG `$root`, so a `$root` token escapes the parity, base-overlap and new `chrome.*` dimension checks while Style Dictionary still emits it.
Kind: test-gap
Source: https://github.com/JDetmar/umbraco-sample/issues/258 ; frontend/test/tokens.test.mjs (`tokenEntries`, about line 179-185, `if (!key.startsWith('$'))`; `chromeTypeFailures`), frontend/scripts/colour-policy.mjs (contrast inventory reads `--color-*`); .factory/run/review.md (Consider, and Outside this change)

- The reviewer probed the pinned Style Dictionary 5.8.1 in memory. `chrome.footer-pad.$root` with `$type: "color"` and `$value: "#111"` builds to `--chrome-footer-pad: #111111;`. `tokenEntries` returns no entry for it, so "every chrome.* token is a dimension" passes. The contrast inventory only follows `--color-*`, so that colour is in no contrast pair either.
- The walker skipped `$root` before #258. So the older "every theme sets the same tokens" and "no theme redefines a base token" tests share the blind spot for every group. No token under `frontend/tokens/` uses `$root` today, so nothing is broken on `main`.
- #258 shipped with this as a review Consider, unfixed.
- What a later change to the token tests should add:
  - Make the walker treat `$root` as a leaf at the group's path, with the group's inherited `$type`.
  - Add made-up-input cases: a `$root` with type `color` under `chrome` fails the dimension check, and a `$root` present in one theme and missing from another fails parity.
  - Run it once against the real build, the way #258's rehearsal did.
- If the owner prefers to forbid `$root` in this repository instead, add a test that fails on any `$root` key under `frontend/tokens/`.
