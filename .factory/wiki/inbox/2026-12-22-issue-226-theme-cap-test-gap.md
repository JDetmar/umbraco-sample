# The per-theme 1536-byte cap test can silently go back to measuring comments, because the four real themes are far below the cap.
Kind: test-gap
Source: https://github.com/JDetmar/umbraco-sample/issues/226; frontend/test/theme-css.test.mjs (capBytes, gzippedSize, withoutComments); .factory/run/review.md

- After issue 226 the cap tests call `gzippedSize(css)` (comments stripped, then gzipped). The reviewer changed only those cap calls back to `gzipSync(css).length` in a temporary copy and all 11 tests stayed green: no real theme is near the cap (comment-free gzip sizes: harbour 364, heather 279, plain 153, spruce 372 bytes against 1536), so the call site is not exercised.
- The new regression test checks the helper itself over the real themes. The plain theme has only one rule, so "a comment between rules" cannot be placed in it; a check that needs two rules needs a fixed fixture, not the real stylesheets.
- Left as an optional finding and shipped. A later change to this file, or an issue about theme tests, should add a fixture whose raw gzip size is above 1536 bytes and whose comment-free size is below it, run through the same cap assertion, and use a fixed two-rule fixture for the comment-placement and rule-size checks.
