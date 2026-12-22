# Every seeded portrait is 240 px wide, so issue 243 tested the portrait `srcset` branch by creating a person and a leadership page through the Management API in a new integration test, and that test has never been run.
Kind: convention
Source: https://github.com/JDetmar/umbraco-sample/issues/243 ; tests/UmbracoSample.Integration.Tests/WidePortraitTests.cs; tests/UmbracoSample.Integration.Tests/Governance/GovernanceSession.cs (`CreateAsync`, made public in this change); .factory/run/critique-round-1.md (finding 1); step implement_test.implement summary

- The seeded content can't exercise any branch that needs a wider file than the seeds have. The critique (round 1, Required, ES-001/ES-006) asked for a responsive case on both portrait views. Without one, a view that dropped its `srcset` would still pass the seeded-content tests.
- The pattern now in the repo:
  - Call `GovernanceSession.SignInAsync`, then `session.CreateAsync(type, template, parent, name, values)`. It publishes the document with it hidden from search and the sitemap.
  - Reuse a seeded 1200 px image (`hero-with-alt.png`, media key 24d064ce-…).
  - Run the test in the `GovernanceSequence` collection, because created pages change the governance counts.
  - Move the created pages to the recycle bin in `finally`.
  - Copy this pattern rather than adding seed content, which would change the e2e visual baselines.
- Not verified: the sandbox has no Docker, so this test had not run when the PR opened. The implementer flagged one risk: the people picker inside the leadership block list is sent as `{type, unique}`, which was confirmed only by reading the Umbraco 17.9 binaries. If `WidePortraitTests` fails in CI, check that value shape first. The e2e spec's count of 5 photos per leadership tab was inferred from the seed content (one person in each six has no photo) and is also unrun.
