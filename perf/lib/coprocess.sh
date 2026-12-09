# Writing to a bash coprocess (ST-034, CS-44). Sourced by perf/load-lock-check.sh; tested by
# perf/test/coprocess.test.mjs. Bash closes a coprocess's pipe in every subshell, so the write must run in the shell
# that started the coprocess, where a write to one that already ended raises SIGPIPE: that would end the shell
# without its EXIT trap, leaving what the trap releases (a run lock) held.

# Writes the lines $2... to the file descriptor $1, a coprocess's input, with SIGPIPE ignored meanwhile. Returns 1
# when the write fails because the coprocess ended (a broken or already closed pipe).
write_to_coprocess() {
  local input="$1" exit_code=0
  shift
  trap '' PIPE
  printf '%s\n' "$@" >&"$input" 2>/dev/null || exit_code=$?
  trap - PIPE
  return "$exit_code"
}
