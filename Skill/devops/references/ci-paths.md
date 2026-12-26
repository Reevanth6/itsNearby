# CI: which jobs a change runs

A pull request runs only the jobs its files can affect (owner, 2026-12-12). The rules live in
`.github/scripts/ci-paths.sh`, which the `changes` job of `ci.yml` runs. Keep this table, the script and the comment
at the top of `ci.yml` in step.

| A PR changes | Jobs that run | Why |
|---|---|---|
| `backend/` | all | The API is what web, mobile, perf and the stack all call |
| `infra/db/` (migrations) | all | A schema change reaches the API and everything that calls it |
| `.github/` (workflows, this script) | all | A CI change must prove itself on every job |
| Any path no rule names (a new top-level folder, a root config file) | all | Unknown means the safe side; add a rule when the folder is known |
| `web/` | web | The web's e2e runs against its own build, with the API stubbed or absent |
| `mobile/` | mobile, mobile-device | |
| `perf/` | perf | |
| `infra/observability/`, `infra/scripts/observability-check.sh` | observability | Loads the alert rules and dashboards into a throwaway Grafana (ST-082) |
| `infra/docker-compose.yml` | local-stack, perf, observability | The stack, and the `otel-lgtm` version the observability check uses |
| `infra/` other than the rows above, `infra/db/` and `infra/terraform/` (scripts) | local-stack, perf | Both start the compose stack |
| `infra/terraform/` | none | No CI job plans or applies it yet; give it a rule when one does |
| `Docs/`, `ReqSec/`, `Skill/`, `.claude/`, `.githooks/`, any `*.md`, `LICENSE`, `.gitignore`, `.gitattributes` | none | Nothing CI runs reads them (`.editorconfig` is not here: the build enforces it, ST-089) |

- **A PR push that changes only docs since a passed run of the PR runs no job (owner, 2026-12-16).** The script
  asks GitHub for the PR branch's passed `ci` runs (newest first; the `changes` job has `actions: read` for this),
  takes the newest whose commit the pushed head still contains, and diffs that commit with the head. If every file
  in that diff matches the docs row above, every job is skipped and `ci-passed` passes. Otherwise, or if there is no
  such run (the first push, a force push, the query failing), the rules in the table apply to the whole PR as
  before. A merge of `main` brings main's files into the diff, so it runs the jobs they need. Dry run:
  `EVENT=pull_request BASE=<base> HEAD=<sha> PASSED_SHAS="<passed sha>" GITHUB_OUTPUT=/dev/null bash .github/scripts/ci-paths.sh`.
  Checked on ST-051's commits (2026-12-16): docs only since the passed commit, all `false`; code since it, all
  `true`; a merge of main since it, all `true`; a passed commit the head doesn't contain (a force push), the PR
  rule; the query failing, a `::notice::` and the PR rule. Only the 30 newest passed runs are read: an older passed
  commit isn't found and the jobs run. Still to confirm on a real docs-only push: that the skipped jobs leave
  `ci-passed` green.
- **A push to `main` runs every job.** Main's history stays complete, and the caches PRs restore from (Gradle,
  pnpm, Flutter) are saved there.
- **A test reads only files whose change runs its job.** A backend test that read `web/src/app` was skipped on a
  web-only PR and failed on main after the merge (#231, 2026-12-26). What compares two parts belongs to the part whose
  job runs for a change of either: a `backend/` change runs the web's job too, so the web's tests compare the lists.
- **`ci-passed`** sums the run up: skipped is fine, failed or cancelled fails it. If `main` gets branch protection,
  require `ci-passed` only; requiring a job that a PR skips would still pass, but naming every job breaks when one
  is renamed.
- **If the changed files can't be listed** (a force-pushed base, a shallow clone), the script warns and runs every
  job.
- **Before changing a rule:** dry-run it on past commits, as the PR that added it did:
  `EVENT=pull_request BASE=<sha>^ HEAD=<sha> GITHUB_OUTPUT=/dev/null bash .github/scripts/ci-paths.sh`.
  A docs-only commit must print all `false`; a commit touching `backend/` all `true`.

## Other time savings in ci.yml

- **mobile-device runs beside mobile**, not after it: it was the last 5 minutes of every mobile run. It restores the
  Gradle cache main saved, so a PR that adds a Gradle dependency downloads it in both jobs (the lesson on public
  registries still holds: a restore, then only what is new).
- **perf (about 8 minutes, 7.5 of them k6)** runs only for backend, migrations, `perf/` and `infra/`. It remains the
  slowest job; `weekly-perf.yml` keeps the full baseline.

## Measured before the change (5 runs on main, 2026-12-11/12)

| Job | Minutes |
|---|---|
| perf | 7–8 |
| mobile | 6–8 (debug APK build 3, release build 1.2, tests 0.9) |
| mobile-device | 5–6, after mobile |
| backend | 2–4 |
| web | 1–2 |
| local-stack | 1 |
| migrations | under 1 |

About 28 runner-minutes and 13 minutes of waiting per run, whatever the change. Expected with these rules (to be
confirmed on the first PRs): a docs-only PR runs only `changes` and `ci-passed`, a web PR about 2 minutes, a mobile
PR about 8 (the two jobs side by side).

## Not done yet, worth measuring

- **The debug APK build in mobile (3 minutes)** mostly pays Gradle's first start; mobile-device builds its own
  debug app. Dropping it would move that start-up into the release build, so measure before removing it, and say
  whether anyone downloads the uploaded `app-debug.apk`.
- **Playwright's browser download in web (16 s)** could be cached on the Playwright version.
