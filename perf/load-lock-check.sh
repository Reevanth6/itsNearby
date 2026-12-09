#!/usr/bin/env bash
# Runs the two search-document loads against the local stack's Postgres to check the lock they share (ST-034,
# CS-46/CS-48): perf/data/search-documents.sql and perf/relevance/seed.sql each take the advisory lock
# perf:search-documents-load inside their transaction, then check for the other's documents, so of two loads at once
# the second is refused. perf/test/load-lock.test.mjs checks the files without Postgres.
# Needs the stack up with no perf or relevance run going: CI job perf runs it after perf/run.sh. Exits 1 at the first
# expectation that fails; removes what it loaded on exit.
set -euo pipefail

repo_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
# compose, psql_in_stack, the id prefixes, remove_search_documents and count_search_documents.
source "$repo_root/perf/lib/stack.sh"

lock_key="perf:search-documents-load"
lock_refusal="another search-document load holds the lock"
# Long enough for both refused loads to start while the lock is held, on a slow runner too.
lock_holding_seconds=15
synthetic_document_count=5
load_output="$(mktemp)"

fail() {
  echo "load lock check: $*" >&2
  exit 1
}

# Loads $synthetic_document_count synthetic documents, as perf/run.sh does; psql's output goes to $load_output.
load_synthetic_documents() {
  psql_in_stack -v document_count="$synthetic_document_count" <"$repo_root/perf/data/search-documents.sql" \
    >"$load_output" 2>&1
}

# Loads the relevance seed, as perf/relevance/run.sh does; psql's output goes to $load_output.
load_relevance_seed() {
  {
    printf 'CREATE TEMPORARY TABLE relevance_input AS SELECT $relevance$%s$relevance$::jsonb AS documents;\n' \
      "$(cat "$repo_root/perf/relevance/documents.json")"
    cat "$repo_root/perf/relevance/seed.sql"
  } | psql_in_stack >"$load_output" 2>&1
}

# Passes when the load just run ($1: its exit code) was refused (psql's ON_ERROR_STOP exit 3) saying $2.
expect_refused() {
  [[ "$1" -eq 3 ]] || fail "expected a refusal (exit 3), got exit $1: $(cat "$load_output")"
  grep -qF -- "$2" "$load_output" || fail "expected \"$2\", got: $(cat "$load_output")"
}

# Passes when $2 search documents have ids starting with the prefix $1.
expect_document_count() {
  local document_count
  document_count="$(count_search_documents "$1")"
  [[ "$document_count" == "$2" ]] || fail "expected $2 documents with ids $1-*, found $document_count"
}

# Checked before the trap is set: the clean-up must never remove a running perf or relevance run's documents.
expect_document_count "$synthetic_document_id_prefix" 0
expect_document_count "$relevance_seed_id_prefix" 0
clean_up() {
  remove_search_documents "$synthetic_document_id_prefix"
  remove_search_documents "$relevance_seed_id_prefix"
  rm -f "$load_output"
}
trap clean_up EXIT

echo "1. While another session holds the lock, both loads are refused and write nothing"
psql_in_stack <<<"BEGIN;
SELECT pg_advisory_xact_lock(hashtextextended('$lock_key', 0));
SELECT pg_sleep($lock_holding_seconds);
COMMIT;" >/dev/null &
lock_holder=$!
# The lock is held once a try from another session fails (a try that succeeds releases it with its statement).
until [[ "$(psql_in_stack -tA -c "SELECT pg_try_advisory_xact_lock(hashtextextended('$lock_key', 0))")" == f ]]; do
  sleep 0.2
done
exit_code=0
load_synthetic_documents || exit_code=$?
expect_refused "$exit_code" "$lock_refusal"
exit_code=0
load_relevance_seed || exit_code=$?
expect_refused "$exit_code" "$lock_refusal"
expect_document_count "$synthetic_document_id_prefix" 0
expect_document_count "$relevance_seed_id_prefix" 0
wait "$lock_holder"

echo "2. Once a perf load has committed, the relevance load is refused by its check"
load_synthetic_documents || fail "the synthetic documents didn't load: $(cat "$load_output")"
exit_code=0
load_relevance_seed || exit_code=$?
expect_refused "$exit_code" "holds $synthetic_document_count documents besides the relevance seed"
expect_document_count "$relevance_seed_id_prefix" 0
remove_search_documents "$synthetic_document_id_prefix"

echo "3. Once a relevance load has committed, the perf load is refused by its check"
load_relevance_seed || fail "the relevance seed didn't load: $(cat "$load_output")"
exit_code=0
load_synthetic_documents || exit_code=$?
expect_refused "$exit_code" "holds the relevance seed"
expect_document_count "$synthetic_document_id_prefix" 0

echo "load lock check: passed"
