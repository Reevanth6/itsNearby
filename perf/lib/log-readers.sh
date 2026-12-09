# Log readers for perf/run.sh, which sources this file after defining `compose` (its docker compose command). Each
# streams a container's log through one awk pass that reads it to the end: leaving early would stop `docker compose
# logs` with a broken pipe, which pipefail reports as a failure. perf/test/log-readers.test.mjs runs them against a
# stand-in docker.

# The API log lines run.sh counts: probe fallbacks (ST-032) and skipped best-effort work (ST-033); see run.sh.
probe_fallback_lines="Search probe passed"
skipped_work_lines="suggestions answer without|Could not keep a search|Could not count a search"

# Prints "<probe fallbacks> <skipped work>" counted in the API log after the marker line $1; fails when the log
# can't be read or no longer holds the marker.
count_api_log_lines_after() {
  "${compose[@]}" logs --no-color api |
    awk -v marker="$1" -v fallback_pattern="$probe_fallback_lines" -v skipped_pattern="$skipped_work_lines" '
      index($0, marker) { is_after_marker = 1; next }
      is_after_marker && $0 ~ fallback_pattern { fallbacks++ }
      is_after_marker && $0 ~ skipped_pattern { skipped++ }
      END { if (!is_after_marker) exit 3; print fallbacks + 0, skipped + 0 }'
}

# Prints the Postgres log lines between the marker lines $2 and $3, read from the time $1 (Unix seconds) on; fails
# when the log can't be read or no longer holds both markers.
postgres_log_between() {
  "${compose[@]}" logs --no-color --no-log-prefix --since "$1" postgres |
    awk -v start_marker="$2" -v end_marker="$3" '
      index($0, end_marker) { is_ended = 1 }
      is_started && !is_ended { print }
      index($0, start_marker) { is_started = 1 }
      END { if (!is_started || !is_ended) exit 3 }'
}
