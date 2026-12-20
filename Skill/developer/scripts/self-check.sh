#!/usr/bin/env bash
# The part of the developer's self-check before review that a machine can do. It lists, for the current change:
#   - CS-31: added lines over 120 characters (C#, SQL) or 100 (TypeScript, Dart);
#   - CS-10: source files the change made longer that are now over 400 lines;
#   - for the author to confirm, not a failure: added start-up rules that bound one setting by another, each of
#     which needs a default that follows the other (lessons.md, "A new limit bounded by another setting").
# The rules are in Skill/developer/references/coding-standards.md. Run it before asking for a review, so that a
# review round isn't spent on these. It only reads.
#
# Usage: bash Skill/developer/scripts/self-check.sh [base]
#   base  the branch the work started from (default: main). The working tree, staged or not, and new untracked
#         files are compared with the commit where the current branch left that branch.
# Exit code: 0 when it lists nothing, 1 when it lists something, 2 when it can't run.
set -euo pipefail

# The limits, as coding-standards.md states them.
readonly wide_line_limit=120   # CS-31: C#, SQL
readonly narrow_line_limit=100 # CS-31: TypeScript, Dart
readonly file_line_limit=400   # CS-10: every source file, tests included

base="${1:-main}"
repo_root="$(git rev-parse --show-toplevel 2>/dev/null)" || {
  echo "self-check: not inside a git checkout" >&2
  exit 2
}
cd "$repo_root"
start="$(git merge-base "$base" HEAD 2>/dev/null)" || {
  echo "self-check: no branch or commit named '$base'; pass the branch your work started from" >&2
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

# Prints "path: N lines, M before this change (limit L)" for each file that the change made longer and that is now
# over the limit. A file that was already over it and did not grow is left out: this change is not the one to split
# it. $1 = limit, the rest = pathspecs.
grown_long_files() {
  local limit="$1"
  shift
  local new_file line_count_now path_at_start path_now line_count_at_start
  {
    # "<status>\t<path at the start>[\t<path now>]": only a rename has both paths.
    git -c core.quotePath=false diff --name-status -M --diff-filter=AMR "$start" -- "$@"
    # An untracked file is new, so it is listed as git lists an added one.
    git -c core.quotePath=false ls-files --others --exclude-standard -- "$@" | while IFS= read -r new_file; do
      printf 'A\t%s\n' "$new_file"
    done
  } | awk -F '\t' -v limit="$limit" '
    # One awk counts the lines of every file: a process for each file is slow on Windows.
    # A new file has no path at the start; /dev/null stands for it, as in a git diff.
    {
      path_at_start = ($1 == "A") ? "/dev/null" : $2
      path_now = (NF >= 3) ? $3 : $2
      line_count = 0
      while ((getline unused_text < path_now) > 0) line_count++
      close(path_now)
      if (line_count > limit) printf "%d\t%s\t%s\n", line_count, path_at_start, path_now
    }
  ' | while IFS=$'\t' read -r line_count_now path_at_start path_now; do
    line_count_at_start=0
    if [[ "$path_at_start" != /dev/null ]]; then
      line_count_at_start="$(git show "$start:$path_at_start" | awk 'END { print NR }')"
    fi
    if ((line_count_now > line_count_at_start)); then
      printf '%s: %d lines, %d before this change (limit %d)\n' \
        "$path_now" "$line_count_now" "$line_count_at_start" "$limit"
    fi
  done
}

# Prints "path:line: text" for each added C# line that compares a setting with another setting (`X <= Other`).
settings_bounded_by_settings() {
  {
    git diff --no-color --no-ext-diff -U0 "$start" -- '*Options*.cs'
    git ls-files --others --exclude-standard -z -- '*Options*.cs' | while IFS= read -r -d '' new_file; do
      git diff --no-color --no-ext-diff --no-index -U0 /dev/null "$new_file" || true
    done
  } | awk '
    /^diff --git / { in_header = 1; next }
    in_header && /^\+\+\+ / { file = substr($0, 7); next }
    /^@@ / { in_header = 0; split($3, added, ","); line = substr(added[1], 2) + 0; next }
    !in_header && /^\+/ {
      text = substr($0, 2)
      sub(/\r$/, "", text)
      sub(/^ +/, "", text)
      # A rule naming a setting on the right of a comparison: "Require(Copy <= Branch", not "Require(Copy > 0".
      if (text ~ /Require\(/ && text ~ /[<>]=? *[A-Z][A-Za-z]+/) printf "%s:%d: %s\n", file, line, text
      line++
    }
  '
}

long_lines="$(
  long_added_lines "$wide_line_limit" '*.cs' '*.sql'
  long_added_lines "$narrow_line_limit" '*.ts' '*.tsx' '*.dart'
)"
long_files="$(grown_long_files "$file_line_limit" '*.cs' '*.ts' '*.tsx' '*.dart')"

if [[ -n "$long_lines" ]]; then
  echo "$long_lines"
  echo "self-check: $(wc -l <<<"$long_lines" | tr -d ' ') added line(s) over the CS-31 limit; wrap them." >&2
fi
if [[ -n "$long_files" ]]; then
  echo "$long_files"
  echo "self-check: $(wc -l <<<"$long_files" | tr -d ' ') file(s) grew past the CS-10 limit; split each by" \
    "responsibility, or give the reason in the PR." >&2
fi
bounded_settings="$(settings_bounded_by_settings)"
if [[ -n "$bounded_settings" ]]; then
  echo "$bounded_settings"
  echo "self-check: $(wc -l <<<"$bounded_settings" | tr -d ' ') added rule(s) bound a setting by another; confirm"     "each has a default that follows the other, with a unit test (not counted as a failure)." >&2
fi
if [[ -n "$long_lines" || -n "$long_files" ]]; then
  exit 1
fi
echo "self-check: no added line is over the CS-31 limit and no file grew past the CS-10 limit."
