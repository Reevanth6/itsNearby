# itsNearby bug tracker

The tester **reports** bugs here and **verifies** them once they are fixed. The developer fixes them and links the fix.

**Rule:** a bug is closed only after the tester has verified the fix **and** an automated regression test exists.

Last updated: 2026-11-29

## Summary

| Severity | Open | Fixed, awaiting verification | Closed |
|---|---|---|---|
| S1 blocker | 0 | 0 | 0 |
| S2 major | 0 | 0 | 0 |
| S3 minor | 0 | 2 | 0 |
| S4 cosmetic | 0 | 0 | 0 |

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
| BUG-002 | `GET /v1/categories` returns 500 after the API migrates a fresh database, until it restarts | S3 | FIXED | ST-001 | API-20.6, ARC-08.4 | 2026-11-29, API (ST-003 perf run) | branch fix/bug-002-stale-types-after-migration | `IntegrationTests/MigrationTests::Types_created_by_migrations_are_readable_through_the_same_data_source`, `infra/scripts/local-stack-smoke.sh` (API-20.6/20.7 checks) | |
| BUG-001 | Kannada pages declare `<html lang="en">` | S3 | FIXED | ST-004 | 02 §11 (WCAG 2.1 AA 3.1.1), D013 | 2026-11-28, web (code review) | PR #2 (4abef75) | `web/src/app/[locale]/layout.test.tsx`, `web/e2e/home.spec.ts` | |

## Closed bugs

| ID | Title | Sev | Story | Fix | Regression test | Closed |
|---|---|---|---|---|---|---|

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
