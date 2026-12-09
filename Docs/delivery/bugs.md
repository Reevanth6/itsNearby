# itsNearby bug tracker

The tester **reports** bugs here and **verifies** them once they are fixed. The developer fixes them and links the fix.

**Rule:** a bug is closed only after the tester has verified the fix **and** an automated regression test exists.

Last updated: 2026-12-01

## Summary

| Severity | Open | Fixed, awaiting verification | Closed |
|---|---|---|---|
| S1 blocker | 0 | 0 | 0 |
| S2 major | 0 | 0 | 0 |
| S3 minor | 2 | 0 | 3 |
| S4 cosmetic | 1 | 0 | 0 |

## Lifecycle

```
NEW → TRIAGED → IN_PROGRESS → FIXED → VERIFIED → CLOSED
                      ↑           │
                      └─REOPENED←─┘   (verification failed)
```

| Step | Who | What |
|---|---|---|
| NEW | tester | Files the bug using the template below, with severity and violated IDs |
| TRIAGED | developer + product owner | Confirms it, sets the story and priority. An invariant violation is always S1 |
| IN_PROGRESS | developer | Branch `fix/bug-<nnn>-<slug>`. **First** writes a failing test that reproduces the bug |
| FIXED | developer | Merged; adds the PR/commit and the regression test path |
| VERIFIED / REOPENED | tester | Re-runs the original steps on the stated client and the regression test. VERIFIED → CLOSED |

**S1/S2** bugs block their story from `DONE` and block release go/no-go.

## Open bugs

| ID | Title | Sev | Status | Story | IDs violated | Found (date, client) | Fix (PR / commit) | Regression test | Verified (date, by) |
|---|---|---|---|---|---|---|---|---|---|
| BUG-006 | On a fresh database the worker logs two errors at start-up: it polls before the API has applied the migrations | S4 | NEW | ST-002 | ARC-09 (an error log should mean something is wrong) | 2026-12-01, local compose (tester session) | | | |
| BUG-005 | API and worker log every SQL statement at Information level (`Npgsql.Command`), about 2.5 lines a second while idle | S3 | NEW | ST-001 | ARC-09.1, 05 §4 (application logs 30 d hot / 90 d archive; log volume and cost) | 2026-12-01, local compose (tester session) | | | |
| BUG-004 | Local smoke and perf scripts can silently test a non-compose process on `localhost:5080` | S3 | NEW | ST-002 | ARC-08.1 (test harness) | 2026-11-29, local (tester session) | | | |

## Closed bugs

| ID | Title | Sev | Story | Fix | Regression test | Closed |
|---|---|---|---|---|---|---|
| BUG-003 | `/health/live` and `/health/ready` share the guest rate limit, so load-balancer probes can get 429 | S3 | ST-002 | branch fix/bug-003-health-rate-limit (merged) | `ApiTests/PipelineTests::Health_endpoints_answer_even_when_the_guest_rate_limit_is_used_up` | 2026-12-01 (tester: fresh compose stack on main 4e6f03a, 30 rapid `/health/live` calls all 200; the test first proves the guest bucket is empty with a 429, then expects live 200 / ready 503, so it fails without the fix) |
| BUG-002 | `GET /v1/categories` returns 500 after the API migrates a fresh database, until it restarts | S3 | ST-001 | PR #5 (36ef494) | `IntegrationTests/MigrationTests::Types_created_by_migrations_are_readable_through_the_same_data_source`, `local-stack-smoke.sh` | 2026-11-29 (tester: fresh compose stack on main 23cbd54, `/v1/categories?lang=en|kn` 200 with Kannada names; regression test shown to fail without the fix) |
| BUG-001 | Kannada pages declare `<html lang="en">` | S3 | ST-004 | PR #2 (4abef75) | `web/src/app/[locale]/layout.test.tsx`, `web/e2e/home.spec.ts` | 2026-11-29 (tester: production build, `/kn` and `/kn/search` → `lang="kn"`, `/en` and `/provider` → `lang="en"`; tests assert the attribute; e2e green in CI) |

## Bug template (copy into a section below)

```
### BUG-<nnn>: <short title>
Severity: S1 | S2 | S3 | S4        Status: NEW        Story: ST-<nnn>
IDs violated: <e.g. LOC-05.1>
Client / version: <web sha | Android x.y.z (build n) | API sha>
Role / language / location: <guest / kn / manual Jayanagar>
Steps to reproduce:
  1. …
Expected (cite doc §): …
Actual: …
Evidence: <screenshot path, response body with phones/OTP redacted, X-Correlation-Id>
Fix: <PR link, commit>          Regression test: <path::test name>
Verification: <date, client, result>
```

## Bug details

<!-- Add BUG-nnn sections here, newest first. -->

### BUG-006: On a fresh database the worker logs two errors at start-up
Severity: S4        Status: NEW        Story: ST-002
IDs violated: ARC-09 (an error-level log should mean something needs attention)
Client / version: local compose stack, main @ 4e6f03a (Windows, Docker Desktop)
Role / language / location: n/a
Steps to reproduce:
  1. `docker compose -f infra/docker-compose.yml --profile app down -v`
  2. `docker compose -f infra/docker-compose.yml --profile app up -d --build`
  3. `docker logs itsnearby-worker-1 | grep fail:`
Expected: no error logs on a normal start.
Actual: `OutboxDispatcher` and `JobRunner` each log `42P01: relation "platform.outbox_events" / "platform.jobs" does not exist`
once. The worker only waits for the API container to start (`depends_on: service_started`), while the API is still
applying the migrations. Both loops recover on the next poll, and the export and deletion jobs then ran fine.
Since ST-017 the worker has a third loop, `RecurringJobScheduler`, which queries `platform.jobs` at start-up too, so a fresh start can log a third error from it; the fix below covers all three.
Evidence: worker log lines 9 and 46 of the session.
Suggested fix: give the API a compose healthcheck on `/health/ready` and make the worker wait for `service_healthy`.
In deployed environments the migrations run as a deploy step before the worker (ARC-08), so this is local only.
Regression test: the compose smoke test could fail on any `fail:` line in the worker log.

### BUG-005: API and worker log every SQL statement at Information level
Severity: S3        Status: NEW        Story: ST-001
IDs violated: ARC-09.1 (structured, redacted logs), 05 §4 application logs (30 d hot, 90 d archive): volume and cost
Client / version: API and worker containers, main @ 4e6f03a
Role / language / location: n/a
Steps to reproduce:
  1. Start the compose stack and leave it idle for 3 minutes.
  2. `docker logs itsnearby-worker-1 | grep -c "Npgsql.Command"`
Expected: SQL command logs only at Debug, or when a query is slow.
Actual: 465 `info: Npgsql.Command[2001] Command execution completed` entries in about 3 minutes while idle: the outbox
poll (500 ms) and the job poll (1 s). That is about 200k lines a day per worker replica. The API logs every query the
same way. Only the SQL text is logged, never parameter values (scan for the session's test phones: 0 hits), so this is
noise and cost, not a privacy leak.
Evidence: `docker logs itsnearby-worker-1 | grep -E "^(info|fail):" | sort | uniq -c`.
Suggested fix: `"Npgsql": "Warning"` under `Logging:LogLevel` in both hosts' appsettings.json. Keep slow-query
visibility through OpenTelemetry (ST-082).
Regression test: a unit test that the configured log level for `Npgsql` is Warning or higher in both hosts.
Note (ST-033, 2026-12-08): `perf/compose.perf.yml` sets `Logging__LogLevel__Npgsql: "Warning"` meanwhile, because this
logging rotated away the lines the perf gate counts. Remove that override with the fix.

### BUG-004: Local smoke and perf scripts can silently test a non-compose process on `localhost:5080`
Severity: S3        Status: NEW        Story: ST-002
IDs violated: ARC-08.1 (the local stack check must check the stack)
Client / version: local harness, main @ 23cbd54 (Windows, Docker Desktop)
Role / language / location: n/a
Steps to reproduce:
  1. Run the API on the host: `dotnet run --project backend/src/Host.Api --launch-profile http` (listens on 127.0.0.1:5080 and [::1]:5080).
  2. Run `bash infra/scripts/local-stack-smoke.sh` or `bash perf/run.sh localities`.
Expected: the scripts check the compose API container (or stop with "port 5080 is taken by another process").
Actual: `localhost` resolves to the loopback listener of the host process, which wins over Docker's 0.0.0.0 mapping. Health, data and storage checks run against the wrong API, so they can pass or fail for reasons unrelated to the stack. In this session a host process started at 22:33 IST served the requests; its type cache was stale after the compose database was recreated, so it returned 500 for categories while the container was correct.
Evidence: `Get-NetTCPConnection -LocalPort 5080` → `ItsNearby.Api` (pid 4784) on 127.0.0.1/::1 and `com.docker.backend` on `::`; the container logs had no request lines for the calls.
Suggested fix: before starting, fail if anything other than Docker already listens on 5080, or address the API through the compose network / container port rather than `localhost`. CI is not affected (clean runners).
Regression test: pending.

### BUG-003: Health endpoints share the guest rate limit, so load-balancer probes can get 429
Severity: S3        Status: VERIFIED → CLOSED 2026-12-01        Story: ST-002
IDs violated: ARC-09.3 (`/health/live` and `/health/ready` are for the load balancer), NFR-03 availability
Client / version: API, main @ 23cbd54 (compose stack)
Role / language / location: guest (load balancer) / n/a / n/a
Steps to reproduce:
  1. From one IP, send about 20 API requests within a few seconds (any endpoints).
  2. `GET /health/ready` from the same IP.
Expected: health endpoints always answer with the real health (200 or 503); they are not rate-limited.
Actual: `429 rate_limited`. The guest token bucket (03 §4.3, burst 20, 60/min per IP) covers every endpoint, including health.
Why it matters: behind the DigitalOcean load balancer, probes come from the balancer's IPs. If `Network:TrustedProxies` is missing or wrong in an environment, all user traffic also appears to come from those IPs, the bucket empties, readiness returns 429, and the balancer takes every instance out of rotation: a full outage caused by load.
Evidence: tester exploratory run, after ~30 requests: `/health/ready -> 429`, then `200` after the bucket refilled.
Fix: `DisableRateLimiting()` on both health endpoints. Because readiness opens a DB connection and is now unthrottled, it must not be reachable from the internet: ST-084 denies `/health/*` at Cloudflare and the load balancer except for the probe source.
Regression test: `backend/tests/ItsNearby.ApiTests/PipelineTests.cs::Health_endpoints_answer_even_when_the_guest_rate_limit_is_used_up` (fails before the fix with 429).
Verification: pending tester.

### BUG-002: `GET /v1/categories` returns 500 after the API migrates a fresh database
Severity: S3        Status: FIXED        Story: ST-001
IDs violated: API-20.6 (categories), ARC-08.4 (migrations)
Client / version: API, main @ 6644b99 (local compose stack, `Database:MigrateOnStartup=true`)
Role / language / location: guest / en and kn / any
Steps to reproduce:
  1. `docker compose -f infra/docker-compose.yml --profile app up -d --build` on an empty volume.
  2. `curl "localhost:5080/v1/categories?lang=en"`.
Expected (API-20.6): 200 with the seeded root categories.
Actual: 500 `internal_error`: "Reading as 'System.Object' is not supported for fields having DataTypeName '-.-'". It returns 200 once the API restarts.
Cause: the API migrates with the same `NpgsqlDataSource` it then serves from. The migrator's first connection loads Npgsql's type catalogue before migration 0001 creates `citext`, so `taxonomy.categories.slug` (citext) has no known type. Integration tests missed it because the API under test gets its own data source after migration.
Severity reasoning: S3. Only local/dev migrate on start; staging and production run migrations as a separate deploy step before the app starts (devops deploy rules). But it broke the README "check it works" table on every first start, and the same thing would happen to any migration that adds a type while the app runs on that data source.
Evidence: first ST-003 smoke run (`categories`: 100 % failed requests); `docker compose logs api` → `System.InvalidCastException` in Npgsql `AdoSerializerHelpers`.
Fix: `SqlMigrator` reloads the data source's types (`NpgsqlDataSource.ReloadTypesAsync`) after applying at least one migration.
Regression test: `backend/tests/ItsNearby.IntegrationTests/MigrationTests.cs::Types_created_by_migrations_are_readable_through_the_same_data_source` (fails before the fix with the same exception). Stack level: `infra/scripts/local-stack-smoke.sh` checks `/v1/categories?lang=en|kn` and `/v1/localities` return 200 from the API process that just migrated (fails before the fix with 500).
Verification: pending tester.

### BUG-001: Kannada pages declare `<html lang="en">`
Severity: S3        Status: FIXED        Story: ST-004
IDs violated: 02 §11 accessibility (WCAG 2.1 AA 3.1.1 "Language of page"), D013 bilingual
Client / version: web, main @ 081f074
Role / language / location: guest / kn / any
Steps to reproduce:
  1. Open `/kn`.
  2. Inspect the `<html>` element.
Expected: `lang="kn"` on Kannada pages, so screen readers use Kannada pronunciation and browsers offer the right fonts and translation.
Actual: `lang="en"` on every page. The single root layout hard-codes it.
Evidence: `web/src/app/layout.tsx` rendered `<html lang="en">` for all routes.
Fix: the customer routes get their own root layout, `app/[locale]/layout.tsx`, with `lang={locale}`. Provider and admin move to the `(console)` route group with their own root layout. URLs are unchanged.
Regression test: `web/src/app/[locale]/layout.test.tsx::sets the page language to the route locale`, `web/e2e/home.spec.ts::Kannada home declares lang=kn`.
Verification: pending tester.
