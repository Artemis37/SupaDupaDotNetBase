#!/usr/bin/env bash
# Runs once from the "setup" service, after Elasticsearch is healthy. Safe to re-run.
set -euo pipefail

ES=http://elasticsearch:9200
AUTH="elastic:${ELASTIC_PASSWORD}"

# Elasticsearch refuses passwords for native/built-in users shorter than 6 characters (HTTP 400).
for name in KIBANA_SYSTEM_PASSWORD APM_WRITER_PASSWORD; do
  value=${!name}
  if (( ${#value} < 6 )); then
    echo "ERROR: $name in .env must be at least 6 characters (an Elasticsearch rule)." >&2
    exit 1
  fi
done

json_escape() { local s=${1//\\/\\\\}; printf '%s' "${s//\"/\\\"}"; }

call() { # method path body: fails with Elasticsearch's own error message
  local out code
  out=$(curl -sS -u "$AUTH" -X "$1" -H 'Content-Type: application/json' "$ES$2" -d "$3" -w $'\n%{http_code}')
  code=${out##*$'\n'}
  if [[ $code != 2* ]]; then
    echo "ERROR: $1 $2 returned HTTP $code: ${out%$'\n'*}" >&2
    exit 1
  fi
}

echo "Setting the kibana_system password"
call POST /_security/user/kibana_system/_password "{\"password\":\"$(json_escape "$KIBANA_SYSTEM_PASSWORD")\"}"

echo "Creating the apm_writer role and user (APM Server writes with it instead of the superuser)"
call PUT /_security/role/apm_writer '{
  "cluster": ["monitor"],
  "indices": [
    { "names": ["traces-apm*", "logs-apm*", "metrics-apm*"], "privileges": ["auto_configure", "create_doc"] },
    { "names": [".apm-agent-configuration", ".apm-source-map"], "privileges": ["read"], "allow_restricted_indices": true }
  ]
}'
call PUT /_security/user/apm_writer "{\"password\":\"$(json_escape "$APM_WRITER_PASSWORD")\",\"roles\":[\"apm_writer\"]}"

echo "Setup done"
