#!/usr/bin/env bash
# Stages everything, runs the self-check, and commits only when it passes (lessons.md, "A commit waits for its checks
# to pass, not only to end"). The architect's hook runs as for any commit.
# Usage: bash Skill/developer/scripts/checked-commit.sh <message file> [base]
set -euo pipefail

message_file="${1:?the file that holds the commit message}"
base="${2:-origin/main}"
[ -s "$message_file" ] || { echo "checked-commit: $message_file is missing or empty" >&2; exit 2; }

git add -A
bash "$(dirname "${BASH_SOURCE[0]}")/self-check.sh" "$base"
git commit -F "$message_file"
