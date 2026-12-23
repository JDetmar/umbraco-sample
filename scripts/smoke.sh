#!/usr/bin/env bash
# Post-deployment smoke test (ES-030). Exits non-zero on the first failure so a pipeline can stop or roll back.
# Usage: scripts/smoke.sh https://site.example
set -euo pipefail

base_url="${1:?usage: smoke.sh <base-url>}"
base_url="${base_url%/}"
# ES-043: every request has a deadline; the retry budget covers a cold container start.
curl_opts=(--silent --show-error --fail --max-time 20 --retry "${SMOKE_RETRIES:-12}" --retry-delay 10 --retry-all-errors)
# The same without --fail, for a check that must see a 4xx answer to report it.
curl_any_status_opts=(--silent --show-error --max-time 20 --retry "${SMOKE_RETRIES:-12}" --retry-delay 10 --retry-all-errors)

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

# Response compression (StaticAssetCompression): the stylesheet arrives compressed, a page never does (BREACH). Checked
# through the deployed ingress, and later the edge, because either could compress on its own.
content_encoding() {
  curl "${curl_opts[@]}" --header "Accept-Encoding: br, gzip" --dump-header - --output /dev/null "$base_url$1" \
    | tr -d '\r' | grep -i '^content-encoding:' || true
}

check_compressed() {
  if [[ "$(content_encoding "$1")" != *[Cc]ontent-[Ee]ncoding:\ * ]]; then
    echo "FAIL $1: expected a compressed response" >&2
    exit 1
  fi
  echo "ok   $1 is compressed"
}

check_not_compressed() {
  local encoding
  encoding="$(content_encoding "$1")"
  if [[ -n "$encoding" ]]; then
    echo "FAIL $1: a page must never be compressed (BREACH), got '$encoding'" >&2
    exit 1
  fi
  echo "ok   $1 is not compressed"
}

check_equals /health/live "Healthy"
check_equals /health/ready "Healthy"
check_equals /health/schema "Healthy"
# The stylesheet built from design tokens is served: the one the home page links, which is its site's theme
# (docs/themes.md), so this script never names a theme bundle itself.
stylesheet="$(fetch / | { grep -o '<link rel="stylesheet" href="[^"]*"' || true; } | head -n 1 | sed 's/.*href="//; s/"$//; s/&amp;/\&/g')"
if [[ -z "$stylesheet" ]]; then
  echo "FAIL /: no stylesheet link" >&2
  exit 1
fi
check_contains "$stylesheet" "--color-text"
# The tab icon the home page links is its theme's SVG, and /favicon.ico sends a client that asks for it without reading the
# page to the same icon (docs/themes.md, "The tab icon"), so no browser logs a missing favicon.
icon="$(fetch / | { grep -o '<link rel="icon" type="image/svg+xml" href="[^"]*"' || true; } | head -n 1 | sed 's/.*href="//; s/"$//; s/&amp;/\&/g')"
if [[ "$icon" != /dist/icon-*.svg* ]]; then
  echo "FAIL /: no tab icon link, or not a theme icon: '$icon'" >&2
  exit 1
fi
icon_type="$(curl "${curl_opts[@]}" --output /dev/null --write-out '%{content_type}' "$base_url$icon")"
if [[ "$icon_type" != image/svg+xml* ]]; then
  echo "FAIL $icon: expected an SVG image, got '$icon_type'" >&2
  exit 1
fi
echo "ok   $icon"
favicon="$(curl "${curl_any_status_opts[@]}" --output /dev/null --write-out '%{http_code} %header{location}' "$base_url/favicon.ico")"
if [[ "$favicon" != "302 $icon" && "$favicon" != "302 $base_url$icon" ]]; then
  echo "FAIL /favicon.ico: expected a 302 to $icon, got '$favicon'" >&2
  exit 1
fi
echo "ok   /favicon.ico redirects to the tab icon"
# Where the home page shows a seeded sample image (dev, ADR 0013), it is served: the seeder wrote the current version's
# file (docs/seed-media.md). Without the sample content (the image smoke test in CI) there is none, and nothing to check.
sample_image="$(fetch / | { grep -o 'src="/media/sample/[^"]*\.png' || true; } | head -n 1 | sed 's/^src="//')"
if [[ -n "$sample_image" ]]; then
  if [[ "$(curl "${curl_any_status_opts[@]}" --output /dev/null --write-out '%{http_code}' "$base_url$sample_image")" != 200 ]]; then
    echo "FAIL $sample_image: the home page's sample image is not served" >&2
    exit 1
  fi
  echo "ok   $sample_image"
  # The seed video beside it is served in the part a browser asks for, as video, and for this site alone to embed (ADR
  # 0039). On dev this is the only check of Blob storage; the integration tests see the local disk.
  sample_video="${sample_image%/*}/background.mp4"
  video_answer() {
    curl "${curl_any_status_opts[@]}" --header "Range: $1" --output /dev/null \
      --write-out '%{http_code} %{size_download} %{content_type} %header{x-content-type-options} %header{cross-origin-resource-policy} %header{content-range}' \
      "$base_url$sample_video"
  }
  one_range="$(video_answer 'bytes=0-1023')" || { echo "FAIL $sample_video: no answer" >&2; exit 1; }
  if [[ ! "$one_range" =~ ^"206 1024 video/mp4 nosniff same-site bytes 0-1023/"([0-9]+)$ ]]; then
    echo "FAIL $sample_video: expected 1024 bytes of video/mp4 as a 206 with nosniff and same-site, got '$one_range'" >&2
    exit 1
  fi
  video_size="${BASH_REMATCH[1]}"
  # Several ranges in one request may be answered in parts or with the whole file, but overlapping ones never multiply
  # what is sent (threat model 0003, V4). 2 KB is ample for the headers between parts.
  several_ranges="$(video_answer 'bytes=0-,0-,0-,0-')" || { echo "FAIL $sample_video: no answer" >&2; exit 1; }
  read -r several_status several_size _ <<<"$several_ranges"
  if [[ "$several_status" != 20[06] && "$several_status" != 416 ]] || (( several_size > video_size + 2048 )); then
    echo "FAIL $sample_video: four overlapping ranges of a $video_size-byte file got '$several_ranges'" >&2
    exit 1
  fi
  echo "ok   $sample_video is served by range"
else
  echo "skip no sample image on the home page, so no sample video either"
fi
# The first-party module that enhances the navigation is served.
check_contains /dist/site.js "aria-expanded"
# A marker from this site's own layout, so Umbraco's built-in "no content" page cannot pass.
check_contains / "${SMOKE_HOME_MARKER:-class=\"skip-link\"}"
# Security headers (TST-09, ADR 0008): the strict policy and nosniff reach visitors through the edge.
check_header / "Content-Security-Policy" "default-src 'self'"
check_header / "Content-Security-Policy" "frame-ancestors 'self'"
check_header_absent_text / "Content-Security-Policy" "unsafe-"
check_header / "X-Content-Type-Options" "nosniff"
check_compressed "$stylesheet"
check_not_compressed /
# The back-office sign-in starts: Umbraco's authorization endpoint must answer the back-office client's own request
# with a redirect to the login page, not an OpenIddict error (such as ID2083 when the site does not see HTTPS).
check_backoffice_signin() {
  local path="/umbraco/management/api/v1/security/back-office/authorize" origin="$base_url" query response status location
  local -a forwarded=()
  # A container smoke test (CI) reaches the site over plain HTTP with no proxy in front; it plays the ingress's part by
  # sending the scheme the ingress would. Against a deployed https URL nothing is added, so the real ingress is tested.
  if [[ "$base_url" == http://* ]]; then
    forwarded=(--header "X-Forwarded-Proto: https")
    origin="https://${base_url#http://}"
  fi
  query="client_id=umbraco-back-office&redirect_uri=${origin}/umbraco/oauth_complete&response_type=code&scope=offline_access&code_challenge=smoke-test-code-challenge-0123456789abcdefghij&code_challenge_method=S256"
  response="$(curl "${curl_any_status_opts[@]}" "${forwarded[@]}" --output /dev/null --write-out '%{http_code} %header{location}' \
    --get --data "$query" "$base_url$path")" || { echo "FAIL back-office sign-in: no answer from $base_url$path" >&2; exit 1; }
  status="${response%% *}"
  location="${response#* }"
  # OpenIddict reports most errors as a redirect back to redirect_uri with error=, so only a redirect to the login page
  # passes; an absolute one must stay on https.
  if [[ "$status" != 302 || "$location" != *"/umbraco/login"* || "$location" == *"error="* \
    || ( "$location" == *://* && "$location" != https://* ) ]]; then
    echo "FAIL back-office sign-in: authorize answered $status to '$location', expected a 302 to the https login page" >&2
    exit 1
  fi
  echo "ok   back-office sign-in starts"
}
# The governance list (ADR 0033) answers an anonymous request, a browser's included, with a 401 and nothing else: no
# redirect to the sign-in page and no page data.
check_governance_list_refuses_anonymous() {
  local path="/umbraco/governance/pages.csv" response
  response="$(curl "${curl_any_status_opts[@]}" --header "Accept: text/html" --output /dev/null \
    --write-out '%{http_code} %{size_download} %header{location}' "$base_url$path")" \
    || { echo "FAIL $path: no answer" >&2; exit 1; }
  if [[ "$response" != "401 0 " ]]; then
    echo "FAIL $path: expected an empty 401 with no redirect for an anonymous request, got '$response' (status, bytes, location)" >&2
    exit 1
  fi
  echo "ok   $path refuses an anonymous request"
}
# An unknown address gets the site's own not-found page with a 404, not Umbraco's unstyled built-in page (DEV-012).
check_not_found() {
  local path="/smoke-test-page-that-does-not-exist/" status body
  body="$(curl "${curl_any_status_opts[@]}" --write-out '\n%{http_code}' "$base_url$path")" \
    || { echo "FAIL $path: no answer" >&2; exit 1; }
  status="${body##*$'\n'}"
  if [[ "$status" != 404 || "$body" != *'class="skip-link"'* ]]; then
    echo "FAIL $path: expected a 404 with the site's own not-found page, got $status" >&2
    exit 1
  fi
  echo "ok   $path is the site's not-found page"
}
# Where the lead form is on (dev, ADR 0022), one synthetic lead goes from the seeded Contact page through the site to
# the MAP stub and must get the thank-you. That proves the stub's internal address, TLS and API key, which rendering
# alone would not. The stub scales to zero and a cold start can outlast the site's 10-second MAP budget (accepted by
# the owner, ADR 0022), so up to 3 attempts 45 s apart: the most the runner's 3 posts per 10 minutes allow, if it has posted nothing else
# in the last 10 minutes (a manual rerun soon after a failed run gets 429s).
hidden_field() {
  python3 -c 'import html,re,sys
m=re.search(r"<input[^>]*name=\"" + re.escape(sys.argv[1]) + r"\"[^>]*value=\"([^\"]*)\"", sys.stdin.read())
print(html.unescape(m.group(1)) if m else "")' "$1"
}
post_lead_once() {
  local jar page token av route
  jar="$(mktemp)"
  page="$(curl "${curl_opts[@]}" --cookie-jar "$jar" "$base_url/contact/")" || { rm -f "$jar"; return 1; }
  token="$(hidden_field RenderToken <<<"$page")"
  av="$(hidden_field __RequestVerificationToken <<<"$page")"
  route="$(hidden_field ufprt <<<"$page")"
  if [[ -z "$token" || -z "$av" || -z "$route" ]]; then
    rm -f "$jar"
    echo "FAIL /contact/: the lead form did not render" >&2
    exit 1
  fi
  sleep 4 # the site refuses a post sooner than 3 s after the render
  local response status result
  response="$(curl --silent --show-error --max-time 30 --write-out '\n%{http_code}' --cookie "$jar" "$base_url/contact/" \
    --data-urlencode "RenderToken=$token" --data-urlencode "__RequestVerificationToken=$av" --data-urlencode "ufprt=$route" \
    --data-urlencode "ConsentVersion=2026-11" --data-urlencode "Name=Smoke Test" --data-urlencode "Email=smoke@example.invalid" \
    --data-urlencode "Message=Post-deployment smoke test (synthetic).")" || response=$'\n000'
  rm -f "$jar"
  status="${response##*$'\n'}"
  if [[ "$response" == *'class="c-form__thanks"'* ]]; then
    return 0
  fi
  # Say why without printing any form value: the result element's class, or none.
  result="$(grep -o 'class="c-form__\(notice\|summary\)"' <<<"$response" | head -1 || true)"
  echo "     /contact/ attempt: no thank-you (HTTP $status, ${result:-no result element})" >&2
  return 1
}
check_lead_form() {
  if post_lead_once || { sleep 45; post_lead_once; } || { sleep 45; post_lead_once; }; then
    echo "ok   /contact/ sends a lead to the MAP stub"
  else
    echo "FAIL /contact/: a lead did not reach the MAP stub" >&2
    exit 1
  fi
}
# A multi-site host serves its sites only on their own hostnames, so its platform address has no site and no site
# not-found page; scripts/smoke-sites.sh checks each site's own instead (SMOKE_OWN_NOT_FOUND=false, ADR 0024).
if [[ "${SMOKE_OWN_NOT_FOUND:-true}" == true ]]; then
  check_not_found
else
  echo "skip the not-found page: this address is not one of the host's sites"
fi
check_backoffice_signin
check_governance_list_refuses_anonymous
if [[ "${SMOKE_LEAD_FORM:-false}" == true ]]; then
  check_lead_form
fi
echo "Smoke test passed for $base_url"
