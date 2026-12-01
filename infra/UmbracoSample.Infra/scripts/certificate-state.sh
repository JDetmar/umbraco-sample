#!/usr/bin/env bash
# Prints the provisioning state and subject of one managed certificate, tab-separated, or "absent" if it does not
# exist yet (ADR 0024). The Pulumi program runs it on every preview and deploy, because a program cannot read its last
# deployment: once the certificate is issued for the configured hostname, the app declares the hostname bound to it.
# Only a 404 for the certificate itself counts as absent; any other error or unexpected output stops the run, so a
# warning, an outage or the wrong subscription can never make a deploy unbind a hostname. Needs only az.
set -uo pipefail

: "${CERTIFICATE_ID:?}"
api="api-version=2024-03-01"
errors="$(mktemp)"
trap 'rm -f "${errors}"' EXIT

if output="$(az rest --method get --url "${CERTIFICATE_ID}?${api}" \
  --query "[properties.provisioningState, properties.subjectName]" --output tsv 2> "${errors}")"; then
  state="$(head -n 1 <<< "${output}")"
  subject="$(sed -n 2p <<< "${output}")"
  if [[ "${state}" =~ ^(Succeeded|Pending|Failed|Canceled|DeleteFailed)$ && "${subject}" =~ ^[a-z0-9.-]+$ ]]; then
    printf '%s\t%s\n' "${state}" "${subject}"
    exit 0
  fi
  echo "unexpected answer for managed certificate ${CERTIFICATE_ID##*/}" >&2
  exit 1
elif grep -q "ResourceNotFound" "${errors}"; then
  echo "absent"
  exit 0
fi
echo "could not read managed certificate ${CERTIFICATE_ID##*/}:" >&2
cat "${errors}" >&2
exit 1
