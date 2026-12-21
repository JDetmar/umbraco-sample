#!/usr/bin/env bash
# Run by the deps workflow (fabro-factory) inside the Dependabot pull request's checkout, before CI decides.
# The workflow takes this script from main, never from the pull request. It commits whatever this changes with
# [dependabot skip] and pushes it to the Dependabot branch, so Dependabot keeps rebasing the branch (ADR 0038).
# Writing a reason to "$DEPS_RUN_DIR/reason.md" hands the pull request back to the owner with that reason.
set -euo pipefail

hand_back() { printf '%s\n' "$1" > "${DEPS_RUN_DIR:?}/reason.md"; exit 0; }

# The factory's sandbox image has to carry the SDK and Node versions this repository pins. When an update moves
# either, the image is rebuilt first (fabro-factory sandbox/Dockerfile), and the owner merges the update.
sdk=$(jq -r '.sdk.version' global.json)
if ! dotnet --list-sdks | grep -q "^${sdk} "; then
  hand_back "This moves the .NET SDK to ${sdk}, which the factory's sandbox image does not have. Rebuild the image from fabro-factory sandbox/Dockerfile with this SDK, then merge this yourself."
fi
nvmrc=$(tr -d '[:space:]v' < .nvmrc)
if [ "$(node --version | tr -d 'v')" != "$nvmrc" ]; then
  hand_back "This moves Node to ${nvmrc}, which the factory's sandbox image does not have. Rebuild the image from fabro-factory sandbox/Dockerfile with this Node version, then merge this yourself."
fi

# Only NuGet, SDK and .NET tool updates can need the fix-ups below, and the two restores fill about 3 GB of the
# sandbox, so an update that touches none of those files (Docker, npm, uv, GitHub Actions) stops here. If the diff
# can't be read (a shallow checkout with no merge base), it carries on and restores as before.
nuget_files='(^|/)(Directory\.Packages\.props|Directory\.Build\.props|[^/]+\.csproj|packages\.lock\.json|global\.json|nuget\.config|dotnet-tools\.json)$'
if changed=$(git diff --name-only origin/main...HEAD 2>/dev/null) && ! grep -qE "$nuget_files" <<<"$changed"; then
  exit 0
fi

# Aspire: a policy test requires AspireCliVersion in the AppHost to equal aspire.cli in the tool manifest,
# and Dependabot updates only the manifest.
tool=$(jq -r '.tools["aspire.cli"].version' .config/dotnet-tools.json)
sed -i -E "s|<AspireCliVersion>[^<]*</AspireCliVersion>|<AspireCliVersion>${tool}</AspireCliVersion>|" \
  src/UmbracoSample.AppHost/UmbracoSample.AppHost.csproj

# NuGet lock files: Dependabot rewrites only the lock files of the projects that reference a package directly,
# and CI restores in locked mode, so every other lock file is regenerated here. Both solutions, because
# infra/Directory.Packages.props imports the root's central pins.
export CI=false
dotnet restore UmbracoSample.slnx --force-evaluate -p:RestoreLockedMode=false --verbosity quiet
dotnet restore infra/UmbracoSample.Infra.slnx --force-evaluate -p:RestoreLockedMode=false --verbosity quiet

# Only lock files and the AppHost project may change. Anything else goes back to the owner unpushed.
others=$(git status --porcelain --untracked-files=all | awk '{print $NF}' \
  | grep -vE '(^|/)packages\.lock\.json$' | grep -vxF 'src/UmbracoSample.AppHost/UmbracoSample.AppHost.csproj' || true)
if [ -n "$others" ]; then
  git checkout -- . && git clean -fdq
  hand_back "The fix-up changed files other than lock files and the AppHost project ($(echo $others)), so nothing was pushed. This one is yours."
fi
