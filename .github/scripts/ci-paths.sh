#!/usr/bin/env bash
# Decides which CI jobs a change needs (ci.yml, job "changes"). Writes key=true|false lines to $GITHUB_OUTPUT.
# Rules and the reasons for them: Skill/devops/references/ci-paths.md.
set -euo pipefail

jobs=(backend migrations local-stack perf observability web mobile)
declare -A need
for job in "${jobs[@]}"; do need[$job]=false; done

run_everything() {
  for job in "${jobs[@]}"; do need[$job]=true; done
}

write_outputs() {
  for job in "${jobs[@]}"; do
    echo "$job=${need[$job]}" | tee -a "${GITHUB_OUTPUT:-/dev/stdout}"
  done
}

# Files nothing CI runs reads.
is_docs() {
  case "$1" in
    # .editorconfig is not here: the build enforces it (ST-089).
    Docs/*|ReqSec/*|Skill/*|*.md|.claude/*|.githooks/*|LICENSE|.gitignore|.gitattributes) return 0 ;;
    *) return 1 ;;
  esac
}

# Sets passed to the newest commit of this PR whose ci run passed and that HEAD still contains (a force push drops
# the older ones), or to nothing. PASSED_SHAS (newest first) replaces the GitHub query in a dry run. Only the 30
# newest passed runs are read, on purpose: a passed commit older than those isn't found, and then the jobs run.
passed=""
find_last_passed() {
  local shas
  if [ -n "${PASSED_SHAS+set}" ]; then
    shas="$PASSED_SHAS"
  elif [ -n "${REPO:-}" ] && [ -n "${HEAD_REF:-}" ]; then
    local runs="repos/$REPO/actions/workflows/ci.yml/runs"
    if ! shas=$(gh api -X GET "$runs" -f event=pull_request -f status=success -f per_page=30 -f branch="$HEAD_REF" \
      --jq '.workflow_runs[].head_sha' 2>&1); then
      echo "::notice::Could not list this PR's passed runs, so the path rules decide: $(echo "$shas" | tr '\n' ' ')"
      return 0
    fi
  else
    return 0
  fi
  local sha
  for sha in $shas; do
    if git merge-base --is-ancestor "$sha" "$HEAD" 2>/dev/null; then
      passed="$sha"
      return 0
    fi
  done
}

# A push to main, or a PR whose base can't be read: everything (the safe side).
if [ "${EVENT:-}" != "pull_request" ] || [ -z "${BASE:-}" ] || [ -z "${HEAD:-}" ]; then
  run_everything
  write_outputs
  exit 0
fi

# A push that changes only docs since a run of this PR that passed needs no job: the code that passed is unchanged.
# A merge of main brings main's files into that diff, so it runs the jobs they need.
find_last_passed
if [ -n "$passed" ] && since_passed=$(git diff --name-only "$passed" "$HEAD"); then
  only_docs=true
  while IFS= read -r file; do
    [ -z "$file" ] && continue
    is_docs "$file" || { only_docs=false; break; }
  done <<< "$since_passed"
  if [ "$only_docs" = true ]; then
    echo "Only docs changed since $passed, whose run passed: no job needs to run."
    write_outputs
    exit 0
  fi
fi

# Three dots: what the PR changed since it left its base, not what main changed since.
if ! files=$(git diff --name-only "$BASE...$HEAD"); then
  echo "::warning::Could not list the changed files; running every job."
  run_everything
  files=""
fi
while IFS= read -r file; do
  [ -z "$file" ] && continue
  if is_docs "$file"; then
    echo "  $file"
    continue
  fi
  case "$file" in
    web/*) need[web]=true ;;
    mobile/*) need[mobile]=true ;;
    perf/*) need[perf]=true ;;
    infra/db/*) run_everything ;;
    infra/terraform/*) ;; # no CI job plans or applies it yet
    infra/observability/*|infra/scripts/observability-check.sh|infra/scripts/alert_rule_cases.py)
      need[observability]=true ;;
    infra/docker-compose.yml) need[local-stack]=true; need[perf]=true; need[observability]=true ;;
    infra/*) need[local-stack]=true; need[perf]=true ;;
    *) run_everything ;; # backend/, .github/, and anything no rule names
  esac
  echo "  $file"
done <<< "$files"

write_outputs
