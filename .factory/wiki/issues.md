# Writing an issue for the factory
For whoever writes or corrects an issue before it gets `factory:ready`. It comes from the 28 issues run up to 2026-12-23. An issue that settles its choices usually goes through in one or two plan rounds; one that leaves a choice, a list or a proof open comes back.

## Does it suit the factory?
- It stays below the spec threshold in CLAUDE.md and needs no new dependency, ADR or exception.
- A run can change visual baselines and the shared schema (ADR 0040, docs/content-flow.md "Without a browser"). It cannot save `contactCard` or `quoteBlock`, and templates, deleting a type and adding a block to the `Page blocks` list are untried that way ([PR 292](https://github.com/JDetmar/umbraco-sample/pull/292)).
- It is one change. Two halves that can be merged apart are two issues.
- It says only what the public repository may say: plain features and faults, technical, with no background.

## Sections
| Section | What it holds |
|---|---|
| Problem | What goes wrong and for whom, in a few sentences |
| How to reproduce | Steps on a page that exists, such as a `/fixture-…/` page |
| Current behaviour on `main` | File, selector or method, and the lines that do it. Checked on the day of filing |
| Proposed change | The method, exact enough to build. It is the default: the agents may replace it only over a real fault |
| Owner rulings | Decisions the owner has made, in words the owner approved. They close a point. By the factory's own documentation they count only in an issue the owner opened |
| Out of scope | What not to build. It binds both agents, so put tempting extras here |
| Acceptance criteria | What must be true, each one testable, and what proves it. End with "No other proof is needed" |
| Files likely affected | Code, tests, docs and generated files |

## What sent issues back
- **An open list.** "Check each image" grew by one image every round. Name every page and the value expected on it. Source: [#243](https://github.com/JDetmar/umbraco-sample/issues/243).
- **A choice left to the agents.** Name exact inputs to accept and to refuse, the method, and what stays refused. The issue that did so went through every step once, in 12 minutes. Source: [#239](https://github.com/JDetmar/umbraco-sample/issues/239).
- **An absolute claim.** "A rename changes the address" is not always true, and two sentences of docs stopped over it. Test each statement against the edge cases, or write "can". Source: [#242](https://github.com/JDetmar/umbraco-sample/issues/242).
- **A result with no tried way to reach it.** "Stops at once" on Ctrl-C stopped twice. For signals, timing and processes, try the method first and say where it stops. Source: [#245](https://github.com/JDetmar/umbraco-sample/issues/245).
- **A method that is only half the change.** A ruling named one line, but other code fed that line. Follow the data to every place that produces it. Source: [#238](https://github.com/JDetmar/umbraco-sample/issues/238).
- **A pattern that reads code or text.** Say which inputs exist today and which don't matter. Source: [#226](https://github.com/JDetmar/umbraco-sample/issues/226).
- **Proof "in the pull request".** The factory writes that text and leaves it out. Ask for a committed test. Source: [#227](https://github.com/JDetmar/umbraco-sample/issues/227).
- **A rule with options.** Give the table of combinations. Source: [#244](https://github.com/JDetmar/umbraco-sample/issues/244).

## Before and after filing
- Try the proposed change in a checkout, against `main` as it is now, with the tests it will meet.
- Read the issue back after posting it: image tags in the text have been rewritten on the way. Describe a change to a view in words. Source: [#243](https://github.com/JDetmar/umbraco-sample/issues/243), [#249](https://github.com/JDetmar/umbraco-sample/issues/249).
- Issues that edit the same lines get `factory:ready` one after the other, each after the last one merged; two theme issues side by side clashed on one row of `docs/themes.md`. Source: [#255](https://github.com/JDetmar/umbraco-sample/issues/255).
- When an issue comes back, correct a wrong fact or close an open list in its text. Only the owner adds to "Owner rulings".
