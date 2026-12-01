#!/usr/bin/env bash
# Per-site smoke test for the multi-site host (ADR 0024, ES-030): each site answers on its own *.localhost hostname with
# its own home page, its own page-not-found page and its own content security policy. Run after scripts/smoke.sh, which
# checks what every host shares, against a container started with Site:Hostnames site-a.localhost and site-b.localhost.
# curl resolves *.localhost to this machine itself, so no DNS or hosts file is needed.
# Usage: scripts/smoke-sites.sh <port>
set -euo pipefail

port="${1:?usage: smoke-sites.sh <port>}"
# ES-043: every request has a deadline. The site is already up (scripts/smoke.sh waited for it), so retries are few.
curl_opts=(--silent --show-error --max-time 20 --retry 6 --retry-delay 5 --retry-all-errors)

# The seed content's titles (scripts/multisite-content.mjs); each must appear only on its own site. Works with the
# bash 3.2 that macOS ships, so no associative arrays.
title() {
  case "$1" in
    site-a) echo "Example Garden Society" ;;
    site-b) echo "Sample Cycling Club" ;;
  esac
}
# The one allowlist entry scoped to a site (src/UmbracoSample.MultiSite/Security/ThirdPartyAllowlist.cs): site-a only.
frame_origin="https://maps.example.org"

fail() {
  echo "FAIL $*" >&2
  exit 1
}

for site in site-a site-b; do
  base="http://${site}.localhost:${port}"
  other="site-a"
  [[ "$site" == site-a ]] && other="site-b"

  home="$(curl "${curl_opts[@]}" --fail "$base/")" || fail "$site /: no answer"
  [[ "$home" == *"$(title "$site")"* ]] || fail "$site /: expected its own title '$(title "$site")'"
  [[ "$home" != *"$(title "$other")"* ]] || fail "$site /: shows the other site's title '$(title "$other")'"
  echo "ok   $site / is its own home page"

  response="$(curl "${curl_opts[@]}" --write-out '\n%{http_code}' "$base/smoke-test-page-that-does-not-exist/")" \
    || fail "$site not-found: no answer"
  status="${response##*$'\n'}"
  [[ "$status" == 404 && "$response" == *"Page not found"* && "$response" == *"$(title "$site")"* \
    && "$response" != *"$(title "$other")"* ]] \
    || fail "$site not-found: expected a 404 with its own page-not-found page and nothing of the other site's, got $status"
  echo "ok   $site has its own page-not-found page"

  policy="$(curl "${curl_opts[@]}" --fail --dump-header - --output /dev/null "$base/" | tr -d '\r' | grep -i '^content-security-policy:' || true)"
  [[ -n "$policy" ]] || fail "$site /: no content security policy"
  if [[ "$site" == site-a ]]; then
    [[ "$policy" == *"$frame_origin"* ]] || fail "$site /: its policy lacks its own frame origin"
  else
    [[ "$policy" != *"$frame_origin"* ]] || fail "$site /: its policy carries another site's frame origin"
  fi
  echo "ok   $site has its own content security policy"
done

status="$(curl "${curl_opts[@]}" --output /dev/null --write-out '%{http_code}' "http://unknown.localhost:${port}/")" || fail "unknown host: no answer"
[[ "$status" == 400 ]] || fail "unknown host: expected 400, got $status"
echo "ok   an unknown host is refused"

echo "Per-site smoke test passed"
