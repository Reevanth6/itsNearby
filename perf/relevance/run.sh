#!/usr/bin/env bash
# Runs the NFR-05 relevance corpus (corpus.jsonl) against the local compose stack over the fixed seed (documents.json,
# loaded by seed.sql) and records the run in perf/relevance/history (ST-034, DEC-022). See perf/relevance/README.md.
# Usage: perf/relevance/run.sh [--note "text"]
# Exits 1 when the run fails the gate (gate.json), 2 on a usage error or when another perf run holds the lock.
# Env: PERF_RUN_LOCK overrides the run lock directory (perf/lib/run-lock.sh).
set -euo pipefail

repo_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
relevance_directory="$repo_root/perf/relevance"
# compose, wait_for_ready_api and psql_in_stack, shared with perf/run.sh.
source "$repo_root/perf/lib/stack.sh"

note=""
while [[ $# -gt 0 ]]; do
  case "$1" in
    --note) note="$2"; shift 2 ;;
    *) echo "Usage: perf/relevance/run.sh [--note \"text\"]" >&2; exit 2 ;;
  esac
done

# What the run measures: the search code and database, the seed and the corpus. A run with any of them changed and
# not committed is recorded as -dirty and never becomes a later run's reference.
dirty_relevant_paths=(backend infra perf/relevance perf/lib perf/compose.perf.yml
  ":(exclude)perf/relevance/history" ":(exclude)perf/relevance/*.md")
git_sha="$(git -C "$repo_root" rev-parse --short HEAD)"
if [[ -n "$(git -C "$repo_root" status --porcelain -- "${dirty_relevant_paths[@]}")" ]]; then
  git_sha="$git_sha-dirty"
fi

# One run at a time (perf/lib/run-lock.sh): a perf run (perf/run.sh) loads its own documents, and seed.sql refuses
# to load next to them.
source "$repo_root/perf/lib/run-lock.sh"

# The seed's ids (seed.sql); removed on exit to leave the local database as it was, and before loading in case a
# killed run left them. The VACUUM frees their pages, as perf/run.sh does for its documents.
seed_document_ids="id BETWEEN '00000000-0000-7000-9100-000000000000' AND '00000000-0000-7000-9100-ffffffffffff'"
remove_seed_documents() {
  psql_in_stack -c "DELETE FROM search.search_documents WHERE $seed_document_ids" >/dev/null || true
  psql_in_stack -c "VACUUM search.search_documents" >/dev/null || true
}

is_stack_started=false
clean_up() {
  if [[ "$is_stack_started" == true ]]; then remove_seed_documents; fi
  release_run_lock
}
trap clean_up EXIT
take_run_lock

echo "Starting the stack with perf settings (perf/compose.perf.yml)..."
"${compose[@]}" up -d --build --quiet-pull
is_stack_started=true
wait_for_ready_api

remove_seed_documents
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

echo "Running the corpus..."
node "$repo_root/perf/relevance/evaluate.mjs" --base-url "$api_base_url_on_host" --git-sha "$git_sha" \
  --relevance-dir "$relevance_directory" --note "$note"
