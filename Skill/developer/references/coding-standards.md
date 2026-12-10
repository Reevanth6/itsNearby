# itsNearby coding standards

**Goal: code a new teammate can read once and understand.** Prefer clear over clever, explicit over implicit, small over large.

Formatting (indentation, line endings, final newline) is enforced by [`.editorconfig`](../../../.editorconfig) and the formatters below. Naming, structure and comments are enforced by review: the **architect** skill checks every rule here. Each rule has an ID (`CS-xx`) so review findings can cite it.

---

## Contents

1. [Rules for every language](#1-rules-for-every-language): naming CS-01..08, structure CS-10..17, comments
   CS-20..23, formatting CS-30..34, resources and concurrency CS-40..48
2. [C# / .NET](#2-c--net)
3. [TypeScript / React (Next.js)](#3-typescript--react-nextjs)
4. [Dart / Flutter](#4-dart--flutter)
5. [SQL (migrations and Dapper queries)](#5-sql-migrations-and-dapper-queries)
6. [Tests](#6-tests)
7. [Review severity for standards violations](#7-review-severity-for-standards-violations)

## 1. Rules for every language

### Naming (CS-01..08)

| ID | Rule | Bad | Good |
|---|---|---|---|
| CS-01 | Names say **what it is or does** in domain language from `ReqSec` (branch, offer, claim, freshness, live status) | `data`, `obj`, `info`, `temp`, `handle()` | `branchHours`, `pendingClaim`, `ExpireLiveStatusAsync()` |
| CS-02 | **No abbreviations** except universally known ones (`id`, `url`, `api`, `otp`, `dto`, `db`, `kn`/`en`) | `brnch`, `cnt`, `usrMgr`, `calcDst` | `branch`, `count`, `userManager`, `CalculateDistanceKm` |
| CS-03 | Single letters only for short lambdas (`x => x.Id`) and loop indices; never for anything that lives longer than one line | `var b = await GetAsync(id);` | `var branch = await GetBranchAsync(branchId);` |
| CS-04 | **Booleans read as yes/no questions**: `is`, `has`, `can`, `should`, `was` | `verified`, `flag`, `status` (bool) | `isVerifiedProvider`, `hasProviderAccess`, `canEditHours` |
| CS-05 | **Functions start with a verb**; async C# methods end in `Async` | `branchData()`, `Hours()` | `LoadBranchAsync()`, `formatOpeningHours()` |
| CS-06 | **Units in the name** when a number has a unit | `radius`, `timeout`, `price` (ambiguous) | `radiusKm`, `timeoutSeconds`, `priceAmount` + `currency` |
| CS-07 | Collections are plural; maps say key → value | `offerList`, `dict` | `offers`, `offersByBranchId` |
| CS-08 | Use the **exact names from `ReqSec/03`** for tables, columns, endpoints, enums, error codes; do not invent synonyms | `shop_timings`, `ERR_NOT_ALLOWED` | `branch_hours`, `forbidden` |

### Structure (CS-10..17)

| ID | Rule |
|---|---|
| CS-10 | **One responsibility per function.** If you need "and" to describe it, split it. Target ≤ 40 lines per function, ≤ 400 lines per file; exceeding needs a reason. |
| CS-11 | **Return early** with guard clauses instead of nesting. Maximum nesting depth: 3. |
| CS-12 | **No magic numbers or strings.** Name them as constants, or put provisional values in config (`appsettings.json`, flags) per the Build-default rule. `5` → `SearchRadius.LadderKm[0]`; `"PUBLISHED"` → a constant/enum. |
| CS-13 | ≤ 4 parameters. More becomes a request/options record. |
| CS-14 | No dead code, commented-out code or unused imports. Git remembers. |
| CS-15 | No duplicated logic: the second copy is fine, the third gets extracted. Do not extract on the first use. |
| CS-16 | Keep related code together: a feature's endpoint, handler, validator and DTOs sit side by side in the module's feature folder. |
| CS-17 | Fail loudly: never swallow exceptions silently. Either handle meaningfully, or let them reach the problem+json handler. |

### Comments (CS-20..23)

| ID | Rule |
|---|---|
| CS-20 | Comments explain **why**, not what. If a comment explains *what*, rename or simplify the code instead. |
| CS-21 | **Cite the requirement ID** where a rule comes from the requirements: `// LOC-05: service-area branches never expose distance.` |
| CS-22 | Public types and members in `*.Contracts`, building blocks and adapters have doc comments (`///`, TSDoc, `///` Dart). |
| CS-23 | `TODO` must carry an owner or release and an ID: `// TODO(R1, ID-04): staff invitations.` Bare `TODO` is rejected. |

### Formatting (CS-30..34)

| ID | Rule |
|---|---|
| CS-30 | Indentation: **4 spaces** for C#; **2 spaces** for TypeScript/TSX, Dart, SQL, JSON, YAML, Terraform, CSS. Never tabs (Makefiles excepted). |
| CS-31 | Max line length **120** (C#, SQL), **100** (TS, Dart). Wrap long argument lists one per line, with a trailing comma where the language allows. |
| CS-32 | LF line endings, UTF-8, final newline, no trailing whitespace. |
| CS-33 | One blank line between members/functions; no multiple blank lines; group code in paragraphs of related lines. |
| CS-34 | Run the formatter before committing: `dotnet format`, `pnpm lint --fix` / Prettier, `dart format .`. Formatting-only noise must not be mixed into feature diffs. |

### Resources, memory and concurrency (CS-40..48)

Owner rule (2026-12-04). The API runs as several replicas plus the worker, so "only one at a time" and "all or
nothing" must hold across processes, not only across threads.

| ID | Rule |
|---|---|
| CS-40 | **Dispose what you create, on every path.** `using` / `await using` for connections, transactions, readers, streams, `HttpResponseMessage`, `CancellationTokenSource`, timers and `IServiceScope`, so an exception can't leak them. Never dispose what dependency injection gave you. `HttpClient` only through `IHttpClientFactory` or a typed client, never `new HttpClient()` per call. |
| CS-41 | **Stop and unsubscribe what you start.** Event handlers, timers, subscriptions and background loops end with their owner. Dart: dispose controllers and cancel `StreamSubscription`s in `dispose()`; prefer `autoDispose` providers. React: every `useEffect` that starts a timer, listener or request returns a cleanup (clear it, remove it, `AbortController.abort()`). |
| CS-42 | **No unbounded memory; let the garbage collector work.** Caches in singletons or statics have a size limit or a TTL and hold immutable values. Large or unbounded results are streamed or paged (`IAsyncEnumerable`, cursor pagination), not `ToList()`-ed. No `GC.Collect()`; no finalizers (wrap unmanaged handles in `SafeHandle`). On hot paths avoid temporary arrays or strings of 85 KB or more (they land on the large object heap): pool them with `ArrayPool<T>` or stream. Long-lived lambdas and static fields never capture request-scoped objects. |
| CS-43 | **Shared mutable state is immutable or guarded.** Anything a singleton or static holds is safe for concurrent requests: an immutable snapshot swapped atomically (`Volatile.Read`/`Interlocked.Exchange`), a `Concurrent*` collection, or a lock. Request data never lives in a singleton. |
| CS-44 | **A lock is released on every path and held only for what it protects.** `lock` only around synchronous code. Async code uses `SemaphoreSlim.WaitAsync` with `Release()` in a `finally` that runs only after the wait succeeded. Hold it for the shortest span; no network or database call under a lock unless that is its purpose (then with a timeout). Every wait takes a `CancellationToken` or a timeout. |
| CS-45 | **No deadlocks.** Never block on async code (`.Result`, `.Wait()`, `GetAwaiter().GetResult()`). Nested locks are taken in one documented order. Database transactions lock rows in one consistent order (for example the user row first), stay short and make no external calls; retry a deadlock (`40P01`) or serialization failure (`40001`) only when the whole transaction is safe to repeat. |
| CS-46 | **An in-process lock does not reach other processes.** Work that must be exclusive across API replicas and the worker uses the database: `SELECT … FOR UPDATE [SKIP LOCKED]`, a unique constraint or `ON CONFLICT`, an advisory lock (`pg_advisory_xact_lock`), an optimistic `version` check, or a lease with fencing (the job runner). A comment names the mechanism. A per-process cache is fine only when replicas may briefly disagree and the comment says so. |
| CS-47 | **Changes are atomic.** A state change, its outbox event and its audit row commit in one transaction (ARC-04, ARC-05). No check-then-act: replace "read, then write if allowed" with a constraint, an upsert, a conditional `UPDATE … WHERE version = @version`, or a row lock. Work that can't be one transaction is idempotent and resumable, so a crash halfway leaves a state the next run can finish. |
| CS-48 | **Races are tested.** Code with a lock, a shared cache or a race-sensitive write has a test that makes the race happen (unit: two tasks held at a gate; integration: two connections or two hosts) and checks the outcome, including that a failed or cancelled path released its lock. |

---

## 2. C# / .NET

| Item | Convention |
|---|---|
| Types, methods, properties, constants, enums | `PascalCase` (`BranchHours`, `MaxResendCount`) |
| Locals, parameters | `camelCase` (`branchId`, `radiusKm`) |
| Private fields | `_camelCase` (`_clock`); prefer primary-constructor parameters for injected services |
| Interfaces | `I` prefix (`ISearchService`) |
| Async | `…Async` suffix, always pass `CancellationToken ct` as the last parameter |
| Namespaces | File-scoped, matching folder: `namespace ItsNearby.Modules.Provider.Hours;` |

Rules:
- Braces on their own line (Allman) for types and members, `if`/`for` bodies always braced unless a single-line guard `if (x is null) return …;`.
- `var` when the type is obvious from the right-hand side; explicit type otherwise.
- Prefer `record` for DTOs/commands/events, `sealed` classes by default.
- Nullable reference types stay enabled; no `!` (null-forgiving) without a comment explaining why it cannot be null.
- SQL in Dapper uses raw string literals (`"""…"""`) formatted per §5; parameters only, never string-concatenate user input.
- Minimal API endpoints: one `Map…` call per endpoint, handler in a named static method when it exceeds ~10 lines.

```csharp
// Good
public sealed class LiveStatusExpiryJob(IDbConnectionFactory db, IClock clock)
{
    /// <summary>Clears live statuses whose expiry has passed (PROV-06, ARC-04.8).</summary>
    public async Task<int> ExpireDueStatusesAsync(CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        var expiredCount = await connection.ExecuteAsync(
            ExpireDueStatusesSql,
            new { now = clock.UtcNow });

        return expiredCount;
    }
}

// Bad: vague names, magic value, nested logic, no ID
public class Job(IDbConnectionFactory d) { public async Task<int> Run() { var c = await d.OpenAsync(); return await c.ExecuteAsync("UPDATE ... WHERE x < now() - interval '2 hours'"); } }
```

## 3. TypeScript / React (Next.js)

| Item | Convention |
|---|---|
| Components, types, interfaces | `PascalCase` (`ResultCard`, `SearchResponse`) |
| Variables, functions, hooks | `camelCase`; hooks start with `use` (`useSavedLocations`) |
| Constants | `UPPER_SNAKE_CASE` for true module-level constants (`MAX_SUGGESTIONS`) |
| Files | Components `PascalCase.tsx`; everything else `kebab-case.ts`; Next.js route files keep framework names (`page.tsx`, `layout.tsx`) |

Rules:
- `strict` TypeScript; no `any` (use `unknown` + narrowing); no non-null `!` without a reason.
- Named exports except where Next.js requires default (pages, layouts).
- Props typed with a named `type …Props`; destructure in the signature.
- Every user-facing string through `t(locale, "key")`; no inline copy.
- Components ≤ 150 lines; extract subcomponents and hooks.
- Double quotes, semicolons, trailing commas (Prettier defaults).

## 4. Dart / Flutter

| Item | Convention |
|---|---|
| Classes, enums, typedefs, widgets | `UpperCamelCase` (`CustomerHomeScreen`) |
| Variables, functions, parameters, enum values | `lowerCamelCase` (`hasProviderAccess`, `AppMode.customer`) |
| Files, folders | `snake_case.dart` (`customer_home_screen.dart`) |
| Providers (Riverpod) | `…Provider` suffix (`categoriesProvider`) |

Rules:
- Follow `flutter_lints`. Run `dart format --line-length 100 .` (or set `formatter: page_width: 100` in `analysis_options.yaml`).
- `const` constructors wherever possible; trailing commas so the formatter puts each argument on its own line.
- One public widget per file; private helpers prefixed `_`.
- `build` methods ≤ 60 lines; extract widgets instead of helper methods returning widgets.
- No business logic in widgets: it goes in providers/services under `lib/core` or the feature folder.

## 5. SQL (migrations and Dapper queries)

- Keywords **UPPER CASE**, identifiers `snake_case` exactly as `ReqSec/03`.
- One clause per line, 2-space indent for continuation; one column per line when the list exceeds the line limit.
- Always qualify with schema (`taxonomy.categories`), alias tables with meaningful short names (`c` for categories is fine inside one query; `branch b`, not `t1`).
- Explicit column lists: never `SELECT *` in application code.
- Constraint and index names follow DB-00.11 (`ix_`, `ux_`, `ck_`, `gx_`).
- Each migration file begins with a comment naming the `ReqSec/03` section it implements.

```sql
SELECT b.id,
       b.display_name,
       ST_Distance(b.public_point, @origin) AS distance_m
FROM provider.branches b
WHERE b.status = 'PUBLISHED'
  AND ST_DWithin(b.public_point, @origin, @radius_m)
ORDER BY distance_m
LIMIT @limit;
```

## 6. Tests

- Test names describe behaviour: `Method_condition_expected` in C# (`Verify_reused_code_returns_otp_already_used`), sentence style in TS/Dart (`'hides distance for service-area branches'`).
- Arrange / Act / Assert separated by blank lines; one behaviour per test.
- Cite the requirement ID in the test name or a comment when the test proves an acceptance criterion.
- Test data uses realistic Bengaluru values (localities, `+91` numbers in the fake range `+9199999000xx`), never real people's data.

## 7. Review severity for standards violations

| Severity | Examples |
|---|---|
| **BLOCKER** (REJECT: these are defects, not style) | A lock not released on some path, a possible deadlock (blocking on async, inconsistent lock order), exclusivity across replicas resting on an in-process lock, a write that can be left half done or lost (CS-44..47) |
| **MAJOR** (fix before merge) | Misleading names (CS-01), wrong `ReqSec/03` names (CS-08), magic provisional values (CS-12), swallowed exceptions (CS-17), unformatted file / mixed tabs (CS-30, CS-34), `any` / unexplained `!`, a resource not disposed on every path, a missing cleanup, unbounded memory, unguarded shared state (CS-40..43), an untested race (CS-48) |
| **MINOR** (fix before merge unless the diff is urgent) | Abbreviations (CS-02), boolean naming (CS-04), missing units (CS-06), function too long (CS-10), deep nesting (CS-11), missing requirement ID on a rule (CS-21), bare TODO (CS-23) |
| **NIT** (author's choice) | Wording of comments, ordering of members, alias choice in a short query |

Apart from the BLOCKER row, standards issues alone never make a verdict **REJECT** unless they hide a defect or make the change unreviewable (for example, a 600-line function or a formatting-only rewrite of an unrelated file).
