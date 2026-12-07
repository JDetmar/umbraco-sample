# 0029. Spec Kit as the per-feature spec workflow

- Status: Accepted by the owner on 2026-12-06 (the owner merged pull request 131)
- Date: 2026-12-06
- Decider: owner
- Clauses: ES-015, ES-016, ES-017, ES-019, ES-037, ES-038, ES-039, ES-040, ES-053

## Context

The repository has three layers of rules, each with one job:

| Layer | Question it answers | Lives in | Evidence |
|---|---|---|---|
| Engineering standard (ES-001 to ES-061) | What bar does every change meet? | The owner's standard, outside the repository | `docs/engineering-conformance.yml` |
| Rigor framework (OWN, ARC, ENV, TST, CMP, OPS, GOV, MSR, AI) | What must a CMS site have? | `docs/engineering-rigor-framework.md` | `docs/traceability.md` |
| Repository rules | How is it done here? | `CLAUDE.md`, the ADRs, the policy tests, the Makefile | `make validate` and CI |

None of them answers a fourth question: what is this feature, and was it agreed before the code was written? During the build-out, a feature's requirements and acceptance criteria were settled in conversation and never committed. `docs/plan.md` records phases, the component pages record the current state, and the pull request template records evidence after the fact. ES-039 says non-trivial features should use spec-driven development, and the traceability page lists that clause as not assessed.

The repository is also built to be reused for more than one site (ADR 0020). A way of specifying features that only works in one conversation does not carry to another repository or another coding agent.

[Spec Kit](https://github.com/github/spec-kit) (MIT, maintained by GitHub) is a toolkit for this. Its command-line tool generates plain files into a repository: a set of agent commands (specify, clarify, plan, tasks, analyze, checklist, implement, converge, constitution), helper scripts, and templates. A "constitution" file is read by every command, and a plan must pass it. Templates can be replaced by files in `.specify/templates/overrides/`, and a set of overrides can later be shipped to many repositories as a preset.

Read as shipped (version 1.4.3), four of its defaults conflict with the layers above:

- Its constitution is meant to hold the project's principles. Written that way here, it would be a second copy of the standard and would drift from it.
- Its plan template has a "Complexity Tracking" table in which a plan justifies its own constitution violations. Under ES-038 an agent never approves its own exception.
- Its tasks template and tasks command make tests optional unless the spec asks for them. Under ES-037 new or changed logic has meaningful tests.
- Its git extension creates numbered branches and commits after each command. Branches and merges here follow the delegation envelope in `CLAUDE.md`.

## Alternatives considered

- **Keep planning in conversation.** No new tooling. Acceptance criteria stay uncommitted, and ES-039 has no evidence.
- **A spec template of our own under `docs/specs/`, with no toolkit.** Fills the gap with one Markdown file and no dependency. It gives no clarify, plan-gate, tasks or analyze steps, so each agent session improvises them, and it only works for agents that read this repository's instructions. It would have to be rebuilt for every other repository.
- **Spec Kit with its lean preset.** One short file per step and less ceremony, but the lean commands replace the core ones, dropping the plan's constitution gate and the analyze step, which are the parts that connect a spec to the standard.
- **Spec Kit as shipped, with its constitution written out as principles.** The quickest start, and the duplication and the three conflicts above come with it.
- **Spec Kit as the workflow only, with a constitution that cites and three tailored templates.** Chosen.

## Decision

Adopt Spec Kit for features above a threshold, as a workflow layer under the three existing ones. A lower layer never waives a higher one: standard, then framework, then the ADRs and `CLAUDE.md`, then the spec.

1. **One home per fact.** `.specify/memory/constitution.md` holds the order of authority and six rules about what a spec, plan and task list must contain, each citing its source. Where a rule depends on a clause's conditions, it names the clause ("any ES-023 trigger") instead of listing them, so it cannot drift from the clause. A policy test caps its length and checks its links.
2. **Tailor templates, not commands.** The nine generated commands, the scripts and the shipped templates stay byte-for-byte as generated; a policy test requires each of them to be listed in Spec Kit's own manifest and to match its hash. Our changes are three files in `.specify/templates/overrides/`:
   - `spec-template.md` adds the CMS questions, each tied to the framework IDs it comes from (editor experience, rendering states, accessibility, sites and themes, scale, URLs and search, third parties and personal data), a table of framework requirements touched, and the owner's approval. It states that tests are requested for every story, which is the condition the tasks command looks for.
   - `plan-template.md` replaces the generic technical context with what the feature adds, turns the constitution check into the tables of the planning workflow that accompanies the standard (clause, obligation, evidence, what comes first, what needs the owner), places every file in a shared library or a host (ADR 0020), and replaces "Complexity Tracking" with "Deviations": an existing ledger gap the feature does not worsen passes, a new unmet MUST stops for the owner, and a SHOULD departure records its reason.
   - `tasks-template.md` makes tests required and follows this repository's order: ADR, threat model and dependency approval first, schema through `make schema`, then each story with its tests, then the lasting documents, `make validate` and the pull request.
3. **A spec records a change; the documents record the current state.** After a merge, the component pages, ADRs, traceability page and ledger are the truth. The spec is set to Implemented and not edited again. A plan's `research.md` holds minor choices only; a significant decision is an ADR (ES-019).
4. **The owner approves a spec before implementation starts.** The threshold for needing one is in `CLAUDE.md`.
5. **Nothing optional is installed.** No git, agent-context or GitHub extension, no preset, and the bundled workflow engine is not used. Spec Kit never edits `CLAUDE.md`. A policy test fails if an extension or preset appears without a new decision.
6. **Pinned and discoverable.** The command-line tool is locked with hashes in `tools/spec-kit/uv.lock` and is needed only to generate or upgrade the files (`make spec-kit-refresh`, which first runs `make spec-kit-audit` against known advisories). Using the commands needs only Bash and `python3` or `jq`. Dependabot watches the lock monthly, and a policy test fails while the generated files and the lock disagree. Feature folders are named by timestamp, so two branches that each add a spec cannot collide.

The first feature through the flow is a pilot: the accepted ADR 0018 revision. The decision is reviewed after it.

## Consequences

- A feature above the threshold has committed acceptance criteria that the owner approved, and the reviewer checks the change against them.
- The standard's planning workflow runs inside the plan's gate, and ES-039 gains evidence once a feature has gone through.
- More files per feature (`spec.md`, `plan.md`, `tasks.md`, sometimes more) and more agent time before code. The threshold keeps small changes out; a single component that follows the existing pattern still starts from its component page.
- About 250 KB of generated files are committed and reviewed as a dependency (ES-017). Upgrades are deliberate: a lock bump, `make spec-kit-refresh`, and a review of the diff. Spec Kit releases often, so most releases are skipped.
- The constitution's links assume the reader can open the standard. Every agent here loads it as a skill; another repository or agent would need the standard's text shipped with a preset.
- Two default behaviours are left in place and watched in the pilot: the implement command may create or edit ignore files on its own, and the specify command checks that a spec holds no implementation detail, which is why the CMS questions are asked in editor and visitor terms.
- The generated commands can be invoked by an agent on its own judgement. Running `/speckit-constitution` would rewrite the constitution from Spec Kit's default outline; `CLAUDE.md` and the constitution forbid it, and the policy test on the constitution's length, links and sources would fail the pull request.
- The owner's approval of a spec is a recorded line in the spec, checked for its shape by a policy test and for its truth in review. No command or repository setting enforces it, which is the same limit DEV-001 records for the envelope.
- Generated files that Spec Kit's manifests do not list (its settings, the manifests themselves, the unused workflow definition) are reviewed in the diff of each upgrade and have no hash check.
- Leaving is one pull request: delete `.specify/`, `.claude/skills/speckit-*`, `tools/spec-kit/`, `SpecKitPolicyTests.cs`, the Makefile targets, the Dependabot entry, the ignore line, the `CLAUDE.md` section and rows, the "Spec" heading in the pull request template, and the Spec Kit lines in the register, the ledger and the traceability page, and supersede this record. Specs already written remain plain Markdown.
- Revisit after the pilot; when a second repository adopts the flow (extract the overrides into a preset); when Spec Kit changes how templates are resolved or what the manifest covers; or when the constitution needs a rule that has no source to cite.
