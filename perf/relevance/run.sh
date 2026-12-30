#!/usr/bin/env bash
# Runs the NFR-05 relevance corpus (corpus.jsonl) against the local compose stack over the fixed seed (documents.json,
# loaded by seed.sql) and records the run in perf/relevance/history (ST-034, DEC-022). See perf/relevance/README.md.
# Usage: perf/relevance/run.sh [--note "text"] [--require-reference]
#   --require-reference fails the run when the history holds no reference run of the corpus (the nightly job).
# Exits 1 when the run fails the gate (gate.json) or can't be recorded (a search fell back after a slow probe, or the
# API log can't be read, or the indexer rewrote a seeded document during the run: ST-051 design §18), 2 on a usage
# error or when another perf run holds the lock, 3 when seed.sql refuses to load
# (other search documents, another load under way, an unknown category slug) or fails (psql's ON_ERROR_STOP code).
# Env: PERF_RUN_LOCK overrides the run lock directory (perf/lib/run-lock.sh); COMPOSE_PROJECT_NAME and the
# port variables of infra/docker-compose.yml give the run a stack of its own beside the shared one (perf/README.md).
set -euo pipefail

repo_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
relevance_directory="$repo_root/perf/relevance"
# compose, wait_for_ready_api, psql_in_stack, remove_search_documents and mark_api_log, shared with perf/run.sh.
source "$repo_root/perf/lib/stack.sh"
# count_api_log_lines_after, shared with perf/run.sh.
source "$repo_root/perf/lib/log-readers.sh"

refuse_usage() {
  echo "Usage: perf/relevance/run.sh [--note \"text\"] [--require-reference]" >&2
  exit 2
}

note=""
require_reference=()
while [[ $# -gt 0 ]]; do
  case "$1" in
    --note)
      if [[ $# -lt 2 ]]; then refuse_usage; fi
      note="$2"
      shift 2
      ;;
    --require-reference)
      require_reference=(--require-reference)
      shift
      ;;
    *) refuse_usage ;;
  esac
done

# What the run measures: the search code and database, the seed and the corpus. A run with any of them changed and
# not committed is recorded as -dirty and never becomes a later run's reference.
dirty_relevant_paths=(backend infra perf/relevance perf/lib perf/data/provider-branches.sql perf/compose.perf.yml
  ":(exclude)perf/relevance/history" ":(exclude)perf/relevance/*.md")
git_sha="$(git -C "$repo_root" rev-parse --short HEAD)"
if [[ -n "$(git -C "$repo_root" status --porcelain -- "${dirty_relevant_paths[@]}")" ]]; then
  git_sha="$git_sha-dirty"
fi

# One run at a time (perf/lib/run-lock.sh): a perf run (perf/run.sh) loads its own documents, and seed.sql refuses
# to load next to them.
source "$repo_root/perf/lib/run-lock.sh"

# The seed is removed on exit to leave the local database as it was.
is_stack_started=false
clean_up() {
  if [[ "$is_stack_started" == true ]]; then
    remove_provider_branches "$relevance_business_slug_prefix"
    remove_search_documents "$relevance_seed_id_prefix"
    remove_seed_index_states "$relevance_seed_id_prefix" "$relevance_seed_last_prefix"
  fi
  release_run_lock
}
trap clean_up EXIT
take_run_lock

echo "Starting the stack with perf settings (perf/compose.perf.yml)..."
"${compose[@]}" up -d --build --quiet-pull
is_stack_started=true
wait_for_ready_api

# A run killed outright (no EXIT trap) left its seed; remove it, and its dead rows, before loading. seed.sql refuses
# to load next to any other document, such as a perf run's synthetic ones (lib/stack.sh).
remove_provider_branches "$relevance_business_slug_prefix"
remove_search_documents "$relevance_seed_id_prefix"
remove_seed_index_states "$relevance_seed_id_prefix" "$relevance_seed_last_prefix"
# A speed run killed outright left its shop owners' offers, which the worker keeps in the index (lib/stack.sh).
remove_provider_owners
echo "Loading the relevance seed (perf/relevance/documents.json)..."
# seed.sql reads the documents from relevance_input, in the same psql session. The JSON goes in a dollar-quoted
# literal, so it must not hold the quote's tag.
documents_json="$(cat "$relevance_directory/documents.json")"
if [[ "$documents_json" == *'$relevance$'* ]]; then
  echo "documents.json must not hold the text \$relevance\$ (seed.sql's quote tag)." >&2
  exit 2
fi
{
  printf 'CREATE TEMPORARY TABLE relevance_input AS SELECT $relevance$%s$relevance$::jsonb AS documents;\n' \
    "$documents_json"
  cat "$relevance_directory/seed.sql"
} | psql_in_stack
# ST-040 slice 2: a search drops a card whose branch isn't public (07 SR-2 step 4), so the seed needs branches. The
# corpus sets no openNow or liveStatus filter, so the open share doesn't change what it judges.
load_provider_branches "$relevance_seed_id_prefix" "$relevance_business_slug_prefix" 50
seed_count="$(count_search_documents "$relevance_seed_id_prefix")"

evaluate=(node "$repo_root/perf/relevance/evaluate.mjs")
# A cold API or database is slow on its first searches: a probe slower than Search:ProbeTimeoutMs makes the search
# fall back to 10 km (07 SR-7), where a sparse-area query can't find what it should. The warm-up sends every query
# once and keeps nothing.
echo "Warming up (every query once; nothing kept)..."
"${evaluate[@]}" measure --base-url "$api_base_url_on_host" --relevance-dir "$relevance_directory"

# The measured run's probe fallbacks are counted in the API log after a marker line, as perf/run.sh counts them; the
# record step refuses a run with any, so the pass rate measures the ranking, not the machine.
results_path="$repo_root/perf/out/relevance/results.json"
rm -f "$results_path"
run_marker="relevance-run-mark $(date +%s%N)-$RANDOM"
if ! mark_api_log "$run_marker"; then
  echo "Could not mark the API log before the run, so its probe fallbacks can't be counted; nothing recorded." >&2
  exit 1
fi
echo "Running the corpus..."
"${evaluate[@]}" measure --base-url "$api_base_url_on_host" --relevance-dir "$relevance_directory" \
  --output "$results_path"
if ! log_counts="$(count_api_log_lines_after "$run_marker")"; then
  echo "The API log can't be read or no longer holds the start of the run (rotated, or the container was" \
    "recreated), so its probe fallbacks can't be counted; nothing recorded." >&2
  exit 1
fi
read -r probe_fallbacks _ <<<"$log_counts"
refuse_reindexed_seed "$relevance_seed_id_prefix" "$relevance_seed_last_prefix" "$seed_count" || exit 1

"${evaluate[@]}" record --results "$results_path" --git-sha "$git_sha" --probe-fallbacks "$probe_fallbacks" \
  ${require_reference[@]+"${require_reference[@]}"} --relevance-dir "$relevance_directory" --note "$note"
