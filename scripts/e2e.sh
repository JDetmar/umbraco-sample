#!/usr/bin/env bash
# End-to-end, accessibility and visual tests (TST-11, TST-12, TST-13) against a running site.
# Runs inside the pinned Playwright image (e2e/Dockerfile) as linux/amd64, so browsers, fonts and rendering
# match the committed screenshots on Linux, Intel Macs and Apple Silicon (through emulation) alike.
# Usage: scripts/e2e.sh [playwright args]      e.g. scripts/e2e.sh --update-snapshots
#        scripts/e2e.sh --lighthouse            Lighthouse CI budgets (TST-14) in the same image
#        scripts/e2e.sh --print-target          Print the stack it would test, and stop
# Needs: Docker or Podman (CONTAINER_RUNTIME=podman), and the site running (make run).
# PORT_BASE=44000 tests the stack that `make run PORT_BASE=44000` started; unset, the default stack. It is the only
# place the tests' target is chosen (e2e/target.cjs reads what this passes in), and every run prints it first.
# Works with the bash 3.2 that macOS ships.
set -euo pipefail

root="$(cd "$(dirname "$0")/.." && pwd)"
runtime="${CONTAINER_RUNTIME:-docker}"
image="$(sed -n 's/^FROM[[:space:]]\{1,\}//p' "$root/e2e/Dockerfile" | head -n 1)"
[[ -n "$image" ]] || { echo "No FROM line in e2e/Dockerfile" >&2; exit 1; }

# The stack under test: the flagship on the port base and the multi-site host on the next port, as the AppHost binds
# them (src/UmbracoSample.AppHost/LocalPorts.cs). The default base is the port the flagship's launch profile names; a
# fast test (LocalPortsTests) keeps the two equal and this derivation the same as the AppHost's.
default_port_base=43835
port_base="${PORT_BASE:-$default_port_base}"
# No leading zero: bash would read the number as octal, and the AppHost refuses it too.
if ! [[ "$port_base" =~ ^[1-9][0-9]*$ ]] || (( port_base < 1024 || port_base > 65530 )); then
  echo "PORT_BASE must be a whole number from 1024 to 65530 without a leading zero, not '$port_base'." >&2
  exit 2
fi
if [[ -n "${PORT_BASE:-}" && ( -n "${E2E_BASE_URL:-}" || -n "${E2E_MULTISITE_PORT:-}" ) ]]; then
  echo "Give PORT_BASE or E2E_BASE_URL and E2E_MULTISITE_PORT, not both." >&2
  exit 2
fi
# Both or neither: one without the other would test two different stacks.
if [[ -n "${E2E_BASE_URL:-}" && -z "${E2E_MULTISITE_PORT:-}" ]] || [[ -z "${E2E_BASE_URL:-}" && -n "${E2E_MULTISITE_PORT:-}" ]]; then
  echo "Give E2E_BASE_URL and E2E_MULTISITE_PORT together, or PORT_BASE instead." >&2
  exit 2
fi

# On Linux the container shares the host network, so localhost is the site. Docker Desktop and Podman machines
# run containers in a VM, where the host is host.docker.internal (host.containers.internal for Podman).
if [[ "$(uname -s)" == "Linux" ]]; then
  network=(--network host)
  site_host=localhost
elif [[ "$runtime" == "podman" ]]; then
  network=()
  site_host=host.containers.internal
else
  network=()
  site_host=host.docker.internal
fi

export E2E_BASE_URL="${E2E_BASE_URL:-http://${site_host}:${port_base}}"
# The multi-site host's port, for its *.localhost pages (e2e/tests/pages.mjs).
export E2E_MULTISITE_PORT="${E2E_MULTISITE_PORT:-$((port_base + 1))}"

# Every run says which stack it tests, so a log shows whether it was this checkout's.
echo "e2e target: flagship ${E2E_BASE_URL}, multi-site host port ${E2E_MULTISITE_PORT} (PORT_BASE=${PORT_BASE:-unset, default ${default_port_base}})"
if [[ "${1:-}" == "--print-target" ]]; then
  exit 0
fi

# Behind a TLS-inspecting proxy, pass its CA bundle and proxy settings through to npm in the container.
# Proxy values pass by name (-e NAME), so they never appear on the command line.
extra=()
if [[ -n "${NODE_EXTRA_CA_CERTS:-}" && -f "${NODE_EXTRA_CA_CERTS}" ]]; then
  extra+=(-v "${NODE_EXTRA_CA_CERTS}:/etc/extra-ca.crt:ro" -e NODE_EXTRA_CA_CERTS=/etc/extra-ca.crt)
fi
for name in HTTPS_PROXY HTTP_PROXY NO_PROXY https_proxy http_proxy no_proxy; do
  if [[ -n "${!name:-}" ]]; then extra+=(-e "$name"); fi
done

# Lighthouse runs the same readiness wait as Playwright's global setup (e2e/global-setup.mjs) first, so it never
# audits listings that the start-up index rebuild has emptied or not yet filled.
task=playwright
if [[ "${1:-}" == "--lighthouse" ]]; then
  task=lighthouse
  shift
fi

export CI="${CI:-}"
# Optional: which share of the Lighthouse pages to run (e2e/lighthouserc.cjs). Empty locally.
export LIGHTHOUSE_SHARD="${LIGHTHOUSE_SHARD:-}"

# FONTCONFIG_FILE puts the image's own Liberation fonts, which have bold faces, first for sans-serif and serif
# (e2e/fonts.conf), so bold text renders as bold.
status=0
"$runtime" run --rm --platform linux/amd64 --ipc host \
  ${network[@]+"${network[@]}"} \
  --user "$(id -u):$(id -g)" -e HOME=/tmp -e CI -e E2E_BASE_URL -e LIGHTHOUSE_SHARD -e E2E_MULTISITE_PORT \
  -e FONTCONFIG_FILE=/e2e/fonts.conf \
  ${extra[@]+"${extra[@]}"} \
  -v "$root/e2e:/e2e" -w /e2e \
  "$image" \
  bash -c 'npm ci --no-audit && if [[ "$0" == lighthouse ]]; then node --input-type=module -e "await (await import(\"./global-setup.mjs\")).default()" && npx lhci autorun "$@"; else rm -rf coverage && npx playwright test "$@"; fi' "$task" "$@" \
  || status=$?

# Diagnostic only (ES-002): reports which lines of the site module the tests ran, failed tests included, mapped through
# the source map that make frontend keeps outside the served folder. The container clears coverage/ before each run, so
# only this run's files count. On a full run it fails when nothing was collected or the site served another build,
# either of which means the run did not test what make frontend built; a filtered run (any Playwright arguments) may
# collect nothing, so there it only says so. The run's own result decides the exit code otherwise.
if [[ "$task" == playwright ]]; then
  empty=()
  if [[ $# -gt 0 ]]; then empty=(--allow-empty); fi
  node "$root/scripts/js-coverage-report.mjs" "$root/e2e/coverage" "$root/artifacts/frontend/site.js.map" ${empty[@]+"${empty[@]}"} \
    || { report=$?; [[ $status -ne 0 ]] || status=$report; }
fi

exit "$status"
