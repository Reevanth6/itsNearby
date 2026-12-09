# The local compose stack as perf/run.sh and perf/relevance/run.sh use it; both source this file after setting
# repo_root, and perf/lib/log-readers.sh after it. The compose project name is fixed (itsnearby), so every
# checkout shares one database.
compose=(docker compose -f "$repo_root/infra/docker-compose.yml" -f "$repo_root/perf/compose.perf.yml" --profile app)
api_base_url_on_host="http://localhost:5080"
ready_timeout_seconds=180

# Waits until the API answers ready (its migrations ran and its startup preparation is done), at most
# ready_timeout_seconds.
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

# Runs psql in the stack's Postgres, stopping at the first error.
psql_in_stack() {
  "${compose[@]}" exec -T postgres psql -U itsnearby -d itsnearby -v ON_ERROR_STOP=1 -q "$@"
}

# The id prefixes of the search documents each script loads: perf/run.sh's synthetic documents
# (perf/data/search-documents.sql) and the relevance seed (perf/relevance/seed.sql). Each script removes its own
# before loading (a run killed outright, with no EXIT trap, leaves them) and refuses to load next to the other's:
# they belong to a run of the other script from another shell, which the run lock doesn't see (perf/lib/run-lock.sh),
# or to a killed one, and only a person can tell which.
synthetic_document_id_prefix="00000000-0000-7000-9000"
relevance_seed_id_prefix="00000000-0000-7000-9100"

# The SQL condition selecting the search documents whose ids start with the prefix $1.
id_prefix_condition() {
  echo "id BETWEEN '$1-000000000000' AND '$1-ffffffffffff'"
}

# Deletes the search documents whose ids start with the prefix $1, then VACUUMs: repeated loads otherwise grow the
# indexes run after run (ST-033 drift). Never fails, as it also runs on exit.
remove_search_documents() {
  psql_in_stack -c "DELETE FROM search.search_documents WHERE $(id_prefix_condition "$1")" >/dev/null || true
  psql_in_stack -c "VACUUM search.search_documents" >/dev/null || true
}

# Prints how many search documents have ids starting with the prefix $1.
count_search_documents() {
  psql_in_stack -tA -c "SELECT count(*) FROM search.search_documents WHERE $(id_prefix_condition "$1")"
}

# Prints the CPU time the container of the service $1 has used since it started, in microseconds (cgroup v2); fails
# when it can't be read. The path stays inside sh -c, or Git Bash would make it a Windows one.
container_cpu_usec() {
  "${compose[@]}" exec -T "$1" sh -c 'cat /sys/fs/cgroup/cpu.stat' |
    awk '$1 == "usage_usec" { print $2; is_found = 1 } END { exit !is_found }'
}

# Writes the line $1 into the API container's log (its main process's standard output), as a marker the log readers
# (perf/lib/log-readers.sh) count after. Needs sh in the API image (aspnet:10.0 has it; a chiseled image would not),
# and exec must run as the main process's user to open its output (both run as USER $APP_UID, backend/Dockerfile).
mark_api_log() {
  "${compose[@]}" exec -T api sh -c 'printf "%s\n" "$1" > /proc/1/fd/1' mark "$1"
}
