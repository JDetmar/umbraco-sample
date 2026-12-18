#!/usr/bin/env bash
# Run by the factory before the planner starts (ADR 0035): restores the local tools and NuGet packages from the lock files.
set -euo pipefail
cd "$(dirname "$0")/.."
make restore
