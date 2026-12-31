# BUG-004: the local scripts reach the compose API on the host's port 5080, where a process started on the host
# (`dotnet run`) wins over Docker's mapping and answers instead, so checks pass or fail against the wrong API.
# Sourced by infra/scripts/local-stack-smoke.sh and perf/lib/stack.sh, which build their API address from
# api_host_port. A listener on the port is allowed only when Docker owns it: com.docker.backend, wslrelay and vpnkit
# on Docker Desktop (wslrelay listens on the loopback addresses too, so the address can't tell them apart),
# docker-proxy and dockerd on Linux.
api_host_port="${API_HOST_PORT:-5080}"
docker_port_owners_pattern='^(com\.docker\.backend|wslrelay|vpnkit|docker-proxy|dockerd)$'
unknown_port_owner="?"

# The port a URL reaches: its explicit port, else its scheme's (443 for https, 80 otherwise). A login (user:pass@)
# and an IPv6 address in brackets are not ports.
port_of_url() {
  local authority="${1#*://}"
  authority="${authority%%/*}"
  authority="${authority##*@}"
  if [[ "$authority" =~ :([0-9]+)$ ]]; then echo "${BASH_REMATCH[1]}"
  elif [[ "$1" == https://* ]]; then echo 443
  else echo 80; fi
}

# The tool that lists the port's listeners: PowerShell wherever Windows is reachable (Git Bash, and WSL, whose own
# `ss` can't see a process on the Windows host), else `ss`. API_PORT_LISTENER_TOOL picks one (the tests do).
api_port_listener_tool() {
  if [[ -n "${API_PORT_LISTENER_TOOL:-}" ]]; then echo "$API_PORT_LISTENER_TOOL"
  elif command -v powershell.exe >/dev/null 2>&1; then echo powershell
  elif command -v ss >/dev/null 2>&1; then echo ss
  fi
}

# Prints the name of each process listening on the API's host port, one per line, or "?" for a listener whose owner
# can't be read (ss without the rights to see another user's process, such as root's docker-proxy).
api_port_listener_names() {
  local tool
  tool="$(api_port_listener_tool)"
  if [[ "$tool" == ss ]]; then
    ss -Hltnp "sport = :$api_host_port" 2>/dev/null | while IFS= read -r listener; do
      [[ -n "$listener" ]] || continue
      if [[ "$listener" =~ users:\(\(\"([^\"]+)\" ]]; then echo "${BASH_REMATCH[1]}"
      else echo "$unknown_port_owner"; fi
    done | sort -u
  elif [[ "$tool" == powershell ]]; then
    powershell.exe -NoProfile -Command "Get-NetTCPConnection -LocalPort $api_host_port -State Listen \
      -ErrorAction SilentlyContinue | ForEach-Object { (Get-Process -Id \$_.OwningProcess).ProcessName }" \
      | tr -d '\r' | sort -u
  fi
}

# Returns non-zero, naming the process, when anything but Docker listens on the API's host port. A listener whose
# owner can't be read is let through with a warning: it may be Docker's. A port that isn't a number stops it, as
# nothing could be checked, and so does 0, which gives the API any free port, that no script would know.
ensure_docker_owns_api_port() {
  local owners foreign_owners
  if [[ ! "$api_host_port" =~ ^[1-9][0-9]*$ ]]; then
    echo "The API's port \"$api_host_port\" isn't a number from 1 up, so who owns it can't be checked (BUG-004)." >&2
    return 1
  fi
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
