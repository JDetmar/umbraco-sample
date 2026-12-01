#!/usr/bin/env bash
# ADR 0024, step 2 of the order of binding: before a deploy adds custom hostnames to the site's app, check that each one
# has the two DNS records the owner adds by hand (threat model 0002, R5). Azure checks the asuid record when a hostname
# is added, and issues a managed certificate only while the CNAME points straight at the app, so a missing or proxied
# record would fail later with a less helpful error. Stops the deploy and names every record that is missing.
# Asks a public resolver, so a record cached by the runner's resolver is not mistaken for the live one. Needs only dig.
set -euo pipefail

: "${HOSTNAMES:?}" "${CNAME_TARGET:?}" "${VERIFICATION_ID:?}"
resolver="${DNS_RESOLVER:-1.1.1.1}"
command -v dig > /dev/null || { echo "dig is not installed; it checks the DNS records before hostnames are bound" >&2; exit 1; }

missing=0
for hostname in ${HOSTNAMES}; do
  # A timeout counts as missing, so the report still names every record.
  cname="$(dig +short +time=5 +tries=2 CNAME "${hostname}" "@${resolver}" | head -n 1)" || cname=""
  if [[ "${cname%.}" != "${CNAME_TARGET}" ]]; then
    echo "missing: CNAME ${hostname} -> ${CNAME_TARGET} (found '${cname%.}'; DNS only, proxy off)" >&2
    missing=1
  fi
  txt="$(dig +short +time=5 +tries=2 TXT "asuid.${hostname}" "@${resolver}" | tr -d '"')" || txt=""
  if ! grep -qxF "${VERIFICATION_ID}" <<< "${txt}"; then
    echo "missing: TXT asuid.${hostname} = ${VERIFICATION_ID}" >&2
    missing=1
  fi
done

if [[ "${missing}" -ne 0 ]]; then
  echo "Add the records above in the DNS zone (make infra-dns-records prints them), then deploy again." >&2
  exit 1
fi
echo "the DNS records for every hostname are in place"
