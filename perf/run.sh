#!/usr/bin/env bash
# Runs k6 scenarios against the local compose stack and records each run in perf/history (ST-003).
# Usage: perf/run.sh <scenario>... [--profile smoke|baseline | --rates <req/s>,<req/s>...] [--note "text"]
#          [--control <git ref>] [--accept-regression "DEC-nnn: reason"]
#   scenarios: localities, categories, category-search, reverse-geocode, search, search-signed-in, search-filters,
#   search-availability, search-second-look, discovery-home, suggestions, suggestions-signed-in and, over the stocked
#   shops only (PERF_STOCKED_SHOPS=1), search-models, offer-pages and provider-offer-update (branch-profile is still to
#   come); a name is lowercase words joined by hyphens and has a perf/k6/<name>.js
#   --rates 10,20,30: find the rate a scenario gives out at (ST-034, DEC-024 "Under load"). Holds each rate for 45 s,
#     lowest first, over the baseline's documents, records each as the profile steady-<rate>, and prints what each
#     cost (p95, errors, fallbacks, CPU per request) with the highest rate held. Each is judged on the limits alone,
#     and one that fails doesn't fail the run; one that couldn't be recorded does.
#   --control <ref>: local runs drift about 30 % between days, so measure <ref>'s API (from a git worktree), then
#     this checkout's, then <ref>'s again, on one stack and dataset, and judge this checkout against those two
#     control runs instead of the history (DEC-022). The control runs are recorded but never gated. <ref> must be
#     an ancestor of this checkout, e.g. "$(git merge-base main HEAD)".
#   --accept-regression: the owner's approved decision accepting a slowdown of one scenario (perf/README.md); later
#     runs of it compare from here.
# After each phase's measured runs, a plan pass keeps the plans each scenario's statements ran with (07 SR-3) in its
# record ("Plan pass" below; not with --rates, as the plans don't depend on the rate).
# Exits 1 when a scenario fails the gate or a phase can't be recorded, as when the indexer rewrote a seeded document
# during it (ST-051 design §18); 2 on a usage error or when another perf run holds the lock.
# Env: PERF_ENVIRONMENT (default "local"; CI sets "ci-github") names the machine profile, since only
#      runs on the same environment are compared. PERF_SEARCH_DOCUMENTS overrides the profile's number of synthetic
#      search documents (40 000 for smoke, 5 lakh for baseline and --rates; DEC-022), e.g. 2000000 for the 05 §9
#      scale.
#      COMPOSE_PROJECT_NAME (default itsnearby, the database every checkout shares) and the port variables of
#      infra/docker-compose.yml give the run a stack and a database of its own beside the shared one (perf/README.md).
#      Take it down with -v afterwards.
#      PERF_RUN_LOCK overrides the run lock directory (default $TMPDIR or /tmp, itsnearby-perf-run.lock; the perf
#      tests point it elsewhere; its scope is one shell environment, see "One run at a time" below).
#      PERF_STALE_STOCK=1 makes every synthetic offer's stock confirmation 8 days old after the load, past every
#      category's window, so nothing passes inStockOnly: the launch-like case of DEC-024 item 6 (design note ST-035
#      section 4d). Its runs carry the dataset version "<n>-stale-stock" and are never compared with the others.
#      PERF_OPEN_PERCENT (0 to 100, default 50) is the share of the synthetic documents' branches open now and live
#      AVAILABLE (perf/data/provider-branches.sql), which search-availability's filters keep. Runs with another share
#      carry the dataset version "<n>-open-<percent>" and are compared only with runs at that share.
#      PERF_SPECIAL_PERCENT (0 to 100, default 0) is the share of those branches with special hours today, whose
#      open-now filter reads their open periods instead of their weekly pattern (design note ST-040 slice 2 §11).
#      Runs with a share carry the dataset version "<n>-special-<percent>" after any open share.
#      PERF_STOCKED_SHOPS=1 loads shops that list 5 to 999 offers, with their catalog rows (perf/data/stocked-shops.sql),
#      in place of the launch-like shape, whose shops list a few (ST-060 design §23.16). Its runs carry the dataset
#      version "stocked-<n>" and are never compared with the others.
set -euo pipefail

repo_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
# compose, wait_for_ready_api and psql_in_stack, shared with perf/relevance/run.sh.
source "$repo_root/perf/lib/stack.sh"
source "$repo_root/perf/lib/cpu-time.sh"
k6_image="grafana/k6:2.4.0"
# A run with COMPOSE_PROJECT_NAME set has a stack and a database of its own, beside the shared one's data.
compose_network="${COMPOSE_PROJECT_NAME:-itsnearby}_default"
api_base_url_in_network="http://api:8080"
perf_environment="${PERF_ENVIRONMENT:-local}"
is_stocked="${PERF_STOCKED_SHOPS:-}"
if [[ -n "$is_stocked" && "$is_stocked" != 1 ]]; then
  echo "PERF_STOCKED_SHOPS is 1 or unset, not \"$is_stocked\"." >&2
  exit 2
fi
search_documents_sql="$repo_root/perf/data/search-documents.sql"
if [[ "$is_stocked" == 1 ]]; then search_documents_sql="$repo_root/perf/data/stocked-shops.sql"; fi
decision_log="$repo_root/Docs/decision-log.md"
# The version of the synthetic documents' shape, from the SQL's "-- shape-version: <n>" line: runs over another
# version are never compared.
search_documents_version="$(sed -n 's/^-- shape-version: //p' "$search_documents_sql")"
if [[ ! "$search_documents_version" =~ ^[0-9]+$ ]]; then
  echo "$search_documents_sql has no '-- shape-version: <n>' line." >&2
  exit 2
fi
# The two shapes have versions of their own, so a change of one leaves the other's history as it is.
if [[ "$is_stocked" == 1 ]]; then search_documents_version="stocked-$search_documents_version"; fi

# Whether $1 lists whole numbers from 1 up, joined by commas, each higher than the one before.
is_rising_list() {
  local number previous_number=0
  if [[ ! "$1" =~ ^[1-9][0-9]*(,[1-9][0-9]*)*$ ]]; then return 1; fi
  for number in ${1//,/ }; do
    if [[ "$number" -le "$previous_number" ]]; then return 1; fi
    previous_number="$number"
  done
}

profile=""
rates=""
note=""
control_ref=""
accepted_regression=""
scenarios=()
while [[ $# -gt 0 ]]; do
  # An empty value, such as an unset variable or a failed $(git merge-base ...), would measure something else.
  if [[ "$1" =~ ^--(profile|rates|control|accept-regression)$ && -z "${2:-}" ]]; then
    echo "$1 needs a value." >&2
    exit 2
  fi
  case "$1" in
    --profile) profile="$2"; shift 2 ;;
    --rates) rates="$2"; shift 2 ;;
    --note) note="$2"; shift 2 ;;
    --control) control_ref="$2"; shift 2 ;;
    --accept-regression) accepted_regression="$2"; shift 2 ;;
    *) scenarios+=("$1"); shift ;;
  esac
done
if [[ ${#scenarios[@]} -eq 0 ]]; then
  echo "Usage: perf/run.sh <scenario>... [--profile smoke|baseline | --rates <req/s>,<req/s>...]" \
    "[--note \"text\"] [--control <git ref>] [--accept-regression \"DEC-nnn: reason\"]" >&2
  exit 2
fi
# record.mjs refuses any other name, but only after the measured runs.
for scenario in "${scenarios[@]}"; do
  if [[ ! "$scenario" =~ ^[a-z]+(-[a-z]+)*$ || ! -f "$repo_root/perf/k6/$scenario.js" ]]; then
    echo "Unknown scenario \"$scenario\": it needs lowercase words joined by hyphens and a perf/k6/$scenario.js." >&2
    exit 2
  fi
done
# These read rows that only perf/data/stocked-shops.sql and provider-owners.sql write.
stocked_scenarios=" search-models offer-pages provider-offer-update "
for scenario in "${scenarios[@]}"; do
  if [[ "$stocked_scenarios" == *" $scenario "* && "$is_stocked" != 1 ]]; then
    echo "$scenario runs over the stocked shops only: set PERF_STOCKED_SHOPS=1." >&2
    exit 2
  fi
done
if [[ -n "$control_ref" && -n "$accepted_regression" ]]; then
  echo "--accept-regression records a slowdown against the history; a --control run is judged against its controls." >&2
  exit 2
fi
# The decision accepts one scenario's slowdown; applied to several, it would hide the others' regressions.
if [[ -n "$accepted_regression" && ${#scenarios[@]} -ne 1 ]]; then
  echo "--accept-regression accepts the slowdown of one scenario; run it with exactly one." >&2
  exit 2
fi

if [[ -n "$rates" ]]; then
  # The steps have their own profiles, and no change to judge: compare two checkouts by running each the same day.
  if [[ -n "$profile$control_ref$accepted_regression" ]]; then
    echo "--rates doesn't go with --profile, --control or --accept-regression." >&2
    exit 2
  fi
  # Lowest first: the work a rate past the limit leaves queued would slow a lower one after it.
  if ! is_rising_list "$rates"; then
    echo "--rates takes whole requests a second, lowest first, such as 10,20,30; not \"$rates\"." >&2
    exit 2
  fi
fi
profile="${profile:-smoke}"

default_document_count=40000
if [[ "$profile" == baseline || -n "$rates" ]]; then default_document_count=500000; fi
document_count="${PERF_SEARCH_DOCUMENTS:-$default_document_count}"
if [[ ! "$document_count" =~ ^[0-9]+$ ]]; then
  echo "PERF_SEARCH_DOCUMENTS must be a whole number, not \"$document_count\"." >&2
  exit 2
fi
if [[ "$is_stocked" == 1 && ! "$document_count" =~ ^[1-9][0-9]*0000$ ]]; then
  echo "PERF_SEARCH_DOCUMENTS must be a multiple of 10000 with PERF_STOCKED_SHOPS, not \"$document_count\"." >&2
  exit 2
fi
is_stock_stale="${PERF_STALE_STOCK:-}"
if [[ -n "$is_stock_stale" && "$is_stock_stale" != 1 ]]; then
  echo "PERF_STALE_STOCK is 1 or unset, not \"$is_stock_stale\"." >&2
  exit 2
fi
default_open_percent=50
open_percent="${PERF_OPEN_PERCENT:-$default_open_percent}"
if [[ ! "$open_percent" =~ ^([0-9]|[1-9][0-9]|100)$ ]]; then
  echo "PERF_OPEN_PERCENT must be a whole number from 0 to 100, not \"$open_percent\"." >&2
  exit 2
fi
special_percent="${PERF_SPECIAL_PERCENT:-0}"
if [[ ! "$special_percent" =~ ^([0-9]|[1-9][0-9]|100)$ ]]; then
  echo "PERF_SPECIAL_PERCENT must be a whole number from 0 to 100, not \"$special_percent\"." >&2
  exit 2
fi

# Docker on Windows (Git Bash) needs a Windows-style path for the bind mount.
host_perf_directory="$repo_root/perf"
if command -v cygpath >/dev/null; then host_perf_directory="$(cygpath -m "$host_perf_directory")"; fi

# Builds and starts the API and worker from the checkout at $1 (this one, or a control worktree). The compose
# project name is fixed (itsnearby), so every checkout shares the one database and its loaded documents. Only this
# checkout starts the other services: a control swaps just the API and worker (--no-deps), so Postgres keeps this
# checkout's settings (auto_explain loaded) and its warm cache, and no bind mount points into the control's worktree.
stack_source=""
start_stack_from() {
  local services=()
  if [[ "$1" != "$repo_root" ]]; then services=(--no-deps api worker); fi
  echo "Starting the stack from $1 with perf settings (perf/compose.perf.yml)..."
  docker compose -f "$1/infra/docker-compose.yml" -f "$1/perf/compose.perf.yml" --profile app \
    up -d --build --quiet-pull ${services[@]+"${services[@]}"}
  stack_source="$1"
  wait_for_ready_api
}

# ST-032: no module writes branch or offer documents yet, so the search scenario would measure an empty read
# model. Every run loads the synthetic documents (perf/data/search-documents.sql) before counting the dataset, so
# all scenarios of a run see the same data, and removes them on exit (lib/stack.sh's remove_search_documents) to
# leave the local database as it was.

# Answers made fast by doing less keep p95 within the target while measuring less work, so record.mjs gets their
# count in the measured run and the gate fails it above its gate.json limit. They are counted in the API log after a
# unique marker line written into it just before the measured run, so no clock is involved. A log that no longer
# holds the marker (the log driver rotated it away, or the container was recreated) or can't be read fails the
# scenario: a short count would pass the gate.
# - ST-032: a search still counting rings after Search:ProbeTimeoutMs falls back to 10 km (07 SR-7; CandidateFinder's
#   "Search probe passed" warning; probeFallbackRateFail).
# - ST-033: best-effort work that failed or was cut off by its timeout: recents left out of suggestions
#   (SearchSuggestions), a search not kept in the history (SearchHistoryRecorder) or not counted as a zero-result
#   search (ZeroResultLog); skippedWorkRateFail.
# lib/stack.sh writes the marker (mark_api_log); perf/lib/log-readers.sh reads the log (count_api_log_lines_after),
# in one awk pass that takes both counts.
source "$repo_root/perf/lib/log-readers.sh"

# Plan pass (07 SR-3): after a phase's measured runs, auto_explain (loaded into every session by compose.perf.yml,
# logging nothing until now) logs every statement's plan as JSON, with actual rows and buffers but without per-node
# timing or parameter values. One virtual user then goes through each scenario's requests (the k6 `plans` profile)
# between two marker lines in the Postgres log, and the plans between them are kept in <scenario>.plans.log, which
# record.mjs summarises into the record. The worker is stopped meanwhile, so its polling stays out of the log; the
# measured runs never pay for the logging. A pass that fails only leaves the record without plans: no gate reads
# them yet.
plan_logging_settings=(log_min_duration=0 log_analyze=on log_buffers=on log_timing=off log_format=json
  log_parameter_max_length=0)
is_plan_pass_running=false

# Switches the plan logging on or off ($1) for every session, the API's pooled ones included (they reload the
# settings before their next statement); fails when Postgres refuses.
set_plan_logging() {
  local setting statements=""
  for setting in "${plan_logging_settings[@]}"; do
    if [[ "$1" == on ]]; then
      statements+="ALTER SYSTEM SET auto_explain.${setting%%=*} = '${setting#*=}';"$'\n'
    else
      statements+="ALTER SYSTEM RESET auto_explain.${setting%%=*};"$'\n'
    fi
  done
  psql_in_stack <<<"${statements}SELECT pg_reload_conf();" >/dev/null || return
  # pg_reload_conf() only signals the postmaster, which passes the reload on to the backends afterwards.
  sleep 1
}

# Writes the line $1 (a marker of this script's own, no quotes) into the Postgres log.
mark_postgres_log() {
  psql_in_stack -c "DO \$\$BEGIN RAISE LOG '$1'; END\$\$"
}

# The scenarios whose runs carry each count, read from gate.json (probeFallbackScenarios, skippedWorkScenarios), which
# the gate checks the records against: a scenario named in one place only would fail every run of it.
gate_scenarios_of() {
  node -e 'console.log(JSON.parse(require("fs").readFileSync(process.argv[1], "utf8"))[process.argv[2]].join(" "))' \
    "$repo_root/perf/gate.json" "$1"
}
probe_fallback_scenarios=" $(gate_scenarios_of probeFallbackScenarios) "
skipped_work_scenarios=" $(gate_scenarios_of skippedWorkScenarios) "
counts_probe_fallbacks() {
  [[ "$probe_fallback_scenarios" == *" $1 "* ]]
}
counts_skipped_work() {
  [[ "$skipped_work_scenarios" == *" $1 "* ]]
}
reads_api_log() {
  counts_probe_fallbacks "$1" || counts_skipped_work "$1"
}

# The scenarios whose record keeps the CPU time per request: those without a k6 setup() that signs users in, whose
# sign-ins and searches the containers' CPU time would include.
keeps_cpu_time() {
  [[ "$1" != *-signed-in && "$1" != provider-offer-update ]]
}

count_rows() {
  local table="$1" table_exists
  table_exists="$("${compose[@]}" exec -T postgres psql -U itsnearby -d itsnearby -tAc \
    "SELECT to_regclass('$table') IS NOT NULL")"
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
dirty_relevant_paths=(backend infra perf ":(exclude)perf/history" ":(exclude)perf/out" ":(exclude)perf/*.md"
  ":(exclude)perf/relevance")
git_sha="$(git -C "$repo_root" rev-parse --short HEAD)"
if [[ -n "$(git -C "$repo_root" status --porcelain -- "${dirty_relevant_paths[@]}")" ]]; then
  git_sha="$git_sha-dirty"
fi

# One run at a time (perf/lib/run-lock.sh): a second run, or a relevance run (perf/relevance/run.sh), would swap the
# stack or change the documents under this one.
source "$repo_root/perf/lib/run-lock.sh"

control_worktree=""
control_sha=""
session=""
are_documents_loaded=false

# Takes away what this run, or one killed before it could, loaded: the owners first, as the worker stops for them.
remove_loaded_rows() {
  remove_provider_owners
  remove_provider_branches "$synthetic_business_slug_prefix"
  remove_search_documents "$synthetic_document_id_prefix"
  remove_catalog_rows "$synthetic_document_id_prefix"
  remove_seed_index_states "$synthetic_document_id_prefix" "$synthetic_seed_last_prefix"
}

clean_up() {
  # Plan logging left on would log every statement of every later session.
  if [[ "$is_plan_pass_running" == true ]]; then end_plan_pass || true; fi
  if [[ "$are_documents_loaded" == true ]]; then remove_loaded_rows; fi
  if [[ -n "$control_worktree" ]]; then
    # Leave the stack running this checkout's code, as a run without --control does.
    if [[ "$stack_source" == "$control_worktree" ]]; then start_stack_from "$repo_root" || true; fi
    git -C "$repo_root" worktree remove --force "$control_worktree" || true
  fi
  release_run_lock
}
# Set before the lock is taken, so an interrupt once its process id is written still gives it back.
trap clean_up EXIT

take_run_lock

# --control: the parent's checkout lives in a worktree beside this one for the length of the run.
if [[ -n "$control_ref" ]]; then
  control_sha="$(git -C "$repo_root" rev-parse --short "$control_ref^{commit}")"
  # A control is what this checkout changed (DEC-022: the parent); any other commit would judge it against
  # unrelated code, and an older schema would only run on this checkout's migrations by luck.
  if ! git -C "$repo_root" merge-base --is-ancestor "$control_sha" HEAD; then
    echo "--control $control_ref must be an ancestor of HEAD, e.g. \"\$(git merge-base main HEAD)\"." >&2
    exit 2
  fi
  # A control's API starts from its own compose file: one without the port's variable publishes 5080 whatever this run
  # asks for, and the run would call the wrong port, or another stack's API.
  if [[ "$api_host_port" != 5080 ]] &&
    ! git -C "$repo_root" grep --quiet API_HOST_PORT "$control_sha" -- infra/docker-compose.yml; then
    echo "--control $control_ref publishes its API on port 5080 only, not on $api_host_port:" \
      "leave API_HOST_PORT out for this run." >&2
    exit 2
  fi
  control_directory="$repo_root/../$(basename "$repo_root")-perf-control"
  # A run killed outright (no EXIT trap) leaves it, and possibly the stack on its code; Docker can also leave an
  # empty bind-mount path there after git removed the worktree. Never removed here: it may hold someone's work.
  if [[ -e "$control_directory" ]]; then
    echo "$control_directory already exists, left by an interrupted run: 'git worktree remove --force' it (or" \
      "delete it if git no longer lists it) and run again." >&2
    exit 2
  fi
  git -C "$repo_root" worktree add --quiet --detach "$control_directory" "$control_sha"
  # Only now is it this run's to remove.
  control_worktree="$control_directory"
  session="control-$control_sha-$(date -u +%Y%m%dT%H%M%SZ)"
fi

# This checkout first, so its migrations have run before its SQL loads the documents; a --control run then switches
# to the control's code for the first phase.
start_stack_from "$repo_root"
# A run killed during its plan pass left the plan logging on (ALTER SYSTEM outlives the container), which the
# measured runs would pay for.
set_plan_logging off
# The relevance seed (perf/relevance/run.sh) would sit among the measured documents; it is never removed here, as a
# relevance run from another shell may be using it (lib/stack.sh).
relevance_seed_count="$(count_search_documents "$relevance_seed_id_prefix")"
if [[ "$relevance_seed_count" != 0 ]]; then
  echo "search.search_documents holds $relevance_seed_count relevance seed documents (perf/relevance/run.sh): a" \
    "relevance run from another shell is using them, or a killed one left them. When none is running, delete ids" \
    "$relevance_seed_id_prefix-* and run again." >&2
  exit 2
fi
# A run killed before its clean-up left its documents; remove them, and their dead rows, before loading.
are_documents_loaded=true
remove_loaded_rows
echo "Loading $document_count synthetic search documents (${search_documents_sql#"$repo_root/"})..."
psql_in_stack -v document_count="$document_count" < "$search_documents_sql"
# ST-040 slice 2: a search drops a card whose branch isn't public (07 SR-2 step 4), so the documents need branches.
echo "Loading their businesses and branches, $open_percent % open now and $special_percent % with special hours" \
  "today (perf/data/provider-branches.sql)..."
load_provider_branches "$synthetic_document_id_prefix" "$synthetic_business_slug_prefix" "$open_percent" \
  "$special_percent"
if [[ " ${scenarios[*]} " == *" provider-offer-update "* ]]; then
  echo "Loading 100 shop owners (perf/data/provider-owners.sql)..."
  psql_in_stack < "$provider_owners_sql"
fi
if [[ "$open_percent" != "$default_open_percent" ]]; then
  search_documents_version="$search_documents_version-open-$open_percent"
fi
if [[ "$special_percent" != 0 ]]; then
  search_documents_version="$search_documents_version-special-$special_percent"
fi
if [[ "$is_stock_stale" == 1 ]]; then
  echo "Making every synthetic offer's stock confirmation 8 days old (PERF_STALE_STOCK)..."
  psql_in_stack -c "UPDATE search.search_documents SET stock_confirmed_at = now() - interval '8 days'
    WHERE doc_kind = 'OFFER' AND $(id_prefix_condition "$synthetic_document_id_prefix")"
  psql_in_stack -c "VACUUM (ANALYZE) search.search_documents"
  search_documents_version="$search_documents_version-stale-stock"
fi
# A version with a suffix is a JSON string; the plain shape version stays a number, as in the history.
if [[ ! "$search_documents_version" =~ ^[0-9]+$ ]]; then
  search_documents_version="\"$search_documents_version\""
fi
dataset="$(dataset_json)"
mkdir -p "$repo_root/perf/out"
# The k6 image runs as a non-root user (uid 12345); on Linux it can't write to a runner-owned 755 directory.
chmod a+rwx "$repo_root/perf/out"

failed_scenarios=()

# Runs scenario $1's k6 script under the k6 profile $2 against the running stack, with k6 run options $3...; the
# summary, when k6 writes one, lands in perf/out/<scenario>.json.
run_k6() {
  local scenario="$1" k6_profile="$2"
  shift 2
  MSYS_NO_PATHCONV=1 docker run --rm --network "$compose_network" -v "$host_perf_directory:/perf" \
    -e BASE_URL="$api_base_url_in_network" -e PERF_PROFILE="$k6_profile" -e PERF_SEARCH_DOCUMENTS="$document_count" \
    "$k6_image" run --quiet "$@" "/perf/k6/$scenario.js"
}

# Lists scenario $2 as unmeasured in the phase directory $1, saying why ($3..., joined like echo's arguments).
leave_unmeasured() {
  echo "${@:3}" >&2
  echo "$2" >>"$1/unmeasured"
}

# Appends to the meta file $3 the API log counts scenario $1's record carries, counted after the marker line $2;
# fails when the log can't be read or no longer holds the marker.
append_api_log_counts() {
  local scenario="$1" log_counts probe_fallbacks skipped_work
  log_counts="$(count_api_log_lines_after "$2")" || return 1
  read -r probe_fallbacks skipped_work <<<"$log_counts"
  {
    if counts_probe_fallbacks "$scenario"; then echo "probe_fallbacks=$probe_fallbacks"; fi
    if counts_skipped_work "$scenario"; then echo "skipped_work=$skipped_work"; fi
  } >>"$3"
}

# Warms the API and database up for scenario $2 of the phase directory $1: the same requests under the `warmup`
# profile (perf/k6/lib/profiles.js), unrecorded (no summary, no thresholds). With thresholds off, k6 fails only when it
# can't run at all (a bad flag, script or config, or a Docker error); measuring then would be the cold run the warm-up
# prevents, so it lists the scenario in unmeasured and fails. So does output it can't remove, which must never be
# recorded as the measured run.
warm_up_scenario() {
  local phase_directory="$1" scenario="$2" warmup_exit_code=0
  run_k6 "$scenario" warmup --summary-mode=disabled --no-thresholds || warmup_exit_code=$?
  if ! rm -f "$repo_root/perf/out/$scenario.json"; then
    leave_unmeasured "$phase_directory" "$scenario" \
      "Could not remove what the warm-up of $scenario wrote; not measuring it."
    return 1
  fi
  if [[ "$warmup_exit_code" -ne 0 ]]; then
    leave_unmeasured "$phase_directory" "$scenario" \
      "Warm-up of $scenario failed (exit $warmup_exit_code); not measuring it."
    return 1
  fi
}

# Measures scenario $2 of phase $1 into the phase directory $3: <scenario>.json (the k6 summary) and <scenario>.meta
# (its end time, k6 exit code, API log counts and CPU time), or lists it in unmeasured.
measure_scenario() {
  local phase="$1" scenario="$2" phase_directory="$3"
  local run_marker="" mark_exit_code=0 cpu_usec_before="" k6_exit_code=0
  echo "== $phase: $scenario ($profile @ $perf_environment, dataset $dataset)"
  if ! wait_for_indexing; then
    leave_unmeasured "$phase_directory" "$scenario" \
      "The index wasn't up to date before the $scenario run; not measuring it."
    return
  fi
  warm_up_scenario "$phase_directory" "$scenario" || return 0
  if reads_api_log "$scenario"; then
    run_marker="perf-run-mark $phase $scenario $(date +%s%N)-$RANDOM"
    mark_api_log "$run_marker" || mark_exit_code=$?
    if [[ "$mark_exit_code" -ne 0 ]]; then
      leave_unmeasured "$phase_directory" "$scenario" \
        "Could not mark the API log before the $scenario run (exit $mark_exit_code); not measuring it."
      return
    fi
  fi
  if keeps_cpu_time "$scenario"; then cpu_usec_before="$(stack_cpu_usec)" || cpu_usec_before=""; fi
  run_k6 "$scenario" "$profile" || k6_exit_code=$?
  printf 'date=%s\nk6_exit_code=%s\n' "$(date -u +%Y-%m-%dT%H:%M:%S.000Z)" "$k6_exit_code" \
    >"$phase_directory/$scenario.meta"
  # No gate reads the CPU time, so a run is worth recording without it.
  if keeps_cpu_time "$scenario" && ! append_cpu_time "$cpu_usec_before" "$phase_directory/$scenario.meta"; then
    echo "Could not read the containers' CPU time; the $scenario record has none." >&2
  fi
  if reads_api_log "$scenario" &&
    ! append_api_log_counts "$scenario" "$run_marker" "$phase_directory/$scenario.meta"; then
    leave_unmeasured "$phase_directory" "$scenario" "The API log can't be read or no longer holds the start of" \
      "the $scenario run (rotated, or the container was recreated), so its probe fallbacks and skipped work can't" \
      "be counted; not recording it."
    return
  fi
  # k6 writes no summary when it can't start; record_scenario then says so through record.mjs.
  if [[ -f "$repo_root/perf/out/$scenario.json" ]]; then
    mv "$repo_root/perf/out/$scenario.json" "$phase_directory/"
  fi
}

# Keeps the plans of scenario $2's requests in the phase directory $1 as <scenario>.plans.log; fails when the pass
# can't run or its plans can't be read back from the log. Plan logging must be on.
capture_scenario_plans() {
  local phase_directory="$1" scenario="$2" marker log_since_seconds
  # The Docker engine's clock (a VM's, on Windows) can trail this one by a few seconds.
  log_since_seconds="$(($(date +%s) - 60))"
  marker="perf-plans $scenario $(date +%s%N)-$RANDOM"
  mark_postgres_log "$marker start" || return 1
  # The k6 profile is perf/k6/lib/profiles.js's planPassProfileName.
  run_k6 "$scenario" plans --summary-mode=disabled --no-thresholds || return 1
  rm -f "$repo_root/perf/out/$scenario.json"
  mark_postgres_log "$marker end" || return 1
  postgres_log_between "$log_since_seconds" "$marker start" "$marker end" >"$phase_directory/$scenario.plans.log"
}

# Runs the plan pass over the measured scenarios of the phase directory $1. The run stops if the logging can't be
# switched off again: the next phase would measure it.
capture_phase_plans() {
  local phase_directory="$1" scenario
  echo "Plan pass (07 SR-3): keeping the plans of each scenario's statements..."
  is_plan_pass_running=true
  if ! "${compose[@]}" stop worker >/dev/null || ! set_plan_logging on; then
    echo "Could not start the plan pass; this phase's records have no plans." >&2
    end_plan_pass
    return
  fi
  for scenario in "${scenarios[@]}"; do
    if grep -qx "$scenario" "$phase_directory/unmeasured" 2>/dev/null; then continue; fi
    if ! capture_scenario_plans "$phase_directory" "$scenario"; then
      rm -f "$phase_directory/$scenario.plans.log"
      echo "Could not keep the plans of $scenario; its record has none." >&2
    fi
  done
  end_plan_pass
}

# Switches the plan logging off and starts the worker again; clean_up calls it after an interrupted pass.
end_plan_pass() {
  set_plan_logging off
  "${compose[@]}" start worker >/dev/null
  is_plan_pass_running=false
}

# Measures every scenario against the running stack into perf/out/<phase>/, and keeps its plans unless the phase is a
# step of --rates. The k6 scripts always come from this checkout, so a control phase sends the same requests.
measure_phase() {
  local phase="$1" scenario
  local phase_directory="$repo_root/perf/out/$phase"
  rm -rf "$phase_directory"
  mkdir -p "$phase_directory"
  for scenario in "${scenarios[@]}"; do
    measure_scenario "$phase" "$scenario" "$phase_directory"
  done
  if [[ -z "$rates" ]]; then capture_phase_plans "$phase_directory"; fi
}

# Prints the value of $2 in the meta file $1 (empty when absent).
meta_value() {
  sed -n "s/^$2=//p" "$1"
}

# Records scenario $2 of the phase directory $1 as commit $3's run, with further record.mjs options $4...; fails
# when the scenario wasn't measured, can't be recorded or fails the gate (record.mjs never fails a control run).
record_scenario() {
  local phase_directory="$1" scenario="$2" phase_sha="$3"
  local meta="$phase_directory/$scenario.meta" plans_log="$phase_directory/$scenario.plans.log" record_arguments=()
  local cpu_usec
  shift 3
  if grep -qx "$scenario" "$phase_directory/unmeasured" 2>/dev/null || [[ ! -f "$meta" ]]; then return 1; fi
  if [[ -f "$plans_log" ]]; then record_arguments+=(--plans-log "$plans_log"); fi
  if counts_probe_fallbacks "$scenario"; then
    record_arguments+=(--probe-fallbacks "$(meta_value "$meta" probe_fallbacks)")
  fi
  if counts_skipped_work "$scenario"; then
    record_arguments+=(--skipped-work "$(meta_value "$meta" skipped_work)")
  fi
  cpu_usec="$(meta_value "$meta" cpu_usec)"
  if [[ -n "$cpu_usec" ]]; then record_arguments+=(--cpu-usec "$cpu_usec"); fi
  node "$repo_root/perf/record.mjs" --summary "$phase_directory/$scenario.json" --scenario "$scenario" \
    --profile "$profile" --environment "$perf_environment" --git-sha "$phase_sha" --dataset "$dataset" \
    --note "$note" --date "$(meta_value "$meta" date)" --history-dir "$repo_root/perf/history" \
    --gate "$repo_root/perf/gate.json" --decision-log "$decision_log" \
    ${record_arguments[@]+"${record_arguments[@]}"} "$@"
}

# Records every measured scenario of a phase: record_phase <phase> <git sha> [control|change|step]. With a role the
# runs join the --control or --rates session. A run that wasn't measured, crossed a k6 threshold (exit 99) or failed the
# gate (NFR target, > 10 % regression, errors, probe fallbacks, skipped work) is listed in failed_scenarios; a control
# run never is: it measures the parent. With --rates nothing reads the list: report_steady_rates ends the run. When
# the indexer rewrote a seeded document during the phase, nothing is recorded and the run exits 1 (ST-051 design
# §18).
record_phase() {
  local phase="$1" phase_sha="$2" role="${3:-}" scenario record_exit_code
  refuse_reindexed_seed "$synthetic_document_id_prefix" "$synthetic_seed_last_prefix" "$document_count" || exit 1
  local phase_directory="$repo_root/perf/out/$phase" judging_arguments=()
  if [[ -n "$role" ]]; then judging_arguments+=(--role "$role" --session "$session"); fi
  if [[ -n "$accepted_regression" ]]; then judging_arguments+=(--accept-regression "$accepted_regression"); fi
  for scenario in "${scenarios[@]}"; do
    record_exit_code=0
    record_scenario "$phase_directory" "$scenario" "$phase_sha" ${judging_arguments[@]+"${judging_arguments[@]}"} ||
      record_exit_code=$?
    if [[ "$role" == control ]]; then
      if [[ "$record_exit_code" -ne 0 ]]; then
        echo "Could not record the $scenario control run (exit $record_exit_code)." >&2
      fi
    elif [[ "$record_exit_code" -ne 0 ]] ||
      [[ "$(meta_value "$phase_directory/$scenario.meta" k6_exit_code)" -ne 0 ]]; then
      failed_scenarios+=("$scenario")
    fi
  done
}

# Prints each scenario's steps of the --rates session with the highest rate it held; fails when a step has no record.
report_steady_rates() {
  local scenario unrecorded_scenarios=()
  for scenario in "${scenarios[@]}"; do
    printf '\n%s at steady rates (%s @ %s, dataset %s, session %s)\n\n' \
      "$scenario" "$git_sha" "$perf_environment" "$dataset" "$session"
    node "$repo_root/perf/steady-rates.mjs" --scenario "$scenario" --session "$session" --rates "$rates" \
      --history-dir "$repo_root/perf/history" || unrecorded_scenarios+=("$scenario")
  done
  if [[ ${#unrecorded_scenarios[@]} -gt 0 ]]; then
    echo "Not every rate was recorded: ${unrecorded_scenarios[*]}" >&2
    return 1
  fi
}

if [[ -n "$control_ref" ]]; then
  start_stack_from "$control_worktree"
  measure_phase control-before
  start_stack_from "$repo_root"
  measure_phase change
  start_stack_from "$control_worktree"
  measure_phase control-after
  # Controls first, so the change is judged against both.
  record_phase control-before "$control_sha" control
  record_phase control-after "$control_sha" control
  record_phase change "$git_sha" change
elif [[ -n "$rates" ]]; then
  session="steady-$git_sha-$(date -u +%Y%m%dT%H%M%SZ)"
  for rate in ${rates//,/ }; do
    profile="steady-$rate"
    measure_phase "$profile"
    record_phase "$profile" "$git_sha" step
  done
  # set -e ends the run here when a rate has no record.
  report_steady_rates
  exit 0
else
  measure_phase run
  record_phase run "$git_sha"
fi

if [[ ${#failed_scenarios[@]} -gt 0 ]]; then
  echo "Perf gate FAILED: ${failed_scenarios[*]}" >&2
  exit 1
fi
echo "Perf gate passed: ${scenarios[*]}"
