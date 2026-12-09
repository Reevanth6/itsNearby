#!/usr/bin/env bash
# Appends to the GitHub job summary ($GITHUB_STEP_SUMMARY) the rows one run added to a TRENDS.md table (perf/history
# or perf/relevance/history), picked by the run's note, under a title: the nightly reports what it measured
# (ST-034, DEC-022). perf/test/trends-summary.test.mjs runs it in bash.
# Usage: perf/lib/trends-summary.sh <title> <TRENDS.md file> <the run's note>
set -euo pipefail

if [[ $# -ne 3 ]]; then
  echo "Usage: perf/lib/trends-summary.sh <title> <TRENDS.md file> <the run's note>" >&2
  exit 2
fi
title="$1"
trends_file="$2"
note="$3"

# The note is a row's last column, so a note that only starts the same way ("nightly run 12" against
# "nightly run 123") doesn't match.
run_rows="$(grep -F -- "| $note |" "$trends_file" 2>/dev/null || true)"
{
  printf '### %s\n\n' "$title"
  if [[ -z "$run_rows" ]]; then
    echo "No run recorded; see the job's log."
  else
    grep -m 2 -E '^\| Date \||^\|---' "$trends_file"
    printf '%s\n' "$run_rows"
    # A row holds the verdict, not its reasons; the log prints them and the records hold them.
    printf '\nReasons behind each verdict: the job'"'"'s log and the uploaded records.\n'
  fi
} >>"${GITHUB_STEP_SUMMARY:?GITHUB_STEP_SUMMARY names the job summary file}"
