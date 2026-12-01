#!/usr/bin/env bash
# ADR 0024, step 5 on a hostname's first deploy: bind the hostname to its managed certificate (SNI) once the
# certificate is issued, so HTTPS works without waiting for a second deploy. Every later deploy declares the same
# binding on the app itself, so the app's state in Pulumi converges on what this sets. Needs only az.
set -euo pipefail

: "${RESOURCE_GROUP:?}" "${APP_NAME:?}" "${ENVIRONMENT_NAME:?}" "${CUSTOM_HOSTNAME:?}" "${CERTIFICATE_ID:?}"
api="api-version=2024-03-01"

# Issuing usually takes a few minutes after the CNAME resolves to the app. Wait at most eight, to stay well inside the
# deploy job's time budget: if it is not issued by then, the next deploy finds it issued and binds it itself.
state=""
for _ in $(seq 1 48); do
  state="$(az rest --method get --url "${CERTIFICATE_ID}?${api}" --query properties.provisioningState --output tsv)"
  case "${state}" in
    Succeeded) break ;;
    Failed|Canceled) echo "managed certificate ${CERTIFICATE_ID##*/} ${state}: check the CNAME points straight at the app (DNS only, proxy off), then see docs/infra-setup.md to recreate it" >&2; exit 1 ;;
  esac
  sleep 10
done
if [[ "${state}" != Succeeded ]]; then
  echo "managed certificate ${CERTIFICATE_ID##*/} still ${state:-unknown} after eight minutes; the next deploy binds it once issued"
  exit 0
fi

bound="$(az containerapp hostname list --resource-group "${RESOURCE_GROUP}" --name "${APP_NAME}" \
  --query "[?name=='${CUSTOM_HOSTNAME}'].bindingType | [0]" --output tsv)"
if [[ "${bound}" == SniEnabled ]]; then
  echo "hostname ${CUSTOM_HOSTNAME%%.*} is already bound"
  exit 0
fi

az containerapp hostname bind --resource-group "${RESOURCE_GROUP}" --name "${APP_NAME}" --environment "${ENVIRONMENT_NAME}" \
  --hostname "${CUSTOM_HOSTNAME}" --certificate "${CERTIFICATE_ID}" --output none
echo "hostname ${CUSTOM_HOSTNAME%%.*} is bound to its managed certificate"
