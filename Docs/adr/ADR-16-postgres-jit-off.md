# ADR-16 Postgres JIT off for the app database

Status: **APPROVED** (2026-12-08, architect call in the ST-032 search perf work; acknowledged by the owner when
approving the merge of PR #30, 2026-12-08)
Scope: the app database in every environment (local, CI, staging, production), through migration
`0020_database_no_jit.sql`.

## Context

- Search must answer within p95 500 ms (NFR-01), and its probe within `Search:ProbeTimeoutMs` (200 ms, 07 SR-7).
- Postgres JIT-compiles a plan whose estimated cost passes `jit_above_cost` (100,000), and optimises and inlines it
  above 500,000. PostGIS declares high costs for its geography functions, so a search statement that scans a few
  thousand rows passes both.
- Evidence, ST-032, 40,000 synthetic documents in the compose stack:
  - A place-only search with a filter that matches nothing: the candidate query ran in 43 ms with JIT off and
    took 1.7 s with JIT on, nearly all of it compiling.
  - The same search took about 2 s end to end with JIT on and 0.25 s with it off.
  - With JIT on, the 200 ms probe fell back on requests that need no fallback.
- The app runs short OLTP statements: single-row writes, keyset pages, bounded searches. Compiling never pays back
  on statements that last milliseconds.
- **Constraints:** ADR-04 portability (the same setting on DigitalOcean managed Postgres), and connections may go
  through a pooler such as PgBouncer, which can refuse startup options.

## Options

| | A. Database default (`ALTER DATABASE … SET jit = off`) in a migration | B. Connection option (`Options=-c jit=off`) | C. `SET LOCAL jit = off` around search statements | D. Raise `jit_above_cost` |
|---|---|---|---|---|
| Covers every statement and process (API, worker, migrator) | Yes | Yes, when every connection string carries it | Search only | Yes |
| Works behind PgBouncer | Yes (server side) | Not always (startup parameter) | Yes, inside a transaction | Yes |
| Versioned with the schema, same in every environment | Yes | No (per-environment secret) | Yes (code) | Server config per environment |
| Cost | One migration | Every connection string | A transaction and a round trip per search | A cost to tune per workload |
| Needs | The migration role may alter the database (it already creates extensions) | Nothing | Nothing | Server parameter access |

## Decision

**A.** Migration `0020_database_no_jit.sql` sets `jit = off` as the database default, and new sessions start with
it. A session keeps the defaults it started with, so:

- Where the API migrates on start (`Database:MigrateOnStartup`, local and dev), `SqlMigrator` closes its data
  source's pooled connections after applying migrations (`NpgsqlDataSource.Clear()`), so the API keeps no session
  with JIT on. Connections another process opened before the API migrated (the worker) keep JIT on until Npgsql
  closes them as idle or the process restarts.
- Elsewhere migrations are a deploy step (ST-084). It must apply them before it starts the new API and worker
  replicas, so none of their sessions predates a migration.

Where the server configuration already turns JIT off (`pg_settings.source = 'configuration file'`), the migration
changes nothing and still records itself. Only the configuration counts: the migration session's own value can also
come from its role, its client options or `SET`, which would leave the app's sessions with JIT on. `MigrationTests`
checks that the data source that migrated hands out sessions with JIT off.

## Consequences

- Plus: search statements cost what their plans cost. Perf runs measure the queries, not compilation.
- Plus: one setting for the API, the worker and any tool connecting to the database.
- Minus: a future analytical query over millions of rows would not get JIT. Turn it on for that session
  (`SET jit = on`) if one ever benefits, measured.
- Devops (ST-084): the production migration role must be allowed to `ALTER DATABASE` (owner or `doadmin`). If it
  is not, set `jit = off` in the managed database's configuration before deploying 0020, which then changes
  nothing (check that `SELECT source FROM pg_settings WHERE name = 'jit'` says `configuration file`). A restore
  with `pg_dump` without `--create` drops database settings: the restore runbook checks `SHOW jit`.
- Devops (ST-084): deploys apply migrations as one step, before starting the new API and worker replicas.
- Migration/rollback: `ALTER DATABASE <name> RESET jit` in a new migration.

## Revisit when

A measured workload in this database (for example reporting over `analytics_events`) runs faster with JIT on.
