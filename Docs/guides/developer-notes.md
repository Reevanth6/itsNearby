# Developer notes: things to know

A living list of what a developer (or a Claude session) needs to know before working here: environment gotchas,
database caveats, how to check work the way CI does, and the open items each story left behind. Read it before you
start a task; update it before you finish one.

**How to maintain it** (owner rule, 2026-12-04; also in `Skill/developer/SKILL.md`):

- Add an entry in the same commit as the work that taught you it. Every "things to know" you report to the owner
  must also be here.
- Each entry says **what** happens, **why** it matters, and **what to do**, with the story or requirement ID and the
  date.
- Delete an entry once it is resolved (git history keeps it). Move a story's open items out once they are fixed or
  recorded somewhere permanent (a backlog row, a bug, an ADR).
- Follow-ups that are other roles' work belong in the story's backlog row; list them here only while they affect
  how a developer works.

---

## 1. Local environment

**Windows line endings make `dotnet format` flag every file** (2026-12-04)
- `core.autocrlf=true` checks files out with CRLF, while `.editorconfig` requires LF (CS-32). So
  `dotnet format --verify-no-changes` reports `ENDOFLINE` and `WHITESPACE` errors in files you never touched.
- Git stores LF, so commits are fine. To check only your own files, convert them to LF, then verify just those:
  ```bash
  for f in $(git diff --name-only -- '*.cs'); do sed -i 's/\r$//' "$f"; done
  ```
  ```powershell
  dotnet format backend/ItsNearby.slnx --verify-no-changes --include (git diff --name-only -- '*.cs')
  ```
- To stop it for good, on a clean tree (commit or stash first, this discards uncommitted work):
  `git config core.autocrlf input`, then `git rm -r --cached -q . ; git reset --hard`.

**The same happens to `pnpm format:check` in `web/`** (2026-12-04, ST-022)
- Prettier flags every CRLF file. Check only your own files, ignoring line endings; run Prettier through `node`
  with stdin closed (in Git Bash, `pnpm exec prettier` with a `[locale]` path hung until it was killed):
  ```bash
  node node_modules/prettier/bin/prettier.cjs --check --end-of-line auto "src/app/[locale]/page.tsx" < /dev/null
  ```
  `--write` on a file fixes it and writes LF, which Git accepts.

**CI does not check backend formatting** (2026-12-04)
- CI checks Prettier (web, perf) and `dart format` (mobile), but not `dotnet format`. Run the check above before
  every backend commit. Follow-up for **devops**: add a backend format check to CI.
- Even with every file in LF, `dotnet format` still reports `WHITESPACE` in 15 files from ST-010 to ST-017 (found
  2026-12-05, ST-023): it wants line breaks inside some anonymous objects and argument lists (for example
  `RetentionTests.cs`, `SessionService.cs`, `Jobs.cs`, `RefreshCookie.cs`). Fix them in one formatting-only commit
  (`dotnet format backend/ItsNearby.slnx` on LF files, then review the diff) before CI gains the check; until
  then, `--include` your own files as above.

**Windows PowerShell 5.1 reads UTF-8 files as ANSI** (2026-12-04)
- `Get-Content` and `Select-String` without `-Encoding UTF8` show `§` as `Â§` and garble Kannada. The file is fine;
  the display is wrong. Use `-Encoding UTF8` (and `-Encoding utf8` on `Set-Content`/`Out-File`), or Git Bash.

**One working tree per session** (2026-12-04)
- On 2026-12-04 two Claude sessions edited the same ST-020 files in the same working tree at the same time. Neither
  could tell which changes were its own.
- For parallel work use a separate worktree per session:
  `git worktree add ../itsNearby-<story> <branch>`. The discovery loop already does this.

**The pre-commit architect review** (2026-12-04)
- Every commit that touches code runs the architect skill through the Claude CLI (`.githooks/pre-commit`, see
  `Skill/README.md`). It takes about 2 minutes; in an agent session run the commit in the background.
- Docs-only commits (`Docs/`, `ReqSec/`, `Skill/`, `*.md`) skip it. The full report is in `.git/architect-review.md`.
- The review is read-only and does not run tests, so run the coverage gate (§3) yourself before committing.

## 2. Database and migrations

**The migrator remembers file names, not contents** (2026-12-04)
- `platform.schema_migrations` records each file's name only, with no checksum. A migration edited after your local
  database ran it is **not** run again, and nothing warns you.
- Editing a migration is allowed only while it exists on an unmerged branch (ARC-08.4). Once it is on `main` it is
  frozen: changes go into a new numbered file (expand/contract).
- If your local database ran an older version of a file, recreate it. This deletes only the local Postgres data:
  ```bash
  docker compose -f infra/docker-compose.yml rm -sf postgres
  docker volume rm itsnearby_pgdata
  docker compose -f infra/docker-compose.yml up -d
  ```
  The API applies every migration again on its next start in Development.
- Integration tests are not affected: Testcontainers starts a fresh database for every run.
- Follow-up for **devops**, before ST-084 brings the first shared environment: store a checksum per migration and
  fail startup on a mismatch, so "never edit an applied file" is enforced by code.

**Migration 0013 changed on 2026-12-04 (ST-020); it is now on `main` and frozen**
- Commits `e8106cb` and `670901f` named every column CHECK in `taxonomy.category_profiles` and made its three array
  columns one-dimensional. A local database that ran 0013 from commit `4bafc76` keeps the old, unnamed checks.
  Recreate it as above.

**`/health/ready` counts applied migrations** (15 since 0015, ST-023; 0014 is on `main` and frozen since PR #23).
A lower number means the API didn't apply the newest files; check that it found the `migrations` folder
(`Database:MigrationsPath`).

**Migration 0015 seeds the launch catalog** (ST-023, DEC-012; on the `st-023-catalog-seed` branch until merged)
- It is a new file, so an existing local database needs nothing special: the API applies it on its next start.
- While the branch is open, 0015 may still change (the review on 2026-12-05 added the Q7 profile and the deletion
  of the old roots' profiles). If you ran an earlier version of it, recreate the local database as above: the
  migrator records names only, so an applied 0015 is never run again.
- It stages the catalog in temporary tables (`ON COMMIT DROP`) and a `pg_temp` function, so it relies on the
  migrator running each file in one transaction (`SqlMigrator`). Running it by hand in psql needs `-1`
  (single transaction), or the staging tables vanish after their `CREATE`.

## 3. Testing and coverage

**Run what CI runs**
- Full gate, the same as CI: `powershell -NoProfile -ExecutionPolicy Bypass -File backend/scripts/coverage.ps1`.
  It needs Docker running, takes about 3 minutes, builds in Release, and fails below 100 % line or branch coverage.
  Report: `backend/artifacts/coverage/report/index.html`.
- Fast loop for one area: `dotnet test backend/tests/ItsNearby.UnitTests --filter "FullyQualifiedName~Taxonomy"`
  (the same filter works for `ItsNearby.IntegrationTests`).
- Update the coverage figure in the backlog row **after** the last fix; a figure measured before review fixes is
  wrong (it happened on ST-020).

**Database constraint tests** (ST-020)
- A test that tries a bad insert runs inside a transaction that is never committed, so a value the constraint
  wrongly lets in can't leak into later tests. It asserts `SqlState` (`PostgresErrorCodes.CheckViolation`) and the
  constraint name, not just "some `PostgresException`".

**Web end-to-end tests need a production build** (ST-022)
- `pnpm e2e` starts `next start`, so run `pnpm build` first or it tests the previous build. Without the API the
  pages show their "couldn't load" and empty states, which is what the e2e specs expect.

**Mobile category lists are auto-disposed** (ST-022, CS-42)
- `categoriesProvider` is `autoDispose` because every search text is its own key. A test that reads it must keep it
  alive while it loads (`container.listen`), or the provider is dropped before it answers; `readKeptAlive` in
  `test/core/api_client_test.dart` does this. `clustersProvider` is not disposed (two keys per language).
- `FakeHttpAdapter(respond: …)` answers per request (path and query), for tests that navigate between screens.

**Perf runs: a cold first scenario, and one record per commit and day** (ST-023, 2026-12-05)
- `perf/run.sh` measures right after `compose up --build`, with no warm-up. `localities` measured p95 13 ms on
  85c8d18, as the first scenario after the API image was rebuilt, then 9.9 and 9.1 ms on a warm API: most likely
  a cold API (JIT, connection pool), from one sample (b19d607's first scenario measured 8.6 ms). Until a warm-up
  exists: **after an image rebuild, discard the first scenario's first run** and rerun it before committing.
- The warm-up (k6 `setup()` or a few requests per scenario in `run.sh`) must land before ST-021's first perf run
  (ST-021 backlog row). A warm-up changes nothing the gate compares on, so warm runs would otherwise be judged
  against cold baselines; ST-021's gazetteer restarts every series anyway. Start each new series from two or
  three runs per scenario, then confirm the cold-start cause with a cold and a warm run on one build.
- A record is named `<date>_<sha>.json`, so a second run of one scenario on the same commit and day overwrites the
  first, while `TRENDS.md` keeps both rows. A record also doesn't say which runs its verdict was judged against.
  Follow-ups in ST-034: the time in the name; the baseline median and shas in each record.
- Removing a committed record is allowed only by the `perf/README.md` rule (environment at fault, slower than its
  reruns, before the PR merges, its `TRENDS.md` row kept with the reason).

**Race tests**
- Hold the work at a gate (`TaskCompletionSource`) so the race really happens, then assert the outcome, including
  that a failed or cancelled path released its lock (CS-48). `TaxonomyCacheTests` shows the pattern.

## 4. Runtime behaviour that surprises people

**The taxonomy is cached for up to about 10 minutes** (ST-020, DEC-010)
- The API serves categories and clusters from an in-memory snapshot, reloaded after `Taxonomy:CacheSeconds`
  (300 s). Responses also carry `Cache-Control: public, max-age=300`, so the browser keeps them too.
- A category edited straight in the database (seed, psql) can take the TTL plus the max-age to appear. To see it
  at once, restart the API and hard-refresh the browser.
- A failed reload keeps serving the last good snapshot and retries every `Taxonomy:ReloadRetrySeconds` (30 s); the
  only sign is the warning log "Taxonomy reload failed". A fresh API with a broken taxonomy answers 500.
- Localities are queried on every request, but their responses carry the same cache header.
- The web home and category pages add Next's own `revalidate` (300 s) on top, so after a taxonomy edit the web can
  be stale for up to about 15 minutes in the worst case: snapshot TTL + browser/CDN max-age + Next revalidate
  (architect review ST-022).

**Text limits count UTF-16 code units, not characters** (ST-022, DEC-010)
- The API checks `q.Length` (.NET counts UTF-16 code units), and the browser's `maxlength` counts the same.
  Flutter's `LengthLimitingTextInputFormatter` counts characters (grapheme clusters), and a Kannada letter is often
  2–4 code units, so it let through Kannada searches the API refused with 400. Use
  `Utf16LengthLimitingTextInputFormatter` (`mobile/lib/core/`) for any box whose text the API length-checks; it
  never splits a character, keeps the cursor and the keyboard's composing range, and when typing or pasting cuts
  only what was inserted (as the web's `maxlength` does), so a letter that doesn't fit is dropped instead of the
  end of the query.
- That formatter cuts while a keyboard is still composing. Flutter avoids that on iOS
  (`MaxLengthEnforcement.truncateAfterCompositionEnds`); check Kannada and transliteration keyboards on iOS before
  using it there, or make it composition-aware.
- To cut text on the web, use `cutToCodeUnits` (`web/src/lib/text.ts`), not `.slice`: a slice can split a Kannada
  letter from its vowel sign, or a surrogate pair.
- Unicode splits Kannada conjuncts at the virama: "ಕ್ಷ" is two characters, "ಕ್" and "ಷ". Write Kannada test data
  with that in mind (a vowel sign stays with its consonant: "ಕಿ" is one character).

**A value that doesn't bind is a `validation_failed` problem** (ST-022, 03 §4.2)
- `RouteHandlerOptions.ThrowOnBadRequest` is on in every environment and `ProblemExceptionHandler` turns the
  `BadHttpRequestException` into its 4xx (`?shortcuts=yes`, `?parentId=abc`, a malformed body). Before, Production
  answered a bare 400 with no body and Development a 500. The value sent is not logged (it can be personal data).
- A too-large body (413) is `payload_too_large`; every other bad request is `validation_failed` ("A value in the
  request is not valid." for a 400, "The request could not be processed." for a 408 or 411). Production shows that
  fixed detail, Development the exception text. Whether a 413 on a typed JSON body reaches the handler is not yet
  tested end to end (coverage map, 03 §4.2).
- A wrong media type on a JSON endpoint is usually **404, not 415**: routing's own 415 only sets the status and
  loses to the fallback route (accepted trade-off, Program.cs); it never reaches the handler. The handler's
  415 → `unsupported_media_type` arm is reached only when routing matched the endpoint and its body binder then
  refuses the media type.
- 03 §4.2 pairs `validation_failed` with 400 only; a 408 or 411 also answers `validation_failed`, with its own
  status (recorded in ST-086 for the product owner and architect).
- `validation_failed` does not carry `errors[]` yet (03 §4.2): that comes with the FluentValidation pipeline
  (03 §1.4 step 9).
- When OpenTelemetry tracing is added, make sure `BadHttpRequestException` messages are not exported (for example
  by `RecordException`): they quote the value sent. The exception handler middleware writes no diagnostics for an
  exception an `IExceptionHandler` handled (.NET 10 default); keep it that way or set `SuppressDiagnosticsCallback`.

**Categories are reached through their cluster** (ST-022, DEC-011)
- The All-categories screens (web `/{locale}/categories`, Android) start from the clusters. A root category with no
  cluster appears only in a search within categories. Every catalog category has a cluster (ST-023 tests it); keep
  it so when adding categories.
- `GET /v1/categories` with no parameter lists **every** root category of every cluster (263 since ST-023), in
  catalog order. Clients go through `cluster=` instead.
- Choosing a category without sub-categories opens `/{locale}/search?categoryId=…` on the web, which the search
  shell ignores until ST-035; Android shows "Search results are coming soon." The home shortcuts come from
  `taxonomy.clusters.home_shortcut_rank` (migration 0014): change them there, not in code.

**The launch catalog's conventions** (ST-023, DEC-012)
- Ids are `0193b000-0000-7000-8000-<number, 12 digits>`. A number is the 08 §3 section × 1000 + a running number
  (Bharatanatyam is 5002, so `…000000005002`); the five categories 0004 seeded keep 11, 12, 21, 31 and 41. Alias,
  profile, attribute and freshness ids use their own prefixes (see 0015). `LaunchCatalogTests.IdOf` builds them.
- `sort_order` is the catalog position: a root is its cluster's sort order × 1000 + its position, a sub-category its
  parent's × 100 + its position. Search breaks ties by sort order, so a category added later (admin or migration)
  needs a value in that scheme, or it jumps ahead of the catalog (a sub-category numbered 1 beats every root).
  0015 stops on more than 999 roots in a cluster, 99 sub-categories under a parent, or a third level (the encoding
  is built for two; a fourth would overflow `int`). Before API-90.10 lets the admin move or add categories, or a
  third level is needed, change the snapshot to order by cluster, then by position at each level, and make
  `sort_order` a position within the parent again (DEC-012 §4).
- The four old roots (`…0001`–`…0004`) are inactive, not deleted: their ids answer 404. 0015 deletes their 0013
  profile rows.
- Most categories have no profile row of their own: they inherit from their parent, then (restriction only) their
  cluster, then the default (DEC-010 §2). Read the effective profile with `GET /v1/categories/{id}`, not the table.
- Attributes have no display order: the API returns them in key order (`colour, fabric, occasion, origin, weave`).
  The provider forms (Epic 5/6) may want a `position` column. Enum values are codes with no EN/KN labels yet.
- Freshness rows exist only on the 16 grocery product categories (stock) and the 13 class groups (price).
  Sub-categories inherit from their parent (01 §5.4), which the freshness code (CAT-06/07, not built yet) must
  implement; the global rows of 0004 are the fallback.
- Some 08 §5 rules are not profile fields and must be enforced where the feature is built: the "Not a government
  office" label (Q13), rejecting outcome claims (Q10), pre-moderating spa photos (Q8), R0 agencies only for care
  and domestic help and home tutors (Q6), "Licence verified" for pre-schools and day care (Q7, which are not
  restricted, even in the restricted care cluster), and keeping lawyers out of the
  coverage bonus and "Nearby" highlights (Q4).
- The API matches on `category_aliases.alias`, normalised when the snapshot loads. `normalized_alias` is only
  `lower(alias)` here, and `weight` and `locale` are unused (the search-relevance review of `TextMatch`, ST-020).

**Web builds need `NEXT_PUBLIC_API_BASE_URL`** (ST-013)
- Without it the browser calls `http://localhost:5080`. Every build outside local development must set it (ST-084).

## 5. Open items by story

Remove a story's section once its items are done.

### ST-022 home shortcuts and All categories (PR #23 merged 2026-12-05, IN_TEST)

- API-90.10 (admin edits shortcuts): `ux_clusters_home_shortcut_rank` is not deferrable, so a reorder clears the
  ranks and sets them again in one transaction (a swap fails with 23505 otherwise), checks `clusters.version`
  (`If-Match`), writes the audit entry in the same transaction (ARC-05) and drops the local snapshot (DEC-010 §4).
- ux-localization to review the new EN/KN copy (web `categories.*`, `home.allCategories`; Android
  `allCategories`, `searchCategories`, `categoriesMatching`, `noCategoryMatch`, `resultsComingSoon`); the Kannada
  joins the native-speaker review before launch (NFR-11).
- Product owner to confirm the DEC-010 amendment (the `q` limit is 1–60 UTF-16 code units, not characters).
- An `ApiTests/PipelineTests` case for a real 413 (a small `MaxRequestBodySize`, a typed-body endpoint and an
  optional-body one), and one for the body binder's 415 (a JSON `POST` without a usable `Content-Type`): until
  then the coverage map marks them PARTIAL with a manual check.
- iOS, before the first build: `category_search_field.dart` uses the formatter on every platform, and it cuts
  mid-composition. Make it composition-aware on iOS (skip the cut while `newValue.composing` is a non-empty range,
  and cut on submit so nothing over 60 code units reaches the API) or choose the formatter per platform;
  ux-localization to test Kannada and transliteration keyboards.
- `validation_failed` problems with `errors[]` (FluentValidation pipeline, 03 §1.4 step 9), and devops /
  security-privacy to keep `BadHttpRequestException` messages out of traces when OpenTelemetry arrives.

### ST-023 launch catalog (branch `st-023-catalog-seed`, PR #24, IN_PROGRESS)

- The Kannada names and aliases are drafts: a native speaker reviews them before launch (NFR-11, DEC-010 §1).
- Product owner to confirm DEC-012: the category / sub-category split, the merged items, how each 08 §5 rule
  became a profile, and in particular Q7 (pre-schools and day care not restricted), eyewear in the restricted
  health cluster with no stock tracking, pharmacy with no stock tracking although OTC sales are allowed, and
  insurance agents taking the 3.16 cluster's restriction.
- search-relevance to review the 1,000-odd curated aliases, above all the ambiguous single words ("nursery" is
  both plant nurseries and pre-schools; plant nurseries come first by sort order), and whether pre-schools want a
  Kannada alias such as ನರ್ಸರಿ ಶಾಲೆ.
- Product owner, with security-privacy for child safety: is an individual running a home crèche a "centre" (Q7,
  listed at R0) or an individual carer (Q6, from R1 with ID checks)? Day care is not restricted, so the future
  listing gate would not hold such a person back at R0, while the 3.21 note says "R0: registered agencies only".
- devops (ST-084): `SqlMigrator` takes no advisory lock. Two API replicas starting on an unmigrated database both
  run the same file, and the second fails on `schema_migrations`. Run migrations as one deploy step, or take
  `pg_advisory_xact_lock` in the migrator (CS-46).
- No category has an icon (`icon_key` is NULL everywhere; there are no icon assets yet).
- Optional nits from the last perf-harness review (14efb00), not done: rename `kindOrder` in
  `perf/lib/run-record.mjs` to `compareKindsByCodeUnit` (CS-05); name its test for the behaviour ("lists the kinds
  in code-unit order, whatever k6's order or the host's collation"); and trap `Intl.Collator` there too, since for
  `[a-z_]` kinds code-unit and root-collation order agree.
- Test helpers still overlap: `AuthTestHost.ReadJsonAsync` and `ApiDatabaseTests.ReadJsonAsync` read a body as
  JSON, and `AuthTestHost.ErrorCodeOf` repeats `JsonResponses.CodeOfAsync` (without the `Async` suffix, CS-05).
  Fold them into `JsonResponses` when those tests are next touched.
- Client test fixtures still model the old roots ("Home services" as a root category):
  `web/src/app/[locale]/categories/page.test.tsx`, `web/src/lib/api.test.ts`,
  `mobile/test/features/category_browsing_test.dart`. They mock the API, so they pass; update them when those
  files are next touched.
- `GET /v1/categories` with no parameter returns all 263 roots unpaged (48 KB). No client calls it (they use
  `cluster=`), but a cursor or a limit is needed before one does.
- The perf gate now compares runs only when every dataset table is in the same size band, so ST-021's gazetteer
  (a bigger `localities` table) starts new series for every scenario.
- devops: a metric for the snapshot's load duration. Measured on 85c8d18 (local, 2026-12-05): the first category
  request after an API restart takes 354–415 ms with the pipeline already warm (about 13 ms after that); the SQL
  is 10–19 ms in psql, the rest is first-call JIT, Npgsql type loading and Dapper's mappers. A TTL reload costs the
  request that triggers it 58–82 ms (the load batch 10–20 ms); the others get the previous snapshot. So the cost
  falls on the first request of each new replica: a warm-up call before it takes traffic would hide it.
- devops: the API logs every SQL command at Information (`Npgsql.Command[2001]`, "Command execution completed"),
  since `Logging:LogLevel:Default` is Information and nothing quiets Npgsql. That is one log line per query in
  production and during perf runs. Set `"Npgsql": "Warning"` in `appsettings.json` (and re-baseline perf), or keep
  it deliberately for slow-query diagnosis. Pre-existing since ST-003, found while measuring ST-023.

### ST-020 taxonomy APIs (PR #21 merged 2026-12-04, IN_TEST)

- Optional nits from the third architect review (2026-12-04), not yet done:
  - tests that a NULL element is refused in `allowed_location_types` and `allowed_price_types` (today it relies on
    `<@` treating NULL as matching nothing);
  - the comment "a reload timeout, say" in `TaxonomyCache.cs` and `TaxonomyCacheTests.cs` names something the
    module doesn't have; say "a cancellation from inside the load, not from the caller's token".
- Other roles' follow-ups are in the ST-020 backlog row: devops reload metrics and alert, the search-relevance
  review of `TextMatch`, a `Taxonomy.Contracts` read interface before the first module needs effective profiles,
  API-90.10 write validation, ST-084 Cloudflare rules, ST-021 locality search. (The ST-023 perf baseline is
  recorded: see the ST-023 backlog row.)
