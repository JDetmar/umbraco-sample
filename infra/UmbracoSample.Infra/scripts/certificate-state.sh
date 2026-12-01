#!/usr/bin/env bash
# Prints the provisioning state of one managed certificate, or "absent" if it does not exist yet (ADR 0024). The
# Pulumi program runs it on every preview and deploy, because a program cannot read its last deployment: once the
# certificate is issued, the app declares the hostname bound to it. Any other error stops the run, so a passing
# outage can never make a deploy unbind a hostname. Needs only az.
set -euo pipefail

: "${CERTIFICATE_ID:?}"
api="api-version=2024-03-01"

if output="$(az rest --method get --url "${CERTIFICATE_ID}?${api}" --query properties.provisioningState --output tsv 2>&1)"; then
  echo "${output}"
elif grep -qiE "not ?found" <<< "${output}"; then
  echo "absent"
else
  echo "could not read managed certificate ${CERTIFICATE_ID##*/}: ${output}" >&2
  exit 1
fi
