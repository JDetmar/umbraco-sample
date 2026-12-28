#!/usr/bin/env bash
# Upgrade check (ES-014, ledger DEV-031): does the image under test import its schema cleanly into a database that an
# earlier image made, as every deploy does? Every other check before a merge starts from an empty database.
#   1. Starts the earlier image on an empty database and waits for its import.
#   2. Stops it and starts the image under test on the same database.
#   3. Requires that import to finish without errors and /health/schema to be Healthy, without another restart: some
#      faults, such as two properties with one sort order, are put right by the next start and would be missed after it.
# It covers one step, from the closest published image, with seed content. It does not cover a jump over several releases,
# a rollback, content volume, or values lost to a removed property (ledger DEV-005): Healthy means that the schema matches
# the files, not that every value survived.
# Usage: scripts/upgrade-check.sh <image under test> [<earlier image>]
#   The earlier image is by default the one main published for the closest earlier commit (scripts/ancestor-image.mjs).
#   Where no public image from before this change is found, the check is skipped with a warning.
# Needs: Docker or Podman (CONTAINER_RUNTIME=podman), curl, Node, and GNU coreutils timeout (scripts/pull-image.sh).
set -euo pipefail

image="${1:?usage: scripts/upgrade-check.sh <image under test> [<earlier image>]}"
earlier="${2:-}"
runtime="${CONTAINER_RUNTIME:-docker}"
start_seconds="${UPGRADE_START_SECONDS:-240}" # ES-043: the longest one start, with its import, may take
root="$(cd "$(dirname "$0")/.." && pwd)"

if ! "$runtime" image inspect "$image" > /dev/null 2>&1; then
  echo "There is no local image $image. Build it with make image first." >&2
  exit 2
fi
if [[ -z "$earlier" ]]; then
  earlier="$(cd "$root" && node scripts/ancestor-image.mjs)"
  if [[ -z "$earlier" ]]; then
    message="Upgrade check skipped: found no public image from before this change to upgrade from. If this repository has published one, make its package public."
    if [[ "${GITHUB_ACTIONS:-}" == true ]]; then echo "::warning::$message"; else echo "$message" >&2; fi
    exit 0
  fi
fi
# The pinned SQL Server image that the image job runs (ES-013).
sql_image="${SQL_IMAGE:-$(sed -n 's/^  SQL_IMAGE: //p' "$root/.github/workflows/ci.yml")}"

"$root/scripts/pull-image.sh" "$sql_image"
if ! "$runtime" image inspect "$earlier" > /dev/null 2>&1; then "$root/scripts/pull-image.sh" "$earlier"; fi

# Throwaway credentials for this run only, never stored (ES-024).
sa_password="Sa1-$(openssl rand -hex 16)"
admin_password="Ad1-$(openssl rand -hex 16)"
hmac_key="$(openssl rand -hex 64)"
if [[ "${GITHUB_ACTIONS:-}" == true ]]; then
  echo "::add-mask::$sa_password"
  echo "::add-mask::$admin_password"
  echo "::add-mask::$hmac_key"
fi

name="upgrade-check-$$"
cleanup() {
  "$runtime" rm --force --volumes "$name-earlier" "$name-tested" "$name-sql" > /dev/null 2>&1 || true
  "$runtime" network rm "$name" > /dev/null 2>&1 || true
}
trap cleanup EXIT

query() { # query <database> <statement>
  "$runtime" exec "$name-sql" /opt/mssql-tools18/bin/sqlcmd -C -S localhost -U sa -P "$sa_password" -d "$1" -b -h -1 -W -Q "SET NOCOUNT ON; $2"
}

# uSync's record of the last import at start-up, as JSON; empty before the first.
import_status() {
  query umbraco "SELECT [value] FROM umbracoKeyValue WHERE [key] = 'uSync.StartupImport.Status'" 2> /dev/null || true
}

fail() { # fail <container> <message>
  echo "FAIL $2" >&2
  echo "--- last lines of the site's log" >&2
  "$runtime" logs "$1" 2>&1 | tail -n 40 | cut -c 1-1000 >&2 || true
  exit 1
}

# Starts an image on the database and waits until it is ready and its own import has finished.
start_site() { # start_site <container> <image>
  local container="$1" before status='' ready='' address deadline
  before="$(import_status)"
  # The deployed site's settings (infra/UmbracoSample.Infra/SiteInfrastructure.cs): it upgrades its own database, and dev
  # imports the seed content with the schema at every start. Without the upgrade setting, a CMS version that migrates the
  # database would wait for a person and never import.
  "$runtime" run -d --name "$container" --network "$name" -p 127.0.0.1::8080 \
    -e "ConnectionStrings__umbracoDbDSN=Server=$name-sql;Database=umbraco;User Id=sa;Password=$sa_password;TrustServerCertificate=true" \
    -e ConnectionStrings__umbracoDbDSN_ProviderName=Microsoft.Data.SqlClient \
    -e Umbraco__CMS__Unattended__InstallUnattended=true \
    -e Umbraco__CMS__Unattended__UpgradeUnattended=true \
    -e "Umbraco__CMS__Unattended__UnattendedUserName=Upgrade Check" \
    -e Umbraco__CMS__Unattended__UnattendedUserEmail=admin@example.com \
    -e "Umbraco__CMS__Unattended__UnattendedUserPassword=$admin_password" \
    -e "Umbraco__CMS__Imaging__HMACSecretKey=$hmac_key" \
    -e Umbraco__CMS__WebRouting__UmbracoApplicationUrl=http://localhost:8080/ \
    -e uSync__Settings__ImportAtStartup=All \
    "$2" > /dev/null

  # Ready can come before the import when the CMS migrates the database first, so both are waited for. The status is this
  # start's own once it differs from the one before it.
  deadline=$((SECONDS + start_seconds))
  while ((SECONDS < deadline)); do
    if [[ "$("$runtime" inspect --format '{{.State.Running}}' "$container")" != true ]]; then
      fail "$container" "$2 stopped while it was starting."
    fi
    address="$("$runtime" port "$container" 8080/tcp 2> /dev/null | head -n 1 || true)"
    site_url="http://$address"
    ready="$(curl --silent --max-time 10 "$site_url/health/ready" || true)"
    status="$(import_status)"
    if [[ "$ready" == Healthy && "$status" != "$before" && "$status" == *'"State":"Completed"'* ]]; then
      if [[ "$status" != *'"Errors":0'[,"}"]* ]]; then fail "$container" "$2 imported with errors: $status"; fi
      return 0
    fi
    sleep 2
  done
  fail "$container" "$2 was not ready with its import finished within ${start_seconds}s (ready: '${ready:-no answer}', import: '${status:-none}')."
}

# The body of /health/schema. Asked again only when there is no answer: the import has finished, so an answer is final, and
# curl's own --retry would repeat a 503, which is what Unhealthy answers with.
schema_health() {
  local body=''
  for _ in 1 2 3; do
    body="$(curl --silent --show-error --max-time 30 "$site_url/health/schema" || true)"
    if [[ -n "$body" ]]; then break; fi
    sleep 2
  done
  echo "$body"
}

"$runtime" network create "$name" > /dev/null
"$runtime" run -d --name "$name-sql" --network "$name" -e ACCEPT_EULA=Y -e "MSSQL_SA_PASSWORD=$sa_password" "$sql_image" > /dev/null
created=false
for _ in $(seq 1 60); do
  if query master "IF DB_ID('umbraco') IS NULL CREATE DATABASE umbraco" > /dev/null 2>&1; then
    created=true
    break
  fi
  sleep 2
done
if [[ "$created" != true ]]; then fail "$name-sql" "SQL Server did not accept connections in time."; fi

echo "Making the database with $earlier"
start_site "$name-earlier" "$earlier"
answer="$(schema_health)"
if [[ "$answer" != Healthy ]]; then
  fail "$name-earlier" "the earlier image does not match its own schema on a new database ('$answer'), so there is nothing sound to upgrade."
fi
"$runtime" stop -t 30 "$name-earlier" > /dev/null

echo "Upgrading it with $image"
start_site "$name-tested" "$image"
answer="$(schema_health)"
if [[ "$answer" != Healthy ]]; then
  # The health check's log line names the items (SchemaDriftHealthCheck).
  items="$("$runtime" logs "$name-tested" 2>&1 | grep -o '[0-9]* schema item(s) [^"\\]*' | head -n 1 || true)"
  {
    echo "FAIL /health/schema is '${answer:-no answer}' after the first start on the earlier image's database: ${items:-the site log names no item}"
    echo "A deploy of this change would fail the same way. The usual cause is a new property placed between existing ones:"
    echo "put it last on its tab (docs/content-flow.md, Changing the schema)."
  } >&2
  exit 1
fi
echo "ok   the schema matches after the first start on the earlier image's database"
