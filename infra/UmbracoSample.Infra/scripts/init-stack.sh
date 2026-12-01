#!/usr/bin/env bash
# Creates a second dev stack of this project for another host (ADR 0020, ADR 0024):
#   make infra-stack-init STACK=sites-dev
# The stack's slug is the name before "-dev", so sites-dev gets the slug "sites" and its own resource group, network,
# environment, database, vault, storage, telemetry and budget. The owner's shared settings are copied from the dev stack
# as config secrets, and the admin password and imaging key are generated, so nothing is typed by hand. It creates the
# stack in Pulumi Cloud and writes Pulumi.<stack>.yaml for review and commit; it never runs `up`, which needs the
# owner's go (ADR 0024). Needs a Pulumi Cloud sign-in that can decrypt the dev stack, and openssl.
set -euo pipefail

stack="${1:?usage: init-stack.sh <name>-dev}"
[[ "${stack}" =~ ^[a-z][a-z0-9-]{1,14}[a-z0-9]-dev$ ]] || { echo "only another dev stack, named <slug>-dev, is created this way" >&2; exit 1; }
slug="${stack%-dev}"
# The default slug is the existing dev stack's, and a double hyphen breaks the slug rule (SiteSettings.Validate).
[[ "${slug}" != umbraco-sample && "${slug}" != *--* ]] || { echo "slug ${slug} is taken by the dev stack or not a valid slug" >&2; exit 1; }
cd "$(dirname "$0")/.."
[[ ! -e "Pulumi.${stack}.yaml" ]] || { echo "Pulumi.${stack}.yaml already exists; this creates a stack only once" >&2; exit 1; }

pulumi stack init "${stack}" --non-interactive
trap 'echo "stopped before ${stack} was fully configured; remove it with: pulumi stack rm ${stack} --yes (from infra/UmbracoSample.Infra), then run this again" >&2' ERR
set_plain() { pulumi config set --stack "${stack}" "$1" "$2"; }
# Values go through standard input, never the command line, so they do not show in the process list.
set_secret() { printf '%s' "$2" | pulumi config set --stack "${stack}" --secret "$1"; }

set_plain azure-native:location "$(pulumi config get azure-native:location --stack dev)"
set_plain umbraco-sample:environment dev
set_plain umbraco-sample:siteSlug "${slug}"
set_plain umbraco-sample:minReplicas 0
set_plain umbraco-sample:monthlyBudget 10
set_plain umbraco-sample:enableEdge false
set_plain umbraco-sample:uptimeTest false
set_plain umbraco-sample:mapStub false

for key in budgetContactEmail adminEmail sqlAdminGroupName sqlAdminGroupObjectId; do
  set_secret "umbraco-sample:${key}" "$(pulumi config get "umbraco-sample:${key}" --stack dev)"
done

# Umbraco's default password rules want at least ten characters; the suffix guarantees every character class.
set_secret umbraco-sample:umbracoAdminPassword "$(openssl rand -base64 30 | tr -d '/+=\n')Aa1!"
set_secret umbraco-sample:imagingHmacKey "$(openssl rand -hex 64)"

echo "Created stack ${stack} (slug ${slug}). Review and commit Pulumi.${stack}.yaml: its secrets are encrypted."
echo "Next: set its hostnames (pulumi config set --secret hostnames <a,b> --stack ${stack}). CD deploys it only after"
echo "the owner names it in the CLAUDE.md delegation envelope and ADR 0013, and gives the go for its first up (ADR 0024)."
