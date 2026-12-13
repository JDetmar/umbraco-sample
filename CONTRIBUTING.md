# Contributing

This guide tells you where to start, depending on what you are here to do.
It points into the rest of the documentation and does not repeat it: every command and repository rule is in [CLAUDE.md](CLAUDE.md), which applies to people and agents alike.

## Which guide is yours

| You are here to | Start with |
|---|---|
| Write and publish pages in the back office | [The editor's guide](docs/editors.md). You do not need Git or a local copy of the site. |
| Build or change components, page types, site chrome, styles, themes or seed content | [Component developers](#component-developers), below |
| Work on the platform: hosting, shared libraries, security, redirects, multi-site, infrastructure, CI and delivery | [Platform contributors](#platform-contributors), below |

The two developer paths overlap, and one change can cross both.
Read [Everyone who changes the repository](#everyone-who-changes-the-repository) first in either case.

## Everyone who changes the repository

1. **Set up once.**
   Follow [Getting started](README.md#getting-started) in the README: `make bootstrap`, one local secret, then `make run`.
   The prerequisites are listed there and in [CLAUDE.md](CLAUDE.md#commands).
   If your change touches anything you would do in the Umbraco back office, read [uSync in brief](docs/content-flow.md#usync-in-brief) before you start.
2. **Check whether your change needs a spec.**
   A new page type, component family, integration or site capability, a change to a trust boundary or to the personal data collected, anything that needs an ADR, and anything longer than one pull request gets a spec before any code.
   The table and the flow are in [CLAUDE.md, "Spec-driven features"](CLAUDE.md#spec-driven-features-adr-0029).
3. **Work on a branch and open a pull request.**
   The [pull request template](.github/PULL_REQUEST_TEMPLATE.md) asks for the spec (or why there is none), the ES clauses and framework IDs the change touches with their evidence, and the definition of done.
4. **Run more than one checkout at once if you need to.**
   Parallel git worktrees are supported under `.claude/worktrees/` in the repository folder, where agent tools put them, or outside it.
   Git and the Docker build context ignore that folder, and the policy tests' repository-wide disk walk skips any folder that holds its own `.git` file or folder, so a worktree there never fails `make validate` in the checkout around it.
   Do not put one under `src/` or `tests/`: some tests read those folders whole.
   Each checkout can run its own stack: start every stack after the first with `make run ISOLATED=1`, which gives it random ports, and `make e2e` in that checkout tests its own stack, as `CLAUDE.md` describes.
5. **Run `make validate` before you hand off.**
   CI runs the same targets, so a change that passes locally should not fail there for a reason you could have seen.
6. **Get it reviewed.**
   The owner reviews every change, or a separate agent context does under the delegation envelope in [CLAUDE.md](CLAUDE.md#agent-delegation-envelope-es-040-es-054).
   The author's own context is never the only reviewer.

These rules apply to every change:

- **Record decisions and gaps.**
  A significant decision gets an ADR from [the template](docs/adr/template.md); an accepted ADR is superseded, never rewritten.
  A known gap goes in the [conformance ledger](docs/engineering-conformance.yml), never implied away.
- **Approve dependencies first.**
  A new dependency needs an entry in [the dependency register](docs/dependencies.md) and the owner's approval before it is merged.
- **Use synthetic data only.**
  Development and CI use synthetic content; production content never reaches your machine, CI or dev.
- **Keep secrets out of the repository.**
  Local secrets go in user secrets, never in source, configuration or CI definitions.

## Component developers

You add and change what editors build pages from: blocks, page types, the site chrome, styles, themes and the seed content that shows them.
Read these in order:

1. **[Components](docs/components/README.md).**
   The content model, how a block becomes HTML, the rules every component follows, the fixtures, the tests, and the step-by-step "Adding a component" checklist.
2. **The page in [docs/components](docs/components/) for the component you are changing.**
   For a new component that follows the existing pattern, write its page first: it serves as the spec.
3. **[How schema and content flow](docs/content-flow.md), starting with "uSync in brief" and "Which workflow do I use?".**
   uSync is how the back office's types and content become files in Git.
   The table there says, for each kind of change, whether to run `make schema`, `make run` or a generator script, and which files to commit.
4. **[Themes](docs/themes.md)**, when you touch styles.
   Design tokens, how a site gets its theme, and "Adding a theme", which has its own [pull request template](.github/PULL_REQUEST_TEMPLATE/new-theme.md).
5. **[The sample site](docs/sample-site.md) and [seed media](docs/seed-media.md)**, when you change seed content or images.

Things that catch people out:

- **Schema changes happen only under `make schema`.**
  Under `make run`, shared types are locked, and a type you create there belongs to that host alone.
- **Most seed content comes from scripts.**
  Saving a sample page in your local back office exports it over the generated file, and a test fails until the file matches the script again, so change the script instead.
  Fixtures and a few hand-kept items are the exceptions; the [workflow table](docs/content-flow.md#which-workflow-do-i-use) lists them.
- **Styles use design tokens only.**
  No raw colours, and every colour pair a component uses is contrast-tested.
- **Markup carries no inline code.**
  No inline script, `<style>`, `style` attribute or `on*` handler.
  A third-party script, style, font, image or frame needs an entry in the allowlist (ADR 0008).
- **Views are shared.**
  Component and chrome views live in `src/UmbracoSample.Views`.
  A host may override at most five of them, listed in its `view-overrides.txt`.
- **Visual baselines change only on purpose.**
  After an intended visual change, run `make e2e-update-snapshots`, look at every changed image and type record, and say why in the pull request.

Tests run at three speeds: `make test` (fast, no containers), `make test-integration` (the real stack, needs Docker) and `make e2e` (journeys, accessibility and visual baselines against a running site).

## Platform contributors

You work on what every site stands on: the hosts and shared libraries, security headers and the content security policy, redirects, health checks, the multi-site host, the Pulumi infrastructure, CI and continuous deployment.
Read these in order:

1. **[Architecture](docs/architecture.md).**
   The deployed site and the delivery path, as diagrams.
2. **[CLAUDE.md](CLAUDE.md#layout), "Layout" and "Rules that are easy to miss".**
   What each project holds and the rules that tests enforce.
3. **[The ADRs](docs/adr/)** for the area you are changing.
   They give the alternatives already considered and why they lost.
4. **The topic pages** your change touches:
   [multi-site](docs/multi-site.md), [themes](docs/themes.md), [the marketing platform API](docs/map-api.md), [threat models](docs/threat-models/), [dependencies](docs/dependencies.md), and [how schema and content flow](docs/content-flow.md).
5. **[Infrastructure setup](docs/infra-setup.md)**, before any change in `infra/`.
   It is the owner's checklist; `make infra-test` runs the Pulumi mock tests without a cloud account.
6. **The [conformance ledger](docs/engineering-conformance.yml) and [traceability](docs/traceability.md).**
   What is met, with its evidence, and what is still open.

Things that catch people out:

- **Shared libraries stay generic.**
  They hold no content and no site-specific values; those belong to the host (ADR 0020).
- **The domain project references nothing.**
  `UmbracoSample.Domain` references no framework or package, and an architecture test enforces it.
- **Threat models come first.**
  A change to a trust boundary, authentication, authorization, sensitive data or external input needs its threat model before implementation (ES-023).
- **Package versions live in one place.**
  They are pinned in `Directory.Packages.props`, lock files are committed, and CI restores in locked mode.
- **Workflows are pinned and least-privilege.**
  Third-party GitHub Actions are pinned to a full commit SHA, and every workflow declares least-privilege `permissions`.
- **Redirects live in `redirects.csv`**, or in a `redirects.<site>.csv` that replaces it for one site.
  Each rule goes straight to the final page; the site refuses to start on a chain, loop, duplicate or unsafe target.
- **Deployment is the owner's.**
  Nobody but the owner runs `pulumi up` or deploys to Azure.
  CD deploys `main` to the dev stacks once CI passes (ADR 0013), so a merge can deploy dev; production is never deployed by CD.
- **The diagrams follow the infrastructure.**
  An `infra/` change that alters the architecture updates [architecture.md](docs/architecture.md) in the same pull request.
