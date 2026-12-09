# The local compose stack as perf/run.sh and perf/relevance/run.sh use it; both source this file after setting
# repo_root. The compose project name is fixed (itsnearby), so every checkout shares one database.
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
