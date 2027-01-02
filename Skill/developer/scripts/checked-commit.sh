#!/usr/bin/env bash
# Stages everything, runs the self-check, and commits only when it passes (lessons.md, "A commit waits for its checks
# to pass, not only to end"). The architect's hook runs as for any commit.
# Usage: bash Skill/developer/scripts/checked-commit.sh <message file> [base] [-- <test command>]
# The test command runs first, and nothing is staged or committed when it fails.
set -euo pipefail

message_file="${1:?the file that holds the commit message}"
shift
base=origin/main
if [ $# -gt 0 ] && [ "$1" != -- ]; then
  base="$1"
  shift
fi
[ -s "$message_file" ] || { echo "checked-commit: $message_file is missing or empty" >&2; exit 2; }

if [ $# -gt 0 ]; then
  [ "$1" = -- ] && [ $# -gt 1 ] || { echo "checked-commit: give the test command after --" >&2; exit 2; }
  shift
  "$@" || { echo "checked-commit: the tests failed, so nothing is committed: $*" >&2; exit 1; }
fi

git add -A
bash "$(dirname "${BASH_SOURCE[0]}")/self-check.sh" "$base"
git commit -F "$message_file"
