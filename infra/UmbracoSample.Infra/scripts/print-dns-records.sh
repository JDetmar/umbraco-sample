#!/usr/bin/env bash
# Prints the DNS records to add by hand for a stack's custom hostnames (ADR 0024; threat model 0002, R5):
#   make infra-dns-records STACK=dev
# Reads the hostnames from the stack's config secret and the values from its last deployment, so it needs a Pulumi
# Cloud sign-in that can decrypt the stack. Run it from the repository root or this folder; it changes nothing.
set -euo pipefail

stack="${1:?usage: print-dns-records.sh <stack>}"
cd "$(dirname "$0")/.."

# A missing key and a failed sign-in or decryption are told apart, so an error is never reported as "no hostnames".
config="$(pulumi config --stack "${stack}" --json)"
if ! grep -q '"umbraco-sample:hostnames"' <<< "${config}"; then
  echo "stack ${stack} has no hostnames. Set them first, for example:" >&2
  echo "  pulumi config set --secret hostnames www.sample.example.org --stack ${stack}   (comma-separated)" >&2
  exit 1
fi
hostnames="$(pulumi config get hostnames --stack "${stack}")"

site_url="$(pulumi stack output siteUrl --stack "${stack}" 2> /dev/null || true)"
verification_id="$(pulumi stack output customDomainVerificationId --stack "${stack}" 2> /dev/null || true)"
if [[ -z "${site_url}" || -z "${verification_id}" ]]; then
  echo "stack ${stack} has not been deployed with this version of the infrastructure yet, so the app's address and" >&2
  echo "verification ID are not known. Deploy it once (CD does on merge), then run this again. A deploy that stops on" >&2
  echo "missing records also names the exact records in its error." >&2
  exit 1
fi
target="${site_url#https://}"

printf 'Add these records in the zone that holds each hostname. In Cloudflare, set the CNAMEs to "DNS only" (grey cloud):\n'
printf 'the proxy blocks the managed certificate and would put a shared cache in front of the sites (ADR 0024).\n\n'
printf '%-6s %-48s %-64s %s\n' Type Name Value Proxy
IFS=',' read -r -a names <<< "${hostnames}"
for hostname in "${names[@]}"; do
  hostname="$(tr -d '[:space:]' <<< "${hostname}")"
  [[ -n "${hostname}" ]] || continue
  printf '%-6s %-48s %-64s %s\n' CNAME "${hostname}" "${target}" "DNS only (grey cloud)"
  printf '%-6s %-48s %-64s %s\n' TXT "asuid.${hostname}" "${verification_id}" "n/a"
done
printf '\nThe names are fully qualified; Cloudflare shows them relative to the zone. Then deploy: the deploy checks the\n'
printf 'records, adds each hostname, issues its certificate and binds it. The records stay valid unless the Container Apps\n'
printf 'environment is recreated. When a hostname is retired, remove both records by hand (R5).\n'
