#!/usr/bin/env bash
# Decides which CI jobs a change needs (ci.yml, job "changes"). Writes key=true|false lines to $GITHUB_OUTPUT.
# Rules and the reasons for them: Skill/devops/references/ci-paths.md.
set -euo pipefail

jobs=(backend migrations local-stack perf web mobile)
declare -A need
for job in "${jobs[@]}"; do need[$job]=false; done

run_everything() {
  for job in "${jobs[@]}"; do need[$job]=true; done
}

# A push to main, or a PR whose base can't be read: everything (the safe side).
if [ "${EVENT:-}" != "pull_request" ] || [ -z "${BASE:-}" ] || [ -z "${HEAD:-}" ]; then
  run_everything
else
  # Three dots: what the PR changed since it left its base, not what main changed since.
  if ! files=$(git diff --name-only "$BASE...$HEAD"); then
    echo "::warning::Could not list the changed files; running every job."
    run_everything
    files=""
  fi
  while IFS= read -r file; do
    [ -z "$file" ] && continue
    case "$file" in
      Docs/*|ReqSec/*|Skill/*|*.md|.claude/*|.githooks/*|LICENSE|.gitignore|.gitattributes) ;; # .editorconfig falls through: the build enforces it (ST-089)
      web/*) need[web]=true ;;
      mobile/*) need[mobile]=true ;;
      perf/*) need[perf]=true ;;
      infra/db/*) run_everything ;;
      infra/terraform/*) ;; # no CI job plans or applies it yet
      infra/*) need[local-stack]=true; need[perf]=true ;;
      *) run_everything ;; # backend/, .github/, and anything no rule names
    esac
    echo "  $file"
  done <<< "$files"
fi

for job in "${jobs[@]}"; do
  echo "$job=${need[$job]}" | tee -a "${GITHUB_OUTPUT:-/dev/stdout}"
done
