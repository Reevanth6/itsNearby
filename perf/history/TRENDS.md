# Performance trends

One row per recorded run, newest first. Written by `perf/record.mjs`; see `perf/README.md`.

| Date | Git sha | Scenario | Profile @ environment | Engine | p95 ms (baseline median, change) | Verdict | Note |
|---|---|---|---|---|---|---|---|
| 2026-12-06 | 3284d1d | reverse-geocode | smoke @ local | postgres | p95 11.7 (median 11.6, +0.9%) | ok | ST-021 baseline, new series (1,632 localities change the dataset's size band). Two index-backed steps (DEC-014) |
| 2026-12-06 | 3284d1d | category-search | smoke @ local | postgres | p95 10.2 (median 9.7, +5.2%) | warn | p95 is +5.2% worse than the median of 1 runs. ST-021 baseline, new series (1,632 localities change the dataset's size band); the warn is run-to-run noise on the same code |
| 2026-12-06 | 3284d1d | categories | smoke @ local | postgres | p95 5.1 (median 5.5, -7.3%) | ok | ST-021 baseline, new series (1,632 localities change the dataset's size band) |
| 2026-12-06 | 3284d1d | localities | smoke @ local | postgres | p95 65.3 (median 62.2, +5.0%) | ok | ST-021 baseline, new series (1,632 localities change the dataset's size band): 7× the 9 ms with 7 rows. `similarity()` and the ILIKEs read every row (about 20 ms of database time a query); within NFR-02. Follow-up before ST-024: search localities in memory, like categories |
| 2026-12-06 | 3284d1d | reverse-geocode | smoke @ local | postgres | p95 11.6 (median 16.9, -31.4%) | improved | First warm run of ST-021's code; "improved" only against the removed 916b94c run. Its record was overwritten by the next run (same sha and day) |
| 2026-12-06 | 3284d1d | category-search | smoke @ local | postgres | p95 9.7 (median 12.2, -20.5%) | improved | First warm run of ST-021's code; "improved" only against the removed 916b94c run. Its record was overwritten by the next run (same sha and day) |
| 2026-12-06 | 3284d1d | categories | smoke @ local | postgres | p95 5.5 (median 8, -31.3%) | improved | First warm run of ST-021's code; "improved" only against the removed 916b94c run. Its record was overwritten by the next run (same sha and day) |
| 2026-12-06 | 3284d1d | localities | smoke @ local | postgres | p95 62.2 (median 88, -29.3%) | improved | First warm run of ST-021's code; "improved" only against the removed 916b94c run. Its record was overwritten by the next run (same sha and day) |
| 2026-12-05 | 916b94c | reverse-geocode | smoke @ local | postgres | p95 16.9 (no baseline) | ok | Measured without a warm-up (k6 2.4 rejected the warm-up's `--no-summary`); 20–31 % slower than the warm reruns on 3284d1d with the same backend code, so its record was removed (perf/README.md rule) |
| 2026-12-05 | 916b94c | category-search | smoke @ local | postgres | p95 12.2 (no baseline) | ok | Measured without a warm-up (k6 2.4 rejected the warm-up's `--no-summary`); 20–31 % slower than the warm reruns on 3284d1d with the same backend code, so its record was removed (perf/README.md rule) |
| 2026-12-05 | 916b94c | categories | smoke @ local | postgres | p95 8 (no baseline) | ok | Measured without a warm-up (k6 2.4 rejected the warm-up's `--no-summary`); 20–31 % slower than the warm reruns on 3284d1d with the same backend code, so its record was removed (perf/README.md rule) |
| 2026-12-05 | 916b94c | localities | smoke @ local | postgres | p95 88 (no baseline) | ok | Measured without a warm-up (k6 2.4 rejected the warm-up's `--no-summary`); 20–31 % slower than the warm reruns on 3284d1d with the same backend code, so its record was removed (perf/README.md rule) |
| 2026-12-05 | 63af385 | localities | smoke @ local | postgres | p95 9.1 (median 11.45, -20.5%) | improved | ST-023 code (85c8d18) rerun on a warm API: the new `localities` baseline. "Improved" only against the cold 85c8d18 run; +6 % on b19d607's 8.6 ms with the same 7 rows, within local noise |
| 2026-12-05 | 63af385 | localities | smoke @ local | postgres | p95 9.9 (median 13, -23.8%) | improved | ST-023 code rerun on a warm API; its record was overwritten by the next run (same sha and day) |
| 2026-12-05 | 85c8d18 | category-search | smoke @ local | postgres | p95 13.1 (no baseline) | ok | ST-023 launch catalog: 375 categories (379 rows incl. 4 inactive old roots), new series |
| 2026-12-05 | 85c8d18 | categories | smoke @ local | postgres | p95 7.5 (no baseline) | ok | ST-023 launch catalog: 379 rows, new series. Faster than b19d607's 9.4 ms on a 42× table because ST-020 serves it from the in-memory snapshot instead of SQL per request |
| 2026-12-05 | 85c8d18 | localities | smoke @ local | postgres | p95 13 (no baseline) | ok | Most likely a cold API: the first scenario after the API image was rebuilt. Record removed so it is not a baseline (`perf/README.md` rule); see the reruns above |
| 2026-11-29 | b19d607 | categories | smoke @ local | postgres | p95 9.4 (no baseline) | ok | ST-003 first local baseline |
| 2026-11-29 | b19d607 | localities | smoke @ local | postgres | p95 8.6 (no baseline) | ok | ST-003 first local baseline |
