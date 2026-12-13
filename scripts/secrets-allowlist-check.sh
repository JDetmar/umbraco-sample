#!/usr/bin/env bash
# Runs the real secret scanner over synthetic fixtures to check what the .gitleaks.toml allowlist lets through (ES-024).
# A uSync item GUID found by the generic rule is allowed in every uSync folder, including the shared schema (ADR 0025).
# Every other rule still reports in those folders, other secrets on the same line are still reported, and GUIDs outside
# uSync folders are still scanned. The one thing the allowlist hides beyond item keys is a secret that is itself a bare
# GUID and that only the generic rule would find; the ledger records that (ES-024 in docs/engineering-conformance.yml).
# The fixtures are fixed values, written to throwaway Git repositories at run time; the values are split in this source
# so the scan of this repository never sees them as secrets.
# Usage: scripts/secrets-allowlist-check.sh [path to .gitleaks.toml]; GITLEAKS names the binary (default: gitleaks).
set -euo pipefail

config_arg="${1:-.gitleaks.toml}"
[ -f "$config_arg" ] || { echo "secrets-allowlist-check: no config at $config_arg" >&2; exit 2; }
config_dir="$(cd "$(dirname "$config_arg")" && pwd)"
config="$config_dir/$(basename "$config_arg")"
gitleaks="${GITLEAKS:-gitleaks}"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT

# A fixed GUID per seed (ES-003): the first 32 hex digits of the seed's Git object id.
guid() { printf 'secrets-allowlist-check %s' "$1" | git hash-object --stdin | sed -E 's/^(.{8})(.{4})(.{4})(.{4})(.{12}).*$/\1-\2-\3-\4-\5/'; }
# Fixed, made-up credentials, in the shape the default rules look for.
token="Zx9Qw3Rt7Y""p2Lm8Nk4Jh6Gf1Ds5Aa0Bv"
cloud_key_id="AKIA""Z7XQ2PLM4RTY6WBN"

# Each case is a fresh repository, without the user's hooks or templates, holding its fixtures in one commit.
new_repo() { mkdir -p "$work/$1" && git -C "$work/$1" init -q --template=; }
commit_fixtures() {
  git -C "$work/$1" add -A
  git -C "$work/$1" -c core.hooksPath=/dev/null -c user.name=fixture -c user.email=fixture@example.invalid \
    -c commit.gpgsign=false commit -q --no-verify -m fixture
}

# Scans a case in the same mode as `make secrets`, in this shell so a gitleaks error stops the script, then sets
# `found` to the rule of each finding, space-separated. The report is removed first, so a stale one is never read.
found=""
scan() {
  local name="$1" config_file="$2"
  rm -f "$work/$name.csv"
  "$gitleaks" git --no-banner --log-level error --redact --exit-code 0 -c "$config_file" \
    --report-format csv --report-path "$work/$name.csv" "$work/$name"
  found="$(tail -n +2 "$work/$name.csv" | cut -d, -f1 | sort | uniq -c | sed 's/^ *//' | tr '\n' ' ')"
}

# uSync item files with GUID keys, in the shape uSync writes them: Key attributes and GUID-valued JSON. The GUIDs are
# seeded from the folder's path inside the case, never the temporary directory, so every run writes the same files.
write_items() {
  local folder="$work/$1" label="$1"
  mkdir -p "$folder/DataTypes"
  for i in $(seq 1 20); do
    {
      printf '<?xml version="1.0" encoding="utf-8"?>\n'
      printf '<DataType Key="%s" Alias="Fixture picker %s" Level="1">\n' "$(guid "key $label $i")" "$i"
      printf '  <Config><![CDATA[{\n  "blocks": [\n    {\n      "contentElementTypeKey": "%s"\n    }\n  ]\n}]]></Config>\n' "$(guid "block $label $i")"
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
write_items usync/src/Fixture.Schema/uSync/Root
write_items usync/src/Fixture.Site/uSync/v17
commit_fixtures usync
scan usync "$no_allowlist"
[ -n "$found" ] || fail "the uSync fixtures raise no finding even without the allowlist, so they test nothing."
scan usync "$config"
[ -z "$found" ] || fail "uSync item GUIDs are reported as secrets: $found"

# 2. Real-looking secrets in a uSync file are still reported: on a line that also holds a uSync key, a GUID-shaped key
#    that a specific rule recognises, and a generic secret that holds a GUID but is not exactly one.
new_repo mixed
mkdir -p "$work/mixed/src/Fixture.Schema/uSync/Root/DataTypes"
{
  printf '<DataType Key="%s" Alias="Fixture" api_token="%s" aws="%s">\n' "$(guid mixed)" "$token" "$cloud_key_id"
  printf '  <Config><![CDATA[{\n  "heroku_api_key": "%s"\n}]]></Config>\n' "$(guid heroku)"
  printf '  <Secret client_secret="%s%s" />\n' "$(guid partial)" "$token"
  printf '</DataType>\n'
} >"$work/mixed/src/Fixture.Schema/uSync/Root/DataTypes/Mixed.config"
commit_fixtures mixed
scan mixed "$config"
for expected in "1 aws-access-token" "2 generic-api-key" "1 heroku-api-key"; do
  grep -qF -- "$expected " <<<"$found" || fail "expected $expected finding(s) in a uSync file, found: ${found:-none}"
done

# 3. The same GUID keys outside a uSync folder are still scanned.
new_repo outside
write_items outside/src/Fixture.Site/Config
commit_fixtures outside
scan outside "$config"
[ -n "$found" ] || fail "GUID keys outside a uSync folder are allowed; the allowlist is wider than uSync."

if [ "$failures" -gt 0 ]; then
  echo "secrets-allowlist-check: $failures check(s) failed against $config" >&2
  exit 1
fi
echo "secrets-allowlist-check: the allowlist passes generic-rule GUIDs in uSync folders only"
