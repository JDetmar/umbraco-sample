# Issue 241 was docs only, and no check in `make validate` or CI looks at Markdown links or heading anchors, so the run proved its new cross-doc link by hand three times.
Kind: test-gap
Source: https://github.com/JDetmar/umbraco-sample/issues/241 ; Makefile `validate` target; tests/UmbracoSample.Repository.Tests/AdrNamingPolicyTests.cs; .factory/run/plan.md, review.md, usage.md; steps implement_test.implement, implement_test.test, implement_test.review.review

- The only docs-link check in the repo is `AdrNamingPolicyTests`, which checks that `docs/adr/README.md` links every ADR file. Nothing checks that relative links in `docs/**/*.md` resolve, or that a `#fragment` matches a heading. The validate target is `lockfiles-check format-check frontend frontend-test build test infra-test secrets`.
- The new link was `docs/editors.md` → `components/form.md#when-this-form-is-not-enough`. The planner, the implementer ("I didn't check it in a rendered page") and the reviewer each resolved the path and slug by hand.
- Figures from usage.md: plan (claude-opus-5-5) took 0.6 min and $0.35. Implement (claude-opus-5-5) took 3.4 min and $0.32, most of it one warm `bash .factory/test.sh` that the test step then ran again. Critique and review (codex gpt-6.2-sol) read 585,955 and 546,109 input tokens (528k and 491k cached) for a two-file Markdown diff. That is more than #239's ~375k to 400k for a code change. Run total: Claude $0.68.
- What a later run should do:
  - On a docs-only issue, check links with a short shell loop over the diff's `](...)` targets: `test -e` on each path, and for the anchor, a grep for the heading. Paste the result in the PR body.
  - Don't add a link checker to validate inside an unrelated issue. It would be a new tool (ES-015) or a new policy test, so the owner has to decide.
  - For the factory: when `git diff --name-only main` holds only `docs/**/*.md`, the implement step could skip its own `make validate`, because the test step runs it anyway.
