#!/usr/bin/env bash
# Runs k6 scenarios against the local compose stack and records each run in perf/history (ST-003).
# Usage: perf/run.sh <scenario>... [--profile smoke|baseline] [--note "text"]
#   scenarios: localities, categories, category-search, reverse-geocode, search, search-signed-in,
#   suggestions, suggestions-signed-in (branch_profile arrives with ST-040)
# Env: PERF_ENVIRONMENT (default "local"; CI sets "ci-github") names the machine profile, since only
#      runs on the same environment are compared.
set -euo pipefail

repo_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
compose=(docker compose -f "$repo_root/infra/docker-compose.yml" -f "$repo_root/perf/compose.perf.yml" --profile app)
k6_image="grafana/k6:2.4.0"
compose_network="itsnearby_default"
api_base_url_in_network="http://api:8080"
api_base_url_on_host="http://localhost:5080"
ready_timeout_seconds=180
perf_environment="${PERF_ENVIRONMENT:-local}"

profile="smoke"
note=""
scenarios=()
while [[ $# -gt 0 ]]; do
  case "$1" in
    --profile) profile="$2"; shift 2 ;;
    --note) note="$2"; shift 2 ;;
    *) scenarios+=("$1"); shift ;;
  esac
done
if [[ ${#scenarios[@]} -eq 0 ]]; then
  echo "Usage: perf/run.sh <scenario>... [--profile smoke|baseline] [--note \"text\"]" >&2
  exit 2
fi

# Docker on Windows (Git Bash) needs a Windows-style path for the bind mount.
host_perf_directory="$repo_root/perf"
if command -v cygpath >/dev/null; then host_perf_directory="$(cygpath -m "$host_perf_directory")"; fi

wait_for_ready_api() {
  local waited_seconds=0
  until [[ "$(curl -s "$api_base_url_on_host/health/ready" || true)" == *'"ready"'* ]]; do
    if [[ "$waited_seconds" -ge "$ready_timeout_seconds" ]]; then
      echo "API not ready after ${ready_timeout_seconds}s" >&2
      return 1
    fi
    sleep 2
    waited_seconds=$((waited_seconds + 2))
  done
}

psql_in_stack() {
  "${compose[@]}" exec -T postgres psql -U itsnearby -d itsnearby -v ON_ERROR_STOP=1 -q "$@"
}

# ST-032: no module writes branch or offer documents yet, so the search scenario would measure an empty read
# model. Every run loads the synthetic documents (perf/data/search-documents.sql) before counting the dataset, so
# all scenarios of a run see the same data, and removes them on exit to leave the local database as it was.
synthetic_document_ids="id BETWEEN '00000000-0000-7000-9000-000000000000' AND '00000000-0000-7000-9000-ffffffffffff'"
remove_synthetic_documents() {
  psql_in_stack -c "DELETE FROM search.search_documents WHERE $synthetic_document_ids" >/dev/null || true
}

# Answers made fast by doing less keep p95 within the target while measuring less work, so record.mjs gets their
# count in the measured run and the gate fails it above its gate.json limit. Each is counted as the difference of
# two counts of the whole API log, so no clock is involved. An unreadable log stops the run: a count of 0 would pass
# the gate.
# - ST-032: a probe slower than Search:ProbeTimeoutMs makes the search fall back to 10 km (07 SR-7; SearchService's
#   "Search probe passed" warning; probeFallbackRateFail).
# - ST-033: best-effort work that failed or was cut off by its timeout: recents left out of suggestions
#   (SearchSuggestions), a search not kept in the history (SearchHistoryRecorder) or not counted as a zero-result
#   search (ZeroResultLog); skippedWorkRateFail.
# The log is read once per point and streamed (it can be large: Npgsql logs every command), and both counts come
# from that one pass.
probe_fallback_lines="Search probe passed"
skipped_work_lines="suggestions answer without|Could not keep a search|Could not count a search"

# Prints "<probe fallbacks> <skipped work>" counted in the whole API log.
read_api_log_counts() {
  "${compose[@]}" logs --no-color api |
    awk -v fallback_pattern="$probe_fallback_lines" -v skipped_pattern="$skipped_work_lines" '
      $0 ~ fallback_pattern { fallbacks++ }
      $0 ~ skipped_pattern { skipped++ }
      END { print fallbacks + 0, skipped + 0 }' ||
    {
      echo "Could not read the API log to count probe fallbacks and skipped work" >&2
      return 1
    }
}

# A recreated container starts a new log, which a later count could outgrow; its id tells.
api_container_id() {
  "${compose[@]}" ps -q api
}

# The scenarios whose runs carry each count (gate.json probeFallbackScenarios, skippedWorkScenarios).
counts_probe_fallbacks() {
  [[ "$1" == search || "$1" == search-signed-in ]]
}
counts_skipped_work() {
  [[ "$1" == search || "$1" == search-signed-in || "$1" == suggestions-signed-in ]]
}
reads_api_log() {
  counts_probe_fallbacks "$1" || counts_skipped_work "$1"
}

count_rows() {
  local table="$1" table_exists
  table_exists="$("${compose[@]}" exec -T postgres psql -U itsnearby -d itsnearby -tAc "SELECT to_regclass('$table') IS NOT NULL")"
  if [[ "$table_exists" != t ]]; then echo 0; return; fi
  "${compose[@]}" exec -T postgres psql -U itsnearby -d itsnearby -tAc "SELECT count(*) FROM $table"
}

dataset_json() {
  printf '{"searchDocuments":%s,"offers":%s,"categories":%s,"localities":%s}' \
    "$(count_rows search.search_documents)" "$(count_rows catalog.offers)" \
    "$(count_rows taxonomy.categories)" "$(count_rows taxonomy.localities)"
}

# Records from uncommitted code are marked, so they are not mistaken for a commit's result and never
# join a baseline. Anything that changes what is measured or how it is judged counts: the API, the
# stack, and all of perf/ (scripts, gate.json, gate code) except its output and docs.
dirty_relevant_paths=(backend infra perf ":(exclude)perf/history" ":(exclude)perf/out" ":(exclude)perf/*.md")
git_sha="$(git -C "$repo_root" rev-parse --short HEAD)"
if [[ -n "$(git -C "$repo_root" status --porcelain -- "${dirty_relevant_paths[@]}")" ]]; then
  git_sha="$git_sha-dirty"
fi

echo "Starting the stack with perf settings (perf/compose.perf.yml)..."
"${compose[@]}" up -d --build --quiet-pull
wait_for_ready_api
echo "Loading the synthetic search documents (perf/data/search-documents.sql)..."
trap remove_synthetic_documents EXIT
psql_in_stack < "$repo_root/perf/data/search-documents.sql"
dataset="$(dataset_json)"
mkdir -p "$repo_root/perf/out"
# The k6 image runs as a non-root user (uid 12345); on Linux it can't write to a runner-owned 755 directory.
chmod a+rwx "$repo_root/perf/out"

failed_scenarios=()
for scenario in "${scenarios[@]}"; do
  echo "== $scenario ($profile @ $perf_environment, dataset $dataset)"
  # Warm-up: the same requests under the `warmup` profile (perf/k6/lib/profiles.js), unrecorded (no summary, no
  # thresholds). With thresholds off, k6 fails only when it can't run at all (a bad flag, script or config, or a
  # Docker error); measuring then would be the cold run the warm-up prevents.
  warmup_exit_code=0
  MSYS_NO_PATHCONV=1 docker run --rm --network "$compose_network" -v "$host_perf_directory:/perf" \
    -e BASE_URL="$api_base_url_in_network" -e PERF_PROFILE=warmup \
    "$k6_image" run --quiet --summary-mode=disabled --no-thresholds "/perf/k6/$scenario.js" || warmup_exit_code=$?
  if [[ "$warmup_exit_code" -ne 0 ]]; then
    echo "Warm-up of $scenario failed (exit $warmup_exit_code); not measuring it." >&2
    failed_scenarios+=("$scenario")
    continue
  fi
  # Whatever the warm-up wrote must never be recorded as the measured run.
  rm -f "$repo_root/perf/out/$scenario.json"
  record_arguments=()
  if reads_api_log "$scenario"; then
    # The id first: a container recreated between the two reads then fails the check below rather than pass it.
    container_before="$(api_container_id)"
    counts_before="$(read_api_log_counts)"
  fi
  k6_exit_code=0
  MSYS_NO_PATHCONV=1 docker run --rm --network "$compose_network" -v "$host_perf_directory:/perf" \
    -e BASE_URL="$api_base_url_in_network" -e PERF_PROFILE="$profile" \
    "$k6_image" run --quiet "/perf/k6/$scenario.js" || k6_exit_code=$?
  if reads_api_log "$scenario"; then
    counts_after="$(read_api_log_counts)"
    read -r fallbacks_before skipped_before <<<"$counts_before"
    read -r fallbacks_after skipped_after <<<"$counts_after"
    if [[ "$(api_container_id)" != "$container_before" ]] ||
      ((fallbacks_after < fallbacks_before || skipped_after < skipped_before)); then
      echo "The API container was recreated (or its log cut) during the $scenario run, so its probe fallbacks" \
        "and skipped work can't be counted; not recording it." >&2
      failed_scenarios+=("$scenario")
      continue
    fi
    if counts_probe_fallbacks "$scenario"; then
      record_arguments+=(--probe-fallbacks "$((fallbacks_after - fallbacks_before))")
    fi
    if counts_skipped_work "$scenario"; then
      record_arguments+=(--skipped-work "$((skipped_after - skipped_before))")
    fi
  fi

  gate_exit_code=0
  node "$repo_root/perf/record.mjs" --summary "$repo_root/perf/out/$scenario.json" --scenario "$scenario" \
    --profile "$profile" --environment "$perf_environment" --git-sha "$git_sha" --dataset "$dataset" \
    --note "$note" --history-dir "$repo_root/perf/history" --gate "$repo_root/perf/gate.json" \
    "${record_arguments[@]}" || gate_exit_code=$?

  # k6 exits 99 when a threshold is crossed; the gate also fails on NFR breach, > 10 % regression, probe
  # fallbacks or skipped work.
  if [[ "$k6_exit_code" -ne 0 || "$gate_exit_code" -ne 0 ]]; then failed_scenarios+=("$scenario"); fi
done

if [[ ${#failed_scenarios[@]} -gt 0 ]]; then
  echo "Perf gate FAILED: ${failed_scenarios[*]}" >&2
  exit 1
fi
echo "Perf gate passed: ${scenarios[*]}"
