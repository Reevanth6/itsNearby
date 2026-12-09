#!/usr/bin/env bash
# Runs the two search-document loads against the local stack's Postgres to check the lock they share (ST-034,
# CS-46/CS-48): perf/data/search-documents.sql and perf/relevance/seed.sql each take the advisory lock
# perf:search-documents-load inside their transaction, then check for the other's documents, so of two loads at once
# the second is refused. perf/test/load-lock.test.mjs checks the files without Postgres.
# Needs the stack up and search.search_documents empty; takes the perf run lock (perf/lib/run-lock.sh), so it runs
# only when no perf or relevance run is going. CI job perf runs it after perf/run.sh. Exits 1 at the first
# expectation that fails, 2 when a run holds the lock or the table isn't empty; removes what it loaded on exit.
# Env: PERF_RUN_LOCK overrides the run lock directory.
set -euo pipefail

repo_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
# compose, psql_in_stack, the id prefixes, remove_search_documents and count_search_documents.
source "$repo_root/perf/lib/stack.sh"
source "$repo_root/perf/lib/run-lock.sh"
source "$repo_root/perf/lib/coprocess.sh"

lock_key="perf:search-documents-load"
lock_refusal="another search-document load holds the lock"
synthetic_document_count=5
wait_seconds=30

are_documents_ours=false
gate_session_input=""
gate_session_process=""
holding_load_process=""
output_directory=""
clean_up() {
  # The gate first: the holding load waits on it, and must end before its documents are removed.
  open_gate
  if [[ -n "$holding_load_process" ]]; then wait "$holding_load_process" || true; fi
  if [[ "$are_documents_ours" == true ]]; then
    remove_search_documents "$synthetic_document_id_prefix"
    remove_search_documents "$relevance_seed_id_prefix"
  fi
  if [[ -n "$output_directory" ]]; then rm -rf "$output_directory"; fi
  release_run_lock
}

fail() {
  echo "load lock check: $*" >&2
  exit 1
}

# Loads $synthetic_document_count synthetic documents as perf/run.sh does, psql's output into the file $1; the
# statement $2, when given, runs first in its session.
load_synthetic_documents() {
  { printf '%s\n' "${2:-}"; cat "$repo_root/perf/data/search-documents.sql"; } |
    psql_in_stack -v document_count="$synthetic_document_count" >"$1" 2>&1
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

# Polls the query $2 until it answers t, for at most wait_seconds; fails saying what it waited for ($1, which names
# the process) with the output of the process $3 (the file $4), when the process ends first or the time runs out.
wait_until() {
  local deadline=$((SECONDS + wait_seconds))
  until [[ "$(psql_in_stack -tA -c "$2")" == t ]]; do
    if ! kill -0 "$3" 2>/dev/null; then fail "the process ended while waiting for $1: $(cat "$4")"; fi
    [[ "$SECONDS" -lt "$deadline" ]] || fail "waited ${wait_seconds}s for: $1; its output so far: $(cat "$4")"
    sleep 0.2
  done
}

# Locks are read from pg_locks: trying the advisory lock from here could take it at the moment a load tries, and
# refuse that load. Locks are per database; a bigint advisory key shows as its high (classid) and low (objid) bits.
this_database="(SELECT oid FROM pg_database WHERE datname = current_database())"
documents_table="'search.search_documents'::regclass"
# Per run: two checks whose run locks live in different places (Git Bash and WSL, which number processes
# separately) mustn't see each other's gate.
gate_application_name="load-lock-check gate $$-$RANDOM$RANDOM"
# wait_until's deadline starts when the gate session is launched, its lock timeout only once docker has started psql
# and the session has run its SETs, so the margin covers that start: a gate kept waiting usually ends first, and
# wait_until shows its lock timeout error (on a slow Docker start, the deadline can still come first).
gate_lock_timeout_margin_seconds=5
gate_lock_timeout_seconds=$((wait_seconds - gate_lock_timeout_margin_seconds))
is_gate_closed_query="SELECT EXISTS (SELECT 1 FROM pg_locks lock JOIN pg_stat_activity activity USING (pid)
  WHERE lock.locktype = 'relation' AND lock.granted AND lock.mode = 'ShareLock' AND lock.database = $this_database
    AND lock.relation = $documents_table AND activity.application_name = '$gate_application_name')"
# One session holds the load lock and waits to write: a load stopped at the gate after passing the lock and check.
is_load_held_at_gate_query="SELECT EXISTS (SELECT 1 FROM pg_locks waiting JOIN pg_locks holding USING (pid)
  WHERE waiting.locktype = 'relation' AND NOT waiting.granted AND waiting.database = $this_database
    AND waiting.relation = $documents_table
    AND holding.locktype = 'advisory' AND holding.granted AND holding.database = $this_database
    AND holding.objsubid = 1
    AND ((holding.classid::bigint << 32) | holding.objid::bigint) = hashtextextended('$lock_key', 0))"

# The gate forces the race (CS-48): a session holding search.search_documents in SHARE mode lets a load take the
# advisory lock and run its check (both only read), then holds it at its first write until the gate opens. The
# session reads its statements from a pipe, so closing the pipe ends it, and its transaction, on every path. Its
# lock timeout ends it when another session's lock keeps the table (a load from a shell whose run lock lives
# elsewhere). Bash unsets a coprocess's variables once it ends, so its input and process id are kept.
close_gate() {
  coproc gate_session { psql_in_stack >"$output_directory/gate" 2>&1; }
  gate_session_input="${gate_session[1]}"
  gate_session_process="$gate_session_PID"
  send_to_gate_session "SET application_name = '$gate_application_name';" \
    "SET lock_timeout = '${gate_lock_timeout_seconds}s';" 'BEGIN;' 'LOCK TABLE search.search_documents IN SHARE MODE;'
  wait_until "the gate session to close the gate" "$is_gate_closed_query" "$gate_session_process" \
    "$output_directory/gate"
}
open_gate() {
  if [[ -z "$gate_session_input" ]]; then return 0; fi
  send_to_gate_session 'COMMIT;'
  local input="$gate_session_input"
  gate_session_input=""
  exec {input}>&-
  wait "$gate_session_process" || true
}
# Writes the statements $@ to the gate session. When the session already ended the write fails, and wait_until then
# shows the session's output (perf/lib/coprocess.sh).
send_to_gate_session() {
  write_to_coprocess "$gate_session_input" "$@" || true
}

# Starts the load $1 (load_synthetic_documents or load_relevance_seed) behind the closed gate, waits until it holds
# the lock there, then runs the load $2 and expects the lock to refuse it; opens the gate and lets $1 commit. $2 runs
# with a lock timeout: if the lock didn't refuse it, it would wait at the gate too.
race_at_gate() {
  local holding_load="$1" refused_load="$2" exit_code=0
  close_gate
  "$holding_load" "$output_directory/holding" &
  holding_load_process=$!
  wait_until "$holding_load to hold the lock at the gate" "$is_load_held_at_gate_query" "$holding_load_process" \
    "$output_directory/holding"
  "$refused_load" "$output_directory/refused" "SET lock_timeout = '${wait_seconds}s';" || exit_code=$?
  expect_refused "$exit_code" "$output_directory/refused" "$lock_refusal"
  open_gate
  wait "$holding_load_process" || fail "$holding_load failed: $(cat "$output_directory/holding")"
  holding_load_process=""
}

# After every function clean_up calls is defined: a refusal here runs it.
trap clean_up EXIT
take_run_lock

# Anything already in the table would belong to a run from another shell (whose run lock lives elsewhere), a killed
# run, or a module, and would change the counts below: never ours to remove.
loaded_count="$(psql_in_stack -tA -c "SELECT count(*) FROM search.search_documents")"
if [[ "$loaded_count" != 0 ]]; then
  echo "The check needs search.search_documents empty, and it holds $loaded_count documents: a run from another" \
    "shell, a killed one, or documents a module wrote. Run it where the table is empty." >&2
  exit 2
fi
are_documents_ours=true
output_directory="$(mktemp -d)"
seed_document_count="$(node -e 'console.log(JSON.parse(require("fs").readFileSync(process.argv[1], "utf8")).length)' \
  "$repo_root/perf/relevance/documents.json")"

echo "1. While a perf load holds the lock, a relevance load is refused by the lock and writes nothing"
race_at_gate load_synthetic_documents load_relevance_seed
expect_document_count "$synthetic_document_id_prefix" "$synthetic_document_count"
expect_document_count "$relevance_seed_id_prefix" 0

echo "2. Once the perf load has committed, the relevance load is refused by its check"
exit_code=0
load_relevance_seed "$output_directory/refused" || exit_code=$?
expect_refused "$exit_code" "$output_directory/refused" \
  "holds $synthetic_document_count documents besides the relevance seed"
expect_document_count "$relevance_seed_id_prefix" 0
remove_search_documents "$synthetic_document_id_prefix"

echo "3. While a relevance load holds the lock, a perf load is refused by the lock and writes nothing"
race_at_gate load_relevance_seed load_synthetic_documents
expect_document_count "$relevance_seed_id_prefix" "$seed_document_count"
expect_document_count "$synthetic_document_id_prefix" 0

echo "4. Once the relevance load has committed, a perf load is refused by its check"
exit_code=0
load_synthetic_documents "$output_directory/refused" || exit_code=$?
expect_refused "$exit_code" "$output_directory/refused" "holds the relevance seed"
expect_document_count "$synthetic_document_id_prefix" 0

echo "load lock check: passed"
