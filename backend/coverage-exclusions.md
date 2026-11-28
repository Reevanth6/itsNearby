# Backend coverage exclusions

Owner rule (2026-11-28): 100 % line and branch coverage. Code may be excluded only if it is listed here with a reason **and** the architect has approved it. Each exclusion is applied either in `coverage.runsettings` (by file) or with `[ExcludeFromCodeCoverage(Justification = "...")]`.

| Code | How excluded | Reason | How it is still verified | Approved |
|---|---|---|---|---|
| `src/Host.Worker/Program.cs` | runsettings `ExcludeByFile` | 10-line host bootstrap (DI registration and `Run()`), with no logic. A host process can't be started inside the test runner | Worker container smoke test in `docker compose` (ST-002); dispatcher logic is 100 % covered by `OutboxDispatcherTests` | Approved 2026-11-28, architect (ST-001 review) |
| Migration SQL (`infra/db/migrations`) | not C#, so not measured | SQL isn't measured by coverlet | Every migration is applied from scratch by `MigrationTests` on PostGIS, and the endpoints that read the data are tested | n/a |
