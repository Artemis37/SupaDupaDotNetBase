#!/usr/bin/env bash
# Creates the SupaDupa databases when they're missing, then applies each Liquibase changelog:
#   identity/changelog.yaml      -> $IDENTITY_DB
#   manufacturer/changelog.yaml  -> $MANUFACTURER_DB
#   agency/changelog.yaml        -> every database in $AGENCY_SHARD_DBS
#
# Settings (environment variables):
#   DB_HOST (sqlserver)  DB_PORT (1433)  DB_USER (sa)  DB_PASSWORD (required)
#   IDENTITY_DB (SupaDupaIdentity)  MANUFACTURER_DB (SupaDupaManufacturer)
#   AGENCY_SHARD_DBS ("SupaDupaAgencyShard1 SupaDupaAgencyShard2")
#   CREATE_DATABASES (true)  LIQUIBASE_COMMAND (update; e.g. "status --verbose" or "update-sql" to preview)
set -euo pipefail

DB_HOST="${DB_HOST:-sqlserver}"
DB_PORT="${DB_PORT:-1433}"
: "${DB_PASSWORD:?DB_PASSWORD is required}"
IDENTITY_DB="${IDENTITY_DB:-SupaDupaIdentity}"
MANUFACTURER_DB="${MANUFACTURER_DB:-SupaDupaManufacturer}"
AGENCY_SHARD_DBS="${AGENCY_SHARD_DBS:-SupaDupaAgencyShard1 SupaDupaAgencyShard2}"
CREATE_DATABASES="${CREATE_DATABASES:-true}"
LIQUIBASE_COMMAND="${LIQUIBASE_COMMAND:-update}"

# Changeset identity includes the changelog path, so always resolve changelogs relative to this folder.
CHANGELOG_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"

export LIQUIBASE_COMMAND_USERNAME="${DB_USER:-sa}"
export LIQUIBASE_COMMAND_PASSWORD="$DB_PASSWORD"
export LIQUIBASE_SHOW_BANNER=false

jdbc_url() {
  echo "jdbc:sqlserver://${DB_HOST}:${DB_PORT};databaseName=$1;encrypt=true;trustServerCertificate=true"
}

create_database() {
  echo "==> Ensuring database $1 exists"
  liquibase execute-sql --url="$(jdbc_url master)" \
    --sql="IF DB_ID(N'$1') IS NULL CREATE DATABASE [$1]"
}

apply_changelog() {
  echo "==> $LIQUIBASE_COMMAND: $1 -> $2"
  # shellcheck disable=SC2086 # LIQUIBASE_COMMAND may carry extra arguments
  liquibase --search-path="$CHANGELOG_DIR" --changelog-file="$1" --url="$(jdbc_url "$2")" $LIQUIBASE_COMMAND
}

if [[ "$CREATE_DATABASES" == "true" ]]; then
  for db in "$IDENTITY_DB" "$MANUFACTURER_DB" $AGENCY_SHARD_DBS; do
    create_database "$db"
  done
fi

apply_changelog identity/changelog.yaml "$IDENTITY_DB"
apply_changelog manufacturer/changelog.yaml "$MANUFACTURER_DB"
for shard in $AGENCY_SHARD_DBS; do
  apply_changelog agency/changelog.yaml "$shard"
done

echo "==> All databases are up to date."
