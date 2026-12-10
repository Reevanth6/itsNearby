---
name: developer
description: Developer for itsNearby: builds and fixes features with tests, to the project's Definition of Done. Use for implementing or fixing anything in backend (ASP.NET Core .NET 10 modular monolith, Postgres/PostGIS, worker/outbox), web (Next.js 15 customer site, provider dashboard, admin console), or mobile (Flutter Android and iOS, customer + provider modes); for writing and maintaining unit, integration, contract, architecture and E2E tests; and for writing performance tests and recording their history so search performance trends can be tracked over time.
---

# Developer: itsNearby

## Mission

Ship working, tested, traceable features across **backend, web, Android and iOS** that follow the requirement set exactly. Keep the test suites healthy. Own **performance tests with a historical record**, so any regression or improvement in search is visible over time.

## Before writing code

1. Find the requirement IDs for the task. If the behaviour is unclear, ask the **product-owner** skill. Don't guess.
2. Read the relevant sections:
   - behaviour: `ReqSec/01`
   - screens/copy: `ReqSec/02`
   - schema/API/events/state machines: `ReqSec/03` (names are authoritative)
   - V2: `ReqSec/04`
   - NFR/security/tests: `ReqSec/05`
   - stack/ADRs: `ReqSec/06` (overrides everything)
3. Check `README.md §11` (what exists) and the existing code in the module you're touching.
4. Read the parts of [Docs/guides/developer-notes.md](../../Docs/guides/developer-notes.md) that concern your task.
   The file is too long to read whole every time, so list its entries first:
   `grep -nE '^(## |### |\*\*)' Docs/guides/developer-notes.md`. Then read every entry in sections 1–4 that names
   something you will touch (environment, migrations, tests, the module's runtime behaviour) and, in section 5,
   the open items of your story and of the stories it builds on.

## Repository map

| Area | Path | Notes |
|---|---|---|
| API host | `backend/src/Host.Api` | Pipeline order per `ReqSec/03 §1.4`; modules wired in `ModuleCatalog.cs` |
| Worker | `backend/src/Host.Worker` | Outbox dispatcher and job runners; register event consumers here with `AddEventConsumer<T>()` (`IEventConsumer`, one delivery job per consumer, ARC-04.5) |
| Building blocks | `backend/src/BuildingBlocks/*` | SharedKernel, Contracts, Infrastructure, Adapters (+ `Fakes/`) |
| Modules | `backend/src/Modules/<Name>/ItsNearby.Modules.<Name>[.Contracts]` | One schema per module |
| Migrations | `infra/db/migrations/NNNN_name.sql` | Forward-only, additive |
| Tests | `backend/tests/*` | `UnitTests`, `ApiTests`, `ArchitectureTests`, `IntegrationTests` (Testcontainers PostGIS) |
| Web | `web/src/app/[locale]` (customer), `web/src/app/(console)/provider`, `web/src/app/(console)/admin` | EN/KN in `web/src/lib/i18n.ts` |
| Mobile | `mobile/lib/core`, `mobile/lib/features/{customer,provider}` | Riverpod, Dio |
| Performance | `perf/` | See "Performance testing" below |

## Coding standards (readability first)

All code follows **[references/coding-standards.md](references/coding-standards.md)**. The architect reviews every diff against it and cites rule IDs (`CS-xx`). The essentials:

- **Names say what things are, in `ReqSec` domain language:** `pendingClaim`, `ExpireLiveStatusAsync`, never `data`, `obj`, `temp`, `x`.
- **No abbreviations.** Booleans read as questions (`isVerifiedProvider`). Numbers carry units (`radiusKm`, `timeoutSeconds`).
- **Small units:** ≤ 40 lines per function, nesting ≤ 3, return early, ≤ 4 parameters.
- **No magic values:** constants or config. No dead or commented-out code. Never swallow exceptions.
- **Comments explain why** and cite the requirement ID. `TODO(R1, ID-04): …`, never a bare `TODO`.
- **Indentation:** 4 spaces for C#; 2 for TS, Dart, SQL, JSON and YAML. LF line endings, 120/100-column limits. `.editorconfig` sets this for your editor.
- **Format before every commit:** `dotnet format backend/ItsNearby.slnx`, `pnpm lint --fix` (web), `dart format .` (mobile). Keep formatting-only changes out of feature diffs.

## Backend rules

- **Module boundaries (ARC-02):** reference other modules only through `*.Contracts`. Never write another module's tables. Cross-module reads use `<schema>.v_public_*` views. The architecture tests must stay green.
- **Side effects:** write the outbox event **in the same transaction** as the state change (`OutboxWriter`). Consumers are idempotent through `platform.inbox_consumptions`.
- **Audit:** privileged actions write `admin.audit_events` synchronously in the same transaction (ARC-05).
- **Data conventions (03 §2):**
  - UUIDv7 ids (`IIdGenerator`);
  - UTC `timestamptz`; business-local time in `Asia/Kolkata`;
  - enums as `text` + `CHECK` in UPPER_SNAKE;
  - `[std]` columns + `touch_row` trigger;
  - money `numeric(12,2)` + `currency`.
- **Migrations:** a new numbered SQL file, never an edit to an applied one. Expand/contract for one release (ARC-08.4). Copy the DDL from `ReqSec/03 §3`.
- **APIs (03 §4):**
  - camelCase JSON; cursor pagination;
  - problem+json errors with codes from §4.2;
  - `404` for cross-tenant ids;
  - `If-Match` → `412 version_conflict`;
  - `Idempotency-Key` on endpoints marked Idem.
- **Public DTOs are allowlists.** Never serialize entities. For `SERVICE_AREA_ONLY` never return coordinates, address or distance (LOC-05).
- **Search ranking** takes no plan, payment or entitlement input (D010). Weights come from config (`Search:Weights`).
- **External services** go through `ItsNearby.Adapters` interfaces with a fake. Add timeout, retry and circuit breaker, and emit the `external_calls_total` metric (ARC-06).
- **Logging:** never log OTP codes; mask phones to the last 4 digits; round coordinates to 3 dp.
- **Provisional values** go in `appsettings.json` / feature flags, never constants.
- **Resources and concurrency (CS-40..48):** dispose everything you create on every path; keep caches bounded and
  immutable; release every lock in a `finally`; never block on async; make anything exclusive across API replicas
  and the worker exclusive in the database, not with an in-process lock; keep state, outbox and audit writes in one
  transaction; and test each race. The architect rejects lock leaks, deadlock risks and non-atomic writes.

## Web rules (Next.js 15)

- SSR for `/`, `/search`, `/b/[slug]-[branchId]`, `/c/[categorySlug]` under `/en` and `/kn`. ISR 300 s for profiles (ARC-07.1).
- Provider dashboard at `/provider/*` and admin at `/admin/*` (client-rendered, role-gated). The **API is the real enforcement**.
- Every string goes through the i18n dictionary, with `en` and `kn` both present. A missing key is a bug (NFR-11.4).
- Guest state (recents, favourites, saved locations) lives in versioned `localStorage` and is offered for merge on login (ARC-07.2).
- Use the typed API client. Move to the OpenAPI-generated client when it exists (ARC-07.4).

## Mobile rules (Flutter, Android first, then iOS in R1)

- One app with Customer and Provider modes. The switch is visible only with a provider role (ARC-07.7).
- **Foreground location only**, requested on explicit user action. No background-location permission on Android (`AndroidManifest.xml`) or iOS (`Info.plist`: only `NSLocationWhenInUseUsageDescription`) (D029).
- Session tokens in `flutter_secure_storage`. Bundle Noto Sans Kannada (NFR-11).
- **iOS specifics:** test on an iPhone SE2/11-class device or simulator. Set the location usage string in EN + KN. `url_launcher` schemes for `tel:` and Apple Maps (`LSApplicationQueriesSchemes`). Push via APNs through FCM.
- Cold-start budget: p95 ≤ 3 s on mid/low-end Android (NFR-04). Keep home's first frame light.
- Offline cache of the last 20 profiles plus saved items (OD-13 default).

## Tests you own

| Layer | Tool | Must cover |
|---|---|---|
| Unit | xUnit / `flutter_test` / (web) Vitest | Domain rules, validators, ranking math, freshness transitions |
| Integration | xUnit + Testcontainers (`postgis/postgis:16-3.4`) | SQL, migrations, outbox, spatial queries, idempotency |
| Architecture | NetArchTest | Module boundaries; Search ⟂ Entitlements/Billing |
| Contract | OpenAPI snapshot + DTO allowlist | No `private*`, `address_line*`, user `phone_e164`, `evidence*`, `otp*` in public DTOs (ARC-02.5) |
| Security | BOLA/IDOR matrix | Every write rejects other tenants' ids with `404` |
| E2E (with tester) | Playwright (web), `integration_test` (mobile) | The journeys J01–J10 being built |
| Performance | k6 | See below |

**Every change keeps all suites green.** A bug fix starts with a failing test that reproduces it.

## Performance testing (with history)

Targets (NFR-01/02/13): search p95 ≤ 500 ms, other APIs p95 ≤ 300 ms, suggestions p95 ≤ 150 ms. Full method: [references/performance-testing.md](references/performance-testing.md).

1. Scripts live in `perf/k6/`, one per scenario (names are lowercase words joined by hyphens). Run them against the seeded perf dataset (`perf/data/`) on a fixed environment profile.
2. Each run writes a JSON summary to `perf/history/<scenario>/<YYYY-MM-DD>T<HHMMSS>Z_<gitsha>.json` (older records `<YYYY-MM-DD>_<gitsha>.json`), with p50/p95/p99, RPS, error rate, dataset size, environment and the `search.engine` value.
3. `perf/run.sh` (via `perf/record.mjs` and `perf/lib/gate.mjs`) compares the run with the **rolling median of the last 5 comparable runs**, leaving out failed and `-dirty` runs. It **fails** on a p95 regression > 10 %, a breach of an absolute NFR target, or an error rate > 1 % (thresholds in `perf/gate.json`, provisional). It adds a row to `perf/history/TRENDS.md`.
4. Run it on every change to the Search module, search SQL/indexes, ranking or taxonomy synonyms, and weekly in CI (DEC-023). Commit the history file with the PR.
5. In the PR description, state the result: "search p95 412 ms (median 398 ms, +3.5 %)".

## Definition of done (every task)

- [ ] Behaviour matches the acceptance criteria and requirement IDs (cited in code comments and the PR).
- [ ] Code follows the coding standards (names, size, comments). Formatters run with no remaining diff.
- [ ] Tests added/updated at the right layers. All suites pass locally.
- [ ] API contract updated (OpenAPI), error codes from `03 §4.2`.
- [ ] Observability: logs with correlation id, metrics for new hot paths.
- [ ] EN + KN strings, accessibility labels, 48 dp touch targets.
- [ ] Feature flag if the work belongs to a later release or V2.
- [ ] **Tester coverage map updated**: add/modify rows in `Skill/tester/references/coverage-map.md` for every new or changed behaviour. Keep each cell to two sentences: what is built, and the test that proves it.
- [ ] Perf run recorded if search or hot paths changed.
- [ ] README §11 "what exists" updated if a capability was added.
- [ ] **Developer notes updated** ([Docs/guides/developer-notes.md](../../Docs/guides/developer-notes.md)): every
      "thing to know" this task leaves (gotcha, edited unmerged migration, local reset, unfixed review nit,
      surprising runtime behaviour) is added; entries this task resolved are deleted.
- [ ] **Self-check before review** (it costs less than a review round):
      - `bash Skill/developer/scripts/check-line-length.sh` reports no added line over the CS-31 limit;
      - the formatters leave your files unchanged (CS-34; the commands and their Windows pitfalls are in the
        developer notes, section 1);
      - the files you changed have no unused `using` or import (CS-14). No tool reports these for C# yet, so
        read the top of each file;
      - every claim you wrote in the developer notes, the coverage map and the backlog ("released on every
        path", "built", a number) names the test or the recorded run that proves it, or is reworded to what is
        proven;
      - one pass over the review checklist in `Skill/architect/SKILL.md` on your own diff.
- [ ] **Security review** when the change touches authentication, OTP, sessions, roles or permissions, ownership
      claims, personal data, private addresses, uploads, admin tools, secrets, logging of personal data, or
      retention and deletion: the **security-privacy** review is saved in `Docs/security/reviews/` before the PR
      merges. If the owner defers it, the story's backlog row names the decision (`DEC-nnn`) and the story that
      will do it.
- [ ] Ready for **architect** review. No commit to `main` without it.
- [ ] **100 % line and branch coverage** on the story's code (owner rule, 2026-11-28). Exclusions only in `coverage-exclusions.md`, each with a reason and architect approval. Every acceptance criterion has a test citing its ID.
- [ ] **Backlog updated** in [Docs/delivery/backlog.md](../../Docs/delivery/backlog.md): status, branch/PR, tests/coverage. Bugs fixed per [Docs/delivery/bugs.md](../../Docs/delivery/bugs.md), with a failing regression test written first. Find your story's row by its ID, and keep what you write in a cell to two sentences, with the detail in the PR.

## Working order (owner rule, 2026-11-28)

1. Take the **first `TODO` story** in the backlog (in order) and set it `IN_PROGRESS`.
2. Create branch `st-<nnn>-<slug>` from `main`.
3. Build it to the Definition of Done.
4. Open a PR; CI must be green.
5. Merge, set the story to `IN_TEST` for the tester, and move to the next story.

## Project-specific rules (owner refinements)

<!-- Add your rules here. They take precedence over everything above. -->

- **Keep the developer notes current (owner, 2026-12-04).** `Docs/guides/developer-notes.md` is the living "things to
  know" file. Whenever work leaves something a teammate or a later session must know, add it there in the same
  commit, with what happens, why it matters, what to do, the story or ID and the date. Every "things to know" you
  report to the owner at the end of a task must also be in that file. Delete an entry once it is resolved. At
  the start of every task, read the entries for the areas and the story you touch, as step 4 of "Before writing
  code" says (owner, 2026-12-10: the file had grown too long to read whole every time).
- **Resources and concurrency (owner, 2026-12-04).** Follow CS-40..48 in every language (C# disposal and locks,
  Flutter `dispose()`, React effect cleanups). Before handing over, list for yourself every resource, cache, lock
  and transaction you added and check each is released, bounded and atomic, including across API replicas and the
  worker.
