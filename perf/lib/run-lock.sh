# The run lock of perf/run.sh and perf/relevance/run.sh (ST-034, CS-44, CS-46), which source this file. Every checkout
# and worktree shares the itsnearby compose project, its database and its search documents, so a second run would swap
# the stack or change the documents under the first. The lock lives outside any checkout, in this shell environment's
# temp folder, and holds its run's process id; a killed run leaves it. Shells with separate temp folders on one Docker
# engine (Git Bash and WSL; a per-user TMPDIR) don't see each other's lock. PERF_RUN_LOCK overrides its directory
# (the perf tests point it elsewhere).
run_lock="${PERF_RUN_LOCK:-${TMPDIR:-/tmp}/itsnearby-perf-run.lock}"
is_run_lock_held=false

# Takes the lock, or exits 2 naming the process that holds it. Set the EXIT trap that calls release_run_lock before
# calling this, so an interrupt once the process id is written still gives the lock back.
take_run_lock() {
  if ! mkdir "$run_lock" 2>/dev/null; then
    echo "Another perf run (process $(cat "$run_lock/pid" 2>/dev/null || echo unknown)) holds $run_lock. If none is" \
      "running, a killed run left it: remove it and run again." >&2
    exit 2
  fi
  # release_run_lock removes only a lock holding this run's process id, so a failed write removes it here.
  if ! echo "$$" >"$run_lock/pid"; then
    rm -rf "$run_lock"
    echo "Could not write the process id into $run_lock." >&2
    exit 2
  fi
  is_run_lock_held=true
}

# Removes the lock only if this run took it and it still holds this run's process id: a refused run never touches
# it, and one someone removed as stale and another run took stays (CS-44).
release_run_lock() {
  if [[ "$is_run_lock_held" == true && "$(cat "$run_lock/pid" 2>/dev/null)" == "$$" ]]; then rm -rf "$run_lock"; fi
}
