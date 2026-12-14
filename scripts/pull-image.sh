#!/usr/bin/env bash
# Pulls one container image with a deadline on each attempt and a bounded number of attempts (ES-043, ES-044).
# A pull with no deadline has stalled on one layer until a CI job's time limit ran out, both as the image job's implicit
# pull and as the SQL Server pull that Aspire starts for the integration and e2e jobs, where it looked like a site that
# never became ready. A healthy pull takes well under a minute, so each attempt gets PULL_ATTEMPT_SECONDS (default four
# minutes), and a stalled or failed one is retried after a growing, jittered wait. Pulling is safe to repeat: layers
# already downloaded are kept, and an image named by digest is the same image on every attempt.
# Usage: scripts/pull-image.sh <image> [pull options]     e.g. scripts/pull-image.sh "${image}" --platform linux/amd64
# Two pulls of one image may run at once (a background head start and a bounded step that waits for it): the runtime
# shares the download, and each caller keeps its own deadline.
# Needs: Docker or Podman (CONTAINER_RUNTIME=podman) and GNU coreutils timeout (gtimeout on macOS with Homebrew's coreutils).
# Worst case with the defaults: about 13 minutes.
set -euo pipefail

image="${1:?usage: scripts/pull-image.sh <image> [pull options]}"
shift
runtime="${CONTAINER_RUNTIME:-docker}"
attempts="${PULL_ATTEMPTS:-3}"
attempt_seconds="${PULL_ATTEMPT_SECONDS:-240}"

timeout_cmd="$(command -v timeout || command -v gtimeout || true)"
[ -n "${timeout_cmd}" ] || { echo "scripts/pull-image.sh needs GNU coreutils timeout (gtimeout on macOS)." >&2; exit 2; }

for attempt in $(seq 1 "${attempts}"); do
  status=0
  # -k: a pull that ignores SIGTERM is killed ten seconds later.
  "${timeout_cmd}" -k 10 "${attempt_seconds}" "${runtime}" pull "$@" "${image}" || status=$?
  if [ "${status}" -eq 0 ]; then
    exit 0
  elif [ "${status}" -eq 126 ] || [ "${status}" -eq 127 ]; then
    # The runtime cannot be run at all; retrying cannot help.
    echo "${runtime} could not be run (exit ${status})." >&2
    exit "${status}"
  elif [ "${status}" -eq 124 ] || [ "${status}" -eq 137 ]; then
    echo "Pull attempt ${attempt} of ${attempts} for ${image} did not finish within ${attempt_seconds}s." >&2
  else
    echo "Pull attempt ${attempt} of ${attempts} for ${image} failed with exit ${status}." >&2
  fi
  if [ "${attempt}" -lt "${attempts}" ]; then
    sleep $(( attempt * 15 + RANDOM % 10 ))
  fi
done
echo "${image} could not be pulled in ${attempts} attempts." >&2
exit 1
