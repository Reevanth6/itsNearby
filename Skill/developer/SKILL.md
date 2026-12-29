---
name: developer
description: Developer for itsNearby: builds and fixes features with tests, to the project's Definition of Done. Use for implementing or fixing anything in backend (ASP.NET Core .NET 10 modular monolith, Postgres/PostGIS, worker/outbox), web (Next.js 15 customer site, provider dashboard, admin console), or mobile (Flutter Android and iOS, customer + provider modes); for writing and maintaining unit, integration, contract, architecture and E2E tests; and for writing performance tests and recording their history so search performance trends can be tracked over time.
---

# Developer: itsNearby

## Mission

Ship working, tested, traceable features across **backend, web, Android and iOS** that follow the requirement set exactly and **pass review the first time**. Keep the test suites healthy. Own **performance tests with a historical record**, so any regression or improvement in search is visible over time.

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
5. **Design first when the task adds something shared:** a cache, a lock, a background task, state kept on the
   client, a migration of a large table or a new search query. Write a few lines (what is shared, who can reach
   it at the same moment, what happens on a failure and at start-up, the `ReqSec` section it follows, how it will
   be measured) and review them with the **architect** skill before any code. ST-031's cache and ST-032's search
   probe were each redesigned during review.
6. Read [references/lessons.md](references/lessons.md): mistakes that earlier work made here, each with the check
   that catches it.

## Pass review the first time

Review rounds from ST-013 to ST-034 kept coming back to these causes. Apply them while you build, and to every
fix after a review.

1. **Every input can be wrong.** For each thing the code reads (a request field, an API answer, a setting, a
   file, a flag's value, stored data): what if it is missing, empty, of another shape or out of range? Refuse or
   report it, never treat it as "none" or "ok", and test each case. Review found a perf gate that passed every run
   when its limit was missing.
2. **Walk through every "at the same moment".** For each shared thing, what does a second party find at each
   step: another request, tab or replica, the worker, the previous release during a rolling deploy, a migration
   while requests run; at start-up, during a reload, after a cancel, after a failure? One test per case, with the
   same outcome on every run (CS-48).
3. **See every new test fail.** Once it passes, break what it guards (drop the line, flip the condition), watch
   it fail, and say so in the commit message: the reviewer can't run tests. A test that passes with the wrong
   code, or by order, timing or luck, isn't finished. `python -u Skill/developer/scripts/break-check.py` does this for
   a list of breaks, and puts each file back.
4. **A departure is decided before review.** When the build can't follow `ReqSec` or an ADR as written, first get
   the decision (architect or product owner, `DEC-nnn`) with the measurement that forces it.

## Repository map

| Area | Path | Notes |
|---|---|---|
| API host | `backend/src/Host.Api` | Pipeline order per `ReqSec/03 §1.4`; modules wired in `ModuleCatalog.cs` |
| Worker | `backend/src/Host.Worker` | Outbox dispatcher and job runners; register event consumers here with `AddEventConsumer<T>()` (`IEventConsumer`, one delivery job per consumer, ARC-04.5) |
| Building blocks | `backend/src/BuildingBlocks/*` | SharedKernel, Contracts, Infrastructure, Adapters (+ `Fakes/`) |
| Modules | `backend/src/Modules/<Name>/ItsNearby.Modules.<Name>[.Contracts]` | One schema per module |
| Migrations | `infra/db/migrations/` | `NNNN_name.sql`, forward-only, additive |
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

## Web and mobile rules

**Before you change anything in `web/` or `mobile/`, read
[references/web-and-mobile.md](references/web-and-mobile.md)**: rendering, guest state, permissions, storage and
start-up rules. Two hold everywhere: every string exists in English and Kannada (NFR-11.4), and location is
foreground only, asked for on the user's action (D029).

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

Targets (NFR-01/02/13): search p95 ≤ 500 ms, other APIs p95 ≤ 300 ms, suggestions p95 ≤ 150 ms. Before writing or
changing a scenario, the dataset or the gate, read
[references/performance-testing.md](references/performance-testing.md): layout, query mix, load profiles, record
format and gate rules.

1. Run `perf/run.sh` on every change to the Search module, search SQL/indexes, ranking or taxonomy synonyms, and
   weekly in CI (DEC-023). It records the run under `perf/history/` and **fails** on a p95 regression > 10 %
   against the median of the last 5 comparable runs, a missed NFR target or an error rate > 1 %.
2. Commit the history file with the PR, and state the result in its description: "search p95 412 ms (median
   398 ms, +3.5 %)".

## Definition of done (every task)

- [ ] Behaviour matches the acceptance criteria and requirement IDs (cited in code comments and the PR).
- [ ] Code follows the coding standards (names, size, comments).
- [ ] Tests added/updated at the right layers. All suites pass locally.
- [ ] API contract updated (OpenAPI), error codes from `03 §4.2`.
- [ ] Observability: logs with correlation id, metrics for new hot paths.
- [ ] EN + KN strings, accessibility labels, 48 dp touch targets.
- [ ] Feature flag if the work belongs to a later release or V2.
- [ ] **Tester coverage map updated**: add/modify rows in `Skill/tester/references/coverage-map.md` for every new or changed behaviour. Keep each cell to two sentences: what is built, and the test that proves it.
- [ ] **Workflow pages updated** (owner, 2026-12-27) when the change adds or alters a workflow, a screen, a state
      of a screen or the words on it, on the web or in the app. See "Keep the workflow pages current" under the
      owner's rules below: the script's step, its pictures, its line of text, and
      `node Docs/testing/workflows/tools/build-pages.mjs --check` passing.
- [ ] Perf run recorded if search or hot paths changed.
- [ ] README §11 "what exists" updated if a capability was added.
- [ ] **Developer notes updated** ([Docs/guides/developer-notes.md](../../Docs/guides/developer-notes.md)): every
      "thing to know" this task leaves (gotcha, edited unmerged migration, local reset, unfixed review nit,
      surprising runtime behaviour) is added; entries this task resolved are deleted.
- [ ] **Self-check before review** (it costs less than a review round), on the whole diff and on every fix after
      a review:
      - run `bash Skill/developer/scripts/self-check.sh`: wrap each added line it lists (CS-31), and split each
        file it lists as grown past 400 lines, or give the reason in the PR (CS-10);
      - the formatters leave your files unchanged (CS-34; the commands and their Windows pitfalls are in the
        developer notes, section 1);
      - every claim, figure and cause you wrote ("released on every path", "built", a number, a "because"), in a
        comment, the developer notes, the coverage map, the backlog, a decision record or the commit message,
        names the test or the recorded run that proves it, or is reworded to what is proven;
      - nothing the change made untrue is left: search the comments, the developer notes, the README, the
        coverage map and the backlog for each name, number and behaviour you changed;
      - one pass over the review checklist in `Skill/architect/SKILL.md` on your own diff;
      - one pass over `references/lessons.md`: every lesson that applies to this change holds.
- [ ] **Security review** when the change touches authentication, OTP, sessions, roles or permissions, ownership
      claims, personal data, private addresses, uploads, admin tools, secrets, logging of personal data, or
      retention and deletion: the **security-privacy** review is saved in `Docs/security/reviews/` before the PR
      merges. If the owner defers it, the story's backlog row names the decision (`DEC-nnn`) and the story that
      will do it.
- [ ] Ready for **architect** review. No commit to `main` without it.
- [ ] **100 % line and branch coverage** on the story's code (owner rule, 2026-11-28). Exclusions only in `coverage-exclusions.md`, each with a reason and architect approval. Every acceptance criterion has a test citing its ID.
- [ ] **Backlog updated** in [Docs/delivery/backlog.md](../../Docs/delivery/backlog.md): status (`IN_TEST` in the story's final PR, "Working order" step 4), branch/PR, tests/coverage. Bugs fixed per [Docs/delivery/bugs.md](../../Docs/delivery/bugs.md), with a failing regression test written first. Find your story's row by its ID, and keep what you write in a cell to two sentences, with the detail in the PR.

## After a review

Every commit that touches code is reviewed again (`.githooks/pre-commit`), so each extra commit is an extra round.

- **One review, one commit.** Fix all of a review's findings, BLOCKER to MINOR, together.
- **A fix is new code.** Take it through "Pass review the first time" and the self-check before committing. On
  ST-031 and ST-014 the rounds after the first were mostly about what the first fix had added (a cache, an error
  reporter).
- **NITs are the author's choice** (coding-standards §7). Take the ones you agree with in that same commit; never
  make a code commit for NITs alone.
- **Learn from it** (owner rule, 2026-12-11). In that same commit, add what the review teaches to
  [references/lessons.md](references/lessons.md), by the rules in
  [Skill/README.md](../README.md#learning-from-mistakes): a lesson for each BLOCKER, MAJOR or MINOR finding whose
  cause could come back, and for a NIT only when it is the second of its kind. When the reviewer marks a finding as
  a repeat of a lesson, add the source to that lesson and give it a check that a machine runs. Do the same after a
  security or UX review, a bug in your story, a CI failure your change caused, a figure of yours that proved wrong,
  and a correction by the owner.

## Working order (owner rule, 2026-11-28)

1. Take the **first `TODO` or `PAUSED` story** in the backlog (in order) whose next part can be built now, and set it
   `IN_PROGRESS`. `IN_PROGRESS` means a session is on it: when you leave a story unfinished, set it `PAUSED`, or `BLOCKED` when it
   waits for an account, a provider, the lawyer or the owner, and say in its row what is next (owner, 2026-12-29).
2. Create branch `st-<nnn>-<slug>` from `main`.
3. Build it to the Definition of Done.
4. **The story's final PR moves its row to `IN_TEST`** (owner, 2026-12-25), in the same commit as its last code, when no
   development is left and nothing blocks it. A story with a slice, a platform or a decision still to come stays
   `IN_PROGRESS` while you go on with it (else `PAUSED`, or `BLOCKED` with the reason), and its row says what is left.
5. Open a PR; CI must be green.
6. Merge, and move to the next story: no later commit is needed for the last one's state.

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
- **Bring main in before every push (owner, 2026-12-16).** A branch that is behind main can pass locally and still
  fail in its PR, against what main has gained since. Before each `git push` of a story branch:
  1. `git fetch origin main` and `git merge --no-edit origin/main`. Merge, never rebase: the branch may already be
     pushed, and pushed history is never rewritten.
  2. Read the merge's whole output: no file unmerged, no conflict marker left. If there are conflicts, resolve them.
     Then run the tests that the merged files touch, your own change's, and the quick suites (unit, architecture, API).
  3. Then push, as a step of its own, never chained behind the merge. If main moved while you were testing, merge again
     first.
  4. **The full backend suite** runs here once, on your change. When main has brought in backend or migration changes
     since, it doesn't run here again: the PR's `backend` check runs it on the combined code, and the PR merges only when
     every check has passed on its last commit (owner, 2026-12-27; until then the full suite was run here again each time).
- **Keep the workflow pages current (owner, 2026-12-27).** [Docs/testing/workflows/](../../Docs/testing/workflows/README.md)
  walks through every workflow step by step, with a picture of each screen on a desktop, at a phone's width and in
  the Android app. Testers follow it by hand, so a screen it doesn't show, or shows as it used to be, is a screen
  nobody checks. When your change adds or alters a workflow, a screen, a state of a screen (empty, error, a dialog,
  a fold opened) or its words, then in the same PR:
  1. add or change the step in the journey's script in `Docs/testing/workflows/tools/`, or in
     `mobile/tool/walkthrough/` for the app. A new workflow gets a new script and a new file in `tools/journeys/`;
  2. take the pictures again on the walkthrough's own stack (`tools/README.md`), never on a stack someone else uses;
  3. add or change the step's line in `tools/journeys/`: what to do, what to see, and the bug it is known by, if any;
  4. run `node Docs/testing/workflows/tools/build-pages.mjs`: it writes the pages and refuses when a picture has no
     step or a step no picture;
  5. open each new picture and compare it with its name. The first review found three of 285 named for a state they
     didn't show (a page still loading, a fold still closed);
  6. when you fix a bug a step links to, remove the link from the step's line, and for an Android bug remove the
     correction the pictures were drawn with (`tools/README.md`).
  A change that can't be pictured yet (no data reaches it, a device is needed) goes under "Not walked yet" in the
  folder's README instead, with the reason.

