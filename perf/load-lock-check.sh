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
racing_document_count=5
blocked_document_count=5
wait_seconds=30

are_documents_ours=false
gate_session_input=""
gate_session_process=""
racing_load=""
output_directory=""
clean_up() {
  # The gate first: the racing load waits on it, and must end before its documents are removed.
  open_gate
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

# Loads the relevance seed as perf/relevance/run.sh does, psql's output into the file $1; the statement $2, when
# given, runs first in its session.
load_relevance_seed() {
  {
    printf '%s\n' "${2:-}"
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

# Polls the query $2 until it answers t, for at most wait_seconds; fails saying it was waiting until $1, or when the
# process $3 (when given) ended first.
wait_until() {
  local deadline=$((SECONDS + wait_seconds))
  until [[ "$(psql_in_stack -tA -c "$2")" == t ]]; do
    if [[ -n "${3:-}" ]] && ! kill -0 "$3" 2>/dev/null; then fail "the load ended before $1"; fi
    [[ "$SECONDS" -lt "$deadline" ]] || fail "waited ${wait_seconds}s, and still not $1"
    sleep 0.2
  done
}

# Read from pg_locks: trying the advisory lock from here could take it at the moment a load tries, and refuse that
# load. Advisory locks are per database; a bigint key shows as its high (classid) and low (objid) 32 bits.
is_load_lock_held_query="SELECT EXISTS (SELECT 1 FROM pg_locks WHERE locktype = 'advisory' AND granted
  AND database = (SELECT oid FROM pg_database WHERE datname = current_database()) AND objsubid = 1
  AND ((classid::bigint << 32) | objid::bigint) = hashtextextended('$lock_key', 0))"
is_gate_closed_query="SELECT EXISTS (SELECT 1 FROM pg_locks WHERE locktype = 'relation' AND granted
  AND relation = 'search.search_documents'::regclass AND mode = 'ShareLock')"
is_load_waiting_at_gate_query="SELECT EXISTS (SELECT 1 FROM pg_locks WHERE locktype = 'relation' AND NOT granted
  AND relation = 'search.search_documents'::regclass)"

# The gate forces the race (CS-48): a session holding search.search_documents in SHARE mode lets a load take the
# advisory lock and run its check (both only read), then holds it at its first write until the gate opens. The
# session reads its statements from a pipe, so closing the pipe ends it, and its transaction, on every path.
# Bash unsets a coprocess's variables once it ends, so its input and process id are kept here.
close_gate() {
  coproc gate_session { psql_in_stack >/dev/null 2>&1; }
  gate_session_input="${gate_session[1]}"
  gate_session_process="$gate_session_PID"
  printf 'BEGIN;\nLOCK TABLE search.search_documents IN SHARE MODE;\n' >&"$gate_session_input"
  wait_until "the gate is closed" "$is_gate_closed_query" "$gate_session_process"
}
open_gate() {
  if [[ -z "$gate_session_input" ]]; then return 0; fi
  local input="$gate_session_input"
  gate_session_input=""
  # In a subshell: a gate session that already ended would end this script with SIGPIPE.
  (printf 'COMMIT;\n' >&"$input") 2>/dev/null || true
  exec {input}>&-
  wait "$gate_session_process" || true
}

# A shell whose run lock lives elsewhere (perf/lib/run-lock.sh) may have a run going: its documents are never ours.
for id_prefix in "$synthetic_document_id_prefix" "$relevance_seed_id_prefix"; do
  loaded_count="$(count_search_documents "$id_prefix")"
  if [[ "$loaded_count" != 0 ]]; then
    echo "$loaded_count documents with ids $id_prefix-* are loaded: a run from another shell, or a killed one." \
      "When none is running, delete them and run again." >&2
    exit 2
  fi
done
are_documents_ours=true
output_directory="$(mktemp -d)"

echo "1. While a perf load holds the lock, a relevance load is refused by the lock and writes nothing"
close_gate
load_synthetic_documents "$racing_document_count" "$output_directory/racing" &
racing_load=$!
wait_until "the perf load holds the lock" "$is_load_lock_held_query" "$racing_load"
wait_until "the perf load waits at the gate" "$is_load_waiting_at_gate_query" "$racing_load"
exit_code=0
# A seed load the lock didn't refuse would wait at the gate too: its lock timeout fails it instead.
load_relevance_seed "$output_directory/seed" "SET lock_timeout = '${wait_seconds}s';" || exit_code=$?
expect_refused "$exit_code" "$output_directory/seed" "$lock_refusal"
open_gate
wait "$racing_load" || fail "the racing load failed: $(cat "$output_directory/racing")"
racing_load=""
expect_document_count "$synthetic_document_id_prefix" "$racing_document_count"
expect_document_count "$relevance_seed_id_prefix" 0

echo "2. Once the perf load has committed, the relevance load is refused by its check"
exit_code=0
load_relevance_seed "$output_directory/seed" || exit_code=$?
expect_refused "$exit_code" "$output_directory/seed" "holds $racing_document_count documents besides the relevance seed"
expect_document_count "$relevance_seed_id_prefix" 0
remove_search_documents "$synthetic_document_id_prefix"

echo "3. Once a relevance load has committed, a perf load is refused by its check"
load_relevance_seed "$output_directory/seed" || fail "the relevance seed didn't load: $(cat "$output_directory/seed")"
exit_code=0
load_synthetic_documents "$blocked_document_count" "$output_directory/blocked" || exit_code=$?
expect_refused "$exit_code" "$output_directory/blocked" "holds the relevance seed"
expect_document_count "$synthetic_document_id_prefix" 0

echo "load lock check: passed"
