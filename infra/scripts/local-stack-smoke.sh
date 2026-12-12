#!/usr/bin/env bash
# Local stack smoke test (ST-002; ARC-08.1, ARC-08.4, ARC-09.3, ADR-11).
# Starts the compose stack from an empty database and checks that:
#   - every migration in infra/db/migrations applies once, in order, and is not re-applied on restart;
#   - /health/live is 200, and /health/ready is 200 with the migration count;
#   - the seeded data endpoints answer 200 from the API process that just migrated (BUG-002);
#   - /health/ready is 503 while the database is down and recovers when it is back;
#   - the worker starts without an error (it waits for the API's migrations, BUG-006) and keeps
#     running throughout;
#   - object storage (SeaweedFS, ADR-15) stores and returns an object and rejects unsigned requests.
# Usage: infra/scripts/local-stack-smoke.sh [--keep]   (--keep leaves the stack running afterwards)
set -euo pipefail

repo_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
source "$repo_root/infra/scripts/api-port-owner.sh"
compose=(docker compose -f "$repo_root/infra/docker-compose.yml" --profile app)
# The port the BUG-004 check reads comes from the address the checks call, so the two can't disagree.
api_base_url="${API_BASE_URL:-http://localhost:$api_host_port}"
api_host_port="$(port_of_url "$api_base_url")"
# Dev-only credentials from infra/seaweedfs/s3.json (same as .env.example Storage__*).
object_storage_url="${OBJECT_STORAGE_URL:-http://localhost:9000}"
object_storage_credentials="itsnearby:itsnearby-dev-secret"
object_storage_signature="aws:amz:us-east-1:s3"
status_wait_timeout_seconds=180
poll_interval_seconds=2
worker_first_polls_seconds=5
keep_stack=false
[[ "${1:-}" == "--keep" ]] && keep_stack=true

failures=0
pass() { echo "PASS  $1"; }
fail() { echo "FAIL  $1"; failures=$((failures + 1)); }

cleanup() {
  if [[ "$failures" -gt 0 ]]; then
    "${compose[@]}" logs --tail 60 api worker postgres object-storage || true
  fi
  if [[ "$keep_stack" == false ]]; then
    "${compose[@]}" down -v >/dev/null 2>&1 || true
  fi
}
trap cleanup EXIT

http_status() { curl -s -o /dev/null -w '%{http_code}' "$api_base_url$1" || true; }
http_body() { curl -s "$api_base_url$1" || true; }

# Signed S3 request; prints the HTTP status. Extra curl arguments follow the object path.
signed_object_request_status() {
  local object_path="$1"; shift
  curl -s -o /dev/null -w '%{http_code}' --aws-sigv4 "$object_storage_signature" \
    --user "$object_storage_credentials" "$@" "$object_storage_url/$object_path" || true
}

# Signed S3 GET; prints the object body.
signed_object_body() {
  curl -s --aws-sigv4 "$object_storage_signature" --user "$object_storage_credentials" \
    "$object_storage_url/$1" || true
}

# Waits until GET $1 returns status $2; returns non-zero on timeout.
wait_for_status() {
  local path="$1" expected_status="$2" waited_seconds=0
  until [[ "$(http_status "$path")" == "$expected_status" ]]; do
    if [[ "$waited_seconds" -ge "$status_wait_timeout_seconds" ]]; then return 1; fi
    sleep "$poll_interval_seconds"
    waited_seconds=$((waited_seconds + poll_interval_seconds))
  done
}

applied_migration_count() {
  "${compose[@]}" exec -T postgres psql -U itsnearby -d itsnearby -tAc \
    "SELECT count(*) FROM platform.schema_migrations"
}

is_service_running() {
  # grep reads all input (no -q): an early exit would SIGPIPE compose and fail under pipefail.
  "${compose[@]}" ps --status running --services | grep -x -- "$1" >/dev/null
}

# Waits until a service's healthcheck reports healthy; returns non-zero on timeout.
wait_for_healthy_service() {
  local service="$1" waited_seconds=0
  until [[ "$(docker inspect -f '{{.State.Health.Status}}' "$("${compose[@]}" ps -q "$service")" 2>/dev/null)" == healthy ]]; do
    if [[ "$waited_seconds" -ge "$status_wait_timeout_seconds" ]]; then return 1; fi
    sleep "$poll_interval_seconds"
    waited_seconds=$((waited_seconds + poll_interval_seconds))
  done
}

# Restarts made by the restart policy (a manual `compose restart` does not count).
# Prints "unknown" when the container is missing, so the caller records a FAIL instead of set -e aborting.
policy_restart_count() {
  local container_id
  container_id="$("${compose[@]}" ps -q "$1" || true)"
  [[ -n "$container_id" ]] || { echo unknown; return; }
  docker inspect -f '{{.RestartCount}}' "$container_id" || echo unknown
}

expected_migration_count="$(find "$repo_root/infra/db/migrations" -name '*.sql' | wc -l | tr -d ' ')"

echo "Starting the stack from an empty database (expecting $expected_migration_count migrations)..."
"${compose[@]}" down -v >/dev/null 2>&1 || true
# BUG-004: a process on the host listening on 5080 would answer every check below instead of the stack.
if ! ensure_docker_owns_api_port; then fail "ARC-08.1 port $api_host_port belongs to the compose API"; exit 1; fi
"${compose[@]}" up -d --build --quiet-pull

if wait_for_status /health/ready 200; then pass "ARC-09.3 /health/ready is 200 after a cold start"
else fail "ARC-09.3 /health/ready did not become 200 within ${status_wait_timeout_seconds}s"; exit 1; fi

# restart: on-failure would hide a crash during the first migration run (the ST-002 healthcheck bug).
api_restart_count="$(policy_restart_count api)"
if [[ "$api_restart_count" == 0 ]]; then pass "ARC-08.1 API started first time, no crash-restart"
else fail "ARC-08.1 API crashed and was restarted $api_restart_count time(s) during the cold start"; fi

# BUG-006: the worker polled platform tables before the API had created them, logging an error
# from each loop. It starts once the API is healthy; give its loops a few polls, then read its log.
sleep "$worker_first_polls_seconds"
worker_error_lines="$("${compose[@]}" logs --no-log-prefix worker 2>&1 | grep -c '^fail:' || true)"
if [[ "$worker_error_lines" == 0 ]]; then pass "ARC-09 the worker started without an error (BUG-006)"
else fail "ARC-09 the worker logged $worker_error_lines error(s) on a normal start (BUG-006)"; fi

ready_body="$(http_body /health/ready)"
if [[ "$ready_body" == *"\"migrations\":$expected_migration_count"* ]]; then
  pass "ARC-08.4 all $expected_migration_count migrations applied ($ready_body)"
else fail "ARC-08.4 expected $expected_migration_count migrations, got: $ready_body"; fi

if [[ "$(http_status /health/live)" == 200 ]]; then pass "ARC-09.3 /health/live is 200"
else fail "ARC-09.3 /health/live is not 200"; fi

# BUG-002: right after the first migration run, data reads failed until the API restarted.
# Must run before the restart below, against the API process that applied the migrations.
for data_path in "/v1/categories?lang=en" "/v1/categories?lang=kn" "/v1/localities?q=kora"; do
  data_status="$(http_status "$data_path")"
  if [[ "$data_status" == 200 ]]; then pass "API-20.6/20.7 GET $data_path is 200 straight after migrating"
  else fail "API-20.6/20.7 GET $data_path is $data_status straight after migrating (BUG-002)"; fi
done

if wait_for_healthy_service object-storage; then pass "ADR-15 object storage healthcheck is healthy"
else fail "ADR-15 object storage did not become healthy within ${status_wait_timeout_seconds}s"; fi
smoke_bucket="smoke-test"
smoke_object="$smoke_bucket/probe.txt"
smoke_content="itsnearby local stack"
bucket_create_status="$(signed_object_request_status "$smoke_bucket" -X PUT)"
object_put_status="$(signed_object_request_status "$smoke_object" -X PUT --data-binary "$smoke_content")"
stored_content="$(signed_object_body "$smoke_object")"
if [[ "$bucket_create_status" == 200 && "$object_put_status" == 200 && "$stored_content" == "$smoke_content" ]]; then
  pass "ADR-15 object storage stores and returns an object (S3 API)"
else
  fail "ADR-15 object storage round trip failed (bucket $bucket_create_status, put $object_put_status, got: ${stored_content:0:120})"
fi
unsigned_status="$(curl -s -o /dev/null -w '%{http_code}' "$object_storage_url/$smoke_object" || true)"
if [[ "$unsigned_status" == 403 ]]; then pass "ADR-15 object storage rejects unsigned requests (403)"
else fail "ADR-15 object storage answered an unsigned request with $unsigned_status, expected 403"; fi

"${compose[@]}" restart api >/dev/null
if wait_for_status /health/ready 200 && [[ "$(applied_migration_count)" == "$expected_migration_count" ]]; then
  pass "ARC-08.4 restart re-applies nothing (still $expected_migration_count rows)"
else fail "ARC-08.4 migration rows changed after an API restart"; fi

"${compose[@]}" stop postgres >/dev/null
if wait_for_status /health/ready 503; then pass "ARC-09.3 /health/ready is 503 while the database is down"
else fail "ARC-09.3 /health/ready did not report 503 with the database down"; fi
if [[ "$(http_status /health/live)" == 200 ]]; then pass "ARC-09.3 /health/live stays 200 while the database is down"
else fail "ARC-09.3 /health/live failed while the database is down"; fi

"${compose[@]}" start postgres >/dev/null
if wait_for_status /health/ready 200; then pass "ARC-09.3 /health/ready recovers when the database is back"
else fail "ARC-09.3 /health/ready did not recover after the database restarted"; fi

# Counted since the manual restart above, so this covers exactly the outage phase.
outage_restart_count="$(policy_restart_count api)"
if [[ "$outage_restart_count" == 0 ]]; then pass "ARC-09.3 API stayed up (no crash-restart) during the database outage"
else fail "ARC-09.3 API crashed and was restarted $outage_restart_count time(s) during the database outage"; fi

# Relies on the worker having no restart policy (a crash leaves it exited). If one is added,
# also assert policy_restart_count worker == 0 here.
if is_service_running worker; then pass "ARC-04 worker survives the database outage"
else fail "ARC-04 worker is not running"; fi

if [[ "$failures" -gt 0 ]]; then echo "$failures check(s) failed"; exit 1; fi
echo "Local stack smoke test passed"
