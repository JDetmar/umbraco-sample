# Canonical commands (ES-052). Humans, agents and CI use the same targets.
# Prerequisites: GNU Make, the .NET SDK pinned in global.json, Docker (or Podman), and gitleaks 8.30.1 for `make secrets`.

SHELL := bash
.SHELLFLAGS := -eo pipefail -c

SLN := UmbracoSample.slnx
CONFIG ?= Release
GITLEAKS ?= gitleaks
# One base for every fixed port of a local stack, so several checkouts can each run their own side by side:
# make run PORT_BASE=44000, then make e2e PORT_BASE=44000. The flagship answers on the base, the multi-site host on the
# next port and the dashboard on the four after it (src/UmbracoSample.AppHost/LocalPorts.cs). Unset, every target uses
# the default stack's ports, as before.
PORT_BASE ?=

.PHONY: help bootstrap restore lockfiles-check build format format-check frontend frontend-test frontend-audit test mutation mutation-domain mutation-components test-integration e2e e2e-update-snapshots lighthouse image smoke validate secrets vuln vendor-advisories run schema spec-kit-lock spec-kit-audit spec-kit-refresh clean infra-test infra-preview infra-dns-records infra-stack-init

help: ## List targets
	@grep -E '^[a-z0-9-]+:.*##' $(MAKEFILE_LIST) | awk -F':.*## ' '{printf "  %-22s %s\n", $$1, $$2}'

bootstrap: restore ## First-time setup: restore tools and packages

restore: ## Restore local tools (including the pinned Aspire CLI) and NuGet packages from lock files
	dotnet tool restore
	dotnet restore $(SLN)

lockfiles-check: restore ## Fail if restore changed or created a lock file (ES-013)
	git diff --exit-code -- '*packages.lock.json'
	@untracked="$$(git ls-files --others --exclude-standard -- '*packages.lock.json')"; \
	if [ -n "$$untracked" ]; then echo "Lock files not committed: $$untracked"; exit 1; fi

frontend: ## Build design tokens and the site stylesheet (needs Node 26 LTS; CI uses the exact version in .nvmrc)
	cd frontend && npm ci && npm run build

frontend-test: ## Token contrast, stylesheet rules and the accordion fallback
	cd frontend && npm ci && npm test

frontend-audit: ## Fail on npm advisories of moderate or above that the ledger has not assessed, in frontend/ and e2e/ (ES-016)
	cd frontend && npm run audit
	cd e2e && node ../frontend/scripts/audit.mjs

build: ## Build the solution (warnings are errors)
	dotnet build $(SLN) -c $(CONFIG) --no-restore

format: ## Apply formatting and code style fixes
	dotnet format $(SLN)

format-check: ## Fail if formatting or code style would change
	dotnet format $(SLN) --verify-no-changes --no-restore

FAST_TEST_PROJECTS := $(filter-out %Integration.Tests,$(wildcard tests/*.Tests))

COVERAGE_DIR := artifacts/coverage
FLAGSHIP_TESTED_LIBRARIES := UmbracoSample.Components UmbracoSample.Views UmbracoSample.Governance UmbracoSample.Security UmbracoSample.Hosting

# A test project that references coverlet.MTP reports the coverage of the assembly it is named after, and only that
# one, so a floor measures that assembly's own tests. The Flagship tests also report the shared libraries moved out of the
# site (ADR 0020), until those get test projects of their own. Coverage is a diagnostic (ES-002): only assemblies in
# tests/coverage-floors.json can fail the build. The stale-report cleanup names its directory literally on purpose.
test: ## Fast tests: unit and policy tests, no containers; reports coverage (floor on the domain only)
	@find artifacts/coverage -name '*.cobertura.*xml' -delete 2>/dev/null || true
	@for project in $(FAST_TEST_PROJECTS); do \
		name=$$(basename "$$project"); \
		coverage=""; \
		if grep -q '"coverlet.MTP"' "$$project"/*.csproj; then \
			include="--coverlet-include [$${name%.Tests}]*"; \
			if [ "$$name" = UmbracoSample.Flagship.Tests ]; then \
				include="$$include $(foreach lib,$(FLAGSHIP_TESTED_LIBRARIES),--coverlet-include [$(lib)]*)"; \
			fi; \
			coverage="--coverlet --coverlet-output-format cobertura $$include --coverlet-file-prefix $$name --results-directory $(COVERAGE_DIR)"; \
		fi; \
		set -f; dotnet test --project "$$project" -c $(CONFIG) --no-build $$coverage || exit 1; set +f; \
	done
	node --test "scripts/test/*.test.mjs"
	node scripts/coverage-report.mjs $(COVERAGE_DIR) tests/coverage-floors.json

mutation: ## Mutation testing (Stryker.NET, ES-002) of the domain, then the component mapping; each fails below its break threshold
	$(MAKE) mutation-domain
	$(MAKE) mutation-components

mutation-domain: ## Mutation testing of the domain; fails below the break threshold in its stryker-config.json
	dotnet tool restore
	cd tests/UmbracoSample.Domain.Tests && dotnet stryker --config-file stryker-config.json --output ../../artifacts/mutation/domain

mutation-components: ## Mutation testing of the component mapper and table text; fails below the break threshold in stryker-components.json
	dotnet tool restore
	cd tests/UmbracoSample.Flagship.Tests && dotnet stryker --config-file stryker-components.json --output ../../artifacts/mutation/components

INTEGRATION_COVERAGE_DIR := artifacts/coverage-integration
# Run with `dotnet tool exec` at this exact version rather than from .config/dotnet-tools.json: with the pinned SDK,
# restoring it beside the RID-specific aspire.cli tool fails ("the commands contained in the package are aspire").
DOTNET_COVERAGE_VERSION := 18.12.0

# dotnet-coverage follows the test host into the sites Aspire starts, so the integration tests' coverage of the sites,
# Razor views included, is measured too (tests/integration-coverage.runsettings.xml). A diagnostic with no floor (ES-002).
# The stale-report cleanup names its directory literally on purpose.
test-integration: ## Integration tests: starts the real Aspire stack (needs Docker); reports the sites' coverage
	@rm -rf artifacts/coverage-integration
	DOTNET_COVERAGE_TELEMETRY_OPTOUT=1 DOTNET_COVERAGE_NOLOGO=1 dotnet tool exec dotnet-coverage@$(DOTNET_COVERAGE_VERSION) --yes -- collect \
		--settings tests/integration-coverage.runsettings.xml --output-format cobertura \
		--output $(INTEGRATION_COVERAGE_DIR)/integration.cobertura.xml \
		"dotnet test --project tests/UmbracoSample.Integration.Tests -c $(CONFIG) --no-build"
	node scripts/coverage-report.mjs $(INTEGRATION_COVERAGE_DIR) --suite integration

image: frontend ## Build a host's container image: make image (the flagship, umbraco-sample:local) or make image HOST=multisite
	@case "$(HOST)" in \
	  ""|flagship) docker build -f src/UmbracoSample.Flagship/Dockerfile --build-arg SOURCE_REVISION="$$(git rev-parse HEAD)" -t umbraco-sample:local . ;; \
	  multisite) docker build -f src/UmbracoSample.MultiSite/Dockerfile --build-arg SOURCE_REVISION="$$(git rev-parse HEAD)" -t umbraco-sample-multisite:local . ;; \
	  *) echo "HOST must be flagship or multisite, not '$(HOST)'." >&2; exit 2 ;; \
	esac

e2e: ## End-to-end, accessibility and visual tests against a running site (make run first; PORT_BASE= as given to make run; needs Docker or Podman)
	PORT_BASE='$(PORT_BASE)' scripts/e2e.sh

e2e-update-snapshots: ## Re-approve visual baselines and type records after an intended visual change (PORT_BASE= as given to make run)
	PORT_BASE='$(PORT_BASE)' scripts/e2e.sh --update-snapshots -g 'looks as approved'

lighthouse: ## Lighthouse CI budgets (TST-14) against a running site, in the same pinned image (make run first; PORT_BASE= as given to make run)
	PORT_BASE='$(PORT_BASE)' scripts/e2e.sh --lighthouse

INFRA_SLN := infra/UmbracoSample.Infra.slnx

infra-test: ## Infrastructure: locked restore, format check, build and Pulumi mock tests (no Azure account needed)
	dotnet restore $(INFRA_SLN) --locked-mode
	dotnet format $(INFRA_SLN) --verify-no-changes --no-restore
	dotnet build $(INFRA_SLN) -c $(CONFIG) --no-restore
	dotnet test --project infra/UmbracoSample.Infra.Tests -c $(CONFIG) --no-build

infra-preview: ## Pulumi preview of a stack: make infra-preview STACK=dev (needs Pulumi Cloud and Azure sign-in; never runs `up`)
	@set -euo pipefail; cd infra/UmbracoSample.Infra; \
	if [ "$(STACK)" = dev ] && [ -z "$${SITE_IMAGE:-}" ]; then SITE_IMAGE="$$(../../scripts/published-image.sh)"; export SITE_IMAGE; fi; \
	pulumi preview --stack "$(STACK)" --diff --non-interactive

infra-dns-records: ## Print the DNS records to add by hand for a stack's hostnames: make infra-dns-records STACK=dev (ADR 0024; changes nothing)
	infra/UmbracoSample.Infra/scripts/print-dns-records.sh "$(STACK)"

infra-stack-init: ## Create another dev stack for a second host: make infra-stack-init STACK=sites-dev (Pulumi Cloud sign-in; never runs `up`)
	infra/UmbracoSample.Infra/scripts/init-stack.sh "$(STACK)"

# With PORT_BASE instead of URL, it smoke-tests a local stack: the flagship, then the multi-site host's own sites.
smoke: ## Smoke-test a running site: make smoke URL=https://host, or a local stack: make smoke PORT_BASE=44000
	@if [ -n "$(URL)" ] && [ -n "$(PORT_BASE)" ]; then echo "Give URL or PORT_BASE, not both." >&2; exit 2; fi
	@if [ -n "$(PORT_BASE)" ]; then \
		set -e; \
		case "$(PORT_BASE)" in ''|0*|*[!0-9]*) echo "PORT_BASE must be a whole number without a leading zero, not '$(PORT_BASE)'." >&2; exit 2 ;; esac; \
		if [ "$(PORT_BASE)" -lt 1024 ] || [ "$(PORT_BASE)" -gt 65530 ]; then echo "PORT_BASE must be from 1024 to 65530, not $(PORT_BASE)." >&2; exit 2; fi; \
		echo "Smoke-testing the local stack: flagship http://localhost:$(PORT_BASE), multi-site host port $$(( $(PORT_BASE) + 1 ))"; \
		scripts/smoke.sh "http://localhost:$(PORT_BASE)"; \
		scripts/smoke-sites.sh "$$(( $(PORT_BASE) + 1 ))"; \
	else \
		scripts/smoke.sh "$(URL)"; \
	fi

secrets: ## Scan committed history on every fetched ref for secrets
	$(GITLEAKS) git --redact --no-banner .

# Restores first, so NuGet audit also runs with today's advisory data; under TreatWarningsAsErrors an advisory already
# fails the restore (NU1901-NU1904). The daily advisories workflow runs this on main without a push (ES-016).
vuln: restore ## Fail on known-vulnerable NuGet packages, including transitive ones, in the site and infrastructure solutions
	@mkdir -p artifacts
	dotnet restore $(INFRA_SLN)
	dotnet list $(SLN) package --vulnerable --include-transitive | tee artifacts/vulnerable-packages.txt
	dotnet list $(INFRA_SLN) package --vulnerable --include-transitive | tee -a artifacts/vulnerable-packages.txt
	@if grep -q "has the following vulnerable packages" artifacts/vulnerable-packages.txt; then \
		echo "Vulnerable packages found (ES-016)."; exit 1; fi

vendor-advisories: ## Fail when a pinned NuGet version is affected by a vendor's GitHub repository advisory (needs network; ES-016)
	node scripts/vendor-advisories.mjs

validate: lockfiles-check format-check frontend frontend-test build test infra-test secrets ## Fast pre-handoff check (ES-053); CI runs the same

# The admin password comes only from the AppHost's user secret (CLAUDE.md); nothing here passes it.
run: frontend ## Run the whole stack locally through Aspire (sites and SQL Server); PORT_BASE=44000 runs a second stack beside another
	UMBRACO_SAMPLE_PORT_BASE='$(PORT_BASE)' dotnet run --project src/UmbracoSample.AppHost

schema: frontend ## Run the stack to edit the shared schema: saves go to src/UmbracoSample.Schema; no seed content (ADR 0025); takes PORT_BASE like run
	UMBRACO_SAMPLE_PORT_BASE='$(PORT_BASE)' UMBRACO_SAMPLE_SCHEMA_MODE=edit dotnet run --project src/UmbracoSample.AppHost

spec-kit-lock: ## Re-resolve the Spec Kit CLI lock after a version change in tools/spec-kit/pyproject.toml (needs uv; ADR 0029)
	uv lock --project tools/spec-kit

spec-kit-audit: ## Fail on a known advisory in the locked Spec Kit CLI or its packages (needs uv; ES-016)
	uv audit --project tools/spec-kit --locked

spec-kit-refresh: spec-kit-audit ## Regenerate the Spec Kit files from the locked CLI, keeping the constitution and template overrides (needs uv; ADR 0029)
	uv run --project tools/spec-kit --locked -- \
		specify init --here --force --non-interactive --integration claude --script sh --ignore-agent-tools

clean: ## Remove build output
	dotnet clean $(SLN) -c $(CONFIG)
