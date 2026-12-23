#!/usr/bin/env bash
# Runs inside the sandbox as the non-root user: the whole Aspire stack, baselines, e2e and integration tests.
set -uo pipefail
t0=$SECONDS; step() { local n=$1; shift; local s=$SECONDS; echo "::: $n"; "$@"; local r=$?; echo "RESULT $n exit=$r seconds=$((SECONDS-s))"; return $r; }
quiet() { "$@" > /tmp/step.log 2>&1 || { local r=$?; tail -n 60 /tmp/step.log; return $r; }; }
step start-docker sudo /usr/local/bin/start-docker || exit 1
docker info 2>/dev/null | grep -iE 'storage|cgroup|kernel|server version'
sql=$(sed -n 's/^ *SQL_IMAGE: *//p' .github/workflows/ci.yml); pw=$(sed -n 's/^FROM //p' e2e/Dockerfile | head -n 1)
step pull-sql docker pull -q "$sql"; step pull-playwright docker pull -q "$pw"
step frontend quiet make frontend; step restore quiet make restore
export CI=true
start_stack() {
  ASPIRE_ALLOW_UNSECURED_TRANSPORT=true env "Parameters__umbraco-admin-password=Ad1-$(openssl rand -hex 16)" setsid nohup dotnet run --project src/UmbracoSample.AppHost --launch-profile http >/tmp/apphost.log 2>&1 &
  local d=$((SECONDS+480)); while ((SECONDS<d)); do
    curl -sf --max-time 5 http://localhost:43835/health/ready >/dev/null && curl -sf --max-time 10 http://localhost:43835/fixture-maximal/ >/dev/null && curl -sf --max-time 10 -H 'Host: site-b.localhost' http://localhost:43836/ >/dev/null && return 0; sleep 3; done
  tail -n 60 /tmp/apphost.log; docker ps -a; return 1; }
step start-stack start_stack
step update-baselines make e2e-update-snapshots; echo "changed baselines:"; git status --short e2e | head
step e2e make e2e
pkill -INT -f UmbracoSample.AppHost; sleep 15; pkill -f UmbracoSample; docker ps -q | xargs -r docker stop >/dev/null
step build quiet make build
step integration make test-integration
echo "RESULT total seconds=$((SECONDS-t0))"
