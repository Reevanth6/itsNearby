# Writing to a bash coprocess (ST-034, CS-44). Sourced by perf/load-lock-check.sh; tested by
# perf/test/coprocess.test.mjs. Bash closes a coprocess's pipe in every subshell, so the write must run in the shell
# that started the coprocess, where a write to one that already ended raises SIGPIPE: that would end the shell
# without its EXIT trap, leaving what the trap releases (a run lock) held.

# Writes the lines $2... to the file descriptor $1, a coprocess's input, with SIGPIPE ignored meanwhile, then resets
# SIGPIPE to its default. Returns 1, silently, when the write fails because the coprocess ended (a broken pipe, or
# one bash already closed on reaping it). For short writes, well under 4 KB (the gate's statements are under 200
# bytes; a Linux pipe holds one page once its user passes pipe-user-pages-soft): a coprocess that stops reading would
# block a longer one for good. Write only until the caller closes the input: the next coprocess, or any later open,
# can get the same number and would receive the write.
write_to_coprocess() {
  local input="$1" exit_code=0
  shift
  trap '' PIPE
  # 2>/dev/null first: redirections apply left to right, and a closed descriptor's error comes from the second.
  printf '%s\n' "$@" 2>/dev/null >&"$input" || exit_code=$?
  trap - PIPE
  return "$exit_code"
}
