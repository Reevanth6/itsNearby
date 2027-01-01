#!/usr/bin/env bash
# The part of the developer's self-check before review that a machine can do. It lists, for the current change:
#   - CS-31: added lines over 120 characters (C#, SQL) or 100 (TypeScript, Dart);
#   - CS-10: source files the change made longer that are now over 400 lines;
#   - web and perf files of the change that Prettier would lay out differently, which CI refuses (CS-34);
#   - added lines holding a hidden control or bidi character (write it as an escape);
#   - a severity whose counts in the summary of bugs.md aren't those of its rows (lessons.md, "Count again after a
#     merge");
#   - a new guest endpoint that ConsentGateTests doesn't name yet, which the integration tests refuse (lessons.md, "A new
#     guest endpoint is named in the list of guest endpoints");
#   - for the author to confirm, not a failure: new write routes, while SuspendedProviderWriteTests didn't change, and
#     new read routes, while RequestLimitTests didn't;
#   - for the author to confirm, not a failure: added queries that order by a time and then an id (lessons.md, "A UUIDv7
#     id or `created_at` doesn't order the rows of one save");
#   - for the author to confirm, not a failure: a story whose branch this is and whose backlog row isn't IN_TEST yet
#     (SKILL.md, "Working order" step 4);
#   - for the author to confirm, not a failure: backend files changed after the last test run with coverage, whose untaken
#     branches CI's gate would find half an hour later (lessons.md, "Every `??`, `?.` and `is null`");
#   - for the author to confirm, not a failure: an `await using` that opens a `try` block of a changed backend file, whose
#     closing brace no test can reach when the block returns (developer-notes.md, section 3);
#   - for the author to confirm, not a failure: a change to the Search module with no new speed record (lessons.md, "A step
#     that runs for every request");
#   - for the author to confirm, not a failure: added start-up rules that bound one setting by another, each of
#     which needs a default that follows the other (lessons.md, "A new limit bounded by another setting");
#   - for the author to confirm, not a failure: a change to what a shop's page answers, while its recording that the
#     clients' tests read didn't change (lessons.md, "The tests of a changed answer").
#   - for the author to confirm, not a failure: a number of under six digits planted in a browser test, which chance can
#     write into a moment or a file's name (lessons.md, "A planted value that must never appear");
#   - for the author to confirm, not a failure: browser test files changed after the last passing run of the browser tests
#     (lessons.md, "Every e2e spec a change touches").
# The rules are in Skill/developer/references/coding-standards.md. Run it before asking for a review, so that a
# review round isn't spent on these. It only reads.
#
# Usage: bash Skill/developer/scripts/self-check.sh [base]
#   base  the branch the work started from (default: origin/main, as a local main falls behind). The working tree, staged or not, and new untracked
#         files are compared with the commit where the current branch left that branch.
# Exit code: 0 when it lists nothing, 1 when it lists something, 2 when it can't run.
set -euo pipefail

# The limits, as coding-standards.md states them.
readonly wide_line_limit=120   # CS-31: C#, SQL
readonly narrow_line_limit=100 # CS-31: TypeScript, Dart
readonly file_line_limit=400   # CS-10: every source file, tests included

base="${1:-origin/main}"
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

# Prints "path:line: hidden character" for each added line holding a control or bidi character, a zero-width space
# or a byte-order mark (lessons.md, "A tool can write an escape as the character itself"). Such a character changes
# how the code reads without showing itself; write it as an escape, a backslash, u and its code. The Kannada joiners U+200C and U+200D
# are left out: Kannada copy needs them. $@ = pathspecs.
hidden_characters_added() {
  {
    git diff --no-color --no-ext-diff -U0 "$start" -- "$@"
    git ls-files --others --exclude-standard -z -- "$@" | while IFS= read -r -d '' new_file; do
      git diff --no-color --no-ext-diff --no-index -U0 /dev/null "$new_file" || true
    done
  } | awk '
    /^diff --git / { in_header = 1; next }
    in_header && /^\+\+\+ / { file = substr($0, 7); next }
    /^@@ / { in_header = 0; split($3, added, ","); line = substr(added[1], 2) + 0; next }
    !in_header && /^\+/ { text = substr($0, 2); sub(/\r$/, "", text); printf "%s:%d:%s\n", file, line, text; line++ }
  ' | grep -P '^[^:]*:[0-9]+:.*[\x{00}-\x{08}\x{0B}\x{0C}\x{0E}-\x{1F}\x{7F}-\x{9F}\x{200B}\x{200E}\x{200F}\x{202A}-\x{202E}\x{2060}-\x{2069}\x{FEFF}]' \
    | sed -E 's/^([^:]*:[0-9]+):.*/\1: hidden control or bidi character/' || true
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

# Prints "path:line: text" for each added line of web code, tests left out, that casts with `as` (lessons.md, "A cast
# a comment defends becomes a check"): narrow the value, or build it so the compiler checks it (`satisfies`).
# `as const` is left out.
casts_added() {
  {
    git diff --no-color --no-ext-diff -U0 "$start" -- 'web/src/*.ts' 'web/src/*.tsx' \
      ':!*.test.ts' ':!*.test.tsx'
    git ls-files --others --exclude-standard -z -- 'web/src/*.ts' 'web/src/*.tsx' ':!*.test.ts' ':!*.test.tsx' \
      | while IFS= read -r -d '' new_file; do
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
      if (text ~ / as (string|number|unknown|never|[A-Z][A-Za-z]*)([^A-Za-z]|$)/) printf "%s:%d: %s\n", file, line, text
      line++
    }
  '
}

# Prints "path: not formatted" for each file of web/ in the change, wherever it is in there, that CI's
# `prettier --check .` would refuse. Line ends are left out, as a Windows checkout has its own.
unformatted_web_files() {
  local prettier="$repo_root/web/node_modules/.bin/prettier"
  if [[ ! -x "$prettier" ]]; then
    echo "self-check: web/node_modules isn't installed, so the web's formatting wasn't checked." >&2
    return 0
  fi
  {
    git diff --name-only --diff-filter=AMR -z "$start" -- web
    git ls-files --others --exclude-standard -z -- web
  } | (cd web && sed -z 's|^web/||'     | xargs -0 -r "$prettier" --list-different --ignore-unknown --end-of-line auto || true)     | while IFS= read -r file; do printf 'web/%s: not formatted
' "$file"; done
}

# The same for perf/, where CI's perf job runs `prettier --check "perf/**/*.{js,mjs,json}"` from the root of the
# repository (lessons.md, "Run each CI format check on the files you touched"). It borrows the web's Prettier.
unformatted_perf_files() {
  local prettier="$repo_root/web/node_modules/.bin/prettier"
  [[ -x "$prettier" ]] || return 0 # unformatted_web_files has said so
  {
    git diff --name-only --diff-filter=AMR -z "$start" -- 'perf/*.js' 'perf/*.mjs' 'perf/*.json'
    git ls-files --others --exclude-standard -z -- 'perf/*.js' 'perf/*.mjs' 'perf/*.json'
  } | (xargs -0 -r "$prettier" --list-different --ignore-unknown --end-of-line auto || true)     | sed 's/$/: not formatted/'
}

# Prints "path:line: text" for each added line of the backend's own code that matches $1 (an awk pattern), unless the
# change also touches the test named $2: that test lists every such route, and fails until a new one is in it.
routes_not_named() {
  local pattern="$1" listing_test="$2"
  {
    git diff --name-only "$start" -- "$listing_test"
    git ls-files --others --exclude-standard -- "$listing_test"
  } | grep -q . && return 0
  {
    git diff --no-color --no-ext-diff -U0 "$start" -- 'backend/src/*.cs'
    git ls-files --others --exclude-standard -z -- 'backend/src/*.cs' | while IFS= read -r -d '' new_file; do
      git diff --no-color --no-ext-diff --no-index -U0 /dev/null "$new_file" || true
    done
  } | awk -v pattern="$pattern" '
    /^diff --git / { in_header = 1; next }
    in_header && /^\+\+\+ / { file = substr($0, 7); next }
    /^@@ / { in_header = 0; split($3, added, ","); line = substr(added[1], 2) + 0; next }
    !in_header && /^\+/ {
      text = substr($0, 2)
      sub(/\r$/, "", text)
      sub(/^ +/, "", text)
      if (text ~ pattern && text !~ /^\/\//) printf "%s:%d: %s\n", file, line, text
      line++
    }
  '
}

# Prints "path:line: text" for each added line of C# or SQL that orders by a time and then by an id.
orders_by_time_and_id() {
  {
    git diff --no-color --no-ext-diff -U0 "$start" -- '*.cs' '*.sql'
    git ls-files --others --exclude-standard -z -- '*.cs' '*.sql' | while IFS= read -r -d '' new_file; do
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
      if (text ~ /ORDER BY [a-z_.]*_at( DESC| ASC)?, *[a-z_.]*id([^a-z_]|$)/) printf "%s:%d: %s\n", file, line, text
      line++
    }
  '
}

# Prints "path:line: text" for each constant of the browser tests' changed files that is a number of three to five digits.
short_planted_numbers() {
  changed_files 'web/e2e/*.ts' | while IFS= read -r file; do
    awk -v file="$file" '
      { sub(/\r$/, "") }
      /^(export )?const [A-Z][A-Z_]* = "?[0-9][0-9][0-9][0-9]?[0-9]?"?;/ { printf "%s:%d: %s\n", file, FNR, $0 }
    ' "$file"
  done
}

# Prints a line for each severity whose counts in the summary of bugs.md differ from what its two tables hold.
wrong_bug_counts() {
  awk -F ' *[|] *' '
    { sub(/\r$/, "") }
    /^## / { section = substr($0, 4) }
    section == "Summary" && $2 ~ /^S[1-4] / { said[substr($2, 1, 2)] = $3 " open, " $4 " fixed, " $5 " closed" }
    section == "Open bugs" && $2 ~ /^BUG-[0-9]+$/ { if ($5 == "FIXED") fixed[$4]++; else unfixed[$4]++ }
    section == "Closed bugs" && $2 ~ /^BUG-[0-9]+$/ { closed[$4]++ }
    END {
      for (number = 1; number <= 4; number++) {
        severity = "S" number
        held = (unfixed[severity] + 0) " open, " (fixed[severity] + 0) " fixed, " (closed[severity] + 0) " closed"
        if (said[severity] != held) printf "%s: the summary says %s; the rows are %s\n", severity, said[severity], held
      }
    }
  ' Docs/delivery/bugs.md
}

# The files of the change under $@ (pathspecs), new ones too; a deleted one is left out.
changed_files() {
  git diff --name-only --diff-filter=AMR "$start" -- "$@"
  git ls-files --others --exclude-standard -- "$@"
}

# Prints each backend file of the change that no coverage report is newer than.
unmeasured_backend_files() {
  local reports=backend/artifacts/coverage/raw file
  changed_files 'backend/src/*.cs' | while IFS= read -r file; do
    if [[ -d "$reports" && -n "$(find "$reports" -name '*.xml' -newer "$file" -print -quit)" ]]; then continue; fi
    echo "$file"
  done
}

# Prints each file of the browser tests in the change that no passing run of theirs is newer than.
unrun_browser_tests() {
  local last_run=web/test-results/.last-run.json file
  changed_files 'web/e2e/*.ts' 'web/e2e/*.mjs' | while IFS= read -r file; do
    if [[ "$last_run" -nt "$file" ]] && grep -q '"status": "passed"' "$last_run"; then continue; fi
    echo "$file"
  done
}

# Prints "path:line" for each `await using` that is the first statement of a `try` block in a changed backend file.
resources_opened_in_try() {
  changed_files 'backend/src/*.cs' | while IFS= read -r file; do
    awk -v file="$file" '
      { text = $0; gsub(/^ +|\r$/, "", text) }
      previous == "{" && before == "try" && text ~ /^await using/ { print file ":" FNR }
      text != "" { before = previous; previous = text }
    ' "$file"
  done
}

# "ST-111 is IN_PROGRESS" for a branch st-111-…, unless the row has moved on; nothing on another branch.
state_of_this_story() {
  local branch story state
  branch="$(git rev-parse --abbrev-ref HEAD)"
  [[ "$branch" =~ ^st-([0-9]{3})(-|$) ]] || return 0
  story="ST-${BASH_REMATCH[1]}"
  state="$(grep -m1 "^| $story |" Docs/delivery/backlog.md | grep -oE '\| (TODO|IN_PROGRESS|PAUSED|IN_REVIEW) \|' | head -1 | tr -d '| ' || true)"
  [[ -z "$state" ]] || echo "$story is $state"
}

long_lines="$(
  long_added_lines "$wide_line_limit" '*.cs' '*.sql'
  long_added_lines "$narrow_line_limit" '*.ts' '*.tsx' '*.dart'
)"
long_files="$(grown_long_files "$file_line_limit" '*.cs' '*.ts' '*.tsx' '*.dart')"
hidden_characters="$(hidden_characters_added '*.cs' '*.sql' '*.ts' '*.tsx' '*.dart' '*.sh' '*.py')"

unformatted="$(
  unformatted_web_files
  unformatted_perf_files
)"

if [[ -n "$unformatted" ]]; then
  echo "$unformatted"
  echo "self-check: $(wc -l <<<"$unformatted" | tr -d ' ') web or perf file(s) aren't formatted; run"     "\"prettier --write --end-of-line auto\" on them, web/'s from web/ and perf/'s from the root." >&2
fi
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
casts="$(casts_added)"
if [[ -n "$casts" ]]; then
  echo "$casts"
  echo "self-check: $(wc -l <<<"$casts" | tr -d ' ') added web line(s) cast with \"as\"; narrow each value or" \
    "check it with \"satisfies\" (not counted as a failure)." >&2
fi
guest_routes="$(routes_not_named '[.]AllowAnonymous[(]' 'backend/tests/ItsNearby.IntegrationTests/ConsentGateTests.cs')"
if [[ -n "$guest_routes" ]]; then
  echo "$guest_routes"
  echo "self-check: $(wc -l <<<"$guest_routes" | tr -d ' ') new guest route(s) that ConsentGateTests doesn't name; add" \
    "each there, with its story and API id." >&2
fi
write_routes="$(routes_not_named '[.]Map(Post|Put|Patch|Delete)[(]' \
  'backend/tests/ItsNearby.IntegrationTests/SuspendedProviderWriteTests.cs')"
if [[ -n "$write_routes" ]]; then
  echo "$write_routes"
  echo "self-check: $(wc -l <<<"$write_routes" | tr -d ' ') new write route(s); name each one under /v1/provider in" \
    "SuspendedProviderWriteTests, as refused or open (not counted as a failure)." >&2
fi
read_routes="$(routes_not_named '[.]MapGet[(]' 'backend/tests/ItsNearby.ApiTests/RequestLimitTests.cs')"
if [[ -n "$read_routes" ]]; then
  echo "$read_routes"
  echo "self-check: $(wc -l <<<"$read_routes" | tr -d ' ') new read route(s); name each one that only a signed-in person" \
    "reads in RequestLimitTests (not counted as a failure)." >&2
fi
time_orders="$(orders_by_time_and_id)"
if [[ -n "$time_orders" ]]; then
  echo "$time_orders"
  echo "self-check: $(wc -l <<<"$time_orders" | tr -d ' ') added order(s) by a time and then an id; confirm that no two of" \
    "these rows are written in one transaction, or order by a position (not counted as a failure)." >&2
fi
unmeasured="$(unmeasured_backend_files)"
if [[ -n "$unmeasured" ]]; then
  echo "self-check: $(wc -l <<<"$unmeasured" | tr -d ' ') backend file(s) changed after the last test run with coverage; run the"     "change's tests with it, then Skill/developer/scripts/uncovered-branches.py (not counted as a failure)." >&2
fi
opened_in_try="$(resources_opened_in_try)"
if [[ -n "$opened_in_try" ]]; then
  echo "$opened_in_try"
  echo "self-check: $(wc -l <<<"$opened_in_try" | tr -d ' ') \"await using\" open(s) a try block; if the block returns, no test"     "can reach its closing brace: move the two into a method of their own (not counted as a failure)." >&2
fi
if [[ -n "$(changed_files 'backend/src/Modules/Search/*.cs')" && -z "$(changed_files 'perf/history/*.json')" ]]; then
  echo "self-check: the change touches the Search module and has no new record in perf/history; run perf/run.sh with"     "--control for the paths it changes, or say in the PR why none is needed (not counted as a failure)." >&2
fi
if [[ -n "$(changed_files 'backend/src/*/PublicProfiles.cs')"   && -z "$(changed_files 'backend/tests/fixtures/public-branch-answers.json')" ]]; then
  echo "self-check: PublicProfiles.cs changed and public-branch-answers.json didn't; run RecordedBranchAnswerTests and"     "record the answers again if it fails (not counted as a failure)." >&2
fi
planted_numbers="$(short_planted_numbers)"
if [[ -n "$planted_numbers" ]]; then
  echo "$planted_numbers"
  echo "self-check: $(wc -l <<<"$planted_numbers" | tr -d ' ') short number(s) in the browser tests; one that must never" \
    "appear needs six digits or more, or a word (not counted as a failure)." >&2
fi
unrun_specs="$(unrun_browser_tests)"
if [[ -n "$unrun_specs" ]]; then
  echo "$unrun_specs"
  echo "self-check: $(wc -l <<<"$unrun_specs" | tr -d ' ') browser test file(s) changed after the last passing run; build the" \
    "web and run these, and the specs that use a changed helper (not counted as a failure)." >&2
fi
story_state="$(state_of_this_story)"
if [[ -n "$story_state" ]]; then
  echo "self-check: $story_state in the backlog. If this is its last PR and nothing blocks it, set it to IN_TEST here;" \
    "else its row says what is left (not counted as a failure)." >&2
fi
if [[ -n "$hidden_characters" ]]; then
  echo "$hidden_characters"
  echo "self-check: $(wc -l <<<"$hidden_characters" | tr -d ' ') added line(s) hold a hidden control or bidi" \
    "character; write each as an escape." >&2
fi
bug_counts="$(wrong_bug_counts)"
if [[ -n "$bug_counts" ]]; then
  echo "$bug_counts"
  echo "self-check: correct the summary of Docs/delivery/bugs.md; its rows are the truth." >&2
fi
if [[ -n "$unformatted" || -n "$long_lines" || -n "$long_files" || -n "$hidden_characters" || -n "$guest_routes" \
  || -n "$bug_counts" ]]; then
  exit 1
fi
echo "self-check: every web and perf file of the change is formatted, no added line is over the CS-31 limit, no file grew past the CS-10 limit, and no added line" \
  "holds a hidden character."
