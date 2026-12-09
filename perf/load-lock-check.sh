#!/usr/bin/env bash
# Runs the two search-document loads against the local stack's Postgres to check the lock they share (ST-034,
# CS-46/CS-48): perf/data/search-documents.sql and perf/relevance/seed.sql each take the advisory lock
# perf:search-documents-load inside their transaction, then check for the other's documents, so of two loads at once
# the second is refused. perf/test/load-lock.test.mjs checks the files without Postgres.
# Needs the stack up; takes the perf run lock (perf/lib/run-lock.sh), so it runs only when no perf or relevance run
# is going. CI job perf runs it after perf/run.sh. Exits 1 at the first expectation that fails, 2 when a run holds
# the lock or another shell's documents are loaded; removes what it loaded on exit.
# Env: PERF_RUN_LOCK overrides the run lock directory.
set -euo pipefail

repo_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
# compose, psql_in_stack, the id prefixes, remove_search_documents and count_search_documents.
source "$repo_root/perf/lib/stack.sh"
source "$repo_root/perf/lib/run-lock.sh"

lock_key="perf:search-documents-load"
lock_refusal="another search-document load holds the lock"
# Large enough that the load is still running when the seed load starts (a few seconds on a runner).
racing_document_count=40000
blocked_document_count=5
lock_wait_tenths=300

are_documents_ours=false
racing_load=""
output_directory=""
clean_up() {
  # A load still running would commit after the removal below.
  if [[ -n "$racing_load" ]]; then wait "$racing_load" || true; fi
  if [[ "$are_documents_ours" == true ]]; then
    remove_search_documents "$synthetic_document_id_prefix"
    remove_search_documents "$relevance_seed_id_prefix"
  fi
  if [[ -n "$output_directory" ]]; then rm -rf "$output_directory"; fi
  release_run_lock
}
trap clean_up EXIT
take_run_lock

fail() {
  echo "load lock check: $*" >&2
  exit 1
}

# Loads $1 synthetic documents as perf/run.sh does, psql's output into the file $2.
load_synthetic_documents() {
  psql_in_stack -v document_count="$1" <"$repo_root/perf/data/search-documents.sql" >"$2" 2>&1
}

# Loads the relevance seed as perf/relevance/run.sh does, psql's output into the file $1.
load_relevance_seed() {
  {
    printf 'CREATE TEMPORARY TABLE relevance_input AS SELECT $relevance$%s$relevance$::jsonb AS documents;\n' \
      "$(cat "$repo_root/perf/relevance/documents.json")"
    cat "$repo_root/perf/relevance/seed.sql"
  } | psql_in_stack >"$1" 2>&1
}

# Passes when a load ($1: its exit code, $2: its output file) was refused (psql's ON_ERROR_STOP exit 3) saying $3.
expect_refused() {
  [[ "$1" -eq 3 ]] || fail "expected a refusal (exit 3), got exit $1: $(cat "$2")"
  grep -qF -- "$3" "$2" || fail "expected \"$3\", got: $(cat "$2")"
}

# Passes when $2 search documents have ids starting with the prefix $1.
expect_document_count() {
  local document_count
  document_count="$(count_search_documents "$1")"
  [[ "$document_count" == "$2" ]] || fail "expected $2 documents with ids $1-*, found $document_count"
}

# Whether a session holds the lock, read from pg_locks: trying the lock from here could take it at the moment the
# racing load tries, and refuse that load. A bigint key shows as its high (classid) and low (objid) 32 bits.
is_lock_held_query="SELECT EXISTS (SELECT 1 FROM pg_locks WHERE locktype = 'advisory' AND granted AND objsubid = 1
  AND ((classid::bigint << 32) | objid::bigint) = hashtextextended('$lock_key', 0))"

# Waits until the racing load holds the lock, at most lock_wait_tenths tenths of a second; fails when it ended first.
wait_for_lock_held_by_racing_load() {
  local waited_tenths=0
  until [[ "$(psql_in_stack -tA -c "$is_lock_held_query")" == t ]]; do
    kill -0 "$racing_load" 2>/dev/null ||
      fail "the racing load ended before it was seen holding the lock: $(cat "$output_directory/racing")"
    ((waited_tenths += 1))
    [[ "$waited_tenths" -lt "$lock_wait_tenths" ]] || fail "the racing load didn't take the lock in time"
    sleep 0.1
  done
}

# A shell whose run lock lives elsewhere (perf/lib/run-lock.sh) may have a run going: its documents are never ours.
for id_prefix in "$synthetic_document_id_prefix" "$relevance_seed_id_prefix"; do
  if [[ "$(count_search_documents "$id_prefix")" != 0 ]]; then
    echo "Documents with ids $id_prefix-* are loaded: a run from another shell, or a killed one. When none is" \
      "running, delete them and run again." >&2
    exit 2
  fi
done
are_documents_ours=true
output_directory="$(mktemp -d)"

echo "1. While a perf load runs, a relevance load is refused by the lock and writes nothing"
load_synthetic_documents "$racing_document_count" "$output_directory/racing" &
racing_load=$!
wait_for_lock_held_by_racing_load
exit_code=0
load_relevance_seed "$output_directory/seed" || exit_code=$?
expect_refused "$exit_code" "$output_directory/seed" "$lock_refusal"
wait "$racing_load" || fail "the racing load failed: $(cat "$output_directory/racing")"
racing_load=""
expect_document_count "$relevance_seed_id_prefix" 0

echo "2. Once the perf load has committed, the relevance load is refused by its check"
exit_code=0
load_relevance_seed "$output_directory/seed" || exit_code=$?
expect_refused "$exit_code" "$output_directory/seed" "documents besides the relevance seed"
expect_document_count "$relevance_seed_id_prefix" 0
remove_search_documents "$synthetic_document_id_prefix"

echo "3. Once a relevance load has committed, a perf load is refused by its check"
load_relevance_seed "$output_directory/seed" || fail "the relevance seed didn't load: $(cat "$output_directory/seed")"
exit_code=0
load_synthetic_documents "$blocked_document_count" "$output_directory/blocked" || exit_code=$?
expect_refused "$exit_code" "$output_directory/blocked" "holds the relevance seed"
expect_document_count "$synthetic_document_id_prefix" 0

echo "load lock check: passed"
