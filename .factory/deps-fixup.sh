#!/usr/bin/env bash
# Run by the deps workflow inside the Dependabot pull request's checkout, before CI decides.
# The workflow commits whatever this changes with [dependabot skip] and pushes it to the Dependabot branch.
# Lock files are not handled here: the dependabot-lockfiles workflow (pull request 200) regenerates them.
set -euo pipefail

# Aspire: a policy test requires AspireCliVersion in the AppHost to equal aspire.cli in the tool manifest,
# and Dependabot updates only the manifest.
tool=$(jq -r '.tools["aspire.cli"].version' .config/dotnet-tools.json)
sed -i -E "s|<AspireCliVersion>[^<]*</AspireCliVersion>|<AspireCliVersion>${tool}</AspireCliVersion>|" \
  src/UmbracoSample.AppHost/UmbracoSample.AppHost.csproj
