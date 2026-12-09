# Perf harness coverage exclusions

Owner rule (2026-11-28): 100 % line and branch coverage. `npm run test:coverage` measures `perf/lib/**` and fails below 100 % lines, branches and functions. Anything outside `lib/` is listed here.

| Code | Why it isn't measured | How it is still verified |
|---|---|---|
| `record.mjs` | 3-line entry point (host bootstrap): it calls `lib/cli.mjs` `main()` and sets the exit code | `main()` is 100 % covered by `test/cli.test.mjs`. CI job `perf` runs the entry point end to end on every PR |
| `k6/**/*.js` | Run by k6 (a Go runtime), not Node, so Node's coverage can't see them | CI job `perf` runs every scenario. A broken script fails the job: with no summary file, `record.mjs` stops with "k6 wrote no summary for …" |
| `run.sh` | Shell orchestration (compose, Docker, psql) | CI job `perf` runs it on every PR; `test/run-sh.test.mjs` spawns it for its run lock |
| `lib/log-readers.sh` | Shell, sourced by `run.sh`: Node's coverage sees only JavaScript | `test/log-readers.test.mjs` runs both readers in bash against a stand-in `docker`: every marker path, and a log longer than a pipe holds |
| `lib/run-lock.sh`, `lib/stack.sh` | Shell, sourced by `run.sh` and `relevance/run.sh` | `test/run-sh.test.mjs` and `test/relevance-run-sh.test.mjs` spawn both scripts against a held and a free lock; CI job `perf` runs both libraries on every PR |
| `lib/trends-summary.sh` | Shell, run by the nightly workflow | `test/trends-summary.test.mjs` runs it in bash: the run's rows only, none, a missing table and a usage error |
| `relevance/evaluate.mjs` | 3-line entry point (host bootstrap): it calls `lib/relevance-cli.mjs` `runRelevance()` and sets the exit code | `runRelevance()` is 100 % covered by `test/relevance-cli.test.mjs` |
| `relevance/run.sh`, `relevance/seed.sql` | Shell and SQL orchestration (compose, psql) | Run by hand and by the nightly relevance job; `test/relevance-run-sh.test.mjs` spawns `run.sh` for its options and run lock; `seed.sql` refuses foreign documents and unknown category slugs |
