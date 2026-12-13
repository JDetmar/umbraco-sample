#!/usr/bin/env bash
# Runs the real secret scanner over synthetic fixtures to check what the .gitleaks.toml allowlist lets through (ES-024):
# a uSync item GUID is allowed in every uSync folder, including the shared schema (ADR 0025), and nothing else is.
# The fixtures are generated in a throwaway Git repository at run time, so no fake secret is ever committed here.
# Usage: scripts/secrets-allowlist-check.sh [path to .gitleaks.toml]; GITLEAKS names the binary (default: gitleaks).
set -euo pipefail

config="$(cd "$(dirname "${1:-.gitleaks.toml}")" && pwd)/$(basename "${1:-.gitleaks.toml}")"
gitleaks="${GITLEAKS:-gitleaks}"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT

guid() { od -An -N16 -tx1 /dev/urandom | tr -d ' \n' | sed -E 's/^(.{8})(.{4})(.{4})(.{4})(.{12})$/\1-\2-\3-\4-\5/'; }
# head closes the pipe early by design, so this pipeline alone runs without pipefail.
random_from() { (set +o pipefail; LC_ALL=C tr -dc "$1" </dev/urandom | head -c "$2"); }

# Each case is a fresh repository holding its fixtures in one commit.
new_repo() { mkdir -p "$work/$1" && git -C "$work/$1" init -q; }
commit_fixtures() {
  git -C "$work/$1" add -A
  git -C "$work/$1" -c user.name=fixture -c user.email=fixture@example.invalid -c commit.gpgsign=false commit -q -m fixture
}

# Scans a case in the same mode as `make secrets` and prints the rule of each finding, one per line.
scan() {
  local name="$1" config_file="$2"
  "$gitleaks" git --no-banner --log-level error --redact --exit-code 0 -c "$config_file" \
    --report-format csv --report-path "$work/$name.csv" "$work/$name"
  tail -n +2 "$work/$name.csv" | cut -d, -f1
}

# uSync item files with GUID keys, in the shape uSync writes them: Key attributes and GUID-valued JSON.
write_items() {
  local folder="$1"
  mkdir -p "$folder/DataTypes"
  for i in $(seq 1 20); do
    {
      printf '<?xml version="1.0" encoding="utf-8"?>\n'
      printf '<DataType Key="%s" Alias="Fixture picker %s" Level="1">\n' "$(guid)" "$i"
      printf '  <Config><![CDATA[{\n  "blocks": [\n    {\n      "contentElementTypeKey": "%s"\n    }\n  ]\n}]]></Config>\n' "$(guid)"
      printf '</DataType>\n'
    } >"$folder/DataTypes/Picker$i.config"
  done
}

failures=0
fail() { echo "secrets-allowlist-check: $1" >&2; failures=$((failures + 1)); }

no_allowlist="$work/no-allowlist.toml"
printf 'title = "fixture"\n[extend]\nuseDefault = true\n' >"$no_allowlist"

# 1. uSync GUID keys, in the shared schema and in a host folder, are reported without the allowlist and allowed with it.
new_repo usync
write_items "$work/usync/src/Fixture.Schema/uSync/Root"
write_items "$work/usync/src/Fixture.Site/uSync/v17"
commit_fixtures usync
[ -n "$(scan usync "$no_allowlist")" ] || fail "the uSync fixtures raise no finding even without the allowlist, so they test nothing."
found="$(scan usync "$config" | sort | uniq -c | tr '\n' ' ')"
[ -z "$found" ] || fail "uSync item GUIDs are reported as secrets: $found"

# 2. A real-looking secret on a line that also holds a uSync key is still reported.
new_repo mixed
mkdir -p "$work/mixed/src/Fixture.Schema/uSync/Root/DataTypes"
printf '<DataType Key="%s" Alias="Fixture" api_token="%s" aws="%s">\n</DataType>\n' \
  "$(guid)" "$(random_from 'A-Za-z0-9' 32)" "AKIA$(random_from 'A-Z2-7' 16)" \
  >"$work/mixed/src/Fixture.Schema/uSync/Root/DataTypes/Mixed.config"
commit_fixtures mixed
found="$(scan mixed "$config" | tr '\n' ' ')"
grep -q 'aws-access-token' <<<"$found" || fail "an AWS key on a uSync key line is not reported: ${found:-no findings}"
grep -q 'generic-api-key' <<<"$found" || fail "an API token on a uSync key line is not reported: ${found:-no findings}"

# 3. The same GUID keys outside a uSync folder are still scanned.
new_repo outside
write_items "$work/outside/src/Fixture.Site/Config"
commit_fixtures outside
found="$(scan outside "$config" | tr '\n' ' ')"
[ -n "$found" ] || fail "GUID keys outside a uSync folder are allowed; the allowlist is wider than uSync."

if [ "$failures" -gt 0 ]; then
  echo "secrets-allowlist-check: $failures check(s) failed against $config" >&2
  exit 1
fi
echo "secrets-allowlist-check: the allowlist passes uSync item GUIDs only"
