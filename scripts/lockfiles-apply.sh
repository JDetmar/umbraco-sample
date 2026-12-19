#!/usr/bin/env bash
# Applies the lock-file diff that the regenerate job of .github/workflows/dependabot-lockfiles.yml produced, to the
# index of the current repository, and refuses anything but added or modified regular packages.lock.json files
# (ADR 0037). The commit job runs this file as it is in the pull request's base commit, never the pull request's copy.
# Usage: scripts/lockfiles-apply.sh <patch>
set -euo pipefail

patch="${1:?usage: lockfiles-apply.sh <patch>}"

refuse() {
  echo "::error::lockfiles-apply: $1" >&2
  git reset --quiet --hard
  exit 1
}

# A rename, copy, deletion or mode change names a second path or a file type that the path check below would not see,
# and a binary patch is never a lock file. Each header starts a line; diff content lines start with +, - or a space.
if grep -Eq '^((rename|copy) (from|to) |(dis)?similarity index |deleted file mode |(old|new) mode |GIT binary patch|Binary files )' "$patch"; then
  refuse "the diff renames, copies, deletes or changes the mode of a file, or is binary"
fi

git apply --index -- "$patch"

changes="$(git diff --cached --no-renames --name-status)"
[ -n "$changes" ] || refuse "the diff changes nothing"
while IFS=$'\t' read -r status path; do
  [[ "$status" == A || "$status" == M ]] || refuse "the diff does not only add or modify files: $status $path"
  [[ "$path" =~ (^|/)packages\.lock\.json$ ]] || refuse "the diff touches a file that is not a packages.lock.json: $path"
done <<< "$changes"

# A new file must be a regular, non-executable file: not a symbolic link (120000) or an executable (100755).
while IFS= read -r line; do
  [[ -z "$line" || "$line" == " create mode 100644 "* ]] || refuse "the diff creates a file that is not a regular file: $line"
done <<< "$(git diff --cached --summary)"

git diff --cached --stat
