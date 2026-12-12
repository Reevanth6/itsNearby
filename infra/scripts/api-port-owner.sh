# BUG-004: the local scripts reach the compose API on the host's port 5080, where a process started on the host
# (`dotnet run`) wins over Docker's mapping and answers instead, so checks pass or fail against the wrong API.
# Sourced by infra/scripts/local-stack-smoke.sh and perf/lib/stack.sh, which build their API address from
# api_host_port. A listener on the port is allowed only when Docker owns it: com.docker.backend, wslrelay and vpnkit
# on Docker Desktop (wslrelay listens on the loopback addresses too, so the address can't tell them apart),
# docker-proxy and dockerd on Linux.
api_host_port="${API_HOST_PORT:-5080}"
docker_port_owners_pattern='^(com\.docker\.backend|wslrelay|vpnkit|docker-proxy|dockerd)$'
unknown_port_owner="?"

# Prints the name of each process listening on the API's host port, one per line, or "?" for a listener whose owner
# can't be read (ss without the rights to see another user's process, such as root's docker-proxy).
api_port_listener_names() {
  if command -v ss >/dev/null 2>&1; then
    ss -Hltnp "sport = :$api_host_port" 2>/dev/null | while IFS= read -r listener; do
      if [[ "$listener" =~ users:\(\(\"([^\"]+)\" ]]; then echo "${BASH_REMATCH[1]}"
      else echo "$unknown_port_owner"; fi
    done | sort -u
  elif command -v powershell.exe >/dev/null 2>&1; then
    powershell.exe -NoProfile -Command "Get-NetTCPConnection -LocalPort $api_host_port -State Listen \
      -ErrorAction SilentlyContinue | ForEach-Object { (Get-Process -Id \$_.OwningProcess).ProcessName }" \
      | tr -d '\r' | sort -u
  fi
}

# Returns non-zero, naming the process, when anything but Docker listens on the API's host port. A listener whose
# owner can't be read is let through with a warning: it may be Docker's.
ensure_docker_owns_api_port() {
  local owners foreign_owners
  owners="$(api_port_listener_names)"
  if grep -qxF "$unknown_port_owner" <<<"$owners"; then
    echo "Warning: couldn't read who listens on port $api_host_port; if it isn't Docker, the checks may reach" \
      "another API (BUG-004)." >&2
  fi
  foreign_owners="$(grep -vxF "$unknown_port_owner" <<<"$owners" | grep -Ev "$docker_port_owners_pattern" || true)"
  foreign_owners="$(sed '/^$/d' <<<"$foreign_owners")"
  if [[ -n "$foreign_owners" ]]; then
    echo "Port $api_host_port is taken by another process ($(paste -sd, - <<<"$foreign_owners")), so" \
      "localhost:$api_host_port may not reach the compose API. Stop it and run again (BUG-004)." >&2
    return 1
  fi
}
