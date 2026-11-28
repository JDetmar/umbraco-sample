#!/usr/bin/env bash
# Post-deployment smoke test (ES-030). Exits non-zero on the first failure so a pipeline can stop or roll back.
# Usage: scripts/smoke.sh https://site.example
set -euo pipefail

base_url="${1:?usage: smoke.sh <base-url>}"
base_url="${base_url%/}"
# ES-043: every request has a deadline; the retry budget covers a cold container start.
curl_opts=(--silent --show-error --fail --max-time 20 --retry "${SMOKE_RETRIES:-12}" --retry-delay 10 --retry-all-errors)

fetch() {
  curl "${curl_opts[@]}" "$base_url$1"
}

check_equals() {
  local path="$1" expected="$2" body
  body="$(fetch "$path")"
  if [[ "$body" != "$expected" ]]; then
    echo "FAIL $path: expected '$expected', got '$body'" >&2
    exit 1
  fi
  echo "ok   $path"
}

check_contains() {
  local path="$1" expected="$2" body
  body="$(fetch "$path")"
  if [[ "$body" != *"$expected"* ]]; then
    echo "FAIL $path: expected the page to contain '$expected'" >&2
    exit 1
  fi
  echo "ok   $path"
}

check_header_absent_text() {
  local path="$1" header="$2" forbidden="$3" headers
  headers="$(curl "${curl_opts[@]}" --dump-header - --output /dev/null "$base_url$path" | tr -d '\r')"
  if grep -i "^$header:" <<<"$headers" | grep -qi -- "$forbidden"; then
    echo "FAIL $path: header '$header' must not contain '$forbidden'" >&2
    exit 1
  fi
  echo "ok   $path $header has no $forbidden"
}

check_header() {
  local path="$1" header="$2" expected="$3" headers
  headers="$(curl "${curl_opts[@]}" --dump-header - --output /dev/null "$base_url$path" | tr -d '\r')"
  if ! grep -qi "^$header: .*$expected" <<<"$headers"; then
    echo "FAIL $path: expected header '$header' containing '$expected'" >&2
    exit 1
  fi
  echo "ok   $path $header"
}

check_equals /health/live "Healthy"
check_equals /health/ready "Healthy"
check_equals /health/schema "Healthy"
# The stylesheet built from design tokens is served.
check_contains /dist/site.css "--color-text"
# A marker from this site's own layout, so Umbraco's built-in "no content" page cannot pass.
check_contains / "${SMOKE_HOME_MARKER:-class=\"skip-link\"}"
# Security headers (TST-09, ADR 0008): the strict policy and nosniff reach visitors through the edge.
check_header / "Content-Security-Policy" "default-src 'self'"
check_header / "Content-Security-Policy" "frame-ancestors 'self'"
check_header_absent_text / "Content-Security-Policy" "unsafe-"
check_header / "X-Content-Type-Options" "nosniff"
# The back-office sign-in starts: Umbraco's authorization endpoint must answer the back-office client's own request
# with a redirect to the login page, not an OpenIddict error (such as ID2083 when the site does not see HTTPS).
check_backoffice_signin() {
  local path="/umbraco/management/api/v1/security/back-office/authorize" status
  local query="client_id=umbraco-back-office&redirect_uri=${base_url}/umbraco/oauth_complete&response_type=code&scope=offline_access&code_challenge=smoke-test-code-challenge-0123456789abcdefghij&code_challenge_method=S256"
  status="$(curl --silent --show-error --max-time 20 --retry "${SMOKE_RETRIES:-12}" --retry-delay 10 --retry-all-errors \
    --output /dev/null --write-out '%{http_code}' --get --data "$query" "$base_url$path")"
  if [[ "$status" != 302 ]]; then
    echo "FAIL back-office sign-in: authorize answered $status, expected a 302 to the login page" >&2
    exit 1
  fi
  echo "ok   back-office sign-in starts"
}
check_backoffice_signin
echo "Smoke test passed for $base_url"
