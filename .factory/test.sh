#!/usr/bin/env bash
# The factory's proof of done (ADR 0035): the same fast check that CLAUDE.md requires before handoff (ES-053).
# Integration, image and e2e tests need Docker, so they run in GitHub Actions CI on the pull request, not in the sandbox.
set -euo pipefail
cd "$(dirname "$0")/.."
make validate
