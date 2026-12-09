# Perf harness coverage exclusions

Owner rule (2026-11-28): 100 % line and branch coverage. `npm run test:coverage` measures `perf/lib/**` and fails below 100 % lines, branches and functions. Anything outside `lib/` is listed here.

| Code | Why it isn't measured | How it is still verified |
|---|---|---|
| `record.mjs` | 3-line entry point (host bootstrap): it calls `lib/cli.mjs` `main()` and sets the exit code | `main()` is 100 % covered by `test/cli.test.mjs`. CI job `perf` runs the entry point end to end on every PR |
| `k6/**/*.js` | Run by k6 (a Go runtime), not Node, so Node's coverage can't see them | CI job `perf` runs every scenario. A broken script fails the job: with no summary file, `record.mjs` stops with "k6 wrote no summary for …" |
| `run.sh` | Shell orchestration (compose, Docker, psql) | CI job `perf` runs it on every PR; `test/run-sh.test.mjs` spawns it for its run lock, and with stand-ins for `docker` and `curl` (`test/stack-shims.mjs`) for its refusal next to the relevance seed |
| `data/search-documents.sql` | SQL, run by `run.sh` through psql | CI job `perf` loads it on every PR; `test/load-lock.test.mjs` checks it takes the load lock first, and `load-lock-check.sh` runs it against Postgres beside `relevance/seed.sql` |
| `load-lock-check.sh` | Shell, run against the stack's Postgres | CI job `perf` runs it on every PR, after `run.sh`; seen failing with the lock key changed in `seed.sql` (step 1: the seed load times out at the gate instead of being refused, and the clean-up opens the gate and removes everything) and with `search-documents.sql` outside a transaction, and refusing under a held run lock |
| `lib/log-readers.sh` | Shell, sourced by `run.sh`: Node's coverage sees only JavaScript | `test/log-readers.test.mjs` runs both readers in bash against a stand-in `docker`: every marker path, and a log longer than a pipe holds |
| `lib/run-lock.sh`, `lib/stack.sh` | Shell, sourced by `run.sh`, `relevance/run.sh` and `load-lock-check.sh` | `test/run-sh.test.mjs` and `test/relevance-run-sh.test.mjs` spawn both scripts against a held and a free lock, and with stand-ins for `docker` and `curl` through document removal and counting; CI job `perf` runs both libraries on every PR |
| `lib/trends-summary.sh` | Shell, run by the nightly workflow | `test/trends-summary.test.mjs` runs it in bash: the run's rows only, none, a missing table and a usage error |
| `relevance/evaluate.mjs` | 3-line entry point (host bootstrap): it calls `lib/relevance-cli.mjs` `runRelevance()` and sets the exit code | `runRelevance()` is 100 % covered by `test/relevance-cli.test.mjs` |
| `relevance/run.sh`, `relevance/seed.sql` | Shell and SQL orchestration (compose, psql) | Run by hand and by the nightly relevance job; `test/relevance-run-sh.test.mjs` spawns `run.sh` for its options, its run lock and what it removes when `seed.sql` refuses; `seed.sql` refuses foreign documents and unknown category slugs, takes the load lock first (`test/load-lock.test.mjs`) and is run beside `data/search-documents.sql` by `load-lock-check.sh` in CI |
