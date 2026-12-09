#!/usr/bin/env bash
# Runs k6 scenarios against the local compose stack and records each run in perf/history (ST-003).
# Usage: perf/run.sh <scenario>... [--profile smoke|baseline] [--note "text"] [--control <git ref>]
#          [--accept-regression "DEC-nnn: reason"]
#   scenarios: localities, categories, category-search, reverse-geocode, search, search-signed-in,
#   suggestions, suggestions-signed-in (branch_profile arrives with ST-040)
#   --control <ref>: local runs drift about 30 % between days, so measure <ref>'s API (from a git worktree), then
#     this checkout's, then <ref>'s again, on one stack and dataset, and judge this checkout against those two
#     control runs instead of the history (DEC-022). The control runs are recorded but never gated.
#   --accept-regression: the owner's decision accepting a slowdown (perf/README.md); later runs compare from here.
# Env: PERF_ENVIRONMENT (default "local"; CI sets "ci-github") names the machine profile, since only
#      runs on the same environment are compared. PERF_SEARCH_DOCUMENTS overrides the profile's number of synthetic
#      search documents (40 000 for smoke, 5 lakh for baseline; DEC-022), e.g. 2000000 for the 05 §9 scale.
set -euo pipefail

repo_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
compose=(docker compose -f "$repo_root/infra/docker-compose.yml" -f "$repo_root/perf/compose.perf.yml" --profile app)
k6_image="grafana/k6:2.4.0"
compose_network="itsnearby_default"
api_base_url_in_network="http://api:8080"
api_base_url_on_host="http://localhost:5080"
ready_timeout_seconds=180
perf_environment="${PERF_ENVIRONMENT:-local}"
# The version of perf/data/search-documents.sql's shape: runs over another version are never compared.
search_documents_version=2

profile="smoke"
note=""
control_ref=""
accepted_regression=""
scenarios=()
while [[ $# -gt 0 ]]; do
  case "$1" in
    --profile) profile="$2"; shift 2 ;;
    --note) note="$2"; shift 2 ;;
    --control) control_ref="$2"; shift 2 ;;
    --accept-regression) accepted_regression="$2"; shift 2 ;;
    *) scenarios+=("$1"); shift ;;
  esac
done
if [[ ${#scenarios[@]} -eq 0 ]]; then
  echo "Usage: perf/run.sh <scenario>... [--profile smoke|baseline] [--note \"text\"] [--control <git ref>]" \
    "[--accept-regression \"DEC-nnn: reason\"]" >&2
  exit 2
fi
if [[ -n "$control_ref" && -n "$accepted_regression" ]]; then
  echo "--accept-regression records a slowdown against the history; a --control run is judged against its controls." >&2
  exit 2
fi

case "$profile" in
  baseline) default_document_count=500000 ;;
  *) default_document_count=40000 ;;
esac
document_count="${PERF_SEARCH_DOCUMENTS:-$default_document_count}"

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

# Builds and starts the API and worker from the checkout at $1 (this one, or a control worktree). The compose
# project name is fixed (itsnearby), so every checkout shares the one database and its loaded documents.
stack_source=""
start_stack_from() {
  echo "Starting the stack from $1 with perf settings (perf/compose.perf.yml)..."
  docker compose -f "$1/infra/docker-compose.yml" -f "$1/perf/compose.perf.yml" --profile app \
    up -d --build --quiet-pull
  stack_source="$1"
  wait_for_ready_api
}

psql_in_stack() {
  "${compose[@]}" exec -T postgres psql -U itsnearby -d itsnearby -v ON_ERROR_STOP=1 -q "$@"
}

# ST-032: no module writes branch or offer documents yet, so the search scenario would measure an empty read
# model. Every run loads the synthetic documents (perf/data/search-documents.sql) before counting the dataset, so
# all scenarios of a run see the same data, and removes them on exit to leave the local database as it was. The
# VACUUM after the delete frees their pages: repeated loads otherwise grow the indexes run after run (ST-033 drift).
synthetic_document_ids="id BETWEEN '00000000-0000-7000-9000-000000000000' AND '00000000-0000-7000-9000-ffffffffffff'"
remove_synthetic_documents() {
  psql_in_stack -c "DELETE FROM search.search_documents WHERE $synthetic_document_ids" >/dev/null || true
  psql_in_stack -c "VACUUM search.search_documents" >/dev/null || true
}

# Answers made fast by doing less keep p95 within the target while measuring less work, so record.mjs gets their
# count in the measured run and the gate fails it above its gate.json limit. They are counted in the API log after a
# unique marker line written into it just before the measured run, so no clock is involved. A log that no longer
# holds the marker (the log driver rotated it away, or the container was recreated) or can't be read fails the
# scenario: a short count would pass the gate.
# - ST-032: a probe slower than Search:ProbeTimeoutMs makes the search fall back to 10 km (07 SR-7; SearchService's
#   "Search probe passed" warning; probeFallbackRateFail).
# - ST-033: best-effort work that failed or was cut off by its timeout: recents left out of suggestions
#   (SearchSuggestions), a search not kept in the history (SearchHistoryRecorder) or not counted as a zero-result
#   search (ZeroResultLog); skippedWorkRateFail.
# The log is streamed through one awk pass, which takes both counts.
probe_fallback_lines="Search probe passed"
skipped_work_lines="suggestions answer without|Could not keep a search|Could not count a search"

# Writes the line $1 into the API container's log (its main process's standard output). Needs sh in the API image
# (aspnet:10.0 has it; a chiseled image would not), and exec must run as the main process's user to open its
# output (both run as USER $APP_UID, backend/Dockerfile).
mark_api_log() {
  "${compose[@]}" exec -T api sh -c 'printf "%s\n" "$1" > /proc/1/fd/1' mark "$1"
}

# Prints "<probe fallbacks> <skipped work>" counted in the API log after the marker line $1; fails when the log
# can't be read or no longer holds the marker.
count_api_log_lines_after() {
  "${compose[@]}" logs --no-color api |
    awk -v marker="$1" -v fallback_pattern="$probe_fallback_lines" -v skipped_pattern="$skipped_work_lines" '
      index($0, marker) { is_after_marker = 1; next }
      is_after_marker && $0 ~ fallback_pattern { fallbacks++ }
      is_after_marker && $0 ~ skipped_pattern { skipped++ }
      END { if (!is_after_marker) exit 3; print fallbacks + 0, skipped + 0 }'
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
  printf '{"version":%s,"searchDocuments":%s,"offers":%s,"categories":%s,"localities":%s}' \
    "$search_documents_version" "$(count_rows search.search_documents)" "$(count_rows catalog.offers)" \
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

# --control: the parent's checkout lives in a worktree beside this one for the length of the run.
control_worktree=""
control_sha=""
session=""
if [[ -n "$control_ref" ]]; then
  control_sha="$(git -C "$repo_root" rev-parse --short "$control_ref^{commit}")"
  control_worktree="$repo_root/../$(basename "$repo_root")-perf-control"
  if [[ -e "$control_worktree" ]]; then
    echo "$control_worktree already exists; remove it (git worktree remove) and run again." >&2
    exit 2
  fi
  git -C "$repo_root" worktree add --quiet --detach "$control_worktree" "$control_sha"
  session="control-$control_sha-$(date -u +%Y%m%dT%H%M%SZ)"
fi

clean_up() {
  remove_synthetic_documents
  if [[ -n "$control_worktree" ]]; then
    # Leave the stack running this checkout's code, as a run without --control does.
    if [[ "$stack_source" == "$control_worktree" ]]; then start_stack_from "$repo_root" || true; fi
    git -C "$repo_root" worktree remove --force "$control_worktree" || true
  fi
}
trap clean_up EXIT

start_stack_from "${control_worktree:-$repo_root}"
echo "Loading $document_count synthetic search documents (perf/data/search-documents.sql)..."
psql_in_stack -v document_count="$document_count" < "$repo_root/perf/data/search-documents.sql"
dataset="$(dataset_json)"
mkdir -p "$repo_root/perf/out"
# The k6 image runs as a non-root user (uid 12345); on Linux it can't write to a runner-owned 755 directory.
chmod a+rwx "$repo_root/perf/out"

failed_scenarios=()

# Measures every scenario against the running stack. The k6 scripts always come from this checkout, so a control
# phase sends the same requests. Each measured run leaves perf/out/<phase>/<scenario>.json (the k6 summary) and
# <scenario>.meta (its end time and API log counts) for record_phase; a scenario that can't be measured is listed
# in perf/out/<phase>/unmeasured.
measure_phase() {
  local phase="$1" scenario warmup_exit_code run_marker mark_exit_code k6_exit_code log_counts
  local phase_directory="$repo_root/perf/out/$phase"
  rm -rf "$phase_directory"
  mkdir -p "$phase_directory"
  chmod a+rwx "$phase_directory"
  for scenario in "${scenarios[@]}"; do
    echo "== $phase: $scenario ($profile @ $perf_environment, dataset $dataset)"
    # Warm-up: the same requests under the `warmup` profile (perf/k6/lib/profiles.js), unrecorded (no summary, no
    # thresholds). With thresholds off, k6 fails only when it can't run at all (a bad flag, script or config, or a
    # Docker error); measuring then would be the cold run the warm-up prevents.
    warmup_exit_code=0
    MSYS_NO_PATHCONV=1 docker run --rm --network "$compose_network" -v "$host_perf_directory:/perf" \
      -e BASE_URL="$api_base_url_in_network" -e PERF_PROFILE=warmup \
      "$k6_image" run --quiet --summary-mode=disabled --no-thresholds "/perf/k6/$scenario.js" || warmup_exit_code=$?
    if [[ "$warmup_exit_code" -ne 0 ]]; then
      echo "Warm-up of $scenario failed (exit $warmup_exit_code); not measuring it." >&2
      echo "$scenario" >>"$phase_directory/unmeasured"
      continue
    fi
    # Whatever the warm-up wrote must never be recorded as the measured run.
    rm -f "$repo_root/perf/out/$scenario.json"
    if reads_api_log "$scenario"; then
      run_marker="perf-run-mark $phase $scenario $(date +%s%N)-$RANDOM"
      mark_exit_code=0
      mark_api_log "$run_marker" || mark_exit_code=$?
      if [[ "$mark_exit_code" -ne 0 ]]; then
        echo "Could not mark the API log before the $scenario run (exit $mark_exit_code); not measuring it." >&2
        echo "$scenario" >>"$phase_directory/unmeasured"
        continue
      fi
    fi
    k6_exit_code=0
    MSYS_NO_PATHCONV=1 docker run --rm --network "$compose_network" -v "$host_perf_directory:/perf" \
      -e BASE_URL="$api_base_url_in_network" -e PERF_PROFILE="$profile" \
      "$k6_image" run --quiet "/perf/k6/$scenario.js" || k6_exit_code=$?
    {
      echo "date=$(date -u +%Y-%m-%dT%H:%M:%S.000Z)"
      echo "k6_exit_code=$k6_exit_code"
    } >"$phase_directory/$scenario.meta"
    if reads_api_log "$scenario"; then
      if ! log_counts="$(count_api_log_lines_after "$run_marker")"; then
        echo "The API log can't be read or no longer holds the start of the $scenario run (rotated, or the" \
          "container was recreated), so its probe fallbacks and skipped work can't be counted; not recording it." >&2
        echo "$scenario" >>"$phase_directory/unmeasured"
        continue
      fi
      read -r probe_fallbacks skipped_work <<<"$log_counts"
      {
        if counts_probe_fallbacks "$scenario"; then echo "probe_fallbacks=$probe_fallbacks"; fi
        if counts_skipped_work "$scenario"; then echo "skipped_work=$skipped_work"; fi
      } >>"$phase_directory/$scenario.meta"
    fi
    # k6 writes no summary when it can't start; record_phase then says so through record.mjs.
    if [[ -f "$repo_root/perf/out/$scenario.json" ]]; then
      mv "$repo_root/perf/out/$scenario.json" "$phase_directory/"
    fi
  done
}

# Prints the value of $2 in the meta file $1 (empty when absent).
meta_value() {
  sed -n "s/^$2=//p" "$1"
}

# Records every measured scenario of a phase: record_phase <phase> <git sha> [record.mjs options...]. A change or
# plain run that fails k6's thresholds or the gate, or wasn't measured, is listed in failed_scenarios; a control run
# never is (it measures the parent, and record.mjs doesn't gate it).
record_phase() {
  local phase="$1" phase_sha="$2" scenario meta record_arguments gate_exit_code k6_exit_code
  shift 2
  local phase_directory="$repo_root/perf/out/$phase"
  local is_control=false
  if [[ "${1:-}" == --role && "${2:-}" == control ]]; then is_control=true; fi
  for scenario in "${scenarios[@]}"; do
    meta="$phase_directory/$scenario.meta"
    if grep -qx "$scenario" "$phase_directory/unmeasured" 2>/dev/null || [[ ! -f "$meta" ]]; then
      if [[ "$is_control" == false ]]; then failed_scenarios+=("$scenario"); fi
      continue
    fi
    record_arguments=(--date "$(meta_value "$meta" date)")
    if counts_probe_fallbacks "$scenario"; then
      record_arguments+=(--probe-fallbacks "$(meta_value "$meta" probe_fallbacks)")
    fi
    if counts_skipped_work "$scenario"; then
      record_arguments+=(--skipped-work "$(meta_value "$meta" skipped_work)")
    fi
    gate_exit_code=0
    node "$repo_root/perf/record.mjs" --summary "$phase_directory/$scenario.json" --scenario "$scenario" \
      --profile "$profile" --environment "$perf_environment" --git-sha "$phase_sha" --dataset "$dataset" \
      --note "$note" --history-dir "$repo_root/perf/history" --gate "$repo_root/perf/gate.json" \
      "${record_arguments[@]}" "$@" || gate_exit_code=$?
    k6_exit_code="$(meta_value "$meta" k6_exit_code)"
    # k6 exits 99 when a threshold is crossed; the gate also fails on NFR breach, > 10 % regression, probe
    # fallbacks or skipped work.
    if [[ "$is_control" == false && ("$k6_exit_code" -ne 0 || "$gate_exit_code" -ne 0) ]]; then
      failed_scenarios+=("$scenario")
    fi
    if [[ "$is_control" == true && "$gate_exit_code" -ne 0 ]]; then
      echo "Could not record the $scenario control run (exit $gate_exit_code)." >&2
    fi
  done
}

if [[ -n "$control_ref" ]]; then
  measure_phase control-before
  start_stack_from "$repo_root"
  measure_phase change
  start_stack_from "$control_worktree"
  measure_phase control-after
  # Controls first, so the change is judged against both.
  record_phase control-before "$control_sha" --role control --session "$session"
  record_phase control-after "$control_sha" --role control --session "$session"
  record_phase change "$git_sha" --role change --session "$session"
else
  measure_phase run
  if [[ -n "$accepted_regression" ]]; then
    record_phase run "$git_sha" --accept-regression "$accepted_regression"
  else
    record_phase run "$git_sha"
  fi
fi

if [[ ${#failed_scenarios[@]} -gt 0 ]]; then
  echo "Perf gate FAILED: ${failed_scenarios[*]}" >&2
  exit 1
fi
echo "Perf gate passed: ${scenarios[*]}"
