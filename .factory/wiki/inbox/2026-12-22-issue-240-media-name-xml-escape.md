# Issue 240 shipped with `imageItem` writing the media name into the uSync XML unescaped, so a name containing `&` produces a `.config` file no XML parser accepts.
Kind: known-failure
Source: https://github.com/JDetmar/umbraco-sample/issues/240 ; scripts/multisite-content.mjs (`imageItem`: `Alias`, `NodeName Default`, `<Parent>` text); .factory/run/review.md (Consider, ES-034 and ES-037)

- The final review passed (`VERDICT: ship`) with this left as a Consider. No committed site module calls `imageItem` yet, so nothing in `src/` is affected and no test covers it.
- The reviewer's reproduction: a temporary module calling `imageItem({ name: 'Rowing & sailing', ... })` wrote a file that an XML parser rejected. Property values are in CDATA and safe; the attribute values and the parent's title text are not.
- The first run that gives a site module a media item, or touches `imageItem`, should escape `&`, `<`, `>` and `"` in those values and use a name containing `&` in the media fixture in `scripts/test/multisite-content.test.mjs` to show the output parses.
- Also still open from the same review, and recorded in `docs/multi-site.md`: `src/UmbracoSample.MultiSite` does not publish its `SeedMedia` folder; the first site to commit an image adds that rule to the project file. Media paths passed to `imageItem` must be lower-case and slash-separated (`MediaSeeder.IsSafe`), or the seeder skips the file.
