#!/usr/bin/env bash
# Run by the factory before the planner starts (ADR 0035, ADR 0040): restores the local tools and NuGet packages from the
# lock files, and starts the sandbox's own Docker so that the run can use the Docker suites and regenerate baselines.
set -euo pipefail
cd "$(dirname "$0")/.."
make restore
sudo start-docker
# `make run` and `make schema` need an admin password. This one is random and goes no further than the sandbox.
dotnet user-secrets --project src/UmbracoSample.AppHost set "Parameters:umbraco-admin-password" "Ad1-$(openssl rand -hex 16)" >/dev/null
