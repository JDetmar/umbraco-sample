#!/usr/bin/env bash
# The factory's proof of done (ADR 0035): the same fast check that CLAUDE.md requires before handoff (ES-053).
# The Docker suites stay required checks in GitHub Actions CI; a run can also use them in the sandbox (ADR 0040).
set -euo pipefail
cd "$(dirname "$0")/.."
make validate
