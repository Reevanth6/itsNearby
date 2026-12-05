# Performance trends

One row per recorded run, newest first. Written by `perf/record.mjs`; see `perf/README.md`.

| Date | Git sha | Scenario | Profile @ environment | Engine | p95 ms (baseline median, change) | Verdict | Note |
|---|---|---|---|---|---|---|---|
| 2026-12-05 | 85c8d18 | category-search | smoke @ local | postgres | p95 13.1 (no baseline) | ok | ST-023 launch catalog (375 categories), new series |
| 2026-12-05 | 85c8d18 | categories | smoke @ local | postgres | p95 7.5 (no baseline) | ok | ST-023 launch catalog (375 categories), new series |
| 2026-12-05 | 85c8d18 | localities | smoke @ local | postgres | p95 13 (no baseline) | ok | ST-023 launch catalog (375 categories), new series |
| 2026-11-29 | b19d607 | categories | smoke @ local | postgres | p95 9.4 (no baseline) | ok | ST-003 first local baseline |
| 2026-11-29 | b19d607 | localities | smoke @ local | postgres | p95 8.6 (no baseline) | ok | ST-003 first local baseline |
