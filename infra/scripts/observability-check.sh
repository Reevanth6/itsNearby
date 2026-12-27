#!/usr/bin/env bash
# ST-082 slice 3 (architect review A-9): loads infra/observability/ (alert rules, notification policy, contact points,
# mute timing, templates, dashboards) into a throwaway grafana/otel-lgtm container of the version compose pins, and
# fails when Grafana refuses any of it, when something is missing after the load, or when a rule's query errors on
# evaluation. It never touches the compose project: its own container name, a loopback port apart from the stack
# (OBSERVABILITY_CHECK_PORT, default 3398), removed on exit.
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
observability="$root/infra/observability"
port="${OBSERVABILITY_CHECK_PORT:-3398}"
name="itsnearby-observability-check-$$"
image="$(sed -n 's/^ *image: *\(grafana\/otel-lgtm:[^ ]*\) *$/\1/p' "$root/infra/docker-compose.yml")"
# The first Python that runs (Windows has a python3 that only opens the Store).
python=""
for candidate in python3 python; do
  if "$candidate" -c '' >/dev/null 2>&1; then python="$candidate"; break; fi
done
grafana="http://127.0.0.1:$port"

[ -n "$image" ] || { echo "::error::No grafana/otel-lgtm image in infra/docker-compose.yml"; exit 1; }
[ -n "$python" ] || { echo "::error::The check needs Python 3"; exit 1; }
# Git Bash on Windows would rewrite the container paths below.
export MSYS_NO_PATHCONV=1

cleanup() { docker rm -f "$name" >/dev/null 2>&1 || true; }
trap cleanup EXIT

docker run -d --name "$name" -p "127.0.0.1:$port:3000" -e ENABLE_LOGS_GRAFANA=true \
  -v "$observability/alerting:/otel-lgtm/grafana/conf/provisioning/alerting:ro" \
  -v "$observability/dashboards.yaml:/otel-lgtm/grafana/conf/provisioning/dashboards/itsnearby.yaml:ro" \
  -v "$observability/dashboards:/etc/itsnearby/dashboards:ro" \
  "$image" >/dev/null

echo "Waiting for Grafana on $grafana ($image)"
for _ in $(seq 1 90); do
  if curl -fsS "$grafana/api/health" >/dev/null 2>&1; then break; fi
  if [ "$(docker inspect -f '{{.State.Running}}' "$name")" != "true" ]; then
    docker logs "$name" | tail -50
    echo "::error::The Grafana container stopped while loading the provisioning"
    exit 1
  fi
  sleep 2
done
curl -fsS "$grafana/api/health" >/dev/null || { docker logs "$name" | tail -50; echo "::error::Grafana never came up"; exit 1; }

failures=0
fail() { echo "::error::$1"; failures=$((failures + 1)); }

# Grafana logs a refused provisioning file and carries on: read its log for it.
if docker logs "$name" 2>&1 | grep -iE 'logger=provisioning.*level=(error|eror)|failed to (provision|load)' ; then
  fail "Grafana refused part of infra/observability (log lines above)"
fi

expected_rules="$(grep -c '^      - uid: ' "$observability/alerting/rules.yaml")"
expected_dashboards="$(find "$observability/dashboards" -name '*.json' | wc -l | tr -d ' ')"
count() { curl -fsS "$grafana$1" | "$python" -c "$2"; }

rules="$(count /api/v1/provisioning/alert-rules 'import json,sys; print(len(json.load(sys.stdin)))')"
[ "$rules" = "$expected_rules" ] || fail "Loaded $rules alert rules, rules.yaml has $expected_rules"
points="$(count /api/v1/provisioning/contact-points \
  'import json,sys; print(sum(1 for p in json.load(sys.stdin) if p["name"].startswith("itsnearby-")))')"
[ "$points" = "3" ] || fail "Loaded $points itsnearby contact points, expected 3"
mutes="$(count /api/v1/provisioning/mute-timings \
  'import json,sys; print(sum(1 for m in json.load(sys.stdin) if m["name"] == "itsnearby-outside-working-hours"))')"
[ "$mutes" = "1" ] || fail "The P2 mute timing did not load"
routes="$(count /api/v1/provisioning/policies 'import json,sys; print(len(json.load(sys.stdin).get("routes") or []))')"
[ "$routes" = "3" ] || fail "The notification policy has $routes routes, expected 3 (P1, P2, P3)"
templates="$(count /api/v1/provisioning/templates \
  'import json,sys; print(sum(1 for t in json.load(sys.stdin) if t["name"] == "itsnearby"))')"
[ "$templates" = "1" ] || fail "The itsnearby message template did not load"
dashboards="$(count '/api/search?tag=itsnearby&type=dash-db' 'import json,sys; print(len(json.load(sys.stdin)))')"
[ "$dashboards" = "$expected_dashboards" ] || fail "Loaded $dashboards dashboards, expected $expected_dashboards"

# Each rule is evaluated every minute; a query Prometheus can't parse shows as health "error".
echo "Waiting for every rule's first evaluation"
for _ in $(seq 1 60); do
  pending="$(count /api/prometheus/grafana/api/v1/rules 'import json,sys
rules=[r for g in json.load(sys.stdin)["data"]["groups"] for r in g["rules"]]
print(sum(1 for r in rules if r.get("lastEvaluation","").startswith("0001")))')"
  [ "$pending" = "0" ] && break
  sleep 3
done
broken="$(count /api/prometheus/grafana/api/v1/rules 'import json,sys
rules=[r for g in json.load(sys.stdin)["data"]["groups"] for r in g["rules"]]
print("\n".join(r["name"] + ": " + r.get("lastError","") for r in rules if r.get("health") == "error"))')"
[ -z "$broken" ] || fail "Rules whose query fails: $broken"

# BUG-044: a rule that reads several measures of one worker must see each of them alone.
# Relative paths: with MSYS_NO_PATHCONV set, a Windows Python can't read "$root".
cases() { (cd "$root" && "$python" infra/scripts/alert_rule_cases.py infra/observability/alerting/rules.yaml "$1"); }
cases rules | docker exec -i "$name" sh -c 'mkdir -p /tmp/cases && cat > /tmp/cases/rules.yml'
cases tests | docker exec -i "$name" sh -c 'cat > /tmp/cases/tests.yml'
docker exec "$name" /otel-lgtm/prometheus/promtool test rules /tmp/cases/tests.yml   || fail "A measure of claim-evidence-retention-late doesn't raise the alert alone"

if [ "$failures" -gt 0 ]; then
  echo "$failures check(s) failed"
  exit 1
fi
echo "infra/observability loads: $rules rules, $points contact points, $routes routes, $dashboards dashboards"
