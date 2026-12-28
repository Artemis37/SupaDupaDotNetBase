#!/usr/bin/env bash
# Runs once at every start from the "dashboard" service, after Kibana is ready.
# @BR-hardware-view-008 @ADR-hardware-view-006 — writes the "Hardware use" dashboard. Changes made to it in Kibana are
# overwritten; a copy under another name is not.
set -euo pipefail

for attempt in 1 2 3 4 5; do
  out=$(curl -sS -u "elastic:${ELASTIC_PASSWORD}" -X PUT "http://kibana:5601/api/dashboards/hardware-use" \
    -H 'Content-Type: application/json' -H 'kbn-xsrf: setup' -H 'elastic-api-version: 2023-10-31' \
    --data-binary @/hardware-use.json -w $'\n%{http_code}' || true)
  if [[ ${out##*$'\n'} == 2* ]]; then
    echo "Dashboard ready: /app/dashboards#/view/hardware-use"
    exit 0
  fi
  echo "Attempt $attempt failed: ${out:0:500}" >&2
  sleep 10
done
exit 1
