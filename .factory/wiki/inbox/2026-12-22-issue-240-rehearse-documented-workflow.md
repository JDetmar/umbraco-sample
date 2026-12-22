# The first code review of issue 240 failed on two Required findings that the plan, two critiques and `make validate` all missed: the reviewer followed the new "add a site" guide in a scratch copy and fed the JPEG reader a valid file from a real encoder.
Kind: factory
Source: https://github.com/JDetmar/umbraco-sample/issues/240 ; .factory/run/review-round-1.md, review.md, critique-round-1.md, usage.md; scripts/test/multisite-content.test.mjs; scripts/media-item.mjs; steps implement_test.review.review (round 1 of 3), implement_test.fix (fix 1 of 3)

What happened:
- The change documented a contributor workflow (copy a module to `scripts/sites/site-c.mjs`, add its `Site:Roots` keys, run `node scripts/multisite-content.mjs`). The implementation's own tests then broke that workflow: one asserted the discovered modules were exactly `site-a` and `site-b`, and the temporary three-site test compared its output with every module in the checkout. The reviewer found it by doing the documented steps in a throwaway copy.
- The byte-built JPEG fixtures had no `FF` fill bytes before a marker, which T.81 B.1.1.2 allows and encoders emit. The reader took the second `FF` as the marker code and refused a valid file ("segment extends past the end of the file"). The reviewer checked it against an ImageMagick-written file.
- Cost of the extra round: Claude fix session 9.5 min, $0.55 (session 9), plus Codex review 2.8 min (session 8) and re-review 2.1 min (session 10). Implementation was 6.0 min, $1.23 (session 7).

What a later run should do:
- When a change adds or edits a how-to in `docs/` (adding a site, a component, a theme), the implement step should rehearse it in a scratch `git worktree` and run the focused tests there before handoff. The Codex reviewer does this every time.
- Tests over discovered items (site modules, themes, components) check properties of each item, never a fixed list or count, so adding one does not fail validation. A temporary-folder test builds its baseline from the same temporary folder.
- A parser for a file format gets at least one fixture with each legal variant the format spec allows (fill bytes, optional segments), not only the minimal form. The plan should name the spec section it follows.
