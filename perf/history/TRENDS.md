# Performance trends

One row per recorded run, newest first. Written by `perf/record.mjs`; see `perf/README.md`.

| Date | Git sha | Scenario | Profile @ environment | Engine | p95 ms (baseline median, change) | Verdict | Note |
|---|---|---|---|---|---|---|---|
| 2026-11-29 | b19d607 | categories | smoke @ local | postgres | p95 9.4 (no baseline) | ok | ST-003 first local baseline |
| 2026-11-29 | b19d607 | localities | smoke @ local | postgres | p95 8.6 (no baseline) | ok | ST-003 first local baseline |
