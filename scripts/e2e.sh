#!/usr/bin/env bash
# End-to-end, accessibility and visual tests (TST-11, TST-12, TST-13) against a running site.
# Runs inside the pinned Playwright image (e2e/Dockerfile) as linux/amd64, so browsers, fonts and rendering
# match the committed screenshots on Linux, Intel Macs and Apple Silicon (through emulation) alike.
# Usage: scripts/e2e.sh [playwright args]      e.g. scripts/e2e.sh --update-snapshots
#        scripts/e2e.sh --lighthouse            Lighthouse CI budgets (TST-14) in the same image
#        scripts/e2e.sh --print-target          Print the stack it would test, and stop
# Needs: Docker or Podman (CONTAINER_RUNTIME=podman), and this checkout's stack running (make run, or make run ISOLATED=1).
# It tests the stack this checkout runs, found through the Aspire CLI (scripts/local-stack.mjs), so it never tests
# another checkout's; E2E_BASE_URL and E2E_MULTISITE_PORT, given together, name a stack instead. This is the only place
# the tests' target is chosen (e2e/target.cjs reads what this passes in), and every run prints it first.
# Works with the bash 3.2 that macOS ships.
set -euo pipefail

root="$(cd "$(dirname "$0")/.." && pwd)"
runtime="${CONTAINER_RUNTIME:-docker}"
image="$(sed -n 's/^FROM[[:space:]]\{1,\}//p' "$root/e2e/Dockerfile" | head -n 1)"
[[ -n "$image" ]] || { echo "No FROM line in e2e/Dockerfile" >&2; exit 1; }

# Both or neither: one without the other would test two different stacks.
if [[ -n "${E2E_BASE_URL:-}" && -z "${E2E_MULTISITE_PORT:-}" ]] || [[ -z "${E2E_BASE_URL:-}" && -n "${E2E_MULTISITE_PORT:-}" ]]; then
  echo "Give E2E_BASE_URL and E2E_MULTISITE_PORT together, or neither to test the stack this checkout runs." >&2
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

if [[ -n "${E2E_BASE_URL:-}" ]]; then
  target_source="named by E2E_BASE_URL and E2E_MULTISITE_PORT"
else
  # The flagship's URL on this machine and the multi-site host's port, as the AppHost bound them; the container reaches
  # this machine as site_host. Fails, and names this checkout, when it runs no stack.
  target="$(node "$root/scripts/local-stack.mjs")"
  read -r flagship_url multisite_port <<< "$target"
  if ! [[ "$flagship_url" =~ ^http://localhost:[0-9]+$ && "$multisite_port" =~ ^[0-9]+$ ]]; then
    echo "scripts/local-stack.mjs gave no usable target for this checkout: '${target}'" >&2
    exit 1
  fi
  export E2E_BASE_URL="${flagship_url/localhost/$site_host}"
  export E2E_MULTISITE_PORT="$multisite_port"
  target_source="the stack of the checkout at ${root} (${flagship_url} on this machine)"
fi

# Every run says which stack it tests, so a log shows that it was this checkout's.
echo "e2e target: flagship ${E2E_BASE_URL}, multi-site host port ${E2E_MULTISITE_PORT}; ${target_source}"
if [[ "${1:-}" == "--print-target" ]]; then
  exit 0
fi

# Behind a TLS-inspecting proxy, pass its CA bundle and proxy settings through to npm in the container.
# Proxy and bypass values pass by name (-e NAME), so they never appear on the command line. A proxy is set when any of
# the four proxy names has a value.
extra=()
if [[ -n "${NODE_EXTRA_CA_CERTS:-}" && -f "${NODE_EXTRA_CA_CERTS}" ]]; then
  extra+=(-v "${NODE_EXTRA_CA_CERTS}:/etc/extra-ca.crt:ro" -e NODE_EXTRA_CA_CERTS=/etc/extra-ca.crt)
fi
proxy_set=false
for name in HTTPS_PROXY HTTP_PROXY https_proxy http_proxy; do
  if [[ -n "${!name:-}" ]]; then extra+=(-e "$name"); proxy_set=true; fi
done
# With a proxy, the container must still reach the site directly: it does so as site_host (host.docker.internal or
# host.containers.internal off Linux), which the machine's NO_PROXY does not list. Each of NO_PROXY and no_proxy keeps
# its own value (or the other's when it has none) and gets the site's names after it; '*' already bypasses everything.
# With no proxy, neither is passed.
bypass() {
  case "$1" in
    '*') printf '%s' '*' ;;
    '') printf '%s' "localhost,.localhost,127.0.0.1,${site_host}" ;;
    *) printf '%s' "$1,localhost,.localhost,127.0.0.1,${site_host}" ;;
  esac
}
if [[ "$proxy_set" == true ]]; then
  upper="$(bypass "${NO_PROXY:-${no_proxy:-}}")"
  lower="$(bypass "${no_proxy:-${NO_PROXY:-}}")"
  export NO_PROXY="$upper" no_proxy="$lower"
  extra+=(-e NO_PROXY -e no_proxy)
fi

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
