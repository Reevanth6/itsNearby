#!/usr/bin/env bash
# Lists the lines a change adds that are longer than the CS-31 limit: 120 characters for C# and SQL, 100 for
# TypeScript and Dart (Skill/developer/references/coding-standards.md). Run it before asking for a review, so that
# a review round isn't spent on it. It only reads.
#
# Usage: bash Skill/developer/scripts/check-line-length.sh [base]
#   base  the branch the work started from (default: main). The working tree, staged or not, and new untracked
#         files are compared with the commit where the current branch left that branch.
# Exit code: 0 when no added line is too long, 1 when some are, 2 when it can't run.
set -euo pipefail

base="${1:-main}"
repo_root="$(git rev-parse --show-toplevel 2>/dev/null)" || {
  echo "check-line-length: not inside a git checkout" >&2
  exit 2
}
cd "$repo_root"
start="$(git merge-base "$base" HEAD 2>/dev/null)" || {
  echo "check-line-length: no branch or commit named '$base'; pass the branch your work started from" >&2
  exit 2
}

# Count characters, not bytes: Kannada text takes three bytes a character.
export LC_ALL=C.UTF-8

# Prints "path:line: N characters (limit L)" for each added line over the limit. $1 = limit, the rest = pathspecs.
long_added_lines() {
  local limit="$1"
  shift
  {
    git diff --no-color --no-ext-diff -U0 "$start" -- "$@"
    # An untracked file has no diff yet: show it as all added. `git diff --no-index` exits 1 when files differ.
    git ls-files --others --exclude-standard -z -- "$@" | while IFS= read -r -d '' new_file; do
      git diff --no-color --no-ext-diff --no-index -U0 /dev/null "$new_file" || true
    done
  } | awk -v limit="$limit" '
    /^diff --git / { in_header = 1; next }
    in_header && /^\+\+\+ / { file = substr($0, 7); next }   # "+++ b/<path>"
    /^@@ / { in_header = 0; split($3, added, ","); line = substr(added[1], 2) + 0; next }
    !in_header && /^\+/ {
      text = substr($0, 2)
      sub(/\r$/, "", text)   # a CRLF checkout must not count the carriage return
      if (length(text) > limit) printf "%s:%d: %d characters (limit %d)\n", file, line, length(text), limit
      line++
    }
  '
}

found="$(
  long_added_lines 120 '*.cs' '*.sql'
  long_added_lines 100 '*.ts' '*.tsx' '*.dart'
)"
if [[ -n "$found" ]]; then
  echo "$found"
  echo "check-line-length: $(wc -l <<<"$found" | tr -d ' ') added line(s) over the CS-31 limit; wrap them." >&2
  exit 1
fi
echo "check-line-length: no added line is over the CS-31 limit."
