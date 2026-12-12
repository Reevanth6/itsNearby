# BUG-004: the local scripts reach the compose API on the host's port 5080, where a process started on the host
# (`dotnet run`) wins over Docker's mapping and answers instead, so checks pass or fail against the wrong API.
# Sourced by infra/scripts/local-stack-smoke.sh and perf/lib/stack.sh. A listener on the port is allowed only when
# Docker owns it: com.docker.backend, wslrelay and vpnkit on Docker Desktop, docker-proxy on Linux.
api_host_port="${API_HOST_PORT:-5080}"
docker_port_owners_pattern='^(com\.docker\.backend|wslrelay|vpnkit|docker-proxy|dockerd)$'

# Prints the name of each process listening on the API's host port, one per line. Where the owner can't be read
# (ss without the rights to see other users' processes) it prints nothing rather than guess.
api_port_listener_names() {
  if command -v powershell.exe >/dev/null 2>&1; then
    powershell.exe -NoProfile -Command "Get-NetTCPConnection -LocalPort $api_host_port -State Listen \
      -ErrorAction SilentlyContinue | ForEach-Object { (Get-Process -Id \$_.OwningProcess).ProcessName }" \
      | tr -d '\r' | sort -u
  elif command -v ss >/dev/null 2>&1; then
    ss -Hltnp "sport = :$api_host_port" 2>/dev/null | grep -o 'users:(("[^"]*"' | cut -d'"' -f2 | sort -u
  fi
}

# Returns non-zero, saying which process, when anything but Docker listens on the API's host port.
ensure_docker_owns_api_port() {
  local foreign_owners
  foreign_owners="$(api_port_listener_names | grep -Ev "$docker_port_owners_pattern" || true)"
  if [[ -n "$foreign_owners" ]]; then
    echo "Port $api_host_port is taken by another process ($(echo "$foreign_owners" | paste -sd, -)), so" \
      "localhost:$api_host_port may not reach the compose API. Stop it and run again (BUG-004)." >&2
    return 1
  fi
}
