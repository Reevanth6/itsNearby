# The CPU time the stack's containers use over a measured run (ST-034). Sourced by perf/run.sh, whose `compose` array
# (perf/lib/stack.sh) it uses.

# Prints the CPU time the container of the service $1 has used since it started, in microseconds (cgroup v2); fails
# when it can't be read. The path stays inside sh -c, or Git Bash would make it a Windows one.
container_cpu_usec() {
  "${compose[@]}" exec -T "$1" sh -c 'cat /sys/fs/cgroup/cpu.stat' |
    awk '$1 == "usage_usec" { print $2; is_found = 1 } END { exit !is_found }'
}

# Prints the CPU time the Postgres and API containers have used so far, "<postgres> <api>" in microseconds; fails when
# either can't be read.
stack_cpu_usec() {
  local postgres_usec api_usec
  postgres_usec="$(container_cpu_usec postgres)" || return 1
  api_usec="$(container_cpu_usec api)" || return 1
  echo "$postgres_usec $api_usec"
}

# Appends to the meta file $2 the CPU time each container has used since $1 (an earlier stack_cpu_usec, empty when it
# failed), as record.mjs takes it; fails when either reading is missing, or a container restarted in between and
# counts from 0 again.
append_cpu_time() {
  local usec_now postgres_before api_before postgres_now api_now
  if [[ -z "$1" ]]; then return 1; fi
  usec_now="$(stack_cpu_usec)" || return 1
  read -r postgres_before api_before <<<"$1"
  read -r postgres_now api_now <<<"$usec_now"
  if [[ "$postgres_now" -lt "$postgres_before" || "$api_now" -lt "$api_before" ]]; then return 1; fi
  printf 'cpu_usec={"postgres":%s,"api":%s}\n' \
    "$((postgres_now - postgres_before))" "$((api_now - api_before))" >>"$2"
}
