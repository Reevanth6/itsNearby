# The local compose stack as perf/run.sh and perf/relevance/run.sh use it; both source this file after setting
# repo_root, and perf/lib/log-readers.sh after it. The compose project name is fixed (itsnearby), so every
# checkout shares one database.
compose=(docker compose -f "$repo_root/infra/docker-compose.yml" -f "$repo_root/perf/compose.perf.yml" --profile app)
source "$repo_root/infra/scripts/api-port-owner.sh"
api_base_url_on_host="http://localhost:$api_host_port"
ready_timeout_seconds=180

# Waits until the API answers ready (its migrations ran and its startup preparation is done), at most
# ready_timeout_seconds. First makes sure the answer will come from the compose API (BUG-004).
wait_for_ready_api() {
  local waited_seconds=0
  ensure_docker_owns_api_port || return 1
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

# The slug prefixes of the businesses each script writes behind its documents (perf/data/provider-branches.sql).
synthetic_business_slug_prefix="perf-synthetic-"
relevance_business_slug_prefix="perf-relevance-"
provider_branches_sql="$repo_root/perf/data/provider-branches.sql"

# Puts public businesses and branches behind the search documents whose ids start with the prefix $1, their slugs
# starting $2, with $3 percent of the branches open now and live AVAILABLE and $4 percent (default 0) with special
# hours today (perf/data/provider-branches.sql).
load_provider_branches() {
  psql_in_stack -v document_prefix="$1" -v slug_prefix="$2" -v open_percent="$3" -v special_percent="${4:-0}" \
    < "$provider_branches_sql"
}

# Deletes the provider rows load_provider_branches wrote with the slug prefix $1, and their availability rows. Never
# fails, as it also runs on exit.
remove_provider_branches() {
  local branch_ids="SELECT branch.id FROM provider.branches branch JOIN provider.businesses business
    ON business.id = branch.business_id WHERE business.slug LIKE '$1%'"
  psql_in_stack >/dev/null <<SQL || true
BEGIN;
DELETE FROM search.branch_availability WHERE branch_id IN ($branch_ids);
DELETE FROM provider.branch_live_status WHERE branch_id IN ($branch_ids);
DELETE FROM provider.branch_hours WHERE branch_id IN ($branch_ids);
DELETE FROM provider.branch_special_hours WHERE branch_id IN ($branch_ids);
DELETE FROM provider.branches WHERE id IN ($branch_ids);
DELETE FROM provider.businesses WHERE slug LIKE '$1%';
COMMIT;
SQL
}

# Prints how many search documents have ids starting with the prefix $1.
count_search_documents() {
  psql_in_stack -tA -c "SELECT count(*) FROM search.search_documents WHERE $(id_prefix_condition "$1")"
}

# Writes the line $1 into the API container's log (its main process's standard output), as a marker the log readers
# (perf/lib/log-readers.sh) count after. Needs sh in the API image (aspnet:10.0 has it; a chiseled image would not),
# and exec must run as the main process's user to open its output (both run as USER $APP_UID, backend/Dockerfile).
mark_api_log() {
  "${compose[@]}" exec -T api sh -c 'printf "%s\n" "$1" > /proc/1/fd/1' mark "$1"
}
