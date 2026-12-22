#!/usr/bin/env bash
# Runs the steps of make validate or make test in order, every one of them, then lists each as passed, failed or not
# run, and exits non-zero if any did not pass (ES-034, ES-053).
#
#   scripts/run-steps.sh [--dry-run] <name> <command> <step>[:<need>[,<need>]]...
#
# Each step runs in the foreground as "<command> <step>". A step with needs runs only if every step it needs passed;
# otherwise it is reported as not run, with the reason, and never started, so it cannot test an old build. Every other
# step always runs, whatever failed before it. <name> only labels the summary lines, "<name>: <step>: <status>".
#
# Exit status: 0 if every step passed, 1 if any failed or did not run, 2 for a usage error, 130 after Ctrl-C.
# Ctrl-C reaches the running step from the terminal as before; the trap below then stops the run when that step returns,
# so no later step starts. This script does not signal, track or time out any process.
#
# --dry-run is passed under make -n: each step is still invoked, as "<command> -n <step>", so its sub-make only prints
# its commands even when a command-line MAKEFLAGS= has dropped -n from what it inherits, and a step that succeeds is
# reported as listed, never as passed.
#
# Bash 3.2 only (the version macOS ships): no associative arrays, mapfile, wait -n or case conversion, and no expansion
# of an array that can be empty. No -e: a failing step must not end the run.
set -u

usage() {
  echo "usage: scripts/run-steps.sh [--dry-run] <name> <command> <step>[:<need>[,<need>]]..." >&2
  exit 2
}

dry_run=false
if [ "${1:-}" = --dry-run ]; then
  dry_run=true
  shift
fi
[ $# -ge 3 ] || usage
name=$1
command=$2
shift 2
[ -n "$name" ] && [ -n "$command" ] || usage

success=passed
dry_flag=""
if $dry_run; then
  success=listed
  dry_flag=-n
fi

# Each step's status, as " <step>=<status> ...", looked up with case (no associative arrays in bash 3.2).
statuses=" "
# The summary lines, in step order.
summary=""
# The steps that did not pass, space-separated.
not_passed=""
count=0

status_of() {
  case "$statuses" in
    *" $1="*)
      local rest=${statuses#*" $1="}
      echo "${rest%% *}"
      ;;
    *) echo "" ;;
  esac
}

trap 'exit 130' INT

for spec in "$@"; do
  step=${spec%%:*}
  needs=""
  case "$spec" in
    *:*) needs=${spec#*:} ;;
  esac
  [ -n "$step" ] || usage
  count=$((count + 1))

  reason=""
  if [ -n "$needs" ]; then
    for need in ${needs//,/ }; do
      need_status=$(status_of "$need")
      if [ "$need_status" != "$success" ]; then
        if [ "$need_status" = failed ]; then
          reason="$need failed"
        else
          reason="$need not run"
        fi
        break
      fi
    done
  fi

  if [ -n "$reason" ]; then
    statuses="$statuses$step=not-run "
    summary="$summary$name: $step: not run ($reason)
"
    not_passed="$not_passed $step"
    continue
  fi

  # $dry_flag unquoted on purpose: empty, it adds no argument (an empty array cannot be expanded under set -u in 3.2).
  if "$command" $dry_flag "$step"; then
    statuses="$statuses$step=$success "
    summary="$summary$name: $step: $success
"
  else
    statuses="$statuses$step=failed "
    summary="$summary$name: $step: failed
"
    not_passed="$not_passed $step"
  fi
done

echo
printf '%s' "$summary"
if [ -n "$not_passed" ]; then
  echo "$name: did not pass:$not_passed"
  exit 1
fi
if $dry_run; then
  echo "$name: dry run, $count steps listed, none run"
else
  echo "$name: every step passed"
fi
exit 0
