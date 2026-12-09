# Perf harness coverage exclusions

Owner rule (2026-11-28): 100 % line and branch coverage. `npm run test:coverage` measures `perf/lib/**` and fails below 100 % lines, branches and functions. Anything outside `lib/` is listed here.

| Code | Why it isn't measured | How it is still verified |
|---|---|---|
| `record.mjs` | 3-line entry point (host bootstrap): it calls `lib/cli.mjs` `main()` and sets the exit code | `main()` is 100 % covered by `test/cli.test.mjs`. CI job `perf` runs the entry point end to end on every PR |
| `k6/**/*.js` | Run by k6 (a Go runtime), not Node, so Node's coverage can't see them | CI job `perf` runs every scenario. A broken script fails the job: with no summary file, `record.mjs` stops with "k6 wrote no summary for …" |
| `run.sh` | Shell orchestration (compose, Docker, psql) | CI job `perf` runs it on every PR; `test/run-sh.test.mjs` spawns it for its run lock |
| `lib/log-readers.sh` | Shell, sourced by `run.sh`: Node's coverage sees only JavaScript | `test/log-readers.test.mjs` runs both readers in bash against a stand-in `docker`: every marker path, and a log longer than a pipe holds |
