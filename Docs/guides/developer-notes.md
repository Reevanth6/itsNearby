# Developer notes: things to know

A living list of what a developer (or a Claude session) needs to know before working here: environment gotchas,
database caveats, how to check work the way CI does, and the open items each story left behind. Before you
start a task, read the entries for the areas and the story you touch (`Skill/developer/SKILL.md`, step 4 of
"Before writing code"); update it before you finish one.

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

**A fake adapter runs in Development, or where the host says so; no settings file names a database for every
environment** (security scan, 2026-12-26)
- `AdapterRegistration.EnsureFakeAllowed` refuses a `Fake` provider outside Development unless
  `Adapters:AllowFakes` is `true`, and in Production whatever it says. A host named "Staging" or "Prod" that
  forgot a provider used to start with the fake scanner and in-memory storage. The test hosts (`ApiFactory`,
  `DatabaseApiFactory`) set the flag; a test that builds its own services in "Staging" sets it too.
- A deployed test environment that really wants fakes sets `Adapters__AllowFakes=true` itself (ST-084). Don't put
  the flag in `appsettings.json`.
- `ConnectionStrings:Postgres` is only in each host's `appsettings.Development.json` now. Run a host locally with
  `ASPNETCORE_ENVIRONMENT=Development` (API, from `launchSettings.json`) or `DOTNET_ENVIRONMENT=Development`
  (worker); anywhere else, a host without its connection string stops at start. The compose file and the test
  hosts always set their own.

**The local stack listens on this machine only** (security scan, 2026-12-26)
- Every port in `infra/docker-compose.yml` is published on `127.0.0.1`: the file's passwords are public, and its API
  serves `/dev/otp-inbox`. `RepositorySafetyTests` fails when a port is published without it.
- The Android emulator still reaches the API at `10.0.2.2:5080`, which is this machine's loopback. A real phone on
  the Wi-Fi no longer does: run `adb reverse tcp:5080 tcp:5080` (and `tcp:9000` for uploads) and use `localhost`.
- A new secret file belongs in `.gitignore` before it is created: `.env.*` (but not `.env.example`), `*.tfvars`,
  keys and keystores, the two Firebase files and `*.mmdb` are ignored, and the same test lists them.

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
  `--include` paths that match no file make the check pass without checking anything (ST-053 f0, 2026-12-20:
  `../backend/...` from inside `backend/`). From `backend/`, give paths relative to it (`src/...`), and confirm
  the check can fail by breaking one file's spacing once.
- To stop it for good, on a clean tree (commit or stash first, this discards uncommitted work):
  `git config core.autocrlf input`, then `git rm -r --cached -q . ; git reset --hard`.

**The same happens to `pnpm format:check` in `web/`** (2026-12-04, ST-022)
- Prettier flags every CRLF file. Check only your own files, ignoring line endings; run Prettier through `node`
  with stdin closed (in Git Bash, `pnpm exec prettier` with a `[locale]` path hung until it was killed):
  ```bash
  node node_modules/prettier/bin/prettier.cjs --check --end-of-line auto "src/app/[locale]/page.tsx" < /dev/null
  ```
  `--write` on a file fixes it and writes LF, which Git accepts.

**The build and CI check C# usings and formatting** (2026-12-16, ST-089)
- An unused `using` fails the build (IDE0005 at warning, `EnforceCodeStyleInBuild`, warnings as errors). IDE0005
  needs the documentation file, so `GenerateDocumentationFile` is on, with CS1591 (no doc comment) off; a broken doc
  comment (a `cref` or `paramref` to nothing, a missing `param`) is now an error.
- CI's backend job runs `dotnet format ItsNearby.slnx --verify-no-changes`. Fix with `dotnet format ItsNearby.slnx`
  on LF files (see the CRLF note above), then review the diff. Members of an object initializer or anonymous type
  may share a line (`.editorconfig`).
- Web: ESLint's `import/order` sorts imports (built-in, packages, `@/`, then relative); `pnpm lint --fix` applies
  it. Dart: `directives_ordering` in `analysis_options.yaml`.
- A change to `.editorconfig` now runs every CI job (`.github/scripts/ci-paths.sh`).
- Perf's run records are out of the Prettier check (root `.prettierignore`: `perf/history/`,
  `perf/relevance/history/`, for CI and for editors that format on save): `JSON.stringify` spreads a short array
  over several lines where Prettier would join it, and a record is never reformatted by hand. CI's perf format
  check failed on the first relevance record until then (ST-034, 2026-12-09).

**A new security advisory stops every fresh restore** (2026-12-10, ST-034)
- NuGet checks each package against the published advisories while it restores, and our warnings are errors. So when
  an advisory comes out, unchanged code stops building with `NU1903` wherever packages are restored afresh: Docker
  images, `dotnet restore --force` and CI. A laptop whose restore is up to date still builds, and CI may notice later
  (on 2026-12-10 it still passed when a restore here failed).
- Find the package: `dotnet list ItsNearby.slnx package --vulnerable --include-transitive`, in `backend/`.
- Fix it, don't suppress the warning: raise the version in `Directory.Packages.props`. If only another package asks
  for it, add a line there with the fixed version, the advisory and when the line can go. Versions in that file hold
  for those packages too (`CentralPackageTransitivePinningEnabled`).
- On 2026-12-10 it was `Microsoft.Bcl.Cryptography`, which comes with JwtBearer (GHSA-jhxf-6qff-p2jg). That advisory
  also covers the .NET 10 runtime before 10.0.16. An image built on a base image you already have can keep the old
  runtime: build with `docker build --pull` (ST-084: do so for every image that is deployed).
- Follow-up for **devops**: Dependabot only watches the GitHub Actions. Let it watch our packages too, so that a fix
  arrives as a PR.

**The React that Next.js brings carries a fix of React's own** (BUG-071, 2026-12-31)
- Our pages don't run on `react-dom` of `web/package.json` but on the copy inside Next.js, for 15.5 a React of August 2025. It lost its place
  in the server's page when a part of the page's data came late, and drew the page again (error #418). `web/patches/next@15.5.31.patch`
  lays React's repair (facebook/react#35494) over that copy; `pnpm install` does it.
- **Delete the patch once Next.js brings a React with that repair,** as 16.5.3 does: the folder `web/patches/` and the entry in
  `pnpm.patchedDependencies`. `next-react.test.ts` tells: take the entry out, install and run it; when it passes, the patch can go.
- **Dependabot opens no PR for Next.js while the patch is there** (seen 2027-01-01): its run on `main` ends in an error, and a grouped PR
  leaves Next.js out. Look at Next.js's releases by hand, at the latest before each release of ours.
- **An update of Next.js by hand stops at `ERR_PNPM_PATCH_NOT_APPLIED`** until the patch is out. When the test fails without the patch, as it did
  for 15.5.31, make it again with `pnpm patch next@<version>` and `pnpm patch-commit`, with the same lines, and delete the old one. From
  15.5.29 to 15.5.31 the patch stayed the same, byte for byte.
- What installs the web's packages elsewhere needs `web/patches/` beside `package.json` before `pnpm install`: the image of ST-084.
- Only the ordinary copy is patched. Next.js takes `react-dom-experimental` once one of its experimental React features is switched on.
- To see such a fault, put a relay before the site that sends the page's data in pieces, 60 to 150 ms apart: 93 of 240 loads had it so, and none
  of 600 without the relay on a calm laptop. Load `/en/categories?cluster=HOME_SERVICES` again and again in one
  tab: with a new browser window for each load, 240 loads of four other pages, the home among them, showed nothing (2027-01-01).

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

**The Android app on this Windows machine** (2026-12-28)
- Android Studio, the SDK (`%LOCALAPPDATA%\Android\Sdk`) and the emulator `Medium_Phone_API_37.0` are installed.
- Build with `flutter build apk -P kotlin.incremental=false` (the same for `flutter run`). The project is on D: and the pub
  cache on C:, and Kotlin's incremental cache fails across drives: "this and base files have different roots".
- Flutter 3.50.1 can't install an NDK here: its `ndk;<version>` isn't understood by command-line tools 24. Install it
  by hand: `sdkmanager --install "ndk/<version>"`.
- The emulator's GPS gives no fix. Feed one: `adb shell appops set com.android.shell android:mock_location allow`, then
  `adb shell cmd location providers` with `add-test-provider`, `set-test-provider-enabled` and
  `set-test-provider-location` for `fused`, `network` and `gps`. Its camera never finishes a shot.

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
- Also for **devops**, before ST-084: an `ALTER TABLE` that waits for a long transaction makes every later request on
  that table wait behind it (architect, BUG-014, 2026-12-10). `SqlMigrator` now ends that wait after 30 s
  (`LockWait`, ST-034), and the file is applied by the next run. Still open: the deploy step that runs it again, and a
  shorter wait than the API's 5 s statement limit, at least for a table on every request's path such as
  `identity.sessions` (`SET LOCAL lock_timeout` in the file).

**Npgsql 10 reads `time` as `TimeOnly` and `date` as `DateOnly`; Dapper can't send a `DateOnly`** (ST-040, 2026-12-12)
- A `time` of `24:00` (a day open all day, 01 §4.6) doesn't fit `TimeOnly`, and a Dapper row typed `TimeSpan` or
  `DateTime` fails to read ("Unable to cast", "Object must implement IConvertible"). Read hours as
  `opens_at::interval` into `TimeSpan`, and `date` columns into `DateOnly` (`ProfileStore`, `ProfileRows`).
- A `DateOnly` parameter fails with "cannot be used as a parameter value". Send a `DateTime` and cast it in SQL
  (`@firstDate::date`, `ProfileStore.DayStart`).

**Migration 0013 changed on 2026-12-04 (ST-020); it is now on `main` and frozen**
- Commits `e8106cb` and `670901f` named every column CHECK in `taxonomy.category_profiles` and made its three array
  columns one-dimensional. A local database that ran 0013 from commit `4bafc76` keeps the old, unnamed checks.
  Recreate it as above.

**`/health/ready` counts applied migrations** (17 since 0017, ST-030).
A lower number means the API didn't apply the newest files; check that it found the `migrations` folder
(`Database:MigrationsPath`).

**Migration 0015 seeds the launch catalog** (ST-023, DEC-012; on `main` and frozen since PR #24, 2026-12-05)
- A database that never ran it needs nothing special: the API applies it on its next start. Catalog changes now
  go in a new migration.
- A local database that ran 0015 from the branch before its review fixes (before commit `add6562`) lacks the Q7
  profile and still has the old roots' 0013 profiles. Recreate it as above: the migrator records names only, so
  an applied 0015 is never run again.
- It stages the catalog in temporary tables (`ON COMMIT DROP`) and a `pg_temp` function, so it relies on the
  migrator running each file in one transaction (`SqlMigrator`). Running it by hand in psql needs `-1`
  (single transaction), or the staging tables vanish after their `CREATE`.

**Migration 0016 builds the Bengaluru gazetteer** (ST-021, DEC-014)
- It adds `kind`, `area_id` and `source_ref` to `taxonomy.localities`, the `BLR` service region, and 1,625 OSM
  localities (1,632 with 0004's), staged in temporary tables like 0015, so the same single-transaction rule
  applies. It takes about 1 s.
- Merged (ST-021), so frozen like the others. A local database that ran a pre-merge 0016 must be recreated as
  above.
- The file's header says how the OSM extract was made (Overpass, the region's bounding box, the kept tags). To
  refresh the data later, don't edit 0016: write a new migration that matches rows on `source_ref`, so ids and
  the curated rows (priorities, aliases, the 0004 ids) stay.
- The touch trigger on `taxonomy.localities` is created last, so every seeded row is at `version` 1; a later
  migration that updates localities bumps their versions (correct, but expect it in tests).

**Migration 0017 creates the search read model** (ST-030, DEC-018)
- `search.search_documents` (03 §3.13 and the 07 §3.8 delta in one `CREATE TABLE`, `fillfactor` 90, not
  partitioned: DEC-017), `search.search_index_state`, the function `search.normalize_search_text` and Taxonomy's
  view `taxonomy.v_public_category_terms`. Merged (PR #28, 2026-12-08), so frozen; a local database that ran a
  pre-merge 0017 must be recreated (as above).
- Beyond 03 (for ST-086 to write into 03 §3.13/§3.15): named CHECKs on the enum columns,
  `ck_sd_service_area_has_no_point` (LOC-05.1: a SERVICE_AREA_ONLY document never has a point), the normaliser
  function and the view.
- `ix_sd_categories_cells` (`ix_sd_categories` until migration 0025, DEC-024) is not partial: a category reindex
  also finds unsearchable documents, reading the index's first column. No index on `branch_id`
  or `business_id` yet. ST-051's BRANCH source needs neither: a BRANCH document's id is its branch's, and
  `ProviderVerified`'s branches come from `provider.v_public_branches`. ST-060 (a branch's update rewrites its
  offers' documents) and the stories that consume `ReviewPublished` and `BusinessManagementChanged` add them with
  their queries.

**Migrations 0025 and 0026 tune search for 5 lakh documents** (ST-034, DEC-024; on `main` and frozen since PR #33,
2026-12-10)
- 0025 adds the generated column `location_cells`, swaps the text, trigram and category GIN indexes for two-column
  ones with it and drops `gx_sd_coverage`; 0026 adds `search.reach_box`, a point index per kind and three partial
  filter indexes. On 5 lakh documents 0025 takes 128 s (83 s rewriting the table, 42 s building indexes), all under an
  exclusive lock that stops search and the indexer; 0026 takes 11 s (`CREATE INDEX` blocks writes, not reads).
- That is acceptable only before launch. After launch (ST-084 on), replacing an index takes two releases: create the new
  one `CONCURRENTLY` in one, drop the old one in the next, so the previous release's SQL keeps its indexes during a
  rolling deploy (ARC-08.4). `CREATE INDEX CONCURRENTLY` can't run inside a transaction and `SqlMigrator` runs each file
  in one, so the migrator first needs a kind of file it runs outside a transaction (devops, before ST-084). Such a file
  needs its lock wait set for the session and reset afterwards: the migrator's `set_config(…, true)` does nothing
  outside a transaction. A column like `location_cells` then goes in as a plain column backfilled in batches, not a
  stored generated column that rewrites the table in one statement.
- `search.reach_box` calls `_ST_Expand`, a private PostGIS function (there is no public one for geography; PostGIS's
  own `ST_DWithin` uses it). Before any PostGIS upgrade, check that it still exists and run
  `SearchLocationCellTests.Every_point_within_a_radius_is_in_its_reach_box` on the new version: the function's body
  depends on it, so the upgrade itself can fail.
- An index whose predicate names a column makes every change of that column a non-HOT update, whatever the index's
  own columns are. Don't put `stock_status`, `stock_confirmed_at` or the other freshness columns in an index of
  `search_documents`, key or predicate (07 SD-7). 0026 first had such an in-stock index: 20,000 stock changes took
  3.5 s and 53 MB of WAL with it, 0.3 s and 2 MB without. HOT also needs room on the row's page: `fillfactor` 90
  leaves 819 bytes and a document takes 800-900, so about one change a page until it is pruned (3,076 of 5,000 stock
  changes in one transaction stayed HOT). ST-060 should check the fillfactor against its real update rate.
- A local database that ran 0026 before its last change (2026-12-09, before the merge) must be recreated as above, or
  fixed by hand: `DROP INDEX IF EXISTS search.ix_sd_in_stock`, then the file's two `gx_sd_*_point` indexes.

**Migration 0027 keeps fewer statistics of the search titles** (ST-034, DEC-025)
- The planner works out a word similarity for every value it keeps of `search_documents.trigram_text`. With a statistics
  target of 10 instead of the default 100, planning takes 4.3 ms a search statement instead of 6.9 on 5 lakh documents
  (5 or 1 save no more). Neither searches nor writes wait for the migration.
- The estimate of how many titles resemble a word gets coarser for it: 11 histogram values have about a tenth of the
  weight, and the rest is Postgres's default of 1 %. A rare or misspelt word looks commoner than it is: about 4,450 of
  5 lakh titles, where it was 50. No plan of the perf mix changed, but the perf documents have only about 360 different
  titles. **Check the plans of rare and misspelt words once there are real titles (ST-084).** If one goes wrong over
  this estimate, raise the target and measure the planning again.

**Give a hot statement values, not functions of its parameters** (ST-034, DEC-025)
- Postgres runs an immutable function of constants while it plans the statement, every time. The body of an SQL function
  it can't inline is planned again each time too: `search.ring_cells` took 2 ms of each search statement's planning. A
  PL/pgSQL function keeps its plans only until Npgsql's pool resets the connection: it sends `DISCARD ALL` before each
  use, which drops them, so the first call took 1.3 ms and later ones 0.3. Worked out in the API and sent as a value it
  takes 0.02 ms. `search.reach_box` (0.2 ms, only in a query of only a place) stays SQL: its value has no simple form.

**Migration 0028 stores when a session signed in** (BUG-014, 2026-12-10)
- The 90-day limit (ID-X1) was counted from the oldest row of a session's family, which the hourly purge deletes after
  about 60 days, so it was never reached. Don't count a limit from rows that a purge deletes: store what it needs on
  a row that stays.
- `identity.sessions.family_started_at` is nullable for one release (ARC-08.4). Once no replica runs an older release
  (after ST-084's first deployment), a migration can fill the empty ones and make it `NOT NULL`. Fill them with the
  family's `min(coalesce(family_started_at, created_at))`, as `SessionService` reads it. A row's own `created_at` is
  wrong: an older release may have added that row to a family that signed in earlier, and its 90 days would start
  again. `SessionService` can then read the session's own row; today every refresh reads all rows of the family.

**Migration 0029 checks the phone of a sign-in code** (BUG-015, 2026-12-10)
- `ck_otp_phone_e164` is `NOT VALID`: it checks a row when it is written or changed, but not the rows already there. The
  purge deletes those within about a day, so a later migration can run `VALIDATE CONSTRAINT ck_otp_phone_e164`.
- It is a file of its own because `ALTER TABLE` keeps its lock until the file's transaction ends. Signing in uses
  `otp_challenges` and then `sessions`, a step-up the other way round. The first version changed both tables in one
  file, and a sign-in running at the same moment failed with `deadlock detected`. Once there is live traffic (ST-084),
  change one table in use per migration file.

## 3. Testing and coverage

**The workflow pages have pictures to keep true** (owner, 2026-12-27)
- `Docs/testing/workflows/` shows every workflow step by step with a picture of each screen. A change to a workflow, a
  screen or its words changes a script's step, its pictures and its line of text there, in the same PR (Definition of
  Done). `Docs/testing/workflows/tools/README.md` says how; `build-pages.mjs --check` fails when they disagree.
- The scripts create accounts, suspend a business and delete an account. Run them only on their own stack
  (`tools/stack/compose.yml`: database on 55432, storage on 9100, API on 5190, web on 3210), never on the shared one.
- Journey 06 needs the QR standee, so start the site with `WEB_QR_STANDEE=on` and `WEB_SITE_URL`: without either it stops at part 6.
  `--from=6` goes on from there.
- When another session's walkthrough holds the ports, run a second one beside it: copies of `stack/compose.yml`, `env.sh` and
  `cors.xml` with another project name and other ports, `WALK_SITE` and `WALK_API` for the scripts, and
  `--dart-define=WALK_API=…` for the app (2026-12-28).
- A guest's page is kept for 5 minutes (DEC-041): a script that changes a shop and then pictures it as a guest waits,
  or signs in. Staff codes: one use a code, one code every 30 seconds, and the staff session ends after 30 idle minutes.

**The clients are tested with answers the API really gives** (BUG-047, BUG-066, 2026-12-28)
- `backend/tests/fixtures/public-branch-answers.json` holds what `GET /v1/branches/{id}` answers a guest for three seeded
  shops. `RecordedBranchAnswerTests` compares it with the API; the app's `recorded_branch_test.dart` and the web's
  `recorded-branch.test.ts` read it. Never write it by hand: when the answer changes, the backend test prints the new one, which
  takes the old one's place in the file. Its times don't move, as the test's clock stands still (`ProfileSeed.Now`). It records
  the seed's made-up shops, as a guest reads them, and never a real one.
- The same two client tests hold the clients' own made-up shop (`branchAnswer`, `storefront`) to the recording's fields and words.
- A phone keeps an old version of the app for months, so a status word the app doesn't know is reported and never takes the page
  away (`_knownWord` in `public_branch_reader.dart`). `locationType` stays strict: what may be shown of an address rests on it (LOC-05).
- A widget test draws no icon and misses none: `icon_font_test.dart` reads the bundle's `FontManifest.json` (BUG-048).

**Both sides of a branch must be hit in one test project** (ST-040, 2026-12-13). `coverage.ps1` merges each
project's Cobertura with ReportGenerator, and coverlet's Cobertura says only what share of a line's branches ran, not
which: the merge keeps the best share, so a `?? throw` whose null side a unit test hits and whose other side an
integration test hits stays at 1 of 2. Put the test of the rare side in the project that runs the common one (a
test without a database can sit in `IntegrationTests`, as `BranchAvailabilityTransactionTests` does).

**A disposed test host must leave memory** (BUG-018, 2026-12-18)
- ASP.NET Core never disposes the rate limiters in a host's pipeline: the API's `GlobalLimiter` (`Program.cs`) and
  the rate-limiting middleware's own limiter for endpoint policies. Each runs a timer, and the timer holds the host:
  its pipeline, its services and its copy of the search vocabulary, about 20 MB. Until BUG-018 every test's API
  host stayed in memory, and a full integration run's test process reached about 18 GB. On a 32 GB laptop with
  Docker's VM holding about 15 GB, that left under 1 GB free and the machine paging. Such runs took 49 minutes to
  1 h 43 min (about 16 minutes on CI), and one had four sign-in tests time out after 2 to 4 minutes.
- `ApiFactory` and `DatabaseApiFactory` register `RateLimiterDisposal` (`ItsNearby.ApiTests`, linked into
  IntegrationTests), which finds the pipeline's limiters and disposes them with the host's services. A new
  `WebApplicationFactory` registers it too. `ApiHostReleaseTests`, in both projects, fail when a disposed host
  stays in memory, for this or any other reason, and when `RateLimiterDisposal` found no limiter (its
  `DisposedLimiterCount`). It does not throw from `DisposeAsync`: at the end of a failing test's `await using`,
  that exception would replace the test's own failure.
- In production a process has one host, so the limiters end with the process; nothing to change there.
- A timeout in a long run that passes alone: read the test process's memory before calling it a flake (Task
  Manager, or `dotnet-counters monitor -n testhost`; `dotnet tool install --tool-path <folder> dotnet-counters`).
  With the fix, 74 sign-in tests kept the process between about 100 and 255 MB, where it grew steadily to
  1.46 GB without it.
- **Open (architect review of the merge of #138 into ST-051 slice 4b, 2026-12-18):** `RateLimiterDisposal.DisposeAsync`
  throws when it finds no limiter, from inside the service provider's disposal. A throwing dispose stops the
  provider there, so the singletons after it (Npgsql data sources, file watchers, logging) are never disposed, and
  every test's teardown fails far from the cause (MINOR, CS-40). Record the case instead (a static count, or a log)
  and have `ApiHostReleaseTests` assert on it. NIT: name the ASP.NET Core version the walk was checked against in
  its message. Follow-ups: a small shared test-support project instead of linking ApiTests files into
  IntegrationTests; the guard checks only `factory.Services`, not other parts of a host.

**Run what CI runs**
- Full gate, the same as CI: `powershell -NoProfile -ExecutionPolicy Bypass -File backend/scripts/coverage.ps1`.
  It needs Docker running, builds and tests **Release**, and fails below 100 % line or branch
  coverage. `-NoBuild` after a plain `dotnet build` (Debug) silently tests the last Release build, old code and all
  (the test counts don't change); to reuse a Debug build pass `-Configuration Debug -NoBuild` (ST-030).
  Report: `backend/artifacts/coverage/report/index.html`.
- Don't edit `.cs` files while the gate runs: each test project builds in turn, so projects run different line
  layouts of the same file and the merged report shows covered lines as missed (ST-031 lost a 9-minute run to a
  comment rewrap). Rerun on a settled tree. The full gate took 9 minutes then, with 453 integration tests, and 19 and
  26 minutes on a busy laptop on 2026-12-10, with 597. With 2,276 it takes about 2 hours here (25 minutes on GitHub), and a
  project says nothing until it ends: a silent hour isn't a hang. A background command ends at 2 hours at most, so run the
  integration tests in three parts by the first letter of the class, with one results folder, and merge the reports after the
  last (2026-12-29: two whole runs were cut off).
- An `await using` followed by a `return`, both inside a `try` block, leaves the block's closing brace uncovered
  whatever the tests do: coverage expects a step there that only a path without a `return` would take. Move that part
  into its own method, as `CandidateFinder.FindWithinLimitsAsync` does (ST-034, 2026-12-10: 4,934 of 4,935 lines).
- A pull request that conflicts with `main` gets no CI run at all: no check appears, and nothing says why. Its
  `mergeable_state` is then `dirty` (`gh api repos/<owner>/<repo>/pulls/<number> --jq .mergeable_state`). Merge `main`
  and push. Other sessions merge into `main` several times a day, so fetch it just before pushing (ST-034, 2026-12-10:
  PR #39 had no checks until then).
- Fast loop for one area: `dotnet test backend/tests/ItsNearby.UnitTests --filter "FullyQualifiedName~Taxonomy"`
  (the same filter works for `ItsNearby.IntegrationTests`).
- A filter matches the whole name, and every test's name starts with `ItsNearby.`: `FullyQualifiedName~Nearby` runs the
  whole suite, over two hours for the integration tests. Name the class (`~HomeApiTests`). *(2027-01-02)*
- Proving a test fails without a line? Toggle the line in place (an edit, or `sed -i`). MSBuild compares
  timestamps, so restoring the file with `mv` from a copy made earlier leaves the previous build in place and the
  next run tests the old code (ST-032). If in doubt, `touch` the file.
- A loop that races something on pool threads (`Task.Run` + `while`) must `await Task.Yield()` each round when its
  call completes synchronously. Otherwise each loop holds a pool thread for the whole test, so timers and the
  continuations of the tests xUnit runs beside it wait for one (the yield frees the thread, not the CPU): in ST-032's
  first CI run, `IpGeolocationTests`' four lookup loops pushed a warm-up test's 1 s retry past its 10 s timeout.
  Locally, with coverage on, it went from 1 s to 4 s, and the racing test itself from about 0.2 s to 2–6 s, because
  its own waiter couldn't run. If timing tests turn flaky again (a private repo's runners may have 2 vCPU), give the
  racing test its own `DisableParallelization` collection rather than raising timeouts (devops).
- **Integration tests leave outbox events pending** (every API test that writes one; nothing dispatches them). A test
  that runs `OutboxDispatcher.DispatchBatchAsync` once must clear them first, as `OutboxDispatcherTests` now does
  in its setup (all integration tests share one collection, so they run one at a time): the batch takes the 100
  oldest, and on CI after ST-060 slice 2 merged main the test's own event fell outside it (2026-12-19).
- **Seen flaky on CI (2026-12-12, PR #65, passed on re-run):**
  `CandidateFinderTests.A_count_that_goes_on_after_it_was_abandoned_ends_with_the_search_refused`. It expects a
  read limit of 100 ms to refuse the search before a count held for 300 ms ends, but got the 50 km ring. On a busy
  runner the fallback read can apparently finish inside the limit. It passed in the same PR's earlier run and
  locally. If it fails again, look at what the test assumes about timing before re-running (BUG candidate; ST-034).
- **Seen flaky locally (2026-12-27, once, in a full unit run on a busy laptop):**
  `CandidateFinderTests.Wider_rings_are_counted_together_and_one_of_them_is_read(5, 30, 50)`. It passed three times
  alone and in the next full run; the cause isn't known.
- **The web's whole suite can time out on a busy laptop (2026-12-27).** With another session's tests running, 3 and then
  2 of 4,904 tests failed, not the same ones; the second run's log says "Test timed out in 5000ms" for both
  (`CatalogPage.rental.test.tsx` was in each run). All pass alone. Read the reason in the log before looking for a bug.
- **Seen flaky locally (2026-12-17, ST-051 slice 4a's coverage run, passed alone and in the next full run):**
  `AuthSessionTests.A_refresh_by_the_previous_release_does_not_move_the_cap` (BUG-014). The failure message was
  lost: `coverage.ps1` stops at the first line a test writes to stderr when its output is redirected with `*>`, so
  run it without a redirect. If it fails again, keep the assertion message and look at what the test's
  `created_at = family_started_at` delete assumes (BUG candidate; ST-010).
- **Seen flaky locally (2026-12-19, the coverage run after merging main into ST-053 b0b, passed alone and in the next
  full run):** `SearchLocationCellTests.Every_point_of_a_ring_is_in_its_cells_and_every_covering_area_in_the_origins_cell`
  (Npgsql's 30 s read timeout) and `SearchHistoryApiTests.With_one_connection_a_signed_in_users_search_is_still_kept`
  (its 3 s `RecordTimeoutMs` with a pool of 1). The next run's testhost stayed between about 390 and 600 MB, so not
  a leak. If either fails again, look at what else was loading the laptop (Defender, another build) before re-running.
- Update the coverage figure in the backlog row **after** the last fix; a figure measured before review fixes is
  wrong (it happened on ST-020).
- CI measures coverage on Linux; locally it is Windows. Code whose path depends on the system (file moves,
  deletes of open files, path rules) can be covered here and not in CI: ST-021's "put in place by another
  attempt" branch was reached only by a race that `File.Move` loses on Windows but not on Linux (PR #25's first
  run, 2,525/2,529 lines). Give such a branch a test that reaches it on both systems, without relying on a race.

**CI keeps Gradle's downloads between runs** (2026-12-10)
- Maven Central answered 429 (too many requests) to `flutter build apk --debug` and failed the `mobile` job on
  `main`. `ci.yml` now caches what Gradle downloads, per Flutter version. `mobile` saves it when it passes;
  `mobile-device` only restores it.
- A 429 can still happen for what isn't cached yet: the new files after a dependency change, or everything after a
  Flutter upgrade or once GitHub has removed the cache (unused for 7 days, or over the repository's limit). Rerun
  the failed jobs; nothing in the code is wrong.
- To start again from an empty cache: `gh cache list --key gradle-`, then `gh cache delete <id>`.

**Database constraint tests** (ST-020)
- A test that tries a bad insert runs inside a transaction that is never committed, so a value the constraint
  wrongly lets in can't leak into later tests. It asserts `SqlState` (`PostgresErrorCodes.CheckViolation`) and the
  constraint name, not just "some `PostgresException`".

**Web end-to-end tests need a production build** (ST-022)
- `pnpm e2e` starts `next start`, so run `pnpm build` first or it tests the previous build. Without the API the
  pages show their "couldn't load" and empty states, which is what the e2e specs expect.
- Stop the compose `api` (and `worker`) before `pnpm build` and `pnpm e2e`, for example after a perf run
  (`docker compose -f infra/docker-compose.yml -f perf/compose.perf.yml --profile app stop api worker`). With the API
  up, the server pages show real categories, and the build's fetch cache (`web/.next/cache/fetch-cache`) keeps them,
  so the categories specs fail even after the API stops; delete that folder and build again (ST-024, 2026-12-07).
- The browser's own calls (the location chip, ST-024) are scripted with `page.route` in each spec, CORS header
  included; `home.spec.ts` aborts anything else to `localhost:5080`, so a running API can't change it.
- The location chip's accessible name contains "search location", so `getByRole("button", { name: "Search" })`
  matches two buttons: use `exact: true` for the search form's button.

**Web component tests: re-renders and dialogs** (ST-053 slice b, 2026-12-19)
- **`rerender(sameElement)` renders nothing.** React skips an element it has seen, so a test that changes a mocked
  `useSession` and calls `rerender(tree)` with the same object tests the old state. Build the tree in a function
  (`const tree = () => (...)`, `rerender(tree())`). The shell's switch and sign-out tests failed until the tree was
  built again for each render.
- **jsdom has `<dialog>` but no `showModal()` or `close()`.** Define both on `HTMLDialogElement.prototype` in the
  test (`ConfirmSheet.test.tsx`), and in `afterEach` call `cleanup()` before deleting them: the file's `afterEach`
  runs before the setup file's, so the unmount would otherwise call a missing `close()`.
- **A "drops the late answer" test must keep the receiver mounted.** React 19 ignores a set on an unmounted
  component, so unmounting the whole tree proves nothing; unmount only the form, and check the shell's state.
- **`beforeEach(() => mock.mockReset())` calls the mock after each test.** The arrow returns the mock, and Vitest calls whatever a hook
  returns as its clean-up: a mock that rejects or never answers then fails or hangs the next step. Put the reset in braces (BUG-054,
  2026-12-30).

**Mobile category lists are auto-disposed** (ST-022, CS-42)
- `categoriesProvider` is `autoDispose` because every search text is its own key. A test that reads it must keep it
  alive while it loads (`container.listen`), or the provider is dropped before it answers; `readKeptAlive` in
  `test/core/api_client_test.dart` does this. `clustersProvider` is not disposed (two keys per language).
- `FakeHttpAdapter(respond: …)` answers per request (path and query), for tests that navigate between screens.
- Two paths never reach `respond`: the approximate area (`approximateAreaAnswer`) and, since ST-036, a search
  (`searchAnswer`, a function of the request; by default no results within 5 km, `emptySearchAnswer`). A test that
  types into the search screen and submits now opens Results; `leaveResultsFor(tester, text)` checks the title and
  goes back (ST-036, 2026-12-12).
- **Await nothing that makes a request in a `testWidgets` body** (for example `sessionProvider.notifier`'s
  `verifyCode` or `signOut`): Dio's timers are fake there and the future never completes, so the test hangs until
  the runner's timeout. Start it, pump (`pumpAndSettle`), then await it. `tester.runAsync` doesn't help: the
  session's lock chain was started on the fake clock and waits on it (ST-036, 2026-12-12).
- **Two lists on one screen:** `scrollUntilVisible` refuses a screen with two `Scrollable`s (Results has the radius
  chips beside the list): pass `scrollable:`. For a lazy list of hundreds of cards, jump its controller to
  `maxScrollExtent` until the end is built (`results_screen_test.dart`, the 1,000 cap).
- **Stopping a background `flutter test --coverage` doesn't stop the run** (Windows, Git Bash, 2026-12-21, ST-054
  m3a). Ending the shell that started it leaves `flutter test` and its testers running; a second run started then
  writes the same `coverage/lcov.info`, and to the same log if it was given one. Both reach the gate, so failures
  and uncovered branches of the earlier code show up in the later run. Wait for a run to end (or find it in the task
  list and end its `flutter_tester` processes) before starting another, and give each run its own log file.
- **Riverpod 3 pauses a hidden route's providers.** Invalidating a provider that only a screen under the current
  route watches does not read it again until that screen is in view; a test that counts its reads goes back first.
- **Keep a fake answer under 50 KB in widget tests.** Dio decodes a larger JSON body in a background isolate, which
  never finishes under the test's fake clock: the screen stays on its skeletons. Serve many cards as pages (the
  1,000-cap test sends 50 pages of 20) (ST-036, 2026-12-12).

**Mobile sign-in tests** (ST-014)
- `testContainer` gives every test an in-memory `FakeSessionStore` (no plugin), so the app's start-up session check
  makes no API call; pass `store: FakeSessionStore(refreshToken: …)` for a returning user, and `clock:` to control
  time. `FakeIdentityApi` (`test/support/identity_api.dart`) answers the Identity API like the real one; put a path
  in its `answers` to return a `problem(...)`, throw a `DioException`, or hold the answer behind a `Completer`.
  `FakeResponse` gives one answer its own status and headers (an error status is sent as problem+json);
  `FakeResponse.page(200, '<html>…')` answers with a web page, as a proxy or CDN in the way would.
- In widget tests pass `clock: () => tester.binding.clock.now()` (and the same to `FakeIdentityApi`), so the resend
  and rate-limit countdowns move with `tester.pump(duration)`.
- While a sign-in request is in flight the progress bar animates, so `pumpAndSettle` times out: `pump(duration)`.
- `hasProviderAccessProvider` is now read from the session and has no setter. `testContainer(hasProviderAccess:
  true)` overrides it for screens that only need the flag; `core/app_mode_test.dart` signs in for real.
- `SecureSessionStore` is tested through the plugin's method channel (`plugins.it_nomads.com/flutter_secure_storage`),
  and the legal links through `plugins.flutter.io/url_launcher`; no extra test packages are needed.

**Locality search is in memory** (ST-024, 2026-12-07)
- The gazetteer loads with the taxonomy snapshot (`TaxonomyStore`, one more SELECT) and `LocalityIndex` searches it,
  so a gazetteer change shows in search only after `Taxonomy:CacheSeconds` (300 s), per replica; reverse geocoding
  and the approximate area still query the database, so they may briefly disagree with search (CS-46).
- Names compare after `TextMatch.Normalize`, like category search: broader than ILIKE (Kannada typed without the
  zero-width non-joiner now finds "ವೈಟ್‌ಫೀಲ್ಡ್"). Spelling is still measured on the English name only, so Kannada
  typos are not found (search-relevance, with the DEC-014 §5 review).
- The last ties go to the lower-case English name, ordinal, then the id; no query uses `ix_localities_name_trgm`
  any more (keep it until admin locality search, LOC-01.5, is designed).
- A failed first taxonomy load now takes the category and the locality endpoints down together; a failed reload
  keeps serving the last good snapshot for both.
- The index checks the gazetteer once, at load: an unknown `kind` or a missing area fails the load (CS-17), as a bad
  default profile does. A migration that adds a kind to `ck_localities_kind` must add it to
  `LocalityIndex.KindsBroadestFirst` too; a `LocalityGazetteerTests` test
  (`Every_kind_the_schema_allows_is_one_locality_search_can_rank`) fails until it does. A reload that fails on
  data never clears by itself, so devops should alert on consecutive taxonomy reload failures (architect
  follow-up, ST-034). Ship a new kind's code no later than any data that uses it: an old replica restarting
  mid-rollout would fail its first load and take the category and locality endpoints down.
- Perf: `localities` p95 11.3 ms on a quiet host (a1a0039, 2026-12-07), 65.3 ms with ST-021's SQL;
  `category-search` 7.1, `categories` 4.9, `reverse-geocode` 12.6 ms (warn at +7.7 % on a one-run baseline, SQL
  unchanged: noise). Unfixed nit: `perf/record.mjs` / `perf/lib/gate.mjs` print a median unrounded
  ("41.849999999999994"); round it to 2 dp when the file is next touched.

**Perf runs: a warm-up per scenario, and one record per commit and day** (ST-023, ST-021, 2026-12-05)
- Since ST-021, `perf/run.sh` runs each scenario for 15 s with 2 VUs (`PERF_PROFILE=warmup`, no summary, no
  thresholds, nothing recorded) before measuring it. Before that, the first scenario after `compose up --build`
  measured cold (`localities` p95 13 ms on 85c8d18, then 9–10 ms warm), and the rule was to discard it.
- A warm-up that can't run (a bad k6 flag, a script or config error, an image that can't be pulled, a missing
  network) fails the scenario without measuring it: measuring would be the cold run the warm-up prevents. Its
  thresholds are off, so HTTP errors alone never fail it; the measured run reports those. CI's perf job runs
  `perf/run.sh` on the same pinned image, so a flag the image rejects fails CI.
- From 2c54360 until 2e43bef fixed it, the warm-up passed `--no-summary`, which `grafana/k6:2.4.0` rejects, so
  every warm-up failed and each scenario was measured without one. Only 916b94c's runs were recorded that way. All
  four were 20–31 % slower than the warm reruns on 3284d1d, which has the same backend code, so their records were
  removed under the `perf/README.md` rule; their `TRENDS.md` rows stay, with the reason.
- A record is named `<date>_<sha>.json`, so a second run of one scenario on the same commit and day overwrites the
  first, while `TRENDS.md` keeps both rows. A record also doesn't say which runs its verdict was judged against.
  Follow-ups in ST-034: the time in the name; the baseline median and shas in each record.
- Removing a committed record is allowed only by the `perf/README.md` rule (environment at fault, slower than its
  reruns, before the PR merges, its `TRENDS.md` row kept with the reason).
- A rerun on a later commit that changed only `perf/history` or docs measures the same code under a new sha. It is a
  clean run and joins the baseline like any other, so the series holds two runs of that code (ST-033: d9cfd12
  reran `suggestions-signed-in` from ca28793).
- The local smoke gate is close to its own noise: the same code moved 5 % between two runs on 3284d1d
  (`category-search` warned at +5.2 %, `localities` +5.0 %) and 8.8 % on 63af385. Before the gate blocks PRs on
  noise, tune `regressionWarnPercent`, `regressionFailPercent` or the smoke duration for `smoke @ local` from this
  history (devops, ST-034; `perf/gate.json` is provisional).
- The host itself varies more than that from day to day: on 2026-12-07 the same code (3284d1d) measured 17–56 %
  slower than on 2026-12-06 (`reverse-geocode` 18.3 against 11.7 ms). When a scenario a change doesn't touch
  fails, measure the base commit the same day from a throwaway worktree (`git worktree add --detach <scratch>
  <sha>`, run `<scratch>/perf/run.sh`, then `git worktree remove --force <scratch>`): its records stay in the
  worktree and go with it. Give both numbers in the `TRENDS.md` note. Don't build, test or lint while perf runs:
  they take the same CPU.
- **5 lakh documents need more than Docker's 64 MB of `/dev/shm`:** `perf/compose.perf.yml` gives the perf stack's
  Postgres 512 MB since 2026-12-09 (ST-034). Without it a parallel VACUUM fails with "could not resize shared memory
  segment ... No space left on device": the load stops with exit 3, and the clean-up's VACUUM fails unseen. Two
  places still have 64 MB: a scratch worktree of a commit from before that change (its own `compose.perf.yml`), so
  measure such a commit at most at the smoke's 40,000 documents (`PERF_SEARCH_DOCUMENTS`), and the plain dev stack,
  so don't load the perf dataset there by hand.
- Follow-ups from the da03ad6 review (architect): the A/B record that never joins a baseline now exists (`role:
  control`, ST-034). Still open: letting an owner-approved "improved" start a new series, so an old slow run doesn't
  loosen the next gate; a host-health check before measuring, or `smoke @ local` thresholds tuned to this variance
  (a minimum regression in ms, or a floor; needs an owner decision).

**Race tests**
- Hold the work at a gate (`TaskCompletionSource`) so the race really happens, then assert the outcome, including
  that a failed or cancelled path released its lock (CS-48). `TaxonomyCacheTests` shows the pattern.
- Threads started with `Task.Run` may start late on CI's two-core runner. Before the first event of the race, wait
  until the racing threads are running (for example, until one has answered from the first state); otherwise an
  outcome that needs them may never happen. ST-021's file-swap test failed on PR #25's second CI run this way. To
  check a race test, make the threads start one after another (`Task.Delay(300 + index * 300)`) and see it still
  passes.
- To prove a database race really happened, wait until one connection blocks on the other's lock:
  `DatabaseLocks.WaitUntilBlockedByAsync` (polls `pg_blocking_pids`), not a fixed delay. `SearchIndexRaceTests` and
  `OutboxDispatcherTests` use it.
- **Tests leave their outbox events pending, and a dispatch takes the oldest 100.** Nothing dispatches in most test
  hosts, so a test that runs `OutboxDispatcher.DispatchBatchAsync` once must first mark the backlog published, as
  `OutboxDispatcherTests.InitializeAsync` does; otherwise its own event misses the batch once over 100 pile up
  (ST-053 b0b, 2026-12-19).
- Let a failed racing thread end the test's waits with its own exception, and stop the racing threads in a
  `finally` before disposing what they use, bounded and without throwing, so cleanup can't replace that exception
  (`IpGeolocationTests`' `WaitForCityAsync` and `StopLookupsAsync`). A wait that only times out hides the defect
  the test is there to catch.

**Check a page's metadata after `page.goto`, never after a click** (CI of ST-081 slice 3, 2026-12-24)
Next.js can stream a page's `<meta>` tags into the body instead of the head, and a click to the next page sometimes
leaves them there: CI's trace of `profile-offers.spec.ts` shows the profile's `index` in the body beside the list's
`noindex` in the head. Local runs, with a slow API too, always removed it, so a pass here proves nothing. Load the address
itself, as a crawler does.

**A new endpoint fails two security tests until it is in them** (ST-085, 2026-12-30)
Both read the list of endpoints from the host (`ApiEndpoints`), so a new one can't be forgotten.
- **It needs a sign-in:** add it to `ShopRequests` with the shop's own ids and a body its owner could send. `AccessMatrixTests` then sends it
  as another owner, the staff of a sibling branch, a former manager, the draft's creator and a customer: each must get 404 `not_found`, and
  no row of the shop may change. Mark it `IsTheCallersOwn` only if it names nobody's thing or lists what is the caller's: then it may answer,
  but nothing of the shop. The owner's test sends the same request and must get past every check; put what ends something in `Endings`. A new
  table that holds something of a shop goes in `AccessMatrixTestBase.TablesOfTheShop`, and `ShopAsync` gives it a row.
- **Staff endpoints** (`/v1/admin/…`) need nothing: the tests call each without a session and as a customer, an owner and a manager.
- **A write without a JSON body answers 404, not 401:** the router leaves out an endpoint that takes JSON, and the page that isn't there
  answers. Send `{}` when a test, or a check by hand, wants the endpoint's own refusal.
- **A guest may read it:** add its paths to `PrivacyCrawlTests.PathsOf`, with ones that lead to the home-visit shop. A new public answer that
  names the shop goes in `AnswersWithTheShop`.
- **The crawl also reads every column of every table** for the owner's home address, its point (200 m around it) and its words. If your
  change makes `Nothing_stored_holds…` fail, the address was written outside its sealed table: don't add an exception.
- The home's words (Zebrawood, Quillfeather, Marzipan) and its pincode 562199 are used nowhere else. Keep it so: another test's use of them
  would look like a leak.

## 4. Runtime behaviour that surprises people

**A phone's sign-in codes are counted in three lanes** (`OtpLimits`, DEC-096, security scan SR-01, 2026-12-27)
- The per-phone limits (5 sends an hour, 10 a day, the 1 h block after 3 locked challenges) are counted apart for:
  codes asked from a session (any purpose but `LOGIN`), `LOGIN` codes from a device that has a session row for that
  phone's account, and every other `LOGIN` code. Each lane has the whole allowance. A stranger who knows a number
  only reaches the last one.
- A device stays known while any session row of it is kept, a signed-out one too: 30 days after the session's
  end (`Identity:Retention:SessionDaysAfterExpiry`). Migration 0078's `ix_sessions_user_device` serves that read.
- "A device that has signed in" is `identity.sessions.device_id`, which comes from the verify request's body; the
  code request's device is its `X-Device-Id` header. A client must send the same id in both (the web and the app
  do), or a returning person is counted with strangers.
- In a test, `AuthTestHost.VerifyAsync` signs every person in as `device-1`, and a device's own sends are limited
  to 10 an hour whatever the number: a test about the owner's device signs in with a device id of its own
  (`OtpLaneTests.SignInOnOwnersDeviceAsync`).
- The limits per IP and per device, the DEC-005 pause and the day's cap are not split by lane.

**Small rules from the older security reviews** (2026-12-27)
- What in a search names or reaches a person is one rule, `PersonalDetails` in the Search module: an email address,
  a UPI ID, or 7 or more digits however they are spaced. The zero-result count leaves out the first two and writes
  "#" for the digits; the interpretation sample leaves out the whole search. A new log of typed words asks it too.
- A business's names and description, a branch's names and public address, and a special day's note hold no hidden
  characters (`VisibleText`, as offers, reports and people's names do): the answer is `invalid` on that field. In a
  note a line break is still `contact_details_not_allowed` (DEC-054 item 5). A tab counts as hidden, also in a
  description, so text pasted from a table is refused. The two joiners Kannada spelling needs are allowed.
- The web's `safeReturnTo` answers the home page for a `returnTo` that isn't an address, such as `//`.

**A screen that shows a code or a document is wrapped in `PrivateScreen`** (Android, DEC-098 item 3, 2026-12-27)
- `PrivateScreen` (`mobile/lib/core/screen_privacy.dart`) keeps the window out of screenshots, recordings, casting and
  the recent apps thumbnail while it is in the tree: `MainActivity` sets the window's `FLAG_SECURE` on the channel
  `app.itsnearby/screen_privacy`. The sign-in code step and the claim screen are wrapped. A new screen that shows a
  code, a document or a whole phone number is wrapped too.
- A screen pushed on top of a private one stays private (the one beneath is still there). The window is one, so a
  dialog or a sheet over it is private as well.
- A person can't screenshot those screens to send to support: the claim's own page on the web still can be.
- iOS has no such flag; nothing is asked of it (`defaultTargetPlatform`), and a test without a handler is ignored.

**Small rules from the security scan's low findings** (2026-12-26)
- A wrong staff authenticator code short of a lock writes a `STAFF_FACTOR_CODE_REFUSED` security audit row with the
  count so far; the fifth writes `STAFF_FACTOR_LOCKED` instead. A test that lists a factor's audit rows sees them.
- The root `.dockerignore` sends an image build only `backend/` and `infra/db/migrations`, without `bin/`, `obj/`
  or any local secret file. Something new that a Dockerfile copies from elsewhere needs a line there.
- The Android app is in no cloud backup (`android:allowBackup="false"`); the two rule files stay for
  device-to-device transfer, which ignores that setting on Android 12 and later.
- The web CI job stops on a high or critical advisory in a shipped package (`pnpm audit --prod`), and Dependabot
  proposes weekly grouped updates for NuGet, npm, pub and Docker as it did for the actions. A red `web` job with no
  change of yours in it may be a new advisory: read the audit step first. If the advisory has no fixed version yet,
  or doesn't apply to how the package is used, don't remove the step: add the advisory's id to
  `pnpm.auditConfig.ignoreCves` in `web/package.json` with the reason and a date to look again in the PR, and take
  it out when the fix is released. If the registry's advisory service itself is down, re-run the job once.
- A failed job's message is stored as a log record would carry it (`JobRunner.StoredErrorOf`: phones, emails and
  coordinates masked, Postgres's row details left out) and cut to 1,000 characters, in `jobs.last_error`,
  `job_attempts.error` and `dead_letters.error`. A test that reads a stored error reads the masked text.
- `GET /v1/admin/users/{id}` writes a `USER_LOOKED_UP` audit row for each read, found or not, and commits it before
  answering. It doesn't count in the hour's look-up limit, which is against trying phone numbers (ST-081 design). The
  row's `kind` says how the admin came to the person: `BY_ID` here, `BY_PHONE` for a look-up (with its `count`, 0 when
  nobody was found). A row from before 2026-12-27 has no `kind`.
- The signed-in person who raised a grievance reads its status however many wrong guesses others made at the
  ticket; a look-up by contact still waits out the hour (`GrievanceLookup`).
- The IP database download unpacks at most `Adapters:IpGeolocator:MaxDatabaseMegabytes` (1024) and its address
  must be https, or http on this machine. It is checked at startup with a month in it, so a `{0}` that doesn't work
  stops the host, not the first download.
- Still as it was, known and harmless today: `POST /v1/media/uploads` stores whatever `businessId` it is sent as
  the upload's subject. Nothing derived from the subject is returned to the uploader, and the storefront measure
  reads only a public point. Before anything about the subject is ever shown to the uploader, check the id as a
  claim does (`ClaimableBusinessSql`) or derive the subject when the file is attached.

**On the web, a visitor's own words are read without a cache, and `?action=` needs a tap** (security scan,
2026-12-26)
- A server read whose address carries text the visitor typed uses `guestReadUncached` (`server-api.ts`), never
  `guestRead` or a `fetch` with `revalidate`: each new text would be a new entry in a cache Next never evicts. The
  category search (`searchCategories`) is the first. It forwards the visitor's address like every guest read, so the
  API's limit is the visitor's. Reads by an id or a known code stay cached.
- A profile runs `?action=call` or `?action=directions` only when this tab holds the mark of a tap on that action
  for that profile, made in the last 30 minutes (`chosen-action.ts`, in sessionStorage). `SignInLink` leaves the
  mark for any `returnTo` that asks for an action, and the results card's Directions link leaves its own. A new
  link that carries `?action=` must leave the mark too (`rememberChosenAction`), or the profile strips the
  parameter and runs nothing. A sign-in link opened in a new tab comes back without the mark: the buttons are
  there, and nothing runs by itself.
- A built site sends `Strict-Transport-Security` for a year with `includeSubDomains` (NFR-08), so every host under
  the site's domain must answer https before launch (ST-084). `next dev` doesn't send it.

**Signing out of every device needs a live session; `/health/ready` asks the database once a second** (security
scan, 2026-12-26)
- `POST /v1/auth/logout {"allDevices": true}` answers 401 `unauthenticated` when the caller's own session has
  ended: an access token outlives its session by up to 15 minutes, and a removed session must not end the ones the
  person kept. Signing out one's own ended session is still a quiet 204. A client that gets the 401 is signed out
  already and only clears its own state.
- `/health/ready` stays open and unlimited for the load balancer (BUG-003), so `DatabaseReadiness` shares one
  database answer among all probes for 1 second, a failure too. A replica can therefore report `ready` or
  `unavailable` up to a second late. The question belongs to no probe, so it takes no cancellation token: the
  command timeout ends it. While it is open there is no second one (BUG-037), so while the database hangs a probe
  waits for the question already asked: up to about 7 s, as before.
- The column encryption key has its own "no local dev secret outside Development" check
  (`FieldEncryptionGuard`): a key is bytes, so `SecretRules` can't read it. It looks at every key version. A new
  dev key must still start with the bytes `local-dev-`.

**No request body is longer than 256 KiB** (`RequestBodyLimit`, NFR-08, security scan, 2026-12-26)
- `Http:MaxRequestBodyBytes` (default 262144, from 1 KiB to 16 MiB) holds for every request, a guest's too: a
  longer declared length is refused before the endpoint runs, and a body with no declared length when the bytes
  read pass the limit. The answer is 413 `payload_too_large`, written by the limit itself: an endpoint whose body
  is bound for it would answer a bare 413 with no body. Files never pass through the API (they go to object
  storage by a signed URL), so nothing honest is near the limit.
- `UseRequestBodyLimit` stays above `UseIdempotencyBuffering` in `Program.cs`: the other way round, the
  Idempotency-Key hash's second read would be counted again and an honest body of over half the limit refused.
- An endpoint that should read less still sets its own limit (`OfferBodies` 64 KiB, client faults 8 KiB). An
  endpoint that needs more needs the setting raised for everyone, so ask first.
- The in-memory test server has no body limit of its own, which is why the limit is middleware and not only the
  server's setting: `RequestBodyLimitTests` runs against it.
- Check a text's length before running a pattern over it (`SpecialHoursRules.NoteOf`), so a pattern only ever reads
  a short text.

**On Android a 503 is never asked again on its own** (`appRetryPolicy`, ST-036, DEC-025 item 2, 2026-12-12)
- Riverpod's app-wide retry asks a failed provider again twice for other 5xx answers and dropped connections, but not
  for a 503: the API sends 503 with `Retry-After` to say "busy, come back then". This holds for every endpoint, not
  only search; the categories and home tests use 500 for "a failure that is retried".
- So an endpoint that can answer 503 shows a busy state with Try again after the named wait, as the results screen
  does (`SearchBusy`), rather than relying on the retry. A named wait is cut to 10 minutes (`maxRetryAfter`).

**An outbox event reaches its consumers through jobs, one per consumer** (ST-030, ARC-04.5)
- The dispatcher doesn't call consumers. For each consumer of an event's type it queues a job
  (`event.<consumer name>`, payload `{eventId}`) on the consumer's queue, and marks the event published in the same
  transaction. The job runner delivers it: inbox row, then the consumer, in the job's transaction.
- So retries, backoff and dead letters for a failing consumer are in `platform.jobs`, `job_attempts` and
  `dead_letters` (source `JOB`), not on the outbox row: `outbox_events.attempts` and `last_error` stay 0 and null.
  A dead delivery is replayed by requeueing its job (ARC-04.9); the inbox makes that safe.
- A consumer's queue must be in `Jobs:Queues` (worker `appsettings.json`), or the worker refuses to start. Each queue
  runs as many jobs at once as its number: `default` is 1 today (ARC-04.7 suggests 8; raise it when jobs need it).
- Write a consumer with `IEventConsumer` and register it in the worker with `services.AddEventConsumer<T>()`. Its
  database writes go through `EventDelivery.Connection` and `Transaction`, never a connection of its own, or they
  stop being atomic with the inbox row (ARC-04.4).
- Rolling deploys: a dispatcher in an older worker doesn't know a newly added consumer, so events it dispatches
  during the rollout never reach that consumer. A new consumer that must see every event (the search indexer) needs
  a catch-up after the rollout (its rebuild job).
- `inbox_consumptions.status` is always `DONE`: a failed delivery rolls its inbox row back (DEC-018 §4).
- Each runner holds up to one pooled connection and polls once a second when idle. Before raising queue concurrency
  (ARC-04.7's values add up to about 34 per worker replica), size the Npgsql pool and the managed Postgres plan
  (devops). LISTEN/NOTIFY (ARC-04.3) or one poller per queue would cut the idle polling.
- A delivery job carries only the event id: any outbox purge (ADR-02's monthly partitions included) must keep the
  events that queued or dead-lettered deliveries still point to, or a replay fails with "no longer stored". The
  replay tool (ARC-04.9) should fill `dead_letters.consumer` from the job type; it is null today.
- Renaming a consumer or moving it to another queue strands its queued deliveries under the old job type or queue:
  move them in a migration, or keep the old ones running for a release. Moving a queue to its own worker deployment
  will trip the start-up check that the dispatcher's worker runs every consumer's queue; revisit it then.
- Every consumer of every event adds a job row and an attempt row: at offer-update volume watch `platform.jobs`
  bloat, autovacuum and the hourly retention delete. The dispatcher inserts one job per round trip; batch it
  (`INSERT … SELECT unnest(…)`) when consumers multiply.
- Review nit not taken (ST-030): `JobRunner` takes 6 constructor parameters and `OutboxDispatcher` 5 (CS-13 says 4);
  both are built by DI or by `JobQueues`, and grouping them would only add a holder type.
- Review nit not taken (ST-030): three identical `new JsonSerializerOptions(JsonSerializerDefaults.Web)` instances
  (`Jobs.cs`, `Database.cs`, `SearchIndexer.cs`). When a fourth appears, share one instance from Contracts (CS-15).

**The worker polls less often while it fails** (BUG-016, 2026-12-10)
- After a failure each job runner and the outbox dispatcher tries again at its normal interval, then doubles the wait up
  to 30 seconds (`PollPacer`). So after an outage a loop can need up to 30 seconds to start again. A local worker
  that seems stuck after you restarted Postgres is waiting: its last log line says when it tries next.
- Only a new error has a stack trace. For the cause of "failed with the same error, 12 times in a row", look up to the
  last entry of the same loop that has one. "works again after …" marks the end.
- This is about the loop's own failures (leasing, dispatching). A job whose handler fails is retried by the job's own
  backoff (ARC-04.5) and doesn't slow its runner.
- A new polling loop uses its own `PollPacer`, never a shared one: it isn't safe for two loops at once. Test its waits with
  `RecordingTimeProvider` (no real waiting) and its log with `RecordingLogger`, as `WorkerOutageTests` does. The older
  `ErrorCountingLogger` copies in three worker suites can move to `RecordingLogger` when those tests next change (CS-15).

**A search never fails because its words can't be read** (ST-119, 07 SR-7, 2026-12-28)
- `QueryReader` answers an exception of `QueryInterpreter` with the plain words, so a bug there no longer shows as a 500:
  look for `search_interpretation_failures_total` or "Reading a search's words failed" in the API log. The log holds the
  exception's type and stack, not its message, which may repeat what the person typed.

**The suggestions read only the place in the words** (ST-119, SRCH-03.1, NFR-13, 2026-12-29)
- `QueryReader.PlaceIn` is `QueryInterpreter`'s first step alone, as the suggestions ask at every keystroke. A new step that comes
  before the place in `Interpret` belongs in `PlaceIn` too; `QueryReaderTests` compares the two.
- It costs about 0.2 ms of the API's CPU for a word or two, and more the longer the text: 7 ms for a sentence of 62 letters, 10 ms for
  200 letters (timed alone on the laptop). p95 of the suggestions on a quiet laptop: 4.4 ms for guests and 14.7 ms signed in, as before
  slice 4a (`perf/history`, session of 06:36Z). The two sessions before it that day ran beside other test suites, and their p95 says
  nothing about the code.

**A draft's phones and address are compared for staff only** (ST-119 slice 3, PROV-01.1, 2026-12-28)
- `DuplicateQuery.DraftId` makes `DuplicateFinder` compare a draft's own public phones and addresses too. Only
  `LinkCandidates` sets it, for the staff case page. Never set it for an answer to the claimant: it would tell them which
  address is listed (security S-3 of ST-050).
- pg_trgm's threshold is set for the whole transaction. `AddressMatches` lowers it to 0.4, so `DuplicateFinder` sets its
  own 0.6 after calling it. A new query that uses `%` in the same transaction must set the one it needs.

**The home's "Nearby" is a search** (ST-119 slice 4a, API-20.5, 2026-12-28)
- `GET /v1/discovery/home` runs `SearchService` with `SearchQuery.IsNearby`: no words, no category, verified businesses only, the
  radius of `Search:Nearby` as if a person had chosen it, so it never widens. `IsNearby` is set by `ReadNearby` alone; the search's
  own endpoint has no parameter for it and still asks for words or a category.
- It passes no contact viewer, so a card never holds a phone number, and `contactAccess` says "sign in" to everyone: a client must
  not show that field on the home.
- Every opening of the home is now one search in the database. If searches queue up, look at this one first (`Search:Nearby`).
- The more of the listings are verified, the more it costs. Measured by hand on 5 lakh synthetic listings on the
  laptop (2026-12-29, 200 requests, one at a time and then five at once): p95 206 and 350 ms with 30 % of them verified, 33 and
  67 ms with 110 verified shops, 18 and 40 ms with none; a search of only a place, beside it, 79 to 88 and 155 to 197 ms. CI
  measures 40,000 listings on each change of the search (`perf/k6/discovery-home.js`). Its radius is fixed, so it never probes and
  has no fallback to count.
- A browser test that lists every request of the home sees `/v1/discovery/home` too, once the visitor's place is known.

**A claimant's draft of a listing is the claimant's alone** (ST-119 slice 7, PROV-02.1, DEC-105, 2026-12-29)
- `provider.claim_listing_drafts` has one row per claim. `ClaimDto.listingDraft` is there exactly while the claim takes a draft
  (`ClaimListingDrafts.TakesDraftSql`): a client shows the part when the field is there, and works no rule out for itself.
- **No approval, staff page, event or search reads it.** After the approval `GET /v1/provider/businesses/{id}` gives it to the claimant as
  `claimDraft`; their own PATCH publishes, and the client then calls DELETE. Between the two calls the draft may be offered once more.
- The listing's own website is never in it to start from: a listing without an owner has none. A `claimDraft.description` or `.website` of
  null means "wrote none", so the profile's form keeps the one the business has (`withDraft`), and the Save doesn't empty it.
- On the web both forms draw their fields with `ProfileTextField`: a change to a text of the profile shows on the claim's page too.
- The owner's role arrives a second or so after the approval, by the worker. A test that opens `/provider` at once sees no business yet.
- It has a retention rule of its own, `ClaimRetention.ListingDraftKeepUntilSql`, not the one of the claim's papers and words.
- A new field goes through `BusinessFieldRules.CheckWords`, which API-40.4 uses too, or something could be kept that can't be saved.

**A business's website has two values** (ST-121, DEC-107, design `Docs/design/ST-121-business-website.md`, 2026-12-29)
- `website_url` is what the owner asked for, `approved_website_url` what customers get. A public read takes the second, or the view's
  `website`; reading the first would publish what nobody has looked at.
- **Whether a link waits is worked out, never stored:** `BusinessWebsites.WaitsSql`, over an alias `business`. The index of 0086 has the
  same condition word for word; change both, or the staff list reads the whole table (`The_list_reads_the_index_made_for_it`).
- A trigger ends the approved link when `website_url` becomes null, so SQL by hand can't leave one behind. SQL that sets an approved link
  sets `website_url` too, or a check refuses it.
- **Whatever takes a business's VERIFIED away must put `website_url` back to the approved link** (PROV-03.4, not built), or the next
  owner's verification makes the last one's link wait. A reclaim and the loss of the last owner do it already.
- In a PATCH only a link that changes is checked, so that one from before a rule stops no other edit; its approval answers
  `422 website_not_allowed`.
- Asking for a link writes no `BranchUpdated`: customers see nothing new. An approval, a removal and the emptying of an approved one do.
- `Uri.IdnHost` throws for a few hosts that `Uri.TryCreate` takes (a lone soft hyphen or combining mark). Read a host through
  `WebsiteLink.HostOf`. `Uri.Host` gives the host as it was typed, so never compare that with a list.
- No consumer reads `BusinessWebsiteDecided` until ST-070 tells the owner; until then the waiting link is just gone after a refusal.
- **The staff's review of a name and of a website are one page on the web:** `components/admin/reviews/` (the list, the item's page, the
  decision) over `businessReview` in `lib/business-review-api.ts`. What differs is in `renames/labels.ts` and `websites/labels.ts`, each one
  `ReviewCopy`, and in the two short pages. A change for one shows on both.
- **What staff do against a business or a person with a reason** (a suspension, a lock, "Stop showing it") is built from three parts in
  `components/admin/enforcement/`: `useOpener` (the button the form takes the place of, and the keyboard back on Cancel), `ReasonFields`
  (the reason and the note), and `useKeptChange` (after a lost answer the same change and key go again). Only a suspension and a lock
  ask for a code.
- The staff's page of a business refuses an answer without `website`: a test's answer needs one, also `current: null`.
- The shop's bar shows a website only where `ContactActions` is given `hasWebsite`; an item's page leaves it out on purpose. Whatever opens
  the address goes through `websiteHrefOf` (https only), and after a sign-in through `openWithoutReferrer`.
- On Android `contactBarOf` takes `isWebsiteShown`, which only the shop's own page passes. `ContactAction.website` has no `clickKind`:
  what has none is never counted.
- The browser tests' Sharma Hardware has a website, so its bar has three actions for a guest and up to four for a customer. The walkthrough's
  shop has `https://sribalaji.example/shop`, a name nobody can register: no script opens it.
- An integration test signs in two people for each ready shop, and one address may sign in ten a minute
  (`VerifyRequestsPerIpPerMinute`): a test of several states walks one shop through them.

**The search indexer** (ST-030, 07 SD-1..7, DEC-018)
- The consumer `search-indexer` runs on the `search-index` queue (4 runners per worker). For an event, every
  document source that lists the event's type names the documents it changes (of any kind); the writer rewrites
  them from their sources in the delivery's transaction. Sources are registered in `SearchModule.RegisterIndexing`
  and read their modules' `v_public_*` views (the architecture test refuses any other cross-module SQL). The BRANCH
  source (ST-051 slice 4b, `BranchDocumentSource`) and the OFFER source (ST-060 slice 3, `OfferDocumentSource`) share
  `BranchPlaces` for a branch's public place.
- Lock, then read: the writer locks each document's `search_index_state` row in key order and only then asks the
  source, so two writers of one document take turns and the later one reads the later state (READ COMMITTED gives
  each statement a fresh snapshot). A source must read through the `IndexingTransaction`'s connection and must not
  cache facts, or the order breaks.
- One event may change at most `Search:Indexing:MaxDocumentsPerEvent` (200) documents, across all sources; above
  that its delivery fails and is retried until it is dead. The delivery holds every document's lock until it
  commits, so a large fan-out would block other writers and could outlive the 5-minute job lease. A source whose
  events can change more (a business with many offers, ST-060) returns none for that event and queues
  batched jobs instead, as `CategoryReindexJob` does, and the OFFER source (ST-060 slice 3) does through
  `search.reindex-branch-offers`. The BRANCH source's widest event, `ProviderVerified`, changes
  every public branch of a business, so `ShopLocation:MaxBranchesPerBusiness` (the API's, 5) must stay under
  `Search:Indexing:MaxDocumentsPerEvent` (the worker's, 200; architect, ST-051 design §20).
  `SearchIndexingRegistrationTests` reads both shipped appsettings and fails if it doesn't. Raising the first past
  the second needs ST-060's batched job (paging by `id`, one transaction per batch) first.
- An event over the cap, or a `TaxonomyChanged` naming no categories, fails the same way on every attempt: its
  delivery job retries with backoff until DEAD and its documents stay stale until a rebuild. Today a dead
  `event.search-indexer` job in `platform.jobs` is the only sign. Later: a non-retryable failure kind in the job
  runner, and an alert on dead jobs in the `search-index` queue with the indexing metrics (05 §7).
- A source returns only the ids asked for (anything else fails the delivery), and a document it leaves out is
  deleted. So a source bug that returns nothing deletes documents; once fixed, a rebuild writes them back.
- `source_version` must grow with every change to the source data: an older version is never written over a newer
  one, the same version is rewritten (`doc_version` + 1).
- `TaxonomyChanged` (EVT-14) queues `search.reindex-categories` jobs, `Search:Indexing:BatchSize` (200) documents
  each. There is no endpoint or tool for the rebuild (`search.rebuild`, ReindexAll) yet; start it per kind with:
  ```sql
  INSERT INTO platform.jobs (id, queue, type, payload, run_at)
  VALUES (gen_random_uuid(), 'search-index', 'search.rebuild',
          '{"docKind":"OFFER","afterId":"00000000-0000-0000-0000-000000000000"}', now());
  ```
  The worker logs "Search rebuild of OFFER documents finished". Run it once a rollout that adds a source has
  finished (see the rolling-deploy point above).
- The rebuild pages by id, so it doesn't insert in geohash order as 07 SD-7 suggests (rows near each other on the
  same pages). If the perf runs show it matters, `CLUSTER` on a geohash index in a maintenance window.
- Text: `tsv` and `trigram_text` are built from `search.normalize_search_text` (NFKC, zero-width joiners removed,
  lower case, single spaces), then `itsnearby_simple` (unaccent). Query understanding (ST-031) must prepare query
  text the same way. A model number such as "HS-1200" becomes the words `hs` and `-1200` in `tsv`; the exact-model
  path is `identity_key` and `trigram_text` (search-relevance, ST-031/032).
- A document's B-weight text is the names and aliases of its own categories, active ones only; parent categories
  are not added (search-relevance decides with ST-031, which may expand a query to sub-categories instead).
- Every write also updates the document's `search_index_state` row: two row versions per document write. Watch
  bloat and autovacuum at offer-update volume.
- Privacy (LOC-05.1): for a service-area provider, `geohash7` is the coverage centre and `coverage` the polygon.
  For a radius area both sit near the private base. Never return either in a public response. The BRANCH source
  (ST-051 slice 4b) simplifies each area at 500 m in UTM 43N (security review ST-051), then clips it to `BLR`.
- Accepted race: a document written while a category reindex runs may have read the old category terms after the
  reindex passed it, and keeps its old B-weight text until its next change or a rebuild.
- `search_index_state` rows of documents that are deleted for good are never removed; ST-060 (offers) decides their
  retention with the offer purge.
- When DEC-017's region partitioning comes, the primary key becomes `(region_code, id)`, and the upsert's
  `ON CONFLICT (id)` and the version guard must change with it.

**The taxonomy is cached for up to about 10 minutes** (ST-020, DEC-010)
- The API serves categories and clusters from an in-memory snapshot, reloaded after `Taxonomy:CacheSeconds`
  (300 s). Responses also carry `Cache-Control: public, max-age=300`, so the browser keeps them too.
- A category edited straight in the database (seed, psql) can take the TTL plus the max-age to appear. To see it
  at once, restart the API and hard-refresh the browser.
- A reload that fails, or takes longer than `Taxonomy:ReloadTimeoutMs` (2 s; ST-034), keeps serving the last good
  snapshot and retries every `Taxonomy:ReloadRetrySeconds` (30 s); the only sign is the warning log "Taxonomy reload
  failed". A fresh API with a broken taxonomy answers 500.
- Locality search answers from the same snapshot (ST-024); reverse geocoding and the approximate area query the
  database.

**Location answers are never cached, and the approximate area depends on who asks** (ST-021, DEC-014)
- `/v1/geocode/*` sends `Cache-Control: no-store`: the answer depends on the caller's point or IP address. Don't
  add a CDN or Next cache in front of them.
- `GET /v1/geocode/approximate-area` looks up the request's IP address (behind proxies, the one `TrustedProxies`
  resolves). Call it from the browser: from a server-rendered page it would look up the web server.
- Locally the fake geolocator answers loopback and private addresses with the Bengaluru centre, so the answer is
  Richmond Town, the suburb nearest it; any public address gets `{ locality: null }`.
- To try DB-IP locally: set `Adapters:IpGeolocator:Provider` to `DbIp` and `DatabaseDirectory` to a folder, in
  both the API and the worker; the worker's daily job downloads the month's `dbip-city-lite-YYYY-MM.mmdb` (about
  60 MB gz) on its first run, and the API picks it up within an hour (or on restart).
- **Production refuses the fake** (ARC-06.3), so every deployed environment needs `Provider = DbIp` and a
  `DatabaseDirectory` the API and the worker share (ST-084). Until the first file is downloaded the API answers
  `{ locality: null }`; it does not fail.
- The API memory-maps the file (about 130 MB of file-backed memory per instance; size containers for it). On
  Windows a mapped file can't be deleted, but the job only deletes the third newest file, which the API stopped
  using at its previous reload; on Linux deletion is always allowed.
- The download has one deadline, `DownloadTimeoutSeconds` (240 s), for headers, body and check. The job runner
  leases a job for 5 minutes and doesn't renew it yet (ARC-04.6), so the worker refuses to start with a timeout
  over 240 s. Raise it only together with lease renewal.
- Each attempt downloads into its own `….mmdb.<guid>.download` file and never overwrites the month's file; the job
  deletes `.download` files older than a day (left by a crash). An unusable newest file (damaged, empty,
  unreadable) is logged as a warning and the API keeps the file it has.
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

**In .NET, `$` in a pattern also matches before a final line break** (BUG-015, 2026-12-10)
- `^\+91[6-9][0-9]{9}$` accepted `+919876543210` followed by a line break, and the send limits took that for a second
  phone. End a pattern that checks input with `\z`.
- JavaScript, Dart and Postgres don't do this: their `$` matches only at the very end unless multiline is on. So the
  web, the app or a CHECK can refuse a value that the API accepts.
- `SearchPlanner.NumberWithUnit` still ends in `$`, which is harmless there: it reads one keyword of a query, and
  `SearchRequestReader` has taken the control characters out (checked 2026-12-10).

**Categories are reached through their cluster** (ST-022, DEC-011)
- The All-categories screens (web `/{locale}/categories`, Android) start from the clusters. A root category with no
  cluster appears only in a search within categories. Every catalog category has a cluster (ST-023 tests it); keep
  it so when adding categories.
- `GET /v1/categories` with no parameter lists **every** root category of every cluster (263 since ST-023), in
  catalog order. Clients go through `cluster=` instead.
- Choosing a category without sub-categories opens its results on the web (`/{locale}/search?categoryId=…`);
  Android opens its results screen with the category (ST-036). The home shortcuts come from
  `taxonomy.clusters.home_shortcut_rank` (migration 0014): change them there, not in code.

**The web results page and the browser's history** (ST-035, DEC-026)
- A history entry whose search has run is marked in `history.state` (`search-arrival.ts`), and only a marked entry
  restores its list and place. `router.refresh()`, a server action or a server patch on this page makes Next.js write
  the entry's state anew, without the mark: Back would then search again from the top. Don't add one here. A reload
  followed by Back or Forward is such a server patch: the store keeps the mark of the entry Back came to, and the
  page writes it back with the kept point below (design note, section 4b; ST-035, 2026-12-11). That needs a render
  after Next.js's answer, which `e2e/results.spec.ts` shows (race 13); if a Next.js upgrade breaks it, that test
  fails.
- Keep Next.js's own fields when writing `history.state`: without them Back reloads the document.
- The entry's state also holds the point of a search from a saved place or a fix (`itsnearbyOrigin`, DEC-026 item
  7). Next.js drops it with the mark whenever its router state comes from the server: `router.refresh()`, a server
  action, a Next.js navigation to the same URL, a reload and then Back to an entry with another query. While the
  entry is on screen `useKeptPoint`'s effect writes the point back, and for an entry Back or Forward came to also the
  mark (`restoreEntryState`; seen in a browser, `e2e/results-place.spec.ts` and `e2e/results.spec.ts`). On any
  other entry, after `router.refresh()`, a server action or a Next.js navigation to the same URL, the mark stays
  lost. So write the URL
  and the kept point only through `results-history.ts`, or the page puts it back; at a sign-out `forgetKeptPoints` (`search-arrival.ts`) makes the
  tab's kept points unreadable and tells it (LOC-01.8, DEC-101); and never put `ownPoint` into a URL, only `urlPoint` (`location.ts`). jsdom has no Next.js
  router, so a unit test can only imitate Next.js's write.
- Every page under `[locale]` loads `results-history.ts` (`HistoryWatch` in the layout), so it hears Back or Forward
  to a results entry from any page and keeps the point and the mark the browser gave it until the site shows
  another URL: after a reload elsewhere, Next.js drops both before the results page mounts. It asks the browser whether
  the entry was left, as `usePathname` in a late part of a page can still say the page before (BUG-072). Keep `HistoryWatch` in
  the layout, as a sign-out must forget that entry (`cameBackTo`) too (LOC-01.8). `HistoryWatch` reads `useSearchParams`, so it has a `Suspense` boundary of its own:
  without it `next build` fails for the pages rendered ahead of time (ARC-07.1).
- In a browser journey, press Back only once the reloaded page is hydrated (wait for something only the browser can
  show, such as the stored place on the chip): before that Next.js doesn't listen for Back, and the URL changes
  while the old page stays on screen.
- A Next.js `<Link>` or `router.push` between results URLs writes the new entry after the page's render and tells
  nobody. `useKeptPoint`'s effect reads the entry again (`rereadEntry`); keep that, or such a link leaves the page on
  "Searching…" (ST-035, 2026-12-11, `use-kept-point.test.ts`).
- Such a push also carries no kept point. So a link on the results page that is another search from the same place
  ("Did you mean" a category, DEC-026 item 12) takes a plain click itself, through `search()`, and leaves a click
  with a modifier key to the browser; its `href` is only for a new tab or a copied address (ST-035, 2026-12-11).
- The server never hears of a search the page pushes itself, so the `category` it named stays an earlier URL's, also
  after Home and Back (seen in a browser). A category the page searches itself is named from `offered-categories.ts`,
  which keeps the offers' names for the tab's life (at most 50, also across a sign-out: catalog names, read only for
  an id the URL holds); a name in component state would be lost on Back after another offer, or after leaving the
  page. The page reads it while rendering, so a new write must be followed by a render (ST-035, 2026-12-11).
- `usePathname()` leaves out a `basePath`, `window.location.pathname` doesn't. `useKeptPoint` compares the two, so
  setting a `basePath` in `next.config` needs that comparison changed first (ST-035, 2026-12-11).
- `history.state` changes before Next.js hands on the URL. Read apart they can pair a new entry's point with the old
  URL, so `useKeptPoint` reads both as one value and takes a new point only with its URL (design note, section 4a).
- Next.js follows the History API only once an effect of its own has run, which on the first load is after the page's
  effects. A URL change from an effect goes through `correctSearchUrl`, which waits for a microtask.
- Next.js hands a pushed URL to `useSearchParams` in a transition, so for a render or two a component can see a new
  value from another store (the chosen area, say) beside the old URL. An effect that then rewrites the URL would undo
  the search just made: `correctSearchUrl` takes the query the effect read and does nothing when the address bar has
  moved on. The unit tests' `useSearchParams` follows the URL at once and can't show this; `e2e/results.spec.ts` does.
- `app/[locale]/search/page.tsx` is a server component and can't import `search-url.ts`, which reaches client hooks
  through `location.ts`. What both need goes in a module of its own, like `uuid.ts`.
- `history.scrollRestoration` is handed on to the next history entry, so the page always leaves it as `auto`.

**Stop `next start` before `next build`** (ST-035, 2026-12-10)
- A server still running on the old build re-renders the home page (it is revalidated every 5 minutes) and writes it
  into `.next`, also after a new build has replaced that folder. The new server then serves a home page that points at
  scripts that no longer exist: nothing on it responds, and most browser tests fail on pages nobody changed.
- Playwright reuses a server already on port 3100 when run locally, so check that none is left, delete `web/.next`
  and build again.
- When other work on the same computer runs browser tests too, give your run its own ports:
  `E2E_PORT=3190 E2E_STUB_API_PORT=5990 pnpm e2e`. It then starts its own servers, and fails if a port is taken. On
  the shared port a run tests the other folder's build, and loses its server when that run ends (ST-119 slice 6,
  2026-12-28: 35 failures, none of them the change's). The addresses are in `web/e2e/addresses.ts`.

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
- **A category is hidden with `is_active = false`, not deleted** (BUG-103, DEC-122, 2027-01-01): lawyers and notaries since 0092. It then
  has no page, list, search word, suggestion or sitemap entry, and no business can choose it. Before you hide another: a business that is
  already in it stays public, can be found by its name and can still be edited, so move or hide it too (an owner who takes the hidden
  category off can't put it back); and look at what its
  `category_rented_items` and aliases answered, since another category may now take the same words. To bring these two back, also delete
  0092's "agreement" row.
- The API matches on `category_aliases.alias`, normalised when the snapshot loads. `normalized_alias` is only
  `lower(alias)` here, and `weight` and `locale` are unused (the search-relevance review of `TextMatch`, ST-020).

**A web sign-out is finished by the API, not by the page** (DEC-097, 2026-12-27)
- The refresh cookie can only be removed by the API, so `signOut()` first notes the sign-out (`lib/sign-out-note.ts`,
  `itsnearby.signOut` in `localStorage`), signs every tab out, and asks the API. The note is `this` or `all` while it waits,
  and `refreshSession()` then answers null; `others` once this browser's session is over but nobody could say whether the
  other devices' are, which stops nothing and is told until the person presses OK.
- `finishSignOut()` asks again, with the token still held or a new one. Called by: every tab that hears "signed-out", so a
  closed tab's sign-out is taken over; `restoreSession()` first at a page load; `verifyCode()` before a new sign-in; a refresh
  that finds the note; `SignOutNotice` when the connection returns or on its button.
- Whatever uses the cookie (refresh, sign-out, verify) runs in `oneTabAtATime` (`lib/one-tab.ts`): the browser's lock across
  tabs, or turns within the tab where there is none (iOS before 15.4) or it is refused (storage denied). It can't be nested:
  a call inside waits for itself.
- With storage full or blocked the note lives in the page only: after a reload the browser is a guest, but the cookie stays.
- **A page can be left while it renews the session** (BUG-070, 2026-12-30). The API takes each refresh token once and ends the
  session at a second use, so the renewal is sent with `keepalive` and noted while it runs (`lib/left-renewal.ts`,
  `itsnearby.renewalBegan`). A page that finds another page's note waits until 3 s after that renewal began, inside
  `oneTabAtATime`, before it uses the cookie: the lock is no help, as a page that is left gives it back at once. Whatever new
  call uses the cookie goes through `oneTabAtATime`, and one that changes it needs `keepalive` too. The 3 s are a judgement, not
  a measurement: a person whose renewal was lost on the way waits that long at the next page, and one whose answer takes longer
  still has to sign in again. A renewal that failed leaves its note too, as the API may have taken the cookie: a sign-in or
  sign-out on another page then waits out the rest of the 3 s. Tried in Chromium only; Safari and Firefox are for the tester before the launch.
- A test of this can't use `page.route`: a scripted answer goes to the page that is gone. `e2e/leaving-page.spec.ts` runs an API
  of its own with a real cookie. By hand, hold the answer back (150 ms is enough): a local API answers too fast to show the fault.
- The consoles show the notice too, inside their header (BUG-063): outside a landmark a screen reader would miss it.

**A page of a console names its tab with `useTabTitle`, never with `document.title`** (BUG-073, 2027-01-01)
- Next's answer to a move comes in parts, and the layout's title is in one of the last: on a slow line it goes in over the title the page has
  set. `useTabTitle` (`src/lib/use-page-title.ts`) names the tab again when another `<title>` element comes in; the error pages'
  `usePageTitle` uses it and adds the brand. It leaves the words inside the element alone: a browser's translation writes there.
- `e2e/tab-title.spec.ts` holds a part of Next's answer back inside the page (`window.fetch`), since `page.route` can only give a whole answer.
  The copy needs the answer's `url`, which Next reads.

**The account menu is one component in three headers** (BUG-063, 2026-12-28)
- `AccountMenu.tsx` is the menu. `AccountNav` puts it in the customer's header; `ConsoleAccount` in the consoles', with "Back to
  customer site" in it. An owner's header ends in `HeaderEnd` (`ProviderParts.tsx`); the staff's is in `StaffMenu`. A console page that
  draws its own frame needs one of the two: `e2e/console-account.spec.ts` opens every `page.tsx` there is and looks for "Account".
- `signOut()` makes the person a guest at once, before the API is asked, so the menu, and in the consoles the whole page, is gone
  while the call runs. `AccountMenu` does it in `flushSync` and then gives the keyboard to the first link to `/signin?`: a guest's
  page or header must have one.
- A page that holds typed text hands `askFirst` to the header (`useGuardedLeave().ask` in `ProviderShell`). "Your data" and
  "Back to customer site" need no guard of ours: they are in the other root layout, so the browser loads a page and `beforeunload` asks.
- **Where the menu opens is each header's own rule** (BUG-093, 2026-12-31). In the customer's header it is placed by the row that holds
  the button (`header.top nav`), in the owner's by the button, which stands at the end of its row, and in the staff's it lies in the page.
  A button that can stand at the left can't place it. `strayMenu` in `e2e/console-account.spec.ts` looks at all three, also at larger text.
- In the staff's console the choices lie in the page (`staysOpen`), as over the links they half cover one. Such a menu must not
  close when the focus leaves it: the page would move between the press and the release, and the click land on nothing.
- `ForOnePerson` begins the staff's pages anew when a person signs out, as `ProviderLocaleProvider` does for owners. State that must
  outlive a sign-out can't live under it.
- Tests: `src/test/session-store.ts` is a session that changes while the page is open. A fixed `useSession` can't show what a
  sign-out leaves behind.

**Web builds need `NEXT_PUBLIC_API_BASE_URL`** (ST-013)
- Without it the browser calls `http://localhost:5080`. Every build outside local development must set it (ST-084).
- It is fixed into the build, on the server too. `WEB_SERVER_API_BASE_URL`, read when `next start` runs and never sent
  to the browser, comes first on the server: the e2e tests set it to an address with no API (BUG-017).

**Mobile builds need `API_BASE_URL` and `WEB_BASE_URL`** (ST-005, ST-014)
- `--dart-define=WEB_BASE_URL=…` is where the sign-in screen opens the Terms and Privacy Notice
  (`/{lang}/legal/terms|privacy`, 404 until ST-080). The default is `http://10.0.2.2:3000`, the web's `pnpm dev` seen
  from the emulator. A release build with either URL not `https://` stops at start (`ensureReleaseConfiguration`);
  CI's release build sets both to staging placeholders, and ST-084 must set the real ones.
- `WEB_BASE_URL` is also the origin of the profile's Share link (`{WEB_BASE_URL}/{lang}/b/{slug}-{id}`, ST-043), so
  at ST-084 it must be the production web site with no path, the same address as the web's `WEB_SITE_URL`. Share is
  hidden when it isn't an https origin, so a development build has no Share button.

**The mobile session** (ST-014, DEC-009)
- The refresh token lives in the Android Keystore / iOS Keychain (`flutter_secure_storage`), the access token only in
  `SessionNotifier`'s memory. Anything that calls a signed-in endpoint gets the token from
  `ref.read(sessionProvider.notifier).accessToken()` every time (it refreshes 30 s before expiry); don't keep it.
- Refreshes, sign-in and sign-out run one at a time (`_exclusively`): presenting a rotated refresh token twice
  revokes the whole family (DB-01.2). Code that already holds that lock must use the `…Locked` methods; calling
  `accessToken()`, `refresh()` or `signOut()` there would wait for itself. A background isolate (push, later) must
  not refresh on its own: it would race the app's refresh.
- The session is restored once per app start (`ItsNearbyApp.initState`). With the API unreachable the app shows the
  guest view and keeps the token; it tries again on the next start, not on resume.
- Sign-in is a sheet (`SignInSheet`, ST-097, 2027-01-01). Back, its cross and a tap beside it ask `PopScope`, which waits while a
  request is in flight. **Flutter's drag-to-close doesn't ask `PopScope`:** `_HeldWhileBusy` takes the drag for that time. Do the same
  in any sheet that must not be left half done.
- **The page behind a sheet goes on living** (a page behind a page is paused): it asks the API again as soon as the session changes.
  So a code that worked gives a `ConsentsMissingSession` until the consents are saved, which every page treats as a guest's;
  otherwise a new account's first requests get 403 `consent_required`. In tests, `signInWithCode` does both steps.
- A snack bar shows behind a sheet: say it in the sheet (`consent_boxes.dart`).
- **The code's six boxes are one clear `TextField` over six drawn ones** (`code_boxes.dart`). The theme's field edges must be switched
  off one by one (`enabledBorder`, `focusedBorder`), which a test without `brandTheme` doesn't show.
  If the code worked but saving the consents failed, leaving or "Change number" signs that session out (Android
  differs from the web here, which keeps the session; ID-02.0).
- `ensureSignedIn(context, ref)` (`features/account/sign_in_screen.dart`) is ADR-12's return-to-action: ST-043's Call
  and Directions await it and go on only when it is true. For a `ConsentsMissingSession` it opens the consent step
  alone (`SignInScreen(isConsentsOnly: true)`); leaving it unfinished signs that session out, as in sign-in.
  What goes on after it needs a `context` and `ref` that outlive the sign-in: the results read their list again then, so
  a card's action runs in `CardContactRunner`, over the list (BUG-047, 2026-12-28).
- Since ST-043 a signed-in user is `SignedInSession` or `ConsentsMissingSession` (ID-02.0, DEC-006): the second is a
  session whose required consents the API says are missing, found at start (`GET /v1/me/consents` after the
  refresh) or from any signed-in call's 403 `consent_required`. It shows the guest view (Sign in, no account
  results) until the consents are recorded. Use `session.account` to read the user of either; a `switch` that
  matches only `SignedInSession` treats it as a guest, which is the safe reading.
- Signed-in calls go through `readSignedIn` / `sendSignedIn` (`_withToken`). A 401 is tried once more with the token
  that replaced the refused one (`_replacementFor`: the token another call already got, else one refresh), so
  several calls refused on one token rotate it once. Never add a second retry or retry a non-401: a 401 is refused
  before the handler runs, other errors are not.
- The access token's deadline is the phone's arrival time plus `accessExpiresAt` less the answer's `Date` header
  (the server's clock), believed only when that lifetime is positive and at most an hour; otherwise the phone's
  clock against `accessExpiresAt`, as before (ST-043 architect §9). Test fakes that answer tokens must send a `date`
  header to exercise this (`test/support/identity_api.dart`'s `serverNow`).
- Every answer is read through `SessionNotifier._read`: a success body of another shape (a proxy's web page, a field
  missing or of another type, a time that doesn't parse) becomes `ApiProblem(status, 'unknown')`. New calls must
  use it too; a cast of `response.data` would throw a `TypeError`, which `on Exception` handlers don't catch, and
  the app would stay on "checking the session" (architect review, ST-014). A field it can't read is also reported
  with the request path, never the body (it can hold tokens; a `FormatException` is reported without its source).
  A body that isn't a JSON object is not reported (nearly always a proxy's page or an empty body). `_unexpected`
  keeps `answer.statusCode!` with a comment rather than the review's `?? …`: Dio always sets the status, and a `??`
  would be a branch no test can reach.
- `reportError` never throws (a reporter that fails prints only its error type), so reporting from inside error
  handling or the session lock can't undo that handling or leave the app stuck.
- The stored token is deleted before the guest view shows. When the Keystore refuses, the session stays shown and
  `signOut()` throws: "Sign out" shows the generic message and stays, and the sign-in sheet's sign-out on leaving
  is reported.
- `reportError(error, stack, context)` (`lib/core/error_reporting.dart`) is for errors the app handles but the team
  should see: an answer field it can't read, and a Keystore that refuses at start, in sign-in or in sign-out (the
  API's own failures are not reported; the API has telemetry). It goes to `FlutterError.onError`, where crash
  reporting will hook in. In a `testWidgets` test a reported error fails the test unless the test takes it
  (`tester.takeException()`); in a plain `test` use `collectReportedErrors()` (`test/support/test_app.dart`).

**Evidence photos lose their metadata at scan (ST-052 slice 4, design §19, §26; 2026-12-16)**

- The stored evidence file is not the uploaded one: `MetadataStripper` rewrites a JPEG or PNG with only what decodes
  it, so its size and SHA-256 are the stripped file's. A JPEG's turn (EXIF Orientation 2 to 8) is the one tag
  written back, as an EXIF segment of its own after JFIF, so portrait photos stay upright for staff.
- A PNG's turn (an eXIf chunk) is dropped with the rest, so a turned PNG shows on its side. Phones save photos as
  JPEG; if turned PNGs turn up in evidence, write the turn back as a one-tag eXIf chunk before IDAT the same way
  (architect MINOR on slice 4, fixed for JPEG only).
- `ExifOrientation.Read` walks the JPEG's segments again after the strip's own walk. Both stop early (the read at
  SOS) and evidence is size-capped, so it is left as is; pass the walked segments in if the strip shows in scan
  timings (architect NIT on the slice 4 follow-up, 2026-12-16).

**An uploaded file can be two objects in the store, and its row names one** (`StoredObjectKeys`, BUG-078, 2026-12-30)

- The upload lies at the key its owner got a URL for; the scan makes a copy under `scanned/`, and the row names the copy only once the file
  is READY. To delete a file, call `storage.DeleteFileAsync(objectKey, ct)`, which takes both from either key. `DeleteAsync` deletes the one
  key it is given: right for the upload of a file that is kept, wrong for a file that goes.
- **A statement that marks a file deleted also sets `upload_key_swept_at = NULL`.** That puts the file back in reach of the hourly
  `media.unfinished-upload-cleanup`, which deletes both objects again 70 minutes after the deletion: a scan may still have been running, the
  upload address may have been used again, or `media.delete-object` may have given up. Without it a file that had been swept while it was
  kept is passed over. The purge of uploads never completed is the one exception: it marks them swept, as their addresses had long expired
  and none was ever scanned.
- The sweep's `WHERE` and the index `ix_media_unswept` (0089) say the same thing: change them together.
- 0089 marks files deleted earlier to be swept again. The release before it would take one of them for a file it kept: delete its
  upload only and mark it swept, so a scanned copy would stay. That matters only where the old worker still runs after 0089. No
  such place exists, as nothing was deployed by then; run the migration's `UPDATE` once more if one ever does.
- **For ST-084:** deleting is final only while the store keeps no older versions and no backup of the evidence. Keep versions off for the
  evidence bucket, or give them an end (security review BUG-078, S-3 and S-4).

## 5. Open items by story

Remove a story's section once its items are done.

### BUG-100 barred words (slice 1, `fix/bug-100-barred-words`, 2027-01-02, DEC-132; design `Docs/design/BUG-100-barred-words.md`)

- **A new statement that writes a public text needs `TextHolds.CheckAsync` after it,** in the same transaction (`ProviderTexts`,
  `OfferTextCheck.CheckAsync`). Without it, a trigger marks the row as not checked (`words_list_version` 0) and the job reads it within five
  minutes. From slice 2 on, an unchecked text isn't shown until then. A new column with a public text goes into the trigger of migration 0099 (in a
  new migration) and into the table's `TextsSql`.
- **`touch_row` passes over an update that changes `words_checked_at`:** it moves neither `version` nor `updated_at`. So never set that column in
  the same UPDATE as a change of the shop's.
- **A changed word list needs a higher `ScreenedText.Version`** (a test compares the hash). Every stored text is then read again. The lists of
  `BarredWords` are part of it, and changing those needs a higher `StarterPlaceRules.Version` too.
- **Test and performance seeds** that write these tables by SQL leave their rows unchecked. That has no effect until slice 2, which must mark
  them as checked.

### ST-083 starter listings (slice 1 of 4 built, `st-083-starter-listings`, 2027-01-01; design `Docs/design/ST-083-starter-listings.md`, DEC-124)

- **How to run it:** `infra/starter-listings/README.md`. A file of the map holds people's phone numbers and names: never in the repository, a
  test, a log or a message. Tests use invented places.
- **Whoever reads public businesses without `provider.v_public_branches` asks `StarterListings.VisibleSql` too;** else starter listings show
  while the switch is off. Four do today (`ClaimService`, `DuplicateFinder`, `ProfileStore`, `AddressMatches`). **The next migration that
  replaces the view carries 0094's last condition on,** word for word: `StarterListingSwitchTests` compares the two.
- **A change to the kinds, the words or the tags** (`StarterKinds`, `StarterHomes`, `StarterStreets`, `StarterPlaceRules`, `BarredWords`) takes
  a new `StarterPlaceRules.Version`. `A_change_of_the_lists_takes_a_new_version_of_the_rules` fails until both values are written anew. `BarredWords`
  is shared on purpose: BUG-100's screen of names and items is to use it, so a word added there counts here as well.
- **A `read` ends every listing whose place the file lacks.** So a test that stores a file starts with no starter listing and takes its own away
  (`StarterListingTestBase`), and a file for a part of the city would end the rest: always the whole query.
- **The rules on the real file** (35,179 places): 8,024 listings, stored in about a minute; a second run of the same file changes nothing. Read
  the file of names after each change of the words: the first look found 16 that shouldn't have been let in.
- **`BarredWords.WordsOf` also makes the keys by which names are compared, and those that go into the hashes of a removal.** Once a removal is
  stored, another way of cutting a text into words lets that shop back in: `The_stored_hashes_stay_what_they_are` then fails.
- **Before slice 2 shows anything:** a map point still counts as an exact place in the listing's score (`ListingCompleteness.OfBranch`), as the
  view says only whether a place is approximate. Design §9.3 says it earns no share.
- **Before slice 3 lets staff remove one:** sending in and approving a claim don't yet refuse an archived business, `read` leaves a listing with
  any open claim, the console has no word for the source `OSM`, and `StarterRemovalKeys` doesn't say which version a removal is written with.

### ST-120 a photo from someone who has no shop (2026-12-29; design `Docs/design/ST-120-work-photo.md`, DEC-108)

- **Which photo a claim takes is the API's answer:** `requiredEvidence` names `WORK_PHOTO` only while `EvidenceRules.NeedsShopPhotoSql` is
  false: no shop on record, and not a verified business. The web and the app offer what it names; keep it so, and give a client no rule of
  its own. The answer is worked out at each read, so whoever still has an old claim reads it too: say nothing of the business in it that
  they shouldn't learn.
- **A shop can be added after the claim was sent:** a draft's creator may add branches while staff decide, and staff may link the claim to a
  listing with a shop. The submission's check can't see that. The case says it by the signal `SHOP_WITHOUT_PHOTO`, which is no bar. After
  the approval nothing asks for a photo of a first shop (DEC-108 item 5).
- **Another kind of evidence** needs: the check on `provider.claim_evidence.evidence_type` (a migration), `EvidenceTypes` and
  `EvidenceRules`, the console's `EVIDENCE_TYPE_LABELS`, the web's `evidence-upload.ts` with its words in `copy-claims.ts`, and the
  app's `evidence_chain.dart` and `claim_text.dart`. Only a storefront photo keeps its location: say so for the new kind as well, and
  read the privacy text beside the upload again.

### BUG-051 the page for businesses (2026-12-29; design `Docs/design/BUG-051-for-business.md`)

- **Its sentences are promises, and other work can make them untrue.** `web/src/lib/copy-business.ts` says that a listing is free
  for up to 5 branches, that no payment changes the order of results, that nobody takes a commission, that a code comes by
  WhatsApp, which documents a claim needs, how long the check takes, and which kinds of business can't join (DEC-078). A change to
  any of these changes the page in the same PR, as ST-120 did with step 3. Next: the first paid stream of DEC-114.
  Since 2026-12-31 the page says "When we add advertisements, each will be marked “Ad”…", and "Good to know" on a
  category's page (`copy-profile.ts`) says "Advertisements, when we add them, will be marked “Ad”…". The change that shows
  the first advertisement says both in the present, and draws it as both promise: marked “Ad”, and apart from the results,
  so that "Are these results paid for? No." holds beside it. The Terms and "Does PeekNear charge me?" change when the first
  paid stream is switched on (`Docs/delivery/proposals/monetization.md` §11).
- **"For businesses" is `ForBusinessesLink`,** which leads a guest to the page and a signed-in person to `/provider`. Use it on the
  customer site in place of a link to `/provider`: until the session is known it is a guest's link.
- **A new customer page with an address of its own** goes into `PATH_WITHOUT_LANGUAGE` (`middleware.ts`), into
  `sitemap-entries.ts` when search engines may list it, into `CUSTOMER_PAGES` of `accessibility.spec.ts` (axe, and 200 % text)
  and into the pages of `legal-links.spec.ts`. No test asks for these four. The two lists of pages for error reports (ST-088,
  below) have one.

### BUG-052 the footer of the customer pages (2026-12-29)

- **`SiteFooter` is in the customer pages' root layout,** after `main`: a new customer page has it without doing anything.
  Never put one in a page. The consoles have a root layout of their own, and no footer.
- **What stays at a phone's foot leaves its room on `body`, not on `main`** (`profile.css`, the Call bar): the footer comes
  after `main`, so room kept in `main` lets the bar cover the footer's links. `e2e/legal-links.spec.ts` looks what is on top of each.
- **A page where people write is named in `isWritingPage`** (`lib/writing-pages.ts`: sign-in, a complaint, "Report wrong info").
  What they wrote is in the page's memory alone. So signing in there only closes the sheet, where elsewhere it loads the page
  again, and the footer's links open in a new tab. The form follows `useSession`, as no reload tells it who signed in, and is in
  `ForOnePerson`, which empties it when that person signs out.
- **Most customer pages are 960 px wide; the results and a shop's page are 1160.** The footer follows by the class of `main`
  (`globals.css`); a third wide page is added to that rule.
- **A page in English alone is named in `isEnglishOnlyPath`** (`lib/offered-locales.ts`): the middleware sends `/kn/…` there
  with a 308, and the header offers no other language on it.

### ST-092 one-time key on every script (DEC-094, 2026-12-26)

- **No page is stored; the API's answers are.** `middleware.ts` makes a nonce for each response, so both root layouts are
  `force-dynamic`. A read keeps its answer only if it names its time (`next: { revalidate }`, or `guestRead`): on a rendered page
  a plain `fetch` is asked for on every view.
- **A new file in `web/public`, metadata route or route handler goes into `FILES`** (`security-headers.ts`), or it answers 404;
  `middleware.test.ts` reads the folders and fails until it is there. A new page needs nothing.
- **A new inline or third-party script is refused** unless it carries the nonce: use `next/script`. Every browser test fails on
  a refusal, through the `test` of `e2e/watched.ts`, which the lint asks for in place of Playwright's.
- **A link's page is fetched ahead whole only with `prefetch`,** as no page is stored; the logo's has it. It costs the server a
  page, so give it only to a link that most visits use.
- **A page under a `loading.tsx` can't answer 404:** its frame has gone with a 200. That is why the middleware itself answers
  addresses without a language or console (`/fr/search`), from `[locale]/[...rest]`.
- **A middleware that throws takes every page down now,** not the consoles alone.
- **For ST-084:** Cloudflare stores no HTML and adds no script (Rocket Loader, e-mail hiding, Web Analytics); each deploy checks
  that a page's header and body hold the same key and that the next fetch holds another; the headers are set at the edge too, as
  Next.js answers a malformed address (`/en/b/%E0%A4%A`) with none.

### ST-071 reports of wrong information (DEC-093, 2026-12-26)

- **No job moves a report case.** `staff_from` says from when it is the staff's, and a round (`shop_asked_at` set, no answer) whether
  the shop may answer. Ask `ReportTurn`; don't add a status for "with the shop".
- **`POST /v1/reports` must never learn who sends it.** It is `WithoutUserLogScope`, the web sends no token and no cookie, and the
  device's id (`itsnearby.reportDeviceId`) and key (`GuestKeys.ReportKeysOf`) are used for nothing else. Don't reuse the ones of
  sign-in or grievances: a report could then be joined to a person's phone number.
- **Staff routes about a business check `IBusinessParties`,** in the list, the count and the case itself (J10).
- **Three people's open "suspicious or fraud" reports lower a shop or an item in the search** (ST-119, DEC-104), until staff
  decide or 24 hours pass. The search asks `ISeriousReports` at each ranking, so nothing is stored on a document and nothing
  is indexed again. Never add the fact to an answer, a log of the owner's or an event: only staff may know it.
- **The room for the fixed call bar is on `main`,** not on the profile, as the report link comes after it (`profile.css`). Whatever
  is added last on those pages is checked against the bar by `offer-page.spec.ts` and `profile-offers.spec.ts`.
- **On Android each purpose has its own device id** (`SecureDeviceId`, a key each): `itsnearby.deviceId` for signing in,
  `itsnearby.reportDeviceId` for reports. `ReportApi` calls `dioProvider`, which sends no token; don't move it to the session.
- Android's words are the web's: change both, `copy-report.ts` and the two `.arb` files.
- **The item on a staff report is the public card itself** (BUG-055, 2026-12-30): Trust asks Catalog's `IOfferCardSource` for it
  and builds none of its own, so staff read the price a customer reads. It is asked for after the case's connection is given
  back: Catalog opens another, and two held by one request can use up the pool.
- A staff table that reads as cards on a phone has the class `report-table`, `data-label` on each cell and explicit roles.
- **Open, small (architect hook on the merge into ST-115, 2026-12-26):** `StaffReportActions.AskShopAsync` calls
  `ReportTargets.FindAsync` without its transaction, and `ShopReports.EditableAsync` checks one branch at a time (up to 50).

### ST-114 PGs and places to stay (DEC-091, 2026-12-26)

- **A category is a stay when it defines the attribute `stay_food`** (migration 0074), and a stay is a rental too. The API
  (`StayCategories`, `StayRules`), the owner's forms and the pages all read that; a business is a stay by its first category.
- **"Women only" depends on `SERVICE_AREA_ONLY`.** Don't add a flag that hides a storefront's address: some twenty places read
  the location type. If a branch's location type ever becomes changeable, check its rooms for women first (`StayRules.Check`).
- **Of `stay_*`, only `stay_for` and `stay_sharing` are searched** (`OfferDocumentSource`): "Wi-Fi: true" would match every
  room. Don't start another attribute's key with `stay_`.
- **A room has no brand or model**, so two rooms of a kind need two names. The new form clears a typed brand when a stay is
  chosen (`withCategory`); the edit form keeps a saved one, because clearing it there would change which item it is.
- The periods a rent can be in are the category's own (`rental_min_period`'s values): a PG has none by the hour.

### BUG-054 the owner's pages in each business's own words (DEC-112, 2026-12-30)

- **Write the general sentence first, in the page's own copy table; a kind's own goes into `copy-owner-kinds.ts` under the same key with
  `.service`, `.rental`, `.stay` or `.areaOnly`.** `tpAs(locale, speaker, key)` says the kind's words where there are any, else the general
  ones. So a new sentence with "product", "stock", "SKU" or "shop" in it needs its endings, and nothing reports a missing one.
- **Three things decide whose words, and they differ on purpose.** The list and Today: the business, by all its categories
  (`useBusinessWords`, read once by the shell). A form or a row: its category (`categoryKindOf`). Hours, the QR page and the branch page:
  whether customers see the address (`addressSpeakerOf`).
- Until the categories are read, or when they can't be, the pages say the general words. A component drawn without the shell in a test does
  too: pass `words` to `renderNew` and `renderEdit`, or wrap it in `BusinessWordsContext`.
- **A service has no Brand and Model boxes** (`takesBrand`), but the edit form draws them for one saved with either (`drawsBrand`): clearing a
  brand there would change which item it is.

### Shop words, and the second look of a search that finds nothing (BUG-007, 009, 011, 012, DEC-110, 2026-12-30)

- **"Shop", "store" and the like are rows** (`search_synonyms.kind = SHOP`, migration 0088), read by `ShopWordFinder`. "Angadi" and "ಅಂಗಡಿ" are
  FILLER rows too, so they never become keywords. A new word for a shop is a row, not code.
- **In a search for shops, a branch isn't yet a shop.** A SERVICE_AREA_ONLY business has nowhere to go to, and a HYBRID one's premises may be
  outside the radius. `SearchCandidate.HasPremisesNearby` tells them apart, in the order, in the count of a ring, and as
  `storefront_meters` in the SQL of the count and the cut: change them together.
- **`CatalogWords` decides what a word is**, from the names and aliases of categories, what they rent out, and the synonyms. It is built with
  the vocabulary, so a new alias changes three things: which shop word is part of a name, what a misspelt word becomes, and which words a
  second try may leave out. An alias with a common English word in it ("best") makes that word "known" everywhere, unless it is a filler, a
  shop word, a rental word or one of `JoiningWords`. A new word of those kinds hides every category word that sounds the same: when it does,
  `ShopSearchTests.The_words_of_categories_that_name_nothing_are_only_these` fails and shows it.
- **"Products", "items" and "things" are known words that a second try still leaves out, unless the query names a category** (BUG-091,
  `CatalogWords.IsGeneral`, design §3.4). A new one goes in that list only if the query means the same without it, in every category;
  `ShopSearchTests.A_general_word_is_never_all_that_a_category_is_called` reads the catalog's terms.
- **To try a query for the second look, take one that names no category.** One that does ("best plumber", "plumbar", which is an alias too)
  finds the category's shops at the first look, whatever its other words.
- **A search holds its one connection through all three tries** (`CandidateFinder.LookAgainAsync`), and they share one `ReadTimeoutMs`. Don't open
  another connection there (DEC-025).
- **Words the catalog doesn't have are looked up in the offers' titles, but only when it knows none of the query's words** (BUG-084,
  `ListedWordsQuestion`, `SearchSql.OfferedWordsSql`), and only in offers within the search's widest radius. So a new alias for one of them ("dal") changes what "toor dal urgent" searches: only "dal".
- **A typed word that is only inside a longer word of the title doesn't count as similar** (BUG-085, `SearchSql.InsideAWord`): "cement" isn't
  "replacement". So "lock" doesn't find "padlock", nor "bike" "motorbike", by the title: give the words a
  synonym, as "lock" and "brush" have (BUG-094, migration 0090). A word with a digit is let through, for model numbers.
- **A product word as a category's alias takes the services of that thing with it** (BUG-094): with "lock" as an alias, "lock repair" asked for a
  product, and the locksmith was gone. Give "<thing> repair" a synonym that expands to a name of the service's category ("key maker"). Not an
  alias: aliases also match by likeness, and "clock repair" is like "lock repair" (0.64); synonyms match by text or sound only.
- **`query.searchedFor` is set only when other words found something**; `raw`, the report of searches that found nothing and the recent searches
  keep the typed words. Cursors are at version 4: they hold the words that were used, so page two reads the same search. An older cursor
  answers 400 `invalid_cursor` during a rolling deploy, as with every version before.
- **The groups are drawn in the order the API sends them.** Web had its own fixed order until now; Android never did.
- **Test data for a second look:** a branch's document also holds its category's name and aliases ("Kirana & general store" puts "store" in it),
  and a title that only resembles the typo already matches ("carpentar" finds "Carpenter works"). Put the word in the description, in a
  category without it, or the first look finds the document and the second never runs.

### ST-113 rental words in search (DEC-090, 2026-12-25)

- **"Bike on rent" is read by `RentalFinder`** from two lists in the taxonomy (migration 0073): rental words
  (`search_synonyms.kind = RENTAL`, by exact text) and `category_rented_items` ("bike" → self-drive rentals). A new thing or
  a new way to say "on rent" is a row, not code. Its terms are stored as `QueryText.Normalize` writes them; a test checks.
- **Don't add "sofa rental" as a category alias.** Typeahead and "Did you mean" read aliases; a rented item is read only
  beside a rental word.
- **Then only the categories that rent it out are searched** (`SearchPlan.FilterCategoryIds`). A shop with "Rentals" in its
  name but filed under another category isn't found by a query with a rented item in it.
- `Normalized` keeps the rental words and `Keywords` doesn't: reports use the first, the search the second.
- **`dart format` before `flutter pub get` reformats every file** at the default width, as the settings can't be read. Run
  it again afterwards.

### ST-112 rentals in search (DEC-088, 2026-12-25)

- **A search card's `rental` is read from Catalog when the page is answered** (`IRentalCardSource`), never indexed. Don't
  add availability to `search_documents`: a copy goes stale without an event.
- **Android keeps a search's first page for 24 hours** to show offline. A fact that ends on its own (an availability, a
  live status) can't be shown from it as current: `ResultCardView.isKept` says the page was kept.
- `SearchCollaborators` needs an `IRentalCardSource`; a test that builds its own container registers `TestRentalCards`.

### ST-111 rental availability (DEC-086, 2026-12-25)

- **What a rental reads as is worked out at each read** (`RentalAvailability.StateOf`), from the owner's last word and the
  `AVAILABILITY` window in `taxonomy.freshness_policies` (5 days). `OfferRows.ListAsync` states it again in SQL for
  `freshness=STALE_AVAILABILITY`: change both together.
- **The taxonomy won't load without that policy row** (migration 0071), as for the other three. A test that builds its own
  snapshot needs it too.
- Dapper takes no `DateOnly` parameter here: pass `ToDateTime(TimeOnly.MinValue)` and cast to `date` in the SQL.

### ST-110 rental offers (DEC-085, 2026-12-25)

- **A category is a rental when it defines the attribute `rental_min_period`** (migration 0070). The API, the owner's form,
  the item's page and the QR standee all read that. To make another category a rental, insert the seven `rental_*` rows and
  set its price types to `FIXED` and `STARTING_AT`; no code changes.
- The rent's period is the price's unit, in English lower case (`day`); the page writes the Kannada one.
- `rental_*` values are left out of the search text on purpose (`OfferDocumentSource`): they would match every rental. So
  don't start another attribute's key with `rental_`.
- The product form's groups are cards since this story: a legend is floated so that it sits inside its box. Give a new
  group the class `offer-group`, with the legend first.

### ST-098 QR standee (DEC-083, 2026-12-24)

- **Off until `WEB_QR_STANDEE=on` and `WEB_SITE_URL` are both set** (https, or localhost to try it). They are read per
  request, so no new build. Before switching it on: the owner confirms the name and the domain (DEC-081).
- **Never change or drop `/b/{branch id}`** (`standeeAddress`): it is on paper. The middleware sends it to the reader's
  language, and the profile page to the address with the name. A domain change needs a redirect from the old domain.
- The browser tests print to PDF in Chromium only. Before switching it on, print both sizes from a real Android phone and
  an iPhone, and scan the paper: Safari has its own rules for paper sizes.
- A business that is all places to stay prints "Scan for rooms and rent" (DEC-112).

### ST-088 error reporting (DEC-080, DEC-118, ADR-18, ADR-19; the API and the web 2026-12-24, Android 2026-12-31)

- **A new page of the web goes on `PAGES` (`web/src/lib/faults/pages.ts`) and `ClientErrorRules.Pages`**, or a test of the
  web fails: `pages.test.ts` compares its list with `web/src/app/**/page.tsx`, `contract.test.ts` with the API's. Until the
  API knows a page, its faults say `unknown`, so a web deployed first is still heard. The catch-all page is on neither list.
- **`POST /v1/events/client-error` skips the guests' limit** and has its own (`Analytics:ClientErrors`), so a failing page
  doesn't use up the visitor's searches. Each API replica counts its own.
- **A report's fields are from lists or strict shapes.** To send something new, add a rule in `ClientErrorRules` with a test
  that a phone number and a sentence are refused. Never log a refused value, only its field.
- **An API path in a step is matched against our own routes** with every parameter as `{id}`; any other becomes `unknown`.
- **Call our API from the web with `apiFetch`, not `fetch`**, so the call is a step in a report. Beside a "could not be read"
  warning, call `reportUnreadable(code)`; both are safe in server pages.
- **A new page, code, error type or kind of failure goes on both lists**, the web's (`web/src/lib/faults/`) and
  `ClientErrorRules`: `contract.test.ts` compares them. Deploy the API first, as it refuses a type or kind it doesn't know.
- **Never call `fetch` for a side matter while a page is drawn on the server**: the visitor waits for it. Queue it, as
  `server.ts` does. (No page is stored since ST-092; for one that is, Next.js would also stop redrawing it.)
- **The web server's sender runs in the middleware's runtime too, on purpose:** a middleware that throws takes every admin and
  provider page down, and its faults wait in that runtime's own memory (tried on a build, 2026-12-24).
- **Lines that Grafana refuses aren't sent again.** For a gap there, read the web container's own log for "Web server fault".
- **A script's hash can hold ten digits in a row** (`layout-2001f9663653791a.js`). `e2e/privacy.spec.ts` reads past it; our logs
  mask those digits as a phone, so find the file by the rest of its name. Next.js also cuts a page's data into several scripts at
  any character, a file's name or a number included; the spec joins them first, by the seam as Next.js 15.5 writes it
  (`self.__next_f.push([1,"`). After an upgrade of Next.js, compare the seam with a page's source (BUG-052, 2026-12-29).
- **Never import `report.ts` in a server page**: it brings the browser's session. `server.ts` is for the server.
- **In a test, an error dispatched on `window` with no listener fails the whole run**, though every test in it passes. Break-checks
  need a clean run first, or everything looks caught.
- **Android (slice c) reports only in a build with `--dart-define=FAULT_REPORTS=on` and `APP_RELEASE=<full commit>`**, over https in
  a release build; any other build is silent. Don't switch it on before the lawyer has answered (launch readiness C5).
- **A new page of the app** gets `settings: const RouteSettings(name: AppScreens.…)`, with the name in `AppScreens`
  (`core/faults/fault_words.dart`) and in `AndroidErrorRules.Screens`. **A new call** gets its template in `callTemplates`. Tests of the
  app and of the API compare the lists.
- **The app's lists on the API only grow**, and the API is deployed before the app that uses a new word: people keep an old
  version for months.
- **A release build's stack has no column, and now and then no line** (tried with `dart compile exe`, 2026-12-31). With
  `--split-debug-info` or `--obfuscate` it has no places at all, so ST-087 must not add either without a way to read them again.
- **Riverpod keeps a provider's error to itself**: only a `ProviderObserver` hears of it, not `FlutterError.onError`.
- **To see a crash and a freeze told** (tried on Android 17, 2027-01-01): a debug build with both settings; `adb shell am crash <app>`;
  for a freeze `adb shell run-as <app> kill -19 <pid>` and a tap, and Android closes it after some seconds. The next start tells each
  once. `adb shell dumpsys activity exit-info <app>` shows what Android keeps.
- **`FakeHttpAdapter` answers `/v1/search`, `/v1/discovery/home` and `/v1/geocode/approximate-area` from fields of their own**, never
  through `respond`: a test that holds an answer back takes another path, or sets that field.
- **Starting the reporting leaves a callback waiting for a frame.** In a test it runs at the next frame, which may be another
  test's in the same file: draw one before you count calls.
- Still open: with ST-084, `NEXT_PUBLIC_RELEASE` at build, `OTEL_EXPORTER_OTLP_*` for the web server, and source maps; with
  ST-087, the app's two settings, native symbols and Play's alerts (design §9.5).

### ST-097 the PeekNear look (slices 1 to 5 merged, #203 to #207; slice 6 on `st-097-staff-pages`, 2026-12-24)

- **A new staff page goes in `components/admin/staff-pages.ts`**, once for the menu and the console's home; a test fails
  for one without a page. Its cards come from its shape, as an owner's page does: a `section`, `form` or `dl` directly in
  `main`. The menu shows to everyone, guests too: the API decides who may do what.
- **An owner's page gets its cards from its shape:** each `section` or `form` directly in `main.provider` is a card, and
  the one main button has the class `primary` (a submit button is amber by itself).
- **A field of a new form is a `div.field`** (BUG-049, 2026-12-28): the label, the box, then a hint (`p.muted`) and the
  problem, one under the other, every box as wide as the others and never wider than a phone. The older shapes (a `<p>`
  with a `label[for]`, a label around its box) have rules of their own; there the hint still stands between the name and the
  box: Find your business, the claim's texts and files, the product form, the report. A bare `<label>` beside an `<input>`
  has no rule: the label sits on the box's line. `web/e2e/form-layout.spec.ts` measures ten forms at both widths and at
  320 px, their buttons too; add a new form there. The boxes fill the grid by themselves: a `width: 100%` on them hides
  that the column must be `minmax(0, 1fr)`, or a select's longest option widens the page.
- **A form's messages are `useFieldProblems`, `FormField` and `FieldError`** (`web/src/components`; BUG-050, 2026-12-29).
  The form gives its values and one pure function from them to `{field: message}`; `check()` on a press answers whether
  to send, and `refuseUnseen()` takes what that function can't see in the values: what the API said (a phone number in a
  name), or a half-typed date, whose value is empty. After a refused press a message shows only for the fields that
  press refused: it says what is wrong now and goes when the field is right, an unseen one when the field is edited. A
  field that turns wrong later stays quiet until the next press.
  - The focus goes to the first `aria-invalid` field, so a message needs no `role="alert"`; when the focus was there
    already (Enter in the box) `useFocusOnRefusal` reads the message out. `isAlert` is for a message that comes
    without the focus: the API's answer about a code or a number, the filters' price.
  - Each radio of a group names the group's message in its own `aria-describedby`, and the `fieldset` doesn't: Chromium
    gives a radio no description from its fieldset. The browser test finds a control that is marked wrong and names nothing.
  - A box that lists the problems (`.error-summary`) is a named `role="group"` that takes the focus, never an alert: it gets
    shorter as the fields are put right, and an alert would be read out again over the typing.
  - A wrong box's edge is red through `--edge`, the colour every box draws its edge in: `border-color` lost to
    `.signin input`, a later rule of the same weight.
  - In a test, `fieldErrors()` (`@/test/field-errors`) is every message on the page. A new form goes into
    `web/e2e/form-errors.spec.ts` as well as `form-layout.spec.ts`.
  - The staff's report of searches answers a wrong pair of dates where its table would be, not at the dates.
- **A `fieldset` without a class is a group's box** in an owner's, a staff's and the complaint form. One with a class gets
  nothing from that rule and brings its whole look (`.hours-day`, `.availability`, `.offer-group`).
- **The overview shows one branch's day** (`provider/today`): its live status, by the same `StatusPanel` as the status
  page, and its first five products. A catalog editor gets no status, as they may not read a schedule (S-77).
- **A shared link's picture is `web/public/brand/share-card.png`**, 1200 x 630, drawn from the wordmark in `BrandLogo.tsx`, `pin.svg` and
  Inter by `Docs/marketing/brand/render-icons.cjs`, with the app's logo files: run it when the name changes (DEC-103). A new name's
  wordmark is new paths in `BrandLogo.tsx`, in Poppins Bold at 116 units with letters 3 units closer; the sizes follow `WORDMARK_BOX`. Pages give it with `shareMetadata`; a page with an `openGraph` of its own
  replaces the layout's whole. A new file in `public/` goes into `FILES` in `security-headers.ts`.
- **A session that ends takes the area with it (LOC-01.8, DEC-101), on the web.** `forget` in `auth.ts` runs for a sign-out here or in
  another tab and for a session ended from elsewhere, before the pages hear of it. It doesn't run again while a sign-out waits for
  the API: an area that is there by then is the next person's. History entries can't be changed until someone goes back to them, so
  each kept point says after how many of the tab's sign-outs it was kept (`itsnearby.signOuts`), and an older one isn't read.
- **`SignInLink` opens sign-in over the page** (`components/signin`); use it on customer pages in place of a link to
  `/signin`. The consoles have no sheet, so there it is the plain link. Once signed in, the page **loads again**
  (`loadPage`): contacts, search and the header then start from the session, with the consents recorded.
- **Consents that are missing while someone is signed in (BUG-038)** are asked for in one place. Every signed-in call goes through
  `withToken` (`auth.ts`), which notes a 403 `consent_required` in `missing-consents.ts`; `ConsentsSheetHost`, around the owners' and
  the staff's pages, asks over the page. A new API module needs nothing of its own, but its refusal must not call this code "not
  found", "forbidden" or lost: return `CONSENTS_FIRST` (the same try can be made again), and check `isConsentsFirst` where its words
  would blame the connection. Customer pages don't ask by themselves, as
  searching needs no consents and the API answers such a person as a guest (ADR-12); `SignInLink` does, for someone who is signed
  in (`SignedInStep`). A customer page whose own calls need the consents would have to put `ConsentsSheetHost` around itself.
- **After the consents, a page that had a refused read is drawn anew** (a new `key`), so what was typed on it since is gone; after a
  refused save alone it stays as it is.
- **The code is one field drawn as six boxes** (`.code-boxes`): its letters' width and the drawing go together.
- In the browser tests, `ScriptedApi` remembers a good code as the refresh cookie would, until a sign-out.
- **"Back to results" shows only on the page opened straight from the list** (`web/src/lib/results-return.ts`): the list
  sets a mark as it goes, which lives until that turn ends. A `loading.tsx` or a `Suspense` around a shop's or an offer's
  page would open it a turn later, and the button would never show.
- **On a phone the week's hours wait for a tap** by CSS (`profile.css`), so they are always in the page: a crawler and a
  browser without scripts get them. Which day is today is told in the browser, as the page is cached.

- **The filter form is on the results page twice in the code, once on the screen:** at the side from 1024 px, else in the
  sheet, which is made anew each time it opens. In a unit test, which has no CSS, look inside one of the two.
- **On a wide window the results page is a grid**, and `header.top` is `display: contents` in it, so that the search sits
  in the header's bar. A new direct child of that `main` takes the full width by itself.
- **"Open now" on a card is the API's `openNow`**; `todayHours` only adds the time (`web/src/lib/card-hours.ts`). A list
  restored after up to 30 minutes can be that old.
- **Write an icon's numbers short** (`12.5`, not `12.500`): the privacy scanner reads `12.` or `77.` with three decimals
  as a place in Bengaluru.

- **The name on the web is `BRAND_NAME` (`web/src/lib/brand.ts`)**; a test fails if it is typed anywhere else. The drawn
  wordmark in `BrandLogo.tsx` changes with it. Browser tests may import it too: it is a plain constant.
- **Still itsNearby, until the name is final:** the API's "covers Bengaluru for now"; the WhatsApp message (none is
  registered yet); and the entry in a staff member's authenticator app (`Totp.Issuer`, `AUTHENTICATOR_ENTRY` on the web),
  where a new name would leave the entries people already have under the old one.
- **`pin.svg` changes its edge in dark mode by itself.** Seen in Chromium only; look at it on an iPhone.
- **Every control has a base style** in `globals.css`, written in `:where()` so that any class wins over it. A submit
  button is amber by itself; give a second one the class `secondary`.
- **Amber is never a text colour**: 1.8:1 on white. Links and focus rings are ink.
- **`inter-rupee.woff2` holds one sign.** Inter keeps ₹ in an 85 kB file that every page with a price would load. Another
  sign outside `inter-latin.woff2` falls back to the system's font.
- **A first visit is drawn in "Arial as Inter" or "Roboto as Inter"** (`stand-in-fonts.css`, BUG-075, 2026-12-31): the
  device's own font at Inter's width and height, so that little moves when Inter arrives. A new font or a new weight
  needs new measures. `size-adjust`: draw the words of the customer pages on a canvas in both fonts, each weight by
  itself, and divide Inter's width by the other's; 600 and 700 differ by more than 1 %. The two `override`s are Inter's
  ascent (96.88 %) and descent (24.12 %) over `size-adjust`.
- **Where the stand-ins were measured:** Arial in Chromium on Windows; Liberation Sans on GitHub's Linux, which draws it a
  little narrower; Roboto in Chrome 145 on the Android 17 emulator at 360, 384 and 411 px. **Not on an iPhone, a Mac or an older Android.** Apple lists Arial and Arial Bold as fonts of iOS
  and macOS. Safari takes `size-adjust` from version 17 and the `override`s from 27.3 (MDN's data, 2026-12-31); in
  Chromium the pages stay still without the `override`s too. Where a device has neither font, or its browser no
  `size-adjust`, the page moves as it did before BUG-075. Look at it on the first iPhone at hand.
- **`e2e/first-visit.spec.ts` answers the visitor's area with none,** so it doesn't see the home and the results move as an area
  becomes known (BUG-095, 2026-12-31). A test of that needs an area and an answer for "Nearby".
- **`e2e/first-visit.spec.ts` holds back the scripts, then the font,** and adds up how far the page jumps. It knows the
  test machine's Arial or its twin only: look at Roboto in Chrome on the emulator. A Playwright screenshot waits for the
  fonts, so none can be taken while they are held.
- **What the header shows only after its scripts have run needs its place from the start** (`.account-wait`): on a phone it
  can start a second row and move the page.
- **A row that fits by a pixel or two breaks in one font and not in the next,** so rules on the window's width decide:
  up to 388 px the menu has its own row; up to 409 px the results' quick buttons are 328 px wide, and "Account" has 10 px
  at its sides (BUG-092), as it is wider than the place kept for "Sign in". With another item, or longer words, work them
  all out again. To try a change, multiply every `size-adjust` in the built CSS by 0.97 and 1.03.
- **The build writes some rules twice,** as `-webkit-margin-start` beside `margin-inline-start`. To see a test fail without
  a rule, take both out of the built CSS, and look at what is left.
- **GitHub's Linux draws the same letters wider or narrower than a laptop or a phone:** the quick buttons need over 5 px
  more there. A browser test of what just fits asks for `text-rendering: geometricPrecision`, also on each button, which
  doesn't inherit it; a test that measures the page as it is keeps the machine's own.

### ST-097 the PeekNear look on Android (slice A1, `st-097-android-look`, 2026-12-26, DEC-095)

- **The look is in `mobile/lib/core/look/`.** Colours outside the theme come from `BrandColors.of(context)`; a state or a
  mark of trust is a `StateLabel`, never a `Chip`, which looks like a button now.
- **Slice A2 (DEC-125, `st-097-android-screens`, 2027-01-01): the area is `AreaLine` under a search box,** never in the bar. `LocationChip`
  is that line with its notes, and watches the area by itself.
- **A filter with a quick choice has no chip of its own** (`activeFilters`), but counts in `filtersOnCount`. A new filter needs its
  place in `SearchFilters._with`, `==`, `hashCode`, the JSON (read as off when absent, for a search an older app saved), the API's
  parameters and both of those.
- **Changing the app's mode goes back to the first page** (`AccountButton`): the modes change the page under the others, and the menu now
  stands on the results too.
- **Slice A3 (`st-097-android-owner`, 2027-01-01): an owner's page has its one amber button in `ActionFootBar`,** with the line that tells how it
  went and why it is off. A second action is outlined, in the page (`MainOrSecondButton` where the first of a list is the main one).
- **`FittingRow` measures its words and puts controls side by side only where they fit;** `Segments` is the "one of a few" built on it. A test of
  either needs `setUpAll(loadAppFonts)`.
- **"For how long?" is a sheet over Today** (`showStatusLengthSheet`). The length picked lives in `chosenStatusLengthProvider`, a branch's own,
  while Today shows that branch; `lengthNow` decides what a tap sets, also after closing time and offline.
- **Words in a closed `DropdownButton` aren't found by `find.text`:** a test that a choice isn't offered opens the list first (`chooseType`).
- **A test that taps a card's button calls `useTallScreen`:** the test screen is 600 high, and a list builds only what is near it.
- **A customer's page has a `BrandBar` and a `PageTitle`.** The results of words have no title to see: `ResultsHeading` is read out. The title is what TalkBack says as the page opens: in a bar, an
  image's own label stands apart from the title that names the page, so `BrandLogo` gives its name by `Semantics`.
- **A style given to a control's own theme needs `fontFamily`.** `ThemeData(fontFamily:)` reaches the text theme only: the
  buttons and chips were in the phone's font, and no test saw it, only a photograph.
- **`FilledButton.tonal` takes the filled button's theme**, so it is amber too. One main button a page; the others are
  outlined.
- **Only the weights 400, 600, 700 and 800 are in the app.** Another one falls to the nearest; a test compares the theme with
  `pubspec.yaml`. To make the files again: Google Fonts' `Inter[opsz,wght].ttf`, `fonttools` instances at `opsz` 14, then
  Latin, arrows and the rupee sign.
- **`hasRoomBeside(context)`** says if the letters are small enough to put things side by side; if not, each gets a line.
- **The name is `appName` in the strings**; a string that says it takes it as `{appName}`. `brand_name_test.dart` compares the
  manifest and iOS with it, and refuses the name typed anywhere else.
- **The tests' font is far wider than Inter.** A test of what fits loads the app's own files (`results_header_test.dart`).
- **The logo and the icons are made from the web's files** by `Docs/marketing/brand/render-icons.cjs`; run it again when the
  logo changes.

### BUG-081 who can join (`fix/bug-081-who-can-join`, 2026-12-30, DEC-111)

- **A migration that opens or closes a kind of business changes `web/src/lib/closed-kinds.ts` too,** and its words in `copy-closed-kinds.ts`.
  `closed-kinds.test.ts` fails on any new migration that names `is_closed_to_businesses` until then. The API alone decides what is closed.

### ST-122 a stolen account opens only for its owner (`st-122-owner-proofs`, 2026-12-29, DEC-109)

- **The reason of the latest lock decides** (`EnforcementRules.Opens`), read from the audit log under the user's row lock. A new lock reason
  opens for any unlock reason until it is named there; the console's `OPENS_A_STOLEN_ACCOUNT` mirrors the rule.
- **The proofs are codes in the audit row's diff.** A new diff property is added to `AuditDiff.AllowedProperties` first.

### ST-081 find and suspend (all three slices built, 2026-12-23)

### ST-064 category rules (DEC-078; slice 0 on `st-064-category-rules`, 2026-12-23)

- **A category is closed to businesses by its profile row** (`is_closed_to_businesses`, migration 0069; NULL inherits).
  Opening one is an UPDATE in a new migration, seen within `Taxonomy:CacheSeconds`. A test lists the 23 closed ones, and
  another refuses a category that needs a credential and is open.
- **Every way a business gets a category goes through `ClosedCategories`** (draft, profile PATCH, claim submit, approval). A
  new one must call it too. The PATCH checks only what it adds, so a business already in a closed category stays editable.
- **The refusal's text is English in every language** and names the category; a client keys on `category_closed`. A category no
  longer shown is named by its id, so staff can find the row to fix.
- **Tests that need a business in a closed category insert the row by SQL**, as `ClosedCategoryTests.EnterAsync` does.
- **Migration 0069, not 0068:** ST-081's branch has 0068. The previous release ignores the new column.
- Still open: slices a and b (credentials), after the pilot starts.

### ST-081 find and suspend (slice 1 of 3 built, 2026-12-23)

- **Slice 1 (built): a suspended business or branch takes no provider write** (J04, DEC-076): `422
  invalid_state_transition` with `ProviderRefusals.Suspended`, checked under the locks. A write that locks through
  `BranchAccess` or `OfferAccess` gets it for free; one that locks a business by itself checks `ScopedBusiness.IsSuspended`.
- **A new `/v1/provider` write endpoint fails `Every_provider_write_endpoint_is_named_as_refused_or_open`** until it is
  named there: as refused, with a call in `SuspendedProviderWriteTests` or `SuspendedOfferWriteTests`, or as open.
- **Slice 2 (built): admins suspend and lock** (API-90.14, 90.15). A new change of this kind asks `IStaffEnforcement` first, in its
  own transaction, and returns without a commit on every later refusal, so the grant comes back.
- **A test that suspends by SQL sets `suspended_from_status` too** (0068's CHECK): use `Suspensions.OfBusiness`.
- **Migration 0068 changed while the branch was open, and 0069 reached main first:** recreate a local database that ran an
  earlier 0068, or 0069 without it.
- **For ST-086** (03 §3.1, §3.2): `businesses.suspended_from_*`, `identity.staff_user_lookups`.
- **`IAuditReads` is for staff pages alone:** its codes and notes never go in an owner's or a customer's answer.
- **The owner's pages ask `isSuspended(business, branch status)`** (`components/provider/suspension.tsx`). A new form goes inside
  `ReadOnlyWhile`, which the browser disables whole; the shell says why, once, above every page. A live status can still be
  cleared.
- **The console's form keeps its code's grant and key after a lost answer** (`useEnforcement`), so "Try again" replays the change:
  the code is spent, and a new one would only fail.
- **The scripted API of the e2e answers 401 to what a test didn't script,** which signs the page out: script each read.
- **Whatever adds or ends a user's sessions takes the user's row first** (`UserAccounts.LockAsync`), then the sessions (BUG-080,
  2026-12-29): a refresh, every sign-out, a lock, an unlock and a deletion. Otherwise an `UPDATE` of the live sessions misses the
  one a refresh is adding. A device is its refresh family: the caller's own session may have been renewed a moment ago.
  `SessionRaceTests` hold a row with `RowGate`, which other race tests may use.

### ST-094 real sign-in codes (slice 1 on `st-094-otp-sender`, 2026-12-23)

- **Codes go out on one channel**, `Identity:Otp:Channel` (WhatsApp, DEC-061). A request naming another gets 400, and a
  challenge on a channel no longer used isn't resent (422).
- **All sign-ins share a daily cap** (ADR-07): `Identity:Otp:SendsPerDay` (300, DEC-074), counted in `identity.otp_daily_sends`, one row
  a day (Asia/Kolkata) and channel. At the cap everyone gets 503 with `Retry-After: 900`. Tests and the perf stack
  raise it, as they all count on one day: a test of the cap moves its clock to days of its own (`OtpDailyCapTests`).
- **The day's row is locked last**, after the challenge row and the phone, IP and device locks. A new send path keeps
  that order and counts through `OtpDailyCap` in the same transaction.
- **An open circuit is asked before anything is written** (`OtpDispatch.RefusesWhileProviderDown`): a send that can't go must not
  use a limit, the cap or DEC-005's pause, or replace a code that works. `CircuitBreaker.IsOpen` changes nothing;
  `AllowsCall` does.
- **The per-IP OTP limit counts an IPv6 address by its /64** (`IpPrefixes`), so `otp_challenges.ip_hash` no longer equals
  the same client's `sessions.ip_hash` on IPv6.
- **For slice 2** (hook review, 2026-12-23): send `Retry-After` while the circuit is open; say in the runbook that a raised cap
  holds once every replica has it (until then the gauge can jump between the two); for an hour after the deploy the
  per-IP limit misses IPv6 sends from before it.
- **Neither host starts in Production yet:** `Otp` is still a fake (slice 2). `Adapters:Push:Provider = "Off"` settles push.
- **Missing:** the edge rate limit before the pilot (ST-084), and 01 §1.2's bot check before the public launch. The privacy notice now
  names WhatsApp messages; the lawyer has to see it (C5).

### ST-096 English only at launch (DEC-071, 2026-12-23)

- **What people are offered is one setting; the Kannada code and copy stay.** Web: `NEXT_PUBLIC_LANGUAGES` at build,
  English alone unless it is **exactly** `en,kn` (not `kn,en`, no space) (`lib/offered-locales.ts`). Android: `offeredLocales` in
  `main.dart`. `locales`, `Locale` and `isLocale` still know both languages.
- **New code that links, redirects to or indexes a language uses `offeredLocales`,** never `locales`.
- **`/kn…` moves to `/en…` with a 307, not a 308:** browsers keep a 308, and Kannada is to come back. The legal and
  grievance pages keep their 308, as they are English only for good (DEC-047).
- **The unit tests offer both languages** (`vitest.setup.ts`; the app's `pumpApp`), so the Kannada code stays covered. What
  ships is covered by `english-only.test.tsx`, `english-only.spec.ts` and `app_test`. A new string still needs its
  Kannada key, which may be `english["…"]`.
- **The e2e runs the build that ships:** tests of Kannada pages start with `needsKannada()` (`e2e/languages.ts`) and are
  skipped; layout tests use `WIDEST_LOCALE`. For both languages, build and run with `NEXT_PUBLIC_LANGUAGES=en,kn`.
- **Still in both languages:** place names and business names in the data, searches typed in Kannada, and the provider's
  field for a Kannada name.

### ST-093 files in an appeal (design approved with changes, DEC-066; all merged: #178, #180, #186; IN_TEST)

- **Open, from the architect hook reading slice a in BUG-023's merge of main (b5ea64f5, 2026-12-23)**, for its next change:
  - MINOR: `add_evidence.dart:119` keeps re-reads in one flag, `_isReReading`. When two overlap, the first to end calls
    `onBusy(false)` while the other still reads, so the appeal can be sent before the claim shows the file (S-7). Count
    them, as the web's `filesOnTheWay` does, and test two reads ending in reverse order.
  - MINOR: `claim_screen.dart:104` builds every child at once since it left `ListView`; `ClaimTimeline(history)` has no
    bound. Say the bound here, or page the timeline.

- **Follow-ups from the architect hook** (ST-053 e3b's merge of main, 1770af3e; its findings are fixed in slice w):
  total evidence on one claim is bounded only by its rounds (DEC-066), so check the case view's list against ADR-02's
  growth notes as volume grows; the removed race test
  (`An_attach_and_a_purge_at_once_never_leave_a_held_file_deleted`) could come back as an attach-first test where the
  purge skips the busy claimant.
- **Each round of files has its own 5** (PROV-02.3, DEC-066): a DRAFT counts every file, an INFO_REQUESTED claim the
  files since the latest request, a REJECTED one the files since the rejection (`EvidenceRules.RoundStartedAtSql`,
  the latest history row into the claim's status). A claim can hold more than 5 files in all now; the web's and
  Android's "n of 5" count the round.
- **A rejected claim takes files only while `appealable`**, and the appeal names them (`evidenceIds`, stored sorted
  in `claim_appeals.evidence_ids`, migration 0066). The server hashes the raw body for idempotency, so the clients
  must send the ids sorted and key an attempt on the reason and the ids (design §4.7).
- **Deploy order:** the backend on every replica before the web and Android: an old replica ignores `evidenceIds`
  and answers 201 with the files dropped (design §7).
- **The retention job never waits while it holds rows** (BUG-022): the stamp skips a row someone holds
  (`SKIP LOCKED`) and the purge only tries each claimant's lock, leaving busy ones for the next daily run. A test
  that needs the job to purge must not hold that claimant's lock. Its gauges feed the P3 alert
  `claim-evidence-retention-late` (ST-116 below); the job logs counts of busy claimants and held rows, never ids.
- **The attach limit's `detail` text changed** ("One submission holds at most 5 evidence items…"). The web and
  Android show their own copy for the `conflict` code, never `detail`.
- **Accepted for R0:** security S-3, attach and remove in a loop, two audit rows a cycle (DEC-067).
- **Test data:** `ClaimRetentionTests`' `MoveAsync` and `ClaimSteps.DecideAsync` date the decision back but not the
  files, so with a decision in the past the claim's files count as added after it. Date the decision `TimeSpan.Zero`
  when a test needs files from before the rejection.
- **Web (slice w, #180):** `claim-text.ts`' `roundStartedAt` mirrors `RoundStartedAtSql` from the claim's
  `history` (the latest line into its status; none counts every file), and `isInRound`, `roundFiles` and
  `appealFileIds` follow from it: one source for the count, the limit, Remove and the ids a reply or appeal sends.
  `EDITABLE_STATUSES` and `isRemovable` are gone (use `takesFiles`, `isInRound`). The count shows only while the
  claim takes files: under review a claim can hold more than 5 in all. The appeal's attempt key is
  `JSON.stringify([reason, sortedIds])`. The case page's marks come from `appealMarksOf` (an id that isn't a
  string, or a replica without `evidenceIds`, marks nothing).
- **A claim ever rejected for `SUSPECTED_FRAUD` gives the claimant every file as `SUBMITTED`** (DEC-068, security
  S-5): `EvidenceRules.ClaimantStatusSql`, read from the history, as an appeal's decision replaces
  `decision_reason_code`. Any new read of `claim_evidence.status` for a claimant goes through it.
- **Open, from the UX review of slice w:** W-UX9, English fallbacks on a Kannada page carry no `lang="en"` (every
  string deferred with `english…[…]`, not only these).
- **What sends a claim's files waits for them (W-UX8, S-7, both clients):** Submit, a reply and an appeal are off
  while a file is added or removed **and until the claim is read again**; a cancel or a lost answer during the attach
  also reads it (the file may have joined). If that read fails, the page and what was typed stay, nothing is sent and
  a retry is offered. Web: `ClaimPanel`'s `isFilesBusy` (a count of uploads and removals, or `isReading`). Android:
  `ClaimScreen`'s `_isUploading`, `_isRemoving` and the read's error.
- **Android (slice a, #186):** `ProviderClaim.newFiles` and `takesFiles` are the round, as the web's
  `roundFiles`. The claim screen is a `SingleChildScrollView`, not a lazy list: a lazy one disposes a form out of
  sight, and with it an upload or the end of a removal (S-8). `AppealScreen` watches `claimProvider`, so its count
  follows the claim; the claim screen keeps the typed reason while the person goes back for a file. A `400` with
  files sent means one is gone, as the text's length is checked first: the claim is read again.
- **Not checked on a device:** where TalkBack's focus lands when a successful action removes the button that had it
  (A-UX6); look at it in the tester's TalkBack pass.

### ST-054 Android provider mode (design reviewed, DEC-060; backend, m1, m2a, m2b1, m2b2 and m3a, m3b, the m2b fixes and m3c merged, #157, #161, #164, #167, #168, #170, #172, #173 and #175, 2026-12-22)

- **Open for ST-054, from the architect hook reviewing main's m3c code in ST-053 e1's second merge (cbb290ac,
  2026-12-22), not fixed there:** MINOR `evidence_list.dart:107`: an EvidenceList unmounted mid-removal skips
  `widget.onBusy(false)`, so ClaimScreen's Send and Withdraw stay disabled; call it from `dispose()` after a
  post-frame callback when `_removingId != null`, with a test. MINOR `claim_screen.dart:59`: the account listener's
  `popUntil(isFirst)` assumes ClaimScreen is never the first route; pop to a named Today route or replace with it
  (S-23). NIT `evidence_api.dart:107`: say in the doc comment that a 404 counted as removed is safe only because
  the claim was just read for this account. Follow-ups: `_reReadAndWait` catches only `ApiProblem`; S-18's cleanup
  now relies on ClaimScreen closing on an account switch.
- **Open for ST-054, from the architect hook reviewing main's m3b code in ST-053 e1's merge (6ad11f8a,
  2026-12-22), not fixed there:** MINOR `evidence_chain.dart:263` (`_complete`): when API-60.2 fails after the PUT
  succeeded, the chain ends without a `mediaId`, so Try again uploads the bytes again under the same ticket; keep
  the PUT's success and resume at 60.2. MINOR `evidence_uploads.dart:76` (`leaveAccount`): a run still on its way can
  finish after the account is left and keep its result for Try again; drop answers that come after
  `leaveAccount`. NIT `pick_cache.dart:31` (`read`): the size check and the read are two steps; also refuse when
  the bytes read are over `maxBytes`.
- **Open for ST-054, from the architect hook reviewing main's m3a code in ST-053 follow-ups' merge (726f6c1a,
  2026-12-21), not fixed there:** MINOR `app_kn.arb:391,394`: `mpClaimTypeExisting` and `mpClaimChanged` call a
  claim "ಹಕ್ಕು" where every other claim string says "ಕ್ಲೇಮ್"; use "ಕ್ಲೇಮ್" as the web's KN terms do, and have the UX
  review confirm (AC-m3.7). NIT `claim_screen.dart:73`, `appeal_screen.dart:86`: the live region's `Text(_result)`
  is built while empty, leaving an empty semantics node; build it only when `_result.isNotEmpty` (UX N6).
- **Open for ST-054, from the architect hook reviewing main's m2b code in ST-053 e0's merge (2026-12-21).** Its three
  MINORs were fixed in #173 (2026-12-22): a 412 has Today read the hours again; the summary's
  post-frame callback returns once the screen is gone; `build`'s first-read adoption says why it is safe. The
  `hasClients` guards it also asked for were not added: a save's answer reaches the screen only while it is mounted,
  with the editor's scroll view shown, so the guard could never be false. Still open:
  - NIT: the HTTP status constants are declared in `hours_screen.dart`, `special_checks.dart` and `special_text.dart`
    (move them beside `ApiProblem`); `special_days_screen.dart` imports `undoDuration` from the hours feature
    (move it to a shared provider file; `LoadFailed` moved to `features/provider/common/` in m3a).
  - Follow-ups: the Undo of a delete makes a new key on each tap, so a retry after an unclear answer can add the row
    twice (note it with S-68); confirm that the hours tiles' `maySetLiveStatus` gate is meant to be the hours-edit
    permission (ST-053 a1 gives both to the same roles).
- **m1: Today, the entry rule and "Sign out of all devices"** (`mobile/lib/features/provider/today/`,
  `mobile/lib/core/provider/`).
  - **Provider mode opens on `isProviderModeAvailableProvider`** (`hasProviderAccess || hasProviderOnboarding`),
    which replaced `hasProviderAccessProvider`; tests override it through `testContainer(hasProviderAccess: true)`.
    The mode switch is in the account menu now (both modes), so no screen has a "Provider mode" or "Sign out" button
    any more: tests open the menu by its tooltip, "Account".
  - **Every provider read watches `providerAccountProvider`** (the signed-in user's id), so another account or a
    sign-out drops what was read (security S-3); the chosen business and branch are in memory only.
  - **Only web pages that exist are linked** (`ProviderWebPages`, AC-W2): onboarding, a business, its profile, a
    claim. "Edit branch details" and "Offers and stock" (AC-W1) join when ST-053 slices c and e build those pages.
  - **Today builds again when a live status ends** (`RebuildAt` with `nextEndOf`, INV-06): one timer, to the
    first current status's end; "Recently ended" dropping after 24 h waits for the next rebuild.
  - **`myClaims` reads API-40.21 to its end** (up to 10 pages of 50): the list has no status filter, so an open
    claim can sit behind closed ones. A status filter on API-40.21 would make this one page.
  - **Kannada is deferred** (owner, 2026-12-13): keys with a draft in the UX review's copy table have it in
    `app_kn.arb`; the rest (the account menu, `mpCommonNetwork`, `mpCommonOpensInBrowser`, `mpTodayCloseBusiness`,
    `mpShellBranchNoLocality`, the relative times) fall back to English. The web's `nav.signOutEverywhere.*` are the
    English text in the Kannada table.
  - **Android backup** (security S-10): `res/xml/data_extraction_rules.xml` and `backup_rules.xml` exclude
    `FlutterSecureStorage.xml` and `FlutterSecureKeyStorage.xml` (flutter_secure_storage 11's two files). A new
    store in another file needs its own line. CI's `flutter build apk` checks them.
  - **Widget tests of Today:** intl puts a narrow no-break space (U+202F) before AM and PM; a `Semantics(label:)`
    without `container: true` joins the text of the rows after it into its label; `scrollUntilVisible` may scroll
    another list, so use `ensureVisible` or `dragUntilVisible` on the `ListView`.
  - **In a fresh checkout, run `flutter pub get` before `dart format`:** without the package config the formatter
    can't read `analysis_options.yaml`'s 100-column width and rewraps every file at 80.

- **m2a: live status on SCR-MP-04 and the offline queue** (`mobile/lib/features/provider/status/`,
  `mobile/lib/core/provider/live_status_queue.dart`, `mobile/lib/core/api_reach.dart`; design §9.3, UX B2, M3, M5).
  - **The queue is one secure-storage key**, `itsnearby.provider.liveStatusQueue`, holding `{v: 1, userId, entries}`
    with one change a branch. `LiveStatusQueue` runs every operation in turn. Only the account the session last
    adopted (`ownedBy`, in `_adoptLocked`) may change it, and nobody after a `forget` until the next adoption; a read
    never makes anyone the owner (architect hook review, 2026-12-21). Without that, a tap that failed to connect during a
    sign-out (after the removal was asked for, before the session turned guest) was written after the removal
    (found 2026-12-21; `live_status_queue_test` "after a forget" and `live_status_changes_queue_test` "during a sign-out").
  - **What stops a gone account's work** (`LiveStatusChangesNotifier`): each build has a `_Run` (account, cancel
    token). When the account changes, the old build's `onDispose` cancels its token at once, before the lazy rebuild,
    so no send of the old run starts or ends; `_update` shows nothing for a gone run; the queue takes no write. Guards
    before each send were removed, because breaking them failed no test: the cancel already stopped the send. Passes
    may overlap: each reads a branch as it gets to it and skips one with a send on its way.
  - **Resume and the end of a Retry-After wait don't start a pass themselves:** they read the live-status options,
    and that answer starts it, so the "ask first" and "ran out" checks use a fresh `Date` (security S-16: a phone
    clock set back would otherwise move both clocks back). The notifier reads the offset from `apiReachProvider`,
    not `serverClockProvider`, which is computed again only after the answer's notification.
  - **A queued change keeps the options' `askAfterMinutes`**, because the options can't be read offline.
  - **Every answer counts as "the API was reached"** (`apiReachProvider`, also an error status) and starts a pass. A
    network failure marks the app offline; a cancel reports nothing. `serverClockProvider` is the phone's clock plus
    the offset from the last answer's `Date` header (UX N3); Today and SCR-MP-04 rebuild on it when a status ends.
  - **The length sheet opens only from Today's "Change"**, with the options Today loaded, so it has no options states.
  - **Tests:** `live_status_changes_support.dart`'s `HeldStorage` holds the queue's reads and writes, and
    `consentsWithdrawn()` ends the account (a 403 `consent_required` on another call) without touching the queue.
  - **A sign-in as another user that the Keystore refuses** leaves the last user signed in, with their queue already
    forgotten and no owner: their later offline taps show as waiting but aren't stored, so they are lost on a restart.
    Rare (the Keystore refuses a write); a fix would give the queue back to the last user when the write fails.
  - **The server-clock offset is taken from every answer's `Date`,** also a 4xx a proxy may have made. The architect
    suggested taking it only from the API's own answers, or ignoring an offset over about a day (as `_lifetimeOf`
    caps a lifetime). Not done in m2a.
  - **The HTTP status constants are repeated** in `session.dart`, `today_text.dart`, `status_text.dart`,
    `live_status_changes.dart` and m2b's `hours_screen.dart` (architect NIT, not taken in m2a): a shared
    `core/http_status.dart` would hold them.
  - **Open:** "Set status" from Today's "Recently ended" rows is not built. `mpStatusSignOutPending` and the m2a keys
    without a UX draft fall back to English (Kannada deferred).
- **m2b1: the weekly hours editor** (`mobile/lib/features/provider/hours/`; PO AC-m2.4 to AC-m2.6, AC-m2.10's hours).
  - **Reached from Today's "Opening hours" row**, shown to whoever may set a status (`maySetLiveStatus`: the people
    API-40.7b lets read the schedule). It reads the schedule read's `version` and `regularHours`.
  - **One Save sends every kind** (API-40.10 replaces them all), the ones not edited as read (AC-m2.4). The UX spec
    has a Save per kind; one PUT for all is the same request with one button, and no kind's edits wait unsent. A
    kind with every day closed saves as none, so the emergency switch on and off again leaves nothing to save.
  - **A 412 keeps the edits and reads again** (AC-m2.6): a kind the user didn't edit takes the new read, an edited
    one stays as typed, and the next Save goes over the new version. "Reload the latest" drops the edits. A read
    again that fails leaves the old version, so the next Save meets the 412 and reads again.
  - **The checks before a save are `BranchHoursRules` in Dart** (`hours_checks.dart`): same times, incomplete,
    overlap on the week's circle (an overnight range against the next morning, Sunday's against Monday's). A rule
    changed in one must change in the other. The API's 400 `errors[]` (`ApiProblem.errors`, read as field and code
    only) mark the range it names `regular[i]` in the order the draft sent: "Check this field."
  - **The time picker is `timePickProvider`** (`showTimePicker`), which the widget tests replace with
    `FakeTimePicks`; one test opens the real picker. "Open until midnight" sets the close to `24:00`.
  - **Tests are slow with nested `find.descendant`:** a finder in a finder in a day's section took 3.5 minutes for one
    tap. `hours_test_support.dart`'s `inDay` and `tapIn` nest once; pass them a plain finder.
  - **After a 412, a kind the user edited is saved as they left it,** so another person's change in that kind is
    overwritten by the second Save; the banner says someone changed it, but not what (architect follow-up on
    m2b1, 2026-12-21). AC-m2.6 says "Review and save again"; whether the editor should show what changed in an
    edited kind is for the product owner and UX to decide.
  - **The editor has its own `ScaffoldMessenger`,** so the copy's Undo goes with the route however it is removed
    (Back, Leave, a route replaced), and a new copy replaces the last Undo without touching any other screen's
    SnackBar. The app's messenger outlives every route, and can't be changed from `dispose`.
- **m2b2: holidays and special hours** (`mobile/lib/features/provider/special/`; PO AC-m2.7, AC-m2.10's special
  hours; 2026-12-21).
  - **Reached from Today's "Holidays and special hours" row,** under "Opening hours", for the same people. The list
    is the schedule read's `specialHours` (the API lists rows ending today or later, so a wholly past row has no
    Delete). Add opens a form screen that pops `true` once the row is added; the list then reads again.
  - **Today is Bengaluru's, from the server's clock** (`indiaDateOf(serverClockProvider)`): the picker's first day
    and whether a row has started. A row that began before today is ended early by the DELETE (DEC-054), so it says
    "Today is back to your usual hours" and has no Undo; one that starts today is deleted, with Undo. Undo is a new
    add with its own key, as on the web: the SnackBar closes after one tap, so there is no retry to share a key
    with (architect, m2b2). Don't make it reuse the deleted row's key.
  - **The form's key is kept with its exact body** (`_lastSent`, security ST-053 S-68) until a definite answer: no
    answer, an unreadable one, a 5xx, a 429 and a 409 `idempotency_in_progress` keep it, so Add again can't add the
    row twice; an edit makes a new body and a new key. The key lives only as long as the form.
  - **The checks before an add are `SpecialHoursRules`' in Dart** (`special_checks.dart`): dates, times for any kind
    but CLOSED and different, no control character in the note, and an overlap with the rows listed. The picker
    keeps the dates between today and 365 days ahead; the API's 400 on `dateFrom` or `dateTo` (a form left open past
    midnight) is shown on the dates; one on a field the form doesn't show (the kind, times for a closure) under Add. A 409 `conflict` reads the rows again to name the one met.
  - **The date picker is `dateRangePickProvider`** (`showDateRangePicker`), which the tests replace with
    `FakeDatePicks`; one test opens the real picker. The time buttons and `pickTimeText` are the weekly editor's.
  - **The UX spec's kind names** ("Closed all day / Different hours / Emergencies only") differ from the web's keys
    the phone copied (Closed / Special hours / Emergency service only), which have Kannada drafts; the UX spec's
    "Also add to other branches" is not on the phone (N5).
- **m3a: claim status** (`mobile/lib/features/provider/claim/`; SCR-MP-03; PO AC-m3.1, AC-m3.3, AC-m3.4, AC-m3.6,
  AC-m3.7; 2026-12-21).
  - **Reached from Today:** Reply in "Needs your attention" (INFO_REQUESTED), and the verification card's See details (REJECTED, and a claim
    being checked, so it can be withdrawn: `BeingChecked` carries the caller's claim id). `openClaim` pushes `ClaimScreen`; the screen reads `claimProvider(claimId)`.
  - **Finishing a draft still opens the web** (`/provider/claims/{id}`); m3b replies to a request on the phone.
  - **AC-m3.5 (CONFLICT_REVIEW) is not built:** the claim read has no conflict flag, and SM-02 has no such status,
    so the phone shows an unknown status as sent, with no action. It needs an API field before it can be shown.
  - **Withdraw and appeal keep their key until a definite answer** (`ApiProblem.mayHaveHappened`, S-68), which
    special days now share: a withdrawal's key goes with the status it was sent from, an appeal's with its trimmed
    reason. A 422, or a 409 to a withdrawal, means someone acted first: the claim is read again and says "This
    claim has changed". The reply's and the appeal's pages pop `MessageOutcome.sent` or `.changed`.
  - **The claim screen invalidates `myClaimsProvider` and `myBusinessesProvider`;** Today under it reads them again
    once it is back in view (section 3: Riverpod pauses a hidden route's providers; tests use `leaveToToday`).
  - **Two screens keep their own `_LoadFailed`** (`status/status_length_sheet.dart`, `today/today_screen.dart`:
    no-access and offline variants) beside the shared `common/load_failed.dart`. Whether they join it is open
    (architect follow-up on m3a, 2026-12-21).
  - **The appeal's limits are the server's** (`appealMinLength` 20, `appealMaxLength` 2000, after trimming);
    the counter is `mpClaimCharacters`.

- **m3b: evidence and the reply** (`mobile/lib/core/provider/evidence_*.dart`, `pick_cache.dart`,
  `mobile/lib/features/provider/claim/{add_evidence, evidence_uploads, evidence_picker, reply_screen}.dart`; SCR-MP-03;
  PO AC-m3.2; design §9.8; security S-9; 2026-12-21).
  - **Six new direct dependencies:** `file_selector` and `image_picker` (the system pickers, no storage or media
    permission), `crypto` (the SHA-256) and `path_provider` (the cache), and in dev
    `file_selector_platform_interface` and `image_picker_platform_interface`, whose fakes test `EvidencePicker`
    without a phone. `crypto` and `path_provider` were in the lock file's tree already; the interfaces came with
    the pickers.
  - **The pickers copy into the app's cache under UUID names** (`{cacheDir}/{uuid}/{name}`, or
    `{cacheDir}/{uuid}{digits}.jpg` from the camera; read in their sources). `PickCache.forget` deletes only such a
    copy inside the cache, and `sweep` only such names, at sign-out, an account switch and app start. A new
    library that writes UUID-named images into the cache would lose them to the sweep.
  - **image_picker uses Android's photo picker only from Android 16 on** (its CHANGELOG, 0.8.13+22); below, the
    gallery is `ACTION_GET_CONTENT`, which may keep a photo's location. Only a storefront photo keeps it (its
    geotag is evidence); every other type is stripped on the phone, so this costs no privacy.
    The picker of Android 17 takes the location out itself: a storefront photo from the gallery comes as `NO_GPS`
    (seen 2026-12-30), so staff can't expect a distance from it.
  - **The upload store's origin is a build setting:** `--dart-define=EVIDENCE_UPLOAD_ORIGIN`, default
    `http://localhost:9000` (the compose MinIO). On the emulator run `adb reverse tcp:9000 tcp:9000`: the URL is
    signed for `localhost`, so 10.0.2.2 won't do. A release build refuses to start without an https origin.
  - **The PUT has its own Dio** (`evidenceStoreClientProvider`), never the session's. Tests give it a Dio with
    `FakeStore` (`test/core/provider/evidence_fakes.dart`).
  - **Widget tests can't do file I/O in the fake clock:** the chain reads the copy through `PickCache.read`, and
    `FakePickCache.files` serves the bytes; `testContainer` overrides `pickCacheProvider` already, so a test reads
    the container's rather than overriding it again.
  - **A lost connection on the API marks the app offline**, which turns Try again off until the API answers; a
    test of Try again fails the PUT instead (`FakeStore.failure`).
  - **The reply's note is required** (API-40.22: 1 to 1000 characters after trimming), though the UX table calls it
    optional: for ux-localization. The reply sends the files whose `createdAt` is after the latest INFO_REQUESTED
    step (`ProviderClaim.filesSinceRequest`). Each form says "This claim has changed" in its own line, beside its
    buttons; the screen's line is at the top of a long list.
  - **Not built:** files in an appeal (ST-093, DEC-064: it needs the backend and the web too), and cleaning a
    PDF's embedded images (not in R0, DEC-063). Removing a file is m3c (below). A screen left mid-upload loses the file's key, so the
    same pick again spends one more of the day's 20 uploads.
  - **CI builds Android with JDK 21** (`ci.yml`, both mobile jobs): AGP 9's release lint calls Java 21 APIs and
    crashed on `image_picker_android` under 17. The app's bytecode stays at 17. The Windows workstation has
    the Android SDK since 2026-12-28 (section 1).
  - **An account change closes the claim screen** (security S-18, S-22, S-23; m3c): `ClaimScreen` listens to
    `providerAccountProvider` and pops to Today; the form's dispose cancels the run and forgets the kept copy.
    `AddEvidence` still binds the account when it starts, for the chain's guard. A PDF goes with
    its embedded images and metadata as it is, accepted for R0 (DEC-063, security S-21).

- **m3c: removing a file** (`mobile/lib/features/provider/claim/evidence_list.dart`; API-40.19b; design §9.9;
  DEC-064; 2026-12-22). The list moved out of `claim_sections.dart` and became stateful: it holds the removal's id,
  its "File removed" line and a refusal; the screen only learns a removal is on its way (Send and Withdraw wait).
  - **A removal stays on its way until the claim's re-read ends** (`onReRead` returns a `Future`), so Send can't
    reply with a file already gone. A re-read that fails keeps the old claim on the screen, as every failed re-read
    does; a reply naming the removed file is then refused (422) and read again.
  - **No confirmation before Remove**, as on the web; a mis-tap costs one of the day's 20 uploads to put it back.
    For ux-localization if providers say so.
- **API-40.12 PUT now needs an `Idempotency-Key`** (design §9.2 item 1). The web's live-status control (ST-053 slice
  d) must send a new key for each tap, and the same key only when it retries that tap; tests go through
  `ProviderDashboardWriteTestBase.SetLiveAsync`, which adds one. The DELETE takes none (a second clear clears
  nothing).
- **The live-status tag is a hash of the branch id and the raw row's `set_at`** (`LiveStatusTags`: `s` and 16
  base64url characters, or `none`), also for a listing nobody manages, whose status the reads hide. It is a hash so a
  CATALOG_EDITOR can't read when the status was last set (security S-11); with no key, someone who hashes every
  microsecond of a guessed window could still find it, which the review accepted as LOW. Clients compare it, never
  parse it. Only the provider's set and clear write `branch_live_status` today. An EXPIRED sweep
  (ARC-04.8, dropped by ST-053 §14) would change the tag and turn every queued change for that branch into a 412:
  decide that case with the sweep.
- **An appealed claim counts as open for `hasProviderOnboarding`** (APPEALED, as in `ClaimStatuses.Open`), though
  DEC-060 item 3 and design §9.1 list only SUBMITTED, IN_REVIEW, INFO_REQUESTED and an appealable REJECTED: the
  appeal is under review again, and its claimant follows it in provider mode. S-13's tests found it missing
  (2026-12-20); fold it into ARC-07.7.1 with ST-086. A DRAFT claim does not count.
- **`If-Match` on API-40.12 is optional and only the phone's queue sends it.** Online taps, on the web and the phone,
  send none, so the last tap wins as before (architect F3).
- **`/me` and every sign-in and refresh answer run one to three more reads** for `hasProviderOnboarding`, in the
  caller's transaction: the claim check on `ix_claims_claimant (claimant_user_id, status)`, then the creator's drafts
  on `ix_business_created_by` (at most `MaximumDrafts`), then, only when there are drafts, Identity's owner check on
  them (`ProviderScope.CreatedOpenDraftAsync`). All indexed (architect hook review, 2026-12-20).
- **Tests:** `AuthTestHost.SendSignedInAsync` adds headers without validation, so a test can send a malformed one;
  `ClaimSteps` holds the submitted-claim and decision steps the claim tests share.
- **For ST-086 (03):** API-40.12 Idem with `liveStatusTag`/If-Match, `GET /v1/provider/live-status-options`,
  `GET /v1/provider/branches/{id}/schedule`, MeDto `hasProviderOnboarding` (ARC-07.7.1, with APPEALED). The claim's
  dates are ST-053 f0's `respondBy`, `appealBy` and `appealClosedReason`, which ST-054's m3 reads (design §9.2 item 5).
- **Open for ST-054, from the architect hook reviewing main's ST-054 code in ST-053 c1's merges (2026-12-21), not
  fixed there:** MINOR `ProviderOnboarding.cs:25` casts the contract's `DbConnection`/`DbTransaction?` to Npgsql
  types unchecked (fail early with a clear message, or take the contract types as `IProviderRoles` does); MINOR
  `BranchScheduleRead.cs:39-42` passes `null` for the transaction while the `snapshot` one is open (pass it where
  the signatures allow); MINOR `mobile/lib/core/provider/provider_api.dart:44` `myClaims` stops after 10 pages
  without saying so (log or report the cap); NIT `LiveStatusTags.cs:73` uses `version_conflict` for the tag's 412
  (check API-01.3's table).
- **Open for ST-054, from the same hook reviewing main's ST-054 m2a code in ST-053 c2's merge (2026-12-21), not
  fixed there:** MINOR `provider_api.dart:89` `sendQueued` resends a queued tap with its key plus an `If-Match`
  from before the change; confirm API-40.12 answers a replay before it checks the precondition, or the phone drops
  its own change as "changed elsewhere". MINOR `app_kn.arb:254`: `mpStatus*` (11 keys), `mpA11y*` (3),
  `mpCommonDismiss` and `mpTodayWaitingCount` have no Kannada (AC-m2.12; add them or record the gap for
  ux-localization). MINOR `provider_models.dart:117` reads `liveStatusTag` with `as String`, so a backend without it
  fails Today's whole list (a contract test, or deploy the backend first). NITs: `_tooManyRequestsStatus` defined
  three times.
  Follow-ups: note why `_askForAnswer` probes the options read on each resume (S-16), and that customer mode now
  runs the live-status notifier for signed-in providers.

### BUG-097, 103, 104, 106: launch gaps from lawyer pack 2 (2027-01-01, DEC-123)

- **A grievance's periods come from the API:** `GET /v1/legal/policies` gives `grievancePeriods`, from `Support:Grievances`. Never
  write "7 days" in a page: use `within()` of `web/src/lib/legal.ts`. Without an answer a page names no period.
- **Who runs the service comes from settings (BUG-098, 2027-01-01):** `Legal:Operator:{LegalName, RegisteredOffice, CompanyNumber,
  CustomerCareEmail, CustomerCarePhone}` and `Support:Grievances:{OfficerName, OfficerEmail, OfficerPostalAddress}`. Outside Development
  the API stops at the start while one is a placeholder (holds "to be added" or "to be appointed", or ends in `.example`
  or `.invalid`). The real values go in the deploy settings only, never in this public repository (DEC-079).
  `Legal:AllowPlaceholders=true` lets a test host or a staging run start with them; Production refuses them whatever it says.
- **The words on ranking follow the weights (BUG-099):** change `Search:Weights` so that their order changes, or add a factor, and
  `web/src/lib/ranking-factors.test.ts` fails until `ranking-factors.ts`, `category.paidAnswer` and `business.fair.body` say the same.
  The groups on the page (DEC-117, DEC-110) have no such test: change the page with them.
- **A raw event lives 90 to about 120 days,** not 90: whole months are dropped (`EventPartitions`). The Privacy Notice says "about 4
  months", so shorten or lengthen both together.
- **A purged evidence row has two causes (DEC-128, migration 0093):** `purge_reason` NULL is the retention job's, `SHOWS_AADHAAR` is a staff
  member's deletion (`StaffEvidenceDeletion`, API-90.2b), which can happen on an open claim. So code that counts a claim's files filters
  `purged_at IS NULL`.
- **`provider.evidence_views` is a record, not only a token (BUG-108):** the claimant's removal of a file and the staff's deletion both read
  it. Only the claim evidence retention job deletes its rows; the comments in migrations 0045 and 0047 say a day, and are out of date.
- **For ST-084: a deleted file must not live on as an old version.** NFR-07.1 wants object storage versioned. There a delete only hides the
  file, so the bucket needs a rule that removes old versions of claim papers within days, or the job must delete each version. Until one
  of them is in place, don't tell a claimant that a file is gone for good on a hosted system.

### ST-053 provider dashboard (every planned slice, a1 to f, merged; IN_TEST since 2026-12-22)

- **From the architect hook reviewing main's e0 code in ST-054 m3a's merge (2026-12-21).** Its MINOR (a unit of
  joiners only passed `UnitRegex`) and NIT (`VisibleText`'s joiners as constants) are fixed on st-053-followups:
  a unit now needs a letter or digit, and `OfferInputTests` refuses U+200C, U+200C U+200D and "./-" as units.
  Architect NIT not taken (8c34a442): `VisibleText`'s `NonJoinerText`/`JoinerText` repeat the code points of
  `ZeroWidthNonJoiner`/`ZeroWidthJoiner` and sit after the method; move them beside those with the next code change.
  - Follow-ups: an admin editor for `attribute_definitions.enum_values` must write `enum_labels_en` and
    `enum_labels_kn` in the same statement, or the new CHECKs answer 500; the `stockStatus` and `categoryId`
    predicates have no index of their own (fine while a list is one branch's).
- **Slice e0 (design §39, DEC-062): the catalog list's filters, enum labels and the control-character rule.**
  - **A stored text that holds a control or bidi character is refused when it is sent again**: rows written
    before e0 are not rewritten, and only the keys a PATCH sends are checked. The editor (e2) must send only
    the groups that changed (D-E2), or the owner can't save an unrelated change.
  - **Enum labels are found by position**: one label per code, in the codes' order. The CHECK catches a
    different count, not a reorder, so a change to `enum_values` (ST-081's taxonomy edit) must rewrite both
    label arrays in the same statement.
  - **The Kannada enum labels in 0065 are drafts** awaiting the ux-localization review; a correction is a new
    migration.
  - **`stockStatus=UNKNOWN` also lists a tracked product with no status set**, as the answer shows it; a
    filter value the list doesn't know is a 400 field error, never an empty list.
  - **One rule says which characters a shown text may hold**: SharedKernel's `VisibleText`, used by Catalog's
    texts and display names. Use it for any new public text (ST-081's enum label editor, reviews), not a regex.
  - **Open, from the security code review (S-84), for Flutter only:** the web card gives each provider text its
    own `<bdi>` since slice e1; the Flutter card still joins brand, model and category names into one string and
    the price with its unit, and needs the same (ST-054's customer mode).
  - **Every editor and tool here can write a `\u` escape as the character itself** (lessons.md): build escapes
    from `chr(92)` in a script, and run the self-check, which lists added lines holding hidden characters.
  - **Architect NIT not taken (aa81cf0e):** `OfferListFilterTests` asserts lists in newest-first order without
    saying so; a change to the sort will fail it as if a filter had moved.

- **Slice e3a (design §44): editing a product or service on the web.**
  - **An answer is used only when it is the route's offer, branch and business** (S-102, `isRouteOffer` in
    `useOfferEdit.ts`): the first read, every re-read and every write's answer. A new write's answer must go through
    it too; anything else drops the draft and reads "not found".
  - **The model is held in a ref beside its state** (`latest` in `useOfferEdit`): a handler that runs after an
    `await` reads `held()`, never the render's `model`, which is the value from before the await.
  - **Every write goes through `useEditWrites`'s one flag**: PATCH, confirm, publish and the re-read. A new edit
    write must use it, or two writes can race at one version (S-105, §43.11 item 11).
  - **A confirm's key is kept only at the same part and version** (`useEditWrites.confirm`, e1's rule): never move
    it to a ref the page reads, to storage or to the URL.
  - **Read-only means no handler sends** (S-105): `isFrozen` covers a write out, no right, SUSPENDED, a held, locked
    or signed-out notice and a category not read yet; `save` also refuses a closed category. Add a new lock there,
    not only in the view. The same holds for what the view only hides: `save(true)` returns without `canPublish` or
    on a PUBLISHED offer (S-112), and `confirm` returns when its part's group is changed (S-113). A category lock
    still lets "Still correct" through (`isFrozen(true)`, D-E8); the view's `isConfirmLocked` is its twin.
  - **"Landed" is not "moved"** (S-111): `applyRebase` names the groups changed elsewhere (`updated` or `kept`) on
    every path, under the "saved, not published" line where the PATCH landed; a group that is only `landed` is mine
    and needs no summary.
  - **"Saved now: {value}" is drawn for price and stock only** (§43.11 item 13); a kept name, description or batch
    shows its flag and "Use the saved version" without the value (the input holds the text).
  - **The edit page's tests**: `edit-page-kit.tsx`'s `renderEdit(business)` returns `again()` (the same tree, as a
    parent's render would draw it) and `leave()` (the page goes, the shell's store stays). Its route is imported
    through a template literal (`${CATALOG_ROUTE}/[offerId]/page`) so the line stays under 100 columns; Vitest
    resolves the alias at run time. The page's one status region is `.offer-said`.
  - **The e2e's scripted API allows `If-Match`** since e3a (`e2e/scripted-api.ts`): no spec had sent a PATCH before.
  - **A `<fieldset>` is as wide as its content by default** (`min-width: min-content`): at 200 % text in Kannada the
    editor's Price group ran 46 px past a 360 px screen until `.offer-group` took `min-width: 0` (globals.css). Give
    any new fieldset the same; the e2e names each element that reaches past the width.
  - **axe runs in the e2e** (`web/e2e/accessibility.spec.ts`, `@axe-core/playwright` 4.14.1, a dev dependency the
    owner approved on 2026-12-22): WCAG 2.2 A and AA, English and Kannada, light and dark, on the customer's home,
    categories, search, sign-in, legal and grievance pages and every state of the catalog and its editor. Add a new
    page or state there, with a selector only it draws, so axe never passes a page still loading.
    Not covered yet: §2's "axe on every page" for the dashboard's branch, hours, status, claim and profile pages, the
    admin console, and the customer's profile, category and results pages with data. axe replaces no manual pass
    (UX-A11Y-01, UX-A11Y-07).
  - **The e3a review NITs not taken** (2026-12-22):
    - E3-UX-B11: `HeldNotice` is `role="alert"` and focused, so it may be read twice; it copies e2's unknown notice,
      and both would change together.
    - E3-UX-B15: an identity detail in a shape the page can't read shows "Not given" though the API holds one. Still
      open after e3b: the edit form counts it as dropped, and a save of identity removes it.
    - E3-UX-B16: the not-found and read-failed states have no h1.
    - E3-UX-B17: `updated` and `landed` groups say so in the summary only, as the plan's copy has a fieldset line for
      `kept` alone.
    - S-113's second half: `confirm` doesn't call `canConfirmOf` itself. The view draws "Still correct" only where
      it is true, and the API refuses a confirm the person may not make.
    - E3-UX-B1's last point: a required detail left empty forces the details group too, but needs no line, as the
      page's own check refuses the save until it is filled.
  - **The architect hook's follow-ups on 8aaec8b7** (APPROVE, 2026-12-22), for e3b:
    - `offerEditPath` encodes the offer id, and the page uses `useParams().offerId` as it comes; if Next ever
      hands the segment back encoded, an id with reserved characters would read "not found". Ids are UUIDs today;
      pin the behaviour with a test or a comment.
    - `useOfferEdit.ts`, `EditParts.tsx` and `offer-edit.ts` were near CS-10's limit; e3b's state is in the e3b
      entry below.
    - The Kannada `wp.offer.edit.saved.EXPIRED` doesn't say customers still don't see it (the UX review let the
      KN stand); pass it to the DEC-031 / ST-106 reader.
    - `afterRefusal`'s `{ ...cause, how: refusal.kind } as Cause` is loose; a helper per cause kind would let the
      compiler check it.
  - **e1's `provider-catalog.spec.ts` still checks the scripted API's own `no-store`**, the check S-101 and S-114
    dropped from e2's and e3a's specs (the proof is `OfferApiTests.cs:30`); drop it with the next change there.
  - **For UX and ST-106**: `wp.offer.edit.valueWithUnit` ("1200 mm") is new, beside e2's label form "Sweep (mm)";
    every `copy-offer-edit.ts` Kannada string is a DEC-031 draft.
  - **Open for a backend slice (§43.11):** the publish planner checks every attribute, not only those sent (D-E3 Q3),
    and a PATCH that sets `newItem` without `titleOverride` drops a custom override (the web sends both since e3b).

- **Slice e3b (design §45): identity, "Change price" and "Renew" on the web.**
  - **An identity change sends the names shown** (D-E3-3, `patchBodyOf`): `titleOverride` and `titleOverrideKn`
    go with every `newItem`, as an item found under another name would otherwise replace the title. Any new write
    that sends `newItem` must do the same.
  - **A service's identity restates its details** (D-E3-11): `DETAILS_GROUPS` in `edit-fields.ts` is the one list
    for what a save confirms and when the details stamp says so; a group that sends `attributes` belongs in it.
  - **"Save and publish" has one rule, `canPublishOf`** (`edit-model.ts`): the view draws by it and `save(true)`
    refuses by it. An ended offer needs a date from today on (or none) and the price confirmed this visit or
    changed; the DTO has no `expiredAt`, so a confirm before this visit doesn't count.
  - **The start focus lives in the shell's store, not the URL** (S-104): `putFocus` on a plain click only (S-116),
    `useStartFocus` peeks in render and takes in an effect. A reload or a new tab starts at the top. Its slot is apart
    from Add another's (`start`); keep them apart (S-117's test).
  - **A changed identity makes an item with no GTIN** (S-115, `OfferPlanner.DraftTarget`): the web never sends
    `gtin`, so a product whose brand or model changed loses its barcode until a later editor sends one.
  - **The e2e's width check skips clipped boxes** (`pastTheWidth` in `provider-offer-edit.spec.ts`): the list's
    visually hidden header row reaches past 360 px in Kannada at 200 % text, which nobody sees.
  - **The e3b review NITs not taken** (2026-12-22):
    - E3b-UX-N1: the renew box says "end date" where the field is "Valid until"; the words are §43.10's table. For
      the DEC-031 / ST-106 reader.
    - E3b-UX-N2: Kannada "ನವೀಕರಿಸಿ" (Renew) shares its root with "updated" on the same page; fine alone, for the
      fluent reader.
    - E3b-UX-N3: a step not done carries no "(to do)"; E3-UX7 c asks only for "(done)".
  - **The architect hook's findings on 9597d88f** (APPROVE, 2026-12-22), for the next change here:
    - MINOR: the renew box's "price confirmed" reads `confirmed.current`, a ref, during render; it is right only
      because the confirm also sets state. If that path ever stops setting state, keep the confirmed parts in state.
    - MINOR: `EditView`'s start-focus effect runs once, on its first draw, and relies on `EditLoader` drawing the
      view only after the read; say so in a comment there, or a render before the read drops the start focus.
    - Follow-up: D-E3-10's date rule is the page's. Check, or test, that publishing an EXPIRED offer whose
      `validUntil` is still past is refused by the API (`PublishChecks`), for a client that skips the page.
    - Follow-up: `focusPrice` looks the price type up by input name in the whole document; scope it to the form if
      two editors ever share a page.
  - **Open from e3a's architect follow-ups:** `useOfferEdit.ts` is 398 lines. e3b moved the publish rule and the
    shown problems out, but the rebase and notice handlers share the hook's closure; split them before the hook
    grows again.

- **Slice e2 (design §42): adding a product or service on the web.**
  - **The shell holds the editor's notice and "unsaved"** (`catalog/offer-notice.tsx`, inside `ProviderShell`). It
    clears when another person signs in, but not on its own first mount: clearing then would drop what a page left
    while the shell mounted. Outside the shell a store that keeps nothing applies.
  - **A page that holds typed state must survive a language switch.** `useBusinessBranches` starts again for another
    language, and a page that shows its loading state then unmounts what was typed. The editor holds the last list
    (`useHeldBranches` in `OfferEditorPage.tsx`); copy that for the next form page that reads the list.
  - **Try again uses the category the held attempt was built for** (`sentFor` in `useOfferEditor`), not the one on
    screen, which a failed re-read in another language drops.
  - **The limit copy names no number**: the API sends none and `Catalog:MaxOffersPerBranch` is config.
    `OfferLimitTests.A_branch_stops_at_its_offer_limit_and_removed_offers_don_t_count` proves that a removed offer
    frees a place, which the copy promises; keep it in step if delete changes.
  - **The way back from the editor is the catalog's plain path**: the list's filters don't come back.
  - **For UX and ST-106**: `wp.offer.err.required.category` ("Choose a category.") is new, the offer and item limit
    copy is reworded without a number, and every e2 Kannada string is a DEC-031 draft.
  - **Page tests**: `editor-page-kit.tsx`'s `renderNew(business, before)` seeds the shell's store once, as a page
    that came before would have; `probe.language.choose("kn")` switches the page's language. A test that opens a
    `ConfirmSheet` stubs `showModal` and `close`, and calls `cleanup()` before deleting them in `afterEach`, or the
    unmount calls a deleted `close`. The editor's page tests are split by what they cover (gate, save, form, fields),
    each with its own `vi.mock` blocks, which Vitest hoists per file.
  - **e2e**: the catalog specs share `e2e/catalog-kit.ts`; its `GET /v1/categories/category-1` answers the full
    API-60.2 shape (kind, ancestors, attributes, the profile), which both the list and the editor read, and
    `GET /v1/categories` answers no children. A scripted reply with `isLost: true` aborts the request, as a dropped
    connection does. A row's Publish is inside a closed `<details>`, which role queries don't see: open its summary.
  - **`offer-batches.test.ts` reads migration 0065 and `appsettings.json`**: a change of an age or level label, or of
    `MaxBatchesPerOffer`, fails it until the web follows.
  - **A page now holds several `role="status"` regions** (the editor's notice, Saving…, the list's own line), each
    drawn empty before its words come so a reader announces them (UX B2, B8). A test reads the one it means by its
    class (`.catalog-status`, `.offer-saved [role=status]`), never `getByRole("status")`.
  - **Save and Save and publish are `aria-disabled`, not `disabled`, while a save is out or held** (UX B8): focus
    stays on the button pressed, and the button ignores the press. `useOfferEditor` refuses a second send too, so a
    mutant that drops the button's own check survives; the button's check is kept so a press runs no page checks.
  - **Every way out of the shell goes through `useGuardedLeave`** (`ProviderShell.tsx`): the menu links and the
    business switcher's Open. A new link or button in the shell that navigates must use it (UX B10).
  - **The picker reads the business's own categories once for its life** (`useOwnCategories` in `LeafPicker.tsx`),
    so Change doesn't read them again and focus can go to their heading at once (UX B3).
  - **The reviews of e2 (UX, security S-97 to S-101) left no NIT untaken** (design §42 item 13), nor did the
    architect hook on 570b2329 (its NIT, `replaceAll` in `fieldIdOf`, is taken).
  - **Two web tests read files outside `web/`**: `offer-batches.test.ts` reads `infra/db/migrations/0065_*.sql`,
    `BatchRules.cs` and `backend/src/Host.Api/appsettings.json`, and `offer-codes.test.ts` reads `CatalogErrors.cs`
    and `Errors.cs`. They guard the two sides against drifting apart, so CI and a local run need the whole repository
    checked out; a sparse checkout of `web/` alone fails them (architect hook follow-up, 2026-12-22).
  - **The e2 Kannada copy (`copy-offer.ts`, `copy-offer-errors.ts`) is a DEC-031 draft** until ST-106's reader.
  - **A render reads the shell's store with `peek…`, never `take…`**: `take` clears, and render-phase code must stay
    pure (React may call an initialiser twice). `useStartCategory` (`offer-notice.tsx`) peeks at the start category
    in `useState(() => …)` and takes it in a mount effect, and only if the entry is still the one it read: one put
    since is another page's (architect hooks on 16c9a8db and b2543708).

- **Slice e1 (design §40): the catalog list on the web.**
  - **The catalog's rights come from API-40.4's `roles`, not `permissions`**: 40.4 lists only
    `business.profile.edit` in `permissions` (`BusinessProfileRow.ToDto`), so `catalog.offer.edit` and
    `branch.profile.edit` are never there. `catalog-access.ts` maps the roles as `ProviderScope.Grants` does; when
    ST-102 adds `permissions[]` overrides, or 40.4 starts listing branch permissions, change it there.
  - **Who may publish and confirm is read from the API's code** (BUG-020, BUG-021, fixed on st-053-slice-e2):
    every catalog role but a draft's creator publishes (`PublishChecks`), and a draft's creator writes and confirms
    on its own unverified business (`OfferAccess`). `canWrite` is the create, edit and confirm rule; the
    "needs confirming" filter still follows `isManaged` on purpose (every price there reads STALE).
    Open: check that `BranchPublication`'s owner-only rule (`wp.publish.ownerOnly`, `PUBLISH_PERMISSION`) matches
    the branch API the same way (architect hook follow-up, 2026-12-22).
  - **Roles are the business's, not the branch's**: 40.6b lists only the branches a role is held on, so a catalog
    editor reaches only their own branch's catalog, but the page can't tell a branch manager of branch A from one of
    B on a page both can see (ST-086's per-branch roles in 40.6b).
  - **A focus re-read reads every page shown** (up to 20 of 50 for a full branch), one after another, so the list
    keeps its place; it is skipped while a write is on its way.
  - **A write's "Try again" is kept with the row's notice** (`useOfferActions`), with the attempt's key, body and
    version (S-75); a new version of the row drops it. Never move the key to a ref, storage or the URL.
  - **Page tests fake only `Date`** (`vi.useFakeTimers({ toFake: ["Date"] })`): freshness words depend on the day,
    and the page's own timers (the slow-loading notice) stay real.
  - **React drops a state update after unmount**, so `useCategoryNames` has no "is mounted" guard; a test of one
    can't fail (removed in e1).
  - **The `trust.*` copy moved to `lib/copy-trust.ts`** (i18n.ts had reached 400 lines), spread into both
    dictionaries like `copy-profile.ts`; add a new trust or price word there. The offer's shape checks are in
    `lib/offers-shape.ts`, beside the calls in `offers-api.ts`.
  - **A title in catalog copy goes through `Titled`** (a `<bdi>`, S-87), and the status region holds a `Said`
    (a key, its numbers and the offer's name), never a joined string. Plain text such as `document.title` uses
    `isolated` (U+2068, U+2069). The earlier provider pages' document titles still join the branch and business
    names unisolated (security S-87 noted the pattern); isolate them when those pages are next changed.
  - **The Kannada catalog copy now uses the customer site's words**: `ದೃಢೀಕರಿಸ…` for "confirmed" and the
    `card.stock.*` stock words. `trust.priceStartingAt` in Kannada became "ಆರಂಭಿಕ ಬೆಲೆ ₹{amount}", on the customer
    card too, so ST-106's fluent reader must review it there as well. `ON_ORDER` reads "More stock on the way"
    on both sites and in the catalog (DEC-065: nothing is ordered through itsNearby).
  - **Architect NIT not taken on 2f0288ac** (no code commit for NITs alone): `useListResult`'s `onSaid` may take
    no argument; take it with the next change to that file. (The other, `OFFER_QUERY_MAX_LENGTH` beside
    `OFFER_PAGE_SIZE`, came with e2.)
  - **S-90:** `offerOf` copies `attributes` shallowly and `isObject` takes arrays and nested objects; e3a's
    `baseOf` reads an offer's attributes by the category's definitions only (`Object.hasOwn`), so keep any new
    reader of them the same.
  - **A provider page has two `role="status"` regions** in a browser: the shell's language notice and the page's
    own. A page test renders the page alone, so it sees one; an e2e scopes the query (`.catalog-status`).
  - **`SpecialList.test.tsx` (slice d) holds a literal U+202E** in a string; the self-check lists only added lines,
    so it passes, but an edit to that line should write it as an escape.

- **ST-053 follow-ups (branch `st-053-followups`, 2026-12-21): the architect hook's open findings on main's c1, c2
  and d code, fixed.**
  - After a branch create or publish commits, any failure while its localities are named (a cancel past the
    bound, a reload that throws, a cancel from inside the source) answers the write unnamed and logs a warning,
    so the key is stored and a retry is replayed (S-62; `BranchReplayTests`).
  - A saved WhatsApp number that is none of the phones is said under the WhatsApp choice
    (`wp.contacts.whatsAppUnmatched`): API-40.9 refuses it as a choice, so the next save removes it. Its Kannada
    copy is a draft for the UX review, with the other KN drafts.
  - The preview's contact labels are a `satisfies` map: a new contact kind fails the build there, and the
    preview's reader (`CONTACT_KINDS`) drops a kind it doesn't know before it gets there.
  - Tests: a person's sign-in remounts the whole branch page, so a late-answer test of the details moves to another
    branch instead (`BranchPage.manage.test.tsx`).
  - The self-check now lists each added web cast (`as`), tests and `as const` left out, without failing.
  - Architect follow-up not taken here (50a525b4): `unmatchedWhatsAppOf` compares stored values exactly, which holds
    while API-40.9 stores E.164; compare normalised numbers if it ever stores looser forms. The UX review should
    check the KN `wp.contacts.whatsAppUnmatched` (its passive ending may read stiffly).
- **Slice c1 (design §34): the branch list, Add branch, and the details' name, location and private address.**
  - **The branch API's 400s name no field**, so the web checks each field itself first (`branch/branch-form.ts`,
    mirroring `BranchFieldRules`: name 2–120, `nameKn` ≤ 120, each line ≤ 120, pincode `^56[02][0-9]{3}$`). A
    rule changed in one must be changed in the other; the only 400 the web maps to a field is
    `publicLocation.addressText` (to line 1).
  - **A storefront save needs `localityId`, `pincode` and `addressText` even with `OWNER_GPS`**; `""` clears
    `nameKn` (PATCH merges with the current values).
  - **The GPS point is kept at full precision only in the form's state** (`lib/shop-fix.ts`, apart from
    `lib/location.ts`, which rounds for search): it goes into the POST/PATCH body and nowhere else, and is dropped
    after the save and on unmount (S-58). `accuracyM` is `Math.ceil`, so 99.2 m is 100 m and still allowed.
  - **Every provider page remounts when another person signs in** (`ProviderLocaleProvider` keys its children by
    user id). That is what drops a GPS fix or a draft taken by the person before (S-56); a guard taken at the
    tap would always equal the one at the save, so there is none.
  - **The private address belongs to `SERVICE_AREA_ONLY` branches only**: no look-up, no point, never sent to
    API-40.6a (S-58). Replays of create and publish are stored without it (S-53, `WithoutPrivateAddress`), so a
    replayed answer has `privateAddress: null`; after a create the web opens the branch page, which reads API-40.7.
    A write's answer names its localities within 3 s of its own (`BranchEndpoints.NamesAfterTheWrite`), not by
    `RequestAborted`, and goes unnamed (`locality: null`, a warning logged) past it (S-62): anything awaited after
    an Idem write commits must not fail, or the key is freed and the retry writes again.
  - **A new Idem endpoint must be marked by `RequireIdempotencyKey`** (it adds `IdempotencyKeyRequired` to the
    metadata). `BranchReplayTests` fails for any marked endpoint whose answer can hold a `PrivateAddress` and has
    no replay shape, and counts the shaped ones (2): a new shaped endpoint changes that count. It also fails for
    a marked endpoint that declares no 2xx answer (`.Produces<T>()`, or `.Produces(204)` for none). The
    stuck-read test waits the whole 3 s bound (an architect NIT, not taken: the bound is a constant).
  - **`lookupsLeft` counts location saves too** (API-40.6a's answer); the web takes one off after each save
    rather than asking again. `null` (an API without the field, one release) hides the line.
  - **`Permissions-Policy` is on every response** (`security-headers.ts`, S-60): geolocation for this origin only;
    camera, microphone, payment and USB for none. A feature that needs one of those must change it there.
  - **The list is a table that becomes cards under 600 px** (`.branch-table` in `globals.css`, each cell's
    `data-label` drawn by `::before`); `e2e/provider-branches.spec.ts` checks 360 px has no sideways scroll.
  - **`LocalitySearch` takes an optional `errorId`**, which marks its input `aria-invalid` and describes it by
    the error; the customer site doesn't pass it.
  - **Test files:** `BranchPage.test.tsx` (page and name) and `BranchPage.location.test.tsx` share
    `branch-test-kit.tsx`; each must repeat the `vi.mock` block, which can't be shared.

- **Slice c2 (design §35): service area, contacts, publish/unpublish/archive, the preview, overview links.**
  - **A client component must not import `@/lib/profile-api`**: it reaches `server-api` and `next/headers`, which
    Vitest accepts and `next build` refuses. The name helpers a client needs live in `lib/profile-names.ts`
    (`namesOf`, `categoryName`, `isBusinessClosed`), re-exported by `profile-api`. After moving an import, run
    `rm -rf .next && pnpm build` before the e2e.
  - **The KN copy tables are `// prettier-ignore`**, wrapped by hand to stay within 100 columns; keep the ignore
    when editing them.
  - **What a page changes in the business's own state, it asks the shell to read again** (`useBusiness().refresh`): a first
    branch published publishes the business. `verificationStatus` stays UNVERIFIED while a claim is open: say the claim's
    state, not the business's (BUG-026, BUG-027).
  - **`useBusinessBranches` keeps its last answer** while it reloads the same business and language (it re-reads on
    the branch version, its `revision` argument), so the switcher doesn't empty after each save.
  - **The publish Idempotency-Key is kept per branch version**: a retry after a lost answer reuses it, and a new
    version gets a new one. A hide that gets a 412 or a refusal reads the branch again (HIDDEN counts as done); an
    archive that gets a 404, or a 412 then a 404 on the read, counts as done (m5).
  - **The preview refuses itself** when the raw answer holds a private address field or a point it may not hold,
    or names another location type than API-40.7's (`privateFieldsOf`, S-55, S-66); the point rule follows the
    page's type, never the body's. It logs the field paths, never their values. A new field in `PublicBranchDto`
    is not drawn until `previewOf` lists it, and one named like an address or a point (`address*`, `latitude`,
    `geom`…) refuses the preview: rename it or change the pattern.
  - **A publish answer keeps the page's private address** (S-65): a replayed one holds none (S-53).
  - **`locality_boundary_missing` names its locality in English only**, so the web shows a generic line without
    the name (§35 item 8); a KN name in the problem's details would let it say which.
  - **Test files:** area, contacts, publish, manage and preview each have their own `BranchPage.*.test.tsx`;
    `standInForDialogs()` in `branch-test-kit.tsx` stands in for `showModal`, and a test must call `cleanup()`
    before dropping the stand-ins.
  - **Publish, hide and archive show by `business.profile.edit`** (`PUBLISH_PERMISSION = CREATE_BRANCH_PERMISSION`,
    the permission API-40.13 and 40.14 check today). If the API gives publishing its own permission, change it here
    too (an architect follow-up, 2026-12-21).
  - **Two architect NITs not taken** (2026-12-21): `LocalityList.add` casts `LocalitySearch`'s choice and the
    sheet's confirm casts `reason`; narrowing either would add a branch no user can reach (the search offers only
    localities; the button is disabled with no reason) against the 100 % gate.


- **Slice d (design §37): weekly hours, holidays and special hours, and live status.**
  - **Both pages read `GET …/schedule`, never API-40.7** (S-69): it holds no address. The schedule names no
    business, so `ScheduleGate` checks the branch against API-40.6b for the route's business (S-57); a branch
    missing there is "not found". Every answer is copied field by field (`branch-hours-api.ts`), so a field the
    API adds never reaches the page until it is listed.
  - **API-40.11's POST and DELETE move the branch version, and CORS doesn't expose `ETag`**, so after each
    holiday write to this branch the page reads the schedule again (D-A1). A kind's hours draft is called
    "changed elsewhere" only when its saved ranges differ from the ones it started from.
  - **The hours PUT has no Idempotency-Key**: a 412 reads the schedule again, and if the kind's ranges equal the
    draft it was saved by a lost answer (D-A9). `weekProblems` in `hours-form.ts` mirrors `BranchHoursRules` (the
    week as a circle, `24:00`, overnight into the next day, 3 ranges a day); change both together.
  - **Special-hours keys are random per branch per attempt, never derived from the content** (D-A4, S-68), kept
    with the exact body until a definite answer: dropped on any 2xx or 4xx, kept on offline, 5xx, 429 and
    `idempotency_in_progress`. A changed form drops every key. A row that has started is "End early" (the API
    ends it yesterday), not "Delete", and has no Undo.
  - **The bulk add is one write and one guard for the whole loop** (`special-add.ts`): the current branch first,
    then at most 50 others from 40.6b's list. It stops on a 429 or a sign-out, and after the current branch is
    refused for anything but "couldn't reach" (the same note would be refused everywhere).
  - **The live-status tag after a Clear is unknown** (204 brings none), so a Clear, a 412 and a 422 read the
    schedule again (D-A3). A set keeps its key per (tag, status, length) until an answer. The expiry timer runs
    from the answer's arrival plus `expiresAt − setAt` after a set (D-A8), so a device clock that is off doesn't
    end it early or late; the page reads again on focus and `visibilitychange`, but not while a write is on its way.
  - **Setting is blocked, with the reason, for an unmanaged or closed business, an unpublished branch and the
    browser offline** (`blockReasonOf`); Clear stays while a status exists (D-A7). Retry-After on 40.12 is an
    upper bound (3600), so the line says "within".
  - **Notes are shown inside `<bdi>`**, never logged (S-71). Backend follow-up for ST-086: refuse format
    characters (`Cf`, e.g. U+202E) in notes too; today only control characters and contact details are refused.
  - **Copy** is in `copy-branch-hours.ts` (`wp.hours`, `wp.special`, `wp.status`); the status labels reuse the
    existing `wp.status.AVAILABLE`/`BUSY`/`UNAVAILABLE`. `TextInput` takes `type` (`date`/`time`), `min`, `max`
    and `maxLength`.
  - **No analytics event yet** (N8): the web has no event client; the analytics story adds it.
  - **Known edges, accepted** (security review of d, outside security): a first delete answered 404 counts as
    done; on "Try again" the stop-after-a-refusal rule follows the first target resent, which is the current branch
    only when it is among them; a language switch remounts the page, dropping drafts and ending a bulk add under
    way (rows not yet sent are not sent).
  - **From the architect hook on d (2026-12-21), not taken:** NIT `DayFieldset` keys ranges by index, so removing a
    middle range moves focus to the next row (the inputs are controlled, so no value is lost); a stable id per range
    is for the UX pass. Follow-ups: `useLiveClock` reads `navigator.onLine` in its initializer, safe because
    `ScheduleGate` renders only after a client read; a shared case list run against `BranchHoursRules` and
    `SpecialHoursRules` and the web's copies would catch a rule changed on one side; the new KN keys join ST-106.

- **Slice f (design §31): the web's claim wizard, claim page and CSP.**
  - **`NEXT_PUBLIC_EVIDENCE_UPLOAD_ORIGIN` is fixed at build** (default `http://localhost:9000`, the compose store).
    It goes into the CSP's `connect-src` and the PUT's origin check, so it must be https or loopback, or
    `next build` throws. One image can't serve two environments: each builds its own (ST-084 sets the Spaces
    origin). `NEXT_PUBLIC_API_BASE_URL` is in the same policy.
  - **The CSP** is every page's own since ST-092, below. Only the admin case page (`isEvidenceViewerPath`,
    `/admin/verification/{id}`) allows `object-src blob:` and `frame-ancestors 'self'` for the PDF viewer (S-46, accepted by the
    owner under DEC-059); browsers then ignore its `X-Frame-Options`. `e2e/security-headers.spec.ts` checks the blob PDF and the
    `connect-src` block.
  - **A new third-party origin (analytics, a map tile host, fonts) is refused by `connect-src` / `img-src`** until
    `security-headers.ts` lists it; the browser console says "Refused to connect".
  - **Session calls can name their person** (`CallGuard {signal, userId}` in `auth.ts`): once the signal aborts, or
    another person is signed in after the token is read, nothing is sent and the call is 401. Every write in
    `claims-api.ts` requires one (S-48); a component gets it from `useCallGuard()`, which aborts on unmount.
  - **API-60.1's key is made once per picked file** (`UploadRequest.ticketKey`), so a retry after a lost answer
    reuses it; only an expired ticket or a 403 asks with a new one (S-51).
  - **A refused send focuses the form's first `aria-invalid` field** (`components/use-focus-on-refusal.ts`, U51); a new
    form gets it from `useFieldProblems` (BUG-050, under ST-097 above).
  - **A name someone typed, inside our copy, goes through `namedLine`** (`named-line.tsx`): a `<bdi>`, `lang="kn"`
    for Kannada script (U57). The copy key must have a `{business}` slot. It and `Titled` give one `<span>`: our
    buttons and many links are flex boxes, where loose words and a `<bdi>` lose the space between them or stand in
    two columns (BUG-056, BUG-061). A `<bdi>` written by hand needs the same; `splitSentences` (`e2e/catalog-kit.ts`)
    finds one without it, on the catalog's pages in `accessibility.spec.ts` (`STATES`).
  - **`ConfirmSheet` has one look on every page**, the sign-in sheet's (`globals.css`, `.confirm-sheet`, BUG-057). A
    closed sheet is still a child of its section, so a rule by position (`:last-child`, `button + button`) reaches it.
  - **The upload is an XHR PUT, not `fetch`**, for progress. It can't refuse a redirect, so `connect-src` stops a
    hop to another origin and a `responseURL` other than the URL sent counts as failed. Only 200 is success.
  - **The claim page and the wizard key their state by the signed-in user**, so a sign-out or another person
    unmounts them; unmounting aborts the upload and its poll.
  - **Decided while building, not in ReqSec:** there is no withdraw while APPEALED (SM-02 has no
    APPEALED→WITHDRAWN move, though §27.2 listed it). Home lists a REJECTED claim only while it is `appealable`
    (slice c1, U61).
  - **Open from the UX review (§32):** the NITs U60
    (raw codes for unknown statuses), U62 (step 1's status region holds the list), U63 (copy) and U64 (focus after
    Upload, Cancel and Remove) are not taken. The KN copy stays DEC-031 drafts (ST-106).
    Two architect NITs are not taken either: `useCallGuard`'s `useRef(new AbortController())` builds one unused
    controller per render, and `EvidenceUpload`'s retry and refresh cast `lastRequest` (set by every send first).

- **Slice f0 (design §28.4): the backend the claim wizard (slice f) needs.**
  - **Upload URLs are signed for `Adapters:ObjectStorage:PublicServiceUrl`** when it is set (compose:
    `http://localhost:9000`), by a second S3 client that never calls storage. SigV4 signs the host, so a URL can't be
    rewritten to another host afterwards; the API still reaches storage at `ServiceUrl`. Staging and production
    leave it empty (Spaces has one public host).
  - **SeaweedFS answers every origin's CORS preflight until the bucket has a rule.** Compose's one-shot
    `object-storage-init` (`infra/seaweedfs/init-bucket.sh`, `cors.xml`) creates `itsnearby-evidence` and limits
    its CORS to PUT from `http://localhost:3000` with `Content-Type`; the API waits for it. The web on another port
    or host gets a 403 preflight: add the origin to `cors.xml` and run `docker compose up object-storage-init`.
    The smoke test PUTs through a URL API-60.1 issued, and checks another origin gets 403.
  - **Spaces CORS and a private evidence bucket are ST-084's** (design §28.1 Q1), with the staging run.
  - **In Git Bash, `docker run` with `/data` or `/etc/...` arguments needs `MSYS_NO_PATHCONV=1`**, or Git Bash turns
    them into Windows paths and the container exits at once (seen 2026-12-20). Compose is not affected.
  - **API-40.19b removes evidence** while the claim is DRAFT, or INFO_REQUESTED for items attached after the latest
    request; a viewed item is kept (409). Both times are the database's: an evidence row's `created_at` is
    `clock_timestamp()` at the insert since f0, not `TestClock`, so a test can't set it by moving the test clock.
  - **API-40.3's 409 with candidates takes a duplicate-check lease** (S-30), so 30 such creates an hour use up
    API-40.2's limit too; a create that finds none takes no lease. Once the limit is used up, every create without
    `acknowledgeDuplicates` is 429, whatever its name (S-40): the wizard shows the wait, not "no match".
  - **Removal and a staff view lock the evidence row** (S-39): the removal `FOR UPDATE`, the viewer `FOR SHARE`.
    A new path that reads or deletes `claim_evidence` for a decision takes one of them too, or races these.
  - **`PublicServiceUrl` must be https, or http on loopback** (S-41); local storage listens on `127.0.0.1:9000`
    only (S-43), so another machine on the network can't reach it.

- **Slice b (design §25): the web pages `/provider`, `/provider/b/{id}` and `…/profile`.**
  - **Provider copy goes through `tp()` (`web/src/lib/copy-provider.ts`), in both languages.**
    `copy-provider.test.ts` fails on a key missing in Kannada, on placeholders that differ, and on an English literal
    between tags in a non-test `.tsx` of `components/provider`. The Kannada drafts wait for a fluent reader
    (DEC-031).
  - **The language is `ProviderLocaleProvider`'s** (`(console)/provider/layout.tsx`): no words until the session is
    known, then the account's language. It sets `<html lang>` and puts back `en` when it unmounts. The admin pages
    stay English.
  - **API field errors:** `BusinessFieldRules` names every refusal in `errors[{field, code}]` (`ProviderFieldCodes`),
    and the web's `ApiError.fieldErrors` carries them. A new rule must name its field, or the form shows only the
    general line.
  - **A save's answer is dropped once its form has gone**, so the shell can keep an old version after a save
    finished on another page; the next save then gets a 412 and the reload (design §25).
  - **The Kannada table in `copy-provider.ts` is `// prettier-ignore`, wrapped by hand.** Prettier counts Kannada
    vowel signs as zero width, so it would leave lines past 100 columns that self-check then lists. Split a long
    Kannada string with `" +` yourself; the ignore comment must be alone on its line, or Prettier ignores it.
  - **The profile names its categories one `GET /v1/categories/{id}` each** (at most 10, again on a language
    switch; architect hook review of slice b). Fine for b. When slice c's category picker needs the list anyway,
    read it once and name the business's categories from it, or add a batch read.
  - **"Contact support" links to the grievance page** (owner, 2026-12-20). Slice f adds the verification note's
    claim link and the claim status (UX §26 U7).
  - **Not built in b:** the unsaved-changes guard on leaving a page; the attention rows are plain text until slice c's
    branch pages (U4); UX U28 (the status legend repeats the heading) and
    U29 (the sheet's description leaves out the account line) wait for slice c's screen-reader pass.

- **Slice b0b (design §24; DEC-056; migration 0061).** A local database that ran 0061 must be recreated if the file
  changes before the merge (section 2).
  - **The staff rename list and decision act only on VERIFIED businesses.** A waiting rename on a REVOKED or listed
    unverified business is never listed; a decision on one clears the four pending columns, writes a
    `BUSINESS_RENAME_DROPPED` audit row (reason `NOT_VERIFIED`) and a `BusinessRenameDecided` event with decision
    `DROP`, commits, and answers 409 `rename_dropped` (§24, architect hook review of b0b).
  - **`requestedAt` is the decision's fencing token**, sent back exactly as read (microseconds). The decision takes
    no If-Match: the owner's other edits don't stale it. A client that rounds the time gets 409.
  - **The previous names (DEC-056) are staff-only.** `previous_display_name`, `previous_display_name_kn` and
    `previous_name_replaced_at` must never reach a provider or public answer; only `BusinessRenameQueue` reads them.
    A later approved rename overwrites them. ST-081's Business 360 should show them, and re-verification (PROV-03.4)
    may want them (DEC-056, revisit).
  - **`BusinessRenameDecided` has no consumer** until ST-070's owner notice; the outbox marks it published, as
    `BranchLocationReviewDecided` (DEC-053). On ST-070's backlog row.
  - **The console reads 409 `rename_dropped` as "not-found"** (nothing waits now, as after another staff member's
    decision) and any other 409 as "changed" (reload to see what waits).
  - **`OutboxDispatcherTests` marks every pending outbox event published before each test.** That is safe only while
    every test class on the shared database is in the one serial collection; `PostgresCollectionTests` fails if one
    is not.
  - **Security code review of b0b (ST-053.md, 2026-12-19): APPROVE, LOW follow-ups.** S-24 is resolved by DEC-056.
    - S-25: a rename on a business that is published but not VERIFIED (a revoked one) waits where no staff member
      sees it until a staff decision drops it (now audited). Nothing writes REVOKED today. When PROV-03.4 or a staff
      revoke is built, drop the rename in that write (with the same audit row and event), or list it for staff. On
      ST-081's backlog row.
    - S-27: the `BusinessRenameDecided` outbox row carries the deciding staff member's `actor_user_id`, as every
      outbox row does; ST-070's notice shows the owner only the reason code's label. ST-086's data inventory (05 §4)
      lists the previous-name columns (staff-only, kept until the next approved rename or erasure).

- **Slice b0a (design §17–§23; DEC-055; migration 0058).** A local database that ran 0058 must be recreated if the
  file changes before the merge (section 2).
  - **API-40.1 and API-40.4 live in `BusinessProfileService`** now; `BusinessDraftService` keeps create, the
    duplicate check and claims. Access is `ProviderScope`'s alone (architect §18 F1): `ReaderOfAsync` for a read,
    `AllowsAsync(business.profile.edit)` for a PATCH, checked again on the row the PATCH locked.
  - **A later unverify must clear all four pending-name columns** (`pending_display_name`, `pending_display_name_kn`,
    `name_review_since`, `name_review_requested_by`). No CHECK ties them to VERIFIED (architect §22.1 A1), so nothing
    fails if a re-verification (PROV-03.4) or a staff revoke forgets; the waiting name would just sit there. b0b's
    staff list and decision act only on VERIFIED businesses either way (b0b drops a rename it meets on any other).
    On ST-081's backlog row.
  - **PROV-03.4's re-verification freeze:** when it is built, API-40.4's PATCH must be refused while frozen too
    (security S-15), and a rename rejected as `IMPERSONATION` should start a re-verification (§22.2). Until then staff
    can suspend the business (ST-052).
  - **ST-070 must show the owner a rejected rename's reason.** Until its notice exists, the owner sees a rejection
    only as the waiting name gone (§21.3).
  - **PROV-02.1's private draft revision** for a claimant of an existing listing is not built (§17.2: a claimant has
    no role until approval). It is a follow-up for the product owner, not a new story; `wp.profile.draftClaim` stays
    unused in slice b.
  - **Only a private draft is changed at once** (`BusinessProfileRow.IsPrivateDraft`: DRAFT and never verified). Any
    other business, a revoked or a listed one too, keeps its public names while a rename waits, and is audited.
  - **API-40.4 can't clear a field:** a JSON null keeps the stored value, as in ST-050 (0058's header).
  - **The audit holds field codes, never values** (§22.4): `fields` is an allowlisted diff key whose values are codes
    (`DISPLAY_NAME`, `DESCRIPTION`, …). `AuditDiff` refuses a name or free text, so don't try to add the old and new
    names. `BusinessProfileApiTests.No_field_value_reaches_the_audit_or_the_events` scans the rows and the events.
  - **Security code review of b0a (ST-053.md, 2026-12-19): APPROVE, LOW follow-ups.** S-20 and S-21 were fixed with
    the architect hook review of c5ce6afc (design §23); still open:
    - S-22: the audit's `fields` key accepts any code-shaped word; allow only the six field codes when it next changes.
  - **A names-only PATCH of a verified business sends no event**, but moves the business version, so the branch's
    search source version moves too; the next event rebuilds the same text (architect §22.1, harmless).

- **`BranchAccess` takes the endpoint's permission; there is no default.** Pass `BranchProfileEdit`,
  `BranchHoursEdit` or `BranchStatusSet` to `ReadAllowedAsync` and `BranchLockRequest.Shared(...)`. Slice a2's hours,
  special-hours and live-status endpoints pass their own. `ProviderScope.Grants` names each permission a role gets;
  a prefix match would hand a branch manager `branch.staff.manage` (security ST-053 S-1).
- **Who sees which branches is `ProviderScope.VisibleBranchesAsync`:** an owner all, an open draft's creator all
  until someone owns it, a branch manager or catalog editor their own, anyone else none (404).
- **`PreviewBranchSql` (ProfileStore) must stay in step with `provider.v_public_branches`:** the preview reads the
  base tables so a draft has one. `BranchPreviewApiTests.A_published_branchs_preview_is_its_public_profile_exactly`
  pins them together as exact JSON; change the view, then the preview.
- **`PublishFactsSql` (BranchPublication) is shared** by the publish check and API-40.6b's `publishBlockers`.
- **`ProviderBranchDto` gained `regularHours`, `specialHours` (from today, IST) and `liveStatus`** on every answer
  that returns a branch. Live status shows only for a MANAGED business, as in public; a draft business never has one.
- **Slice a2 (the writes; design §14, §16; migration 0057).** A local database that ran 0057 must be recreated if
  the file changes before the merge.
  - **`ck_business_reopens_on`:** `reopens_on` may be set only while TEMPORARILY_CLOSED. A later staff write that
    moves a business to SUSPENDED or ACTIVE (ST-081) must clear it in the same UPDATE, or it fails the check.
  - **Live status reaches `branch_availability` only for a MANAGED business** (D037). `ReadyBranchAsync` leaves the
    business NEVER_MANAGED: tests of live status call `SetManagementAsync` first.
  - **Live-status times come from the transaction's `now()`**, the same moment for `set_at`, `expires_at` and the
    "until closing" end; never compute them in C#. The hourly limit is a counter row per branch
    (`provider.live_status_write_counts`, a fixed UTC hour), and `Retry-After` is its upper bound.
  - **The hours write reads the returned DTO inside its transaction** (`ReadDtoAsync` on the same connection): it
    relies on Npgsql running commands in the connection's open transaction.
  - **An hours PUT always moves the version and sends `BranchUpdated[hours]`**, even when nothing changed.
  - **EVT-11 is written for draft branches too**; `WebRevalidationConsumer` refreshes only published ones, and
    `BranchDocumentSource` ignores it (live status lives in the availability row).
  - **API-40.9 contacts take `isPublic`:** an email is private unless set, a phone or WhatsApp number can't be
    private (400). 0057 made every existing email private.
  - **For ST-086 (03):** API-40.9's `isPublic`, `special_hours_limit_reached`, the three audit actions
    (BRANCH_HOURS_CHANGED, SPECIAL_HOURS_CHANGED, BUSINESS_OPERATIONAL_STATUS_CHANGED), 0057's columns, check and
    table, and the operational reason codes.
- **The branch read takes its schedule outside the branch's snapshot** (`BranchService.ReadDtoAsync` then
  `BranchSchedules.ReadAsync`; architect hook on e422d69, MINOR, no change asked): after a write, the schedule can
  come from a moment later than the `version`. Slice a2's hours and live-status writes return this DTO: read both in
  the write's transaction there (slice a2's hours write does).
- **Open NIT (architect hook on 5d65996, optional):** the list's and the preview's REPEATABLE READ snapshots could
  also be `READ ONLY`, to state the intent.

### BUG-032 a business without an owner (DEC-089; design `Docs/design/BUG-032-ownerless-business.md`, 2026-12-25)

- **Three rules hang on `management_changed_at`** (ST-060 S-9), written when the last owner leaves and on a reclaim, never on a
  first approval: a confirmation made by then counts for nobody (`PublicOfferCards`, `OfferDocumentSource`, `OfferDtos` and
  the list filter in `OfferRows`; change all four together); while the business is UNMANAGED it is history instead, shown
  with its date (DEC-073 item 4); and UNMANAGED **with** the column set means "lost its owner", while a listing we seeded
  is UNMANAGED without it (`ClaimRouting`).
- **A new personal field on a business or a branch goes into `OwnerDataScrub`**, or the next owner reads it and staff may
  publish it. `OwnerDataScrubTests` searches every table outside Identity for the number, but not for other values.
- **A new business or branch role ends in `StaffRolesOfOwnerlessBusiness` too** (DEC-052 item 7): ST-102 adds the roles people
  can really be given.
- **`branch_contact_changes` can be emptied, never changed** (0072, 0082): `previous_phones` to `'{}'`, for a business
  without an owner, for an archived one, and 30 days after the change. Its readers must take an empty list.
- **A consumer of `AccountClosed` that locks a business takes the business first**, `ClaimantDeletion` the claimant first; so
  they are two consumers, and `OwnerlessBusinesses` reads the row without a lock before it takes it.
- **A shop without an owner stays public without a phone**; the publish checklist applies again only to a new publish.

### ST-115 your data (`st-115-your-data`, 2026-12-26; design `Docs/design/ST-115-account-and-data.md`)

- **Open, from the security scan (DEC-098 item 2):** `GET` of a finished data file answers any live session of the person for
  its 7 days, without a fresh code. Whoever holds a stolen session can fetch a file the person asked for. To build with this
  story: a `DATA_EXPORT` step-up for the download, or the download kept to the session that asked.
- **A STEP_UP code is asked for with the one action it unlocks** (`stepUpPurpose`, 0076), and `POST /v1/auth/step-up` with another
  action answers like a wrong code. A new action goes into `StepUpPurposes.All`, and its client sends it both times.
- **A page never asks for the full phone number of the signed-in person:** leave `phone` out of a STEP_UP challenge and the code goes
  to the account's own.
- **What a deletion does to a business is decided in one place**, `AccountClosurePreview.OutcomeWithoutOwner`; the deletion
  (`OwnerlessBusinesses`) uses it too, and `AccountClosurePreviewTests` compares what was said with what was done. A new outcome needs
  its words on the page.
- **A data file's download may answer 403 `step_up_required`** (S-2): then get a `DATA_EXPORT` code and send its token as
  `X-Step-Up-Token` with the GET. The browser that confirmed the request is free for `DownloadWithoutCodeMinutes` (15).
- **The page must read `/v1/me/account-closure` again when it asks**, since a co-owner may have left (design §6).
- **Open, narrow (older than ST-115):** a request repeated in the very moment its job completes can answer 500, as the open request
  is gone between two statements of `DeletionRequestService.RequestAsync`. Taking the user's row first would deadlock with the
  worker's deletion of the grants; retry once instead when the page makes it likelier (slice 2).

**The file:**

- **The worker needs `Security:FieldEncryption` now**, the API's own keys: it seals a person's file and the API opens it. Without it
  the worker doesn't start. Its `appsettings.Development.json` holds the local key, the same as the API's
  (`PersonalDataPartsTests` compares them). A new key goes to both hosts before either makes it `CurrentKeyVersion`.
- **A module that starts to hold something about a person adds it to its `IPersonalDataPart`**, and a new part goes into
  `PersonalDataParts` (worker) and the list in `PersonalDataPartsTests`. `PersonalDataCoverageTests` fails for a new column whose
  name says that it names a person or holds a contact, an address or their words, until it is in a part or has its reason there. A
  column with another kind of name isn't noticed: think of the file when you add one.
- **A part reads lists through `PersonalDataReader.ListAsync` only**, with a SELECT that ends in its ORDER BY, newest first; it adds
  the limit of 5,000 and the file names the list it cut.
- **Whose business it is has one answer for the file**, `IPersonalBusinesses.OwnAsync`: owned now, or a draft of theirs that nobody
  verified or owns. Don't use `created_by` alone (S-4).
- **A failed part shows only its section and the error's type and stack** in `platform.jobs.last_error` and the log
  (`PersonalDataPartException`, S-10). To see more, run the part locally on a copy of the case; don't add the inner error.
- **Deploy the API before the worker with migration 0077:** an API of the release before answers 404 for a file the new worker
  sealed, until it is replaced too (architect hook, 2026-12-26). No environment has a file yet.
- **The page** is "Your data" at `/{locale}/account`; the Android app has none yet, and needs one before its own launch (ST-043). Step-up calls live in `lib/step-up.ts` now, not in
  `auth.ts`; a new use passes its purpose first, and no number. `useCodeSheet` gives any page a code for one thing.
- **What the page says about deletion is `copy-account.ts`**, one line for each fact. A change of a retention, of
  `OwnerDataScrub` or of `ClosureOutcomes` changes its line too; an outcome the page doesn't know is shown as a page that can't be
  read, never guessed.
- **A new page goes into both lists of pages**, `web/src/lib/faults/pages.ts` and the API's `ClientErrorRules.Pages`.
- **Data files are sealed only:** `identity.data_exports.content`, the clear column of the release before 0077, went with
  migration 0080 (ST-116), in one release, as nothing is deployed yet (DEC-099 item 3). From the first deployment on, a dropped
  column takes two releases again (ARC-08.4).

### ST-116 how long a claim's papers and words are kept (2026-12-27; design `ST-116-claim-words.md`, DEC-099)

- **One rule, `ClaimRetention.KeepUntilSql`**, for the daily job, its gauges and the person's data file: from `claims.closed_at`, 1 year (REJECTED,
  WITHDRAWN, EXPIRED) or 3 (APPROVED, REVOKED); at once for a claim that expired or was withdrawn without ever being sent in (DEC-100). Every UPDATE
  that can close a DRAFT takes `ClaimRetention.ForgetUnsentSql`, which clears its note.
- **The last day to send in, to reply or to appeal ends with the day in India** (`ClaimLastDay`, BUG-046): `submitBy`, `respondBy` and `appealBy` are times in
  that day, for the page to show its date, not the moment it ends. A new deadline shown as a day uses the same rule. A test that needs one
  open or over takes `ClaimSteps.WindowBegan`.
- **`claims.closed_at` is set by a trigger** whenever the status changes; no code writes it. A test that dates a decision back sets it after the
  status, in a statement of its own (`ClaimSteps.DecideAsync`, `ClaimRetentionTests.MoveAsync`).
- **A claim's words** are `claims.note` and `decision_note`, `claim_responses.note`, `claim_appeals.reason` and `decision_note`, and
  `verification_case_notes.note`. All can be NULL now: deleted (`claims.words_deleted_at`). **A new place for such words goes into
  `ClaimWordsPurge`**, and `No_copy_of_a_claims_words_is_left_anywhere…` fails for a copy anywhere in the database once a step of its journey
  writes one: add the step.
- **The audit never holds a claim's note**, only its id (`noteId`): the audit is kept 3 years.
- **The two append-only note tables** let a note go only when it is over 360 days old and its claim's words are marked deleted. So the periods
  can't be set below 365 days (checked at start-up): a shorter one needs a migration of `provider.guard_claim_words_mutation`.
- **An alert over several measures of one worker reads them by `__name__`, never with `or`** (BUG-044): `or` drops a series whose labels match one
  before it. `infra/scripts/alert_rule_cases.py` fires the rule with each measure alone, in `observability-check.sh`.
- **Not covered:** a hold for one claim (runbook, L-07).
- **Which message a claim shows is `ClaimMessages`' one rule** (BUG-045), for the claim's read and for the list's `hasMessage`. After an
  upheld appeal and after a reply the claim is IN_REVIEW alike, with a note in `decision_note` alike: only `decision_reason_code` tells them
  apart. A new decision that leaves a claim IN_REVIEW with a note needs its reason codes there. The person's file has every message that is
  kept, whatever the page shows, a question as `infoRequested` by its reason codes. The web and the app show the note they are given and
  ask for no status: don't put the status checks back.

### ST-066 what a business sells, for customers (s1 merged in #190; s2 on `st-066-s2-offer-page`, 2026-12-23)

- **Stock is fresh for 1 day and a price for 7, in every category** (DEC-072, migration 0081). A category may still have a window of
  its own, by a new migration; in a test, `OwnWindow` gives it one until it is disposed. A running API reads the change within
  `Taxonomy:CacheSeconds` (5 minutes), without a restart. The performance data's ages follow the windows (shape version 5).
- **The 5 free branches (`ShopLocation:MaxBranchesPerBusiness`) are asked about when a branch is added, and never after:** a business
  that has more keeps them. Rows written by SQL (seeds, the performance data) aren't asked at all.
- **Freshness words have one home:** `priceConfirmedText` and `stockConfirmedText` (`web/src/lib/result-text.ts`), drawn by
  `OfferFacts`. A new screen with a price uses them; none works freshness out from a date (UX-DS-03).
- **"Nothing listed" and "See all" follow what the API sent, not what could be drawn** (`offersPreviewOf`).
- **`guestRead` keeps no 404** (S-7), so each ask for an unknown id reaches the API, under its per-IP limit.
- **Anything fixed to the bottom of a phone** sets `--contact-bar-height` through `useBarRoom`; the page's padding and
  scroll padding follow it. One such bar a page: a second would overwrite the first's height. jsdom has no `ResizeObserver`: `vitest.setup.ts` has an empty one.
- **Next answers an RSC request 200 even when its page is a 404**; test a 404's status on the HTML.
- **An offer's address has one maker, `OfferSlug.Of`** in Catalog's contracts, from the English title. No client makes a
  slug; the id is the key, and any other words redirect once.
- **A page that may end in `notFound()` ends there in the lookup its metadata shares** (S-12). Next puts the metadata of
  a page that throws `notFound()` later into the 404's data.
- **A server page can't import a file that imports `lib/auth.ts`**, even for one helper, and only `next build` says so.
  Field checks are in `lib/shape.ts`.
- **`guestRead`'s count of 429s is one web process's.** With several replicas, sum the log lines or count in a metric
  (ST-082).
- **A thrown error's `digest` is what alerts see**: `OFFER_UNAVAILABLE` for an offer the API didn't answer.
- **A back-to-results e2e chooses an area first** (`chooseKoramangala`): without one, a line added above the list moves
  it by 69 px.
- **The e2e's stub API has shops in each state** (`shops` in `stub-api.mjs`), in no search, list or sitemap.
- **On Android (s3, 2026-12-27), price and stock have one reader and one set of words too:** `card_facts.dart` and
  `fact_text.dart`. A new screen with a price uses `TitleWithPrice` or `OfferPrice`; none works freshness out from a date.
- **An offer's page reads its business with the session, and the offer without:** the contacts are who asks's own, and
  nothing of the business shows while it is read again after a sign-in or sign-out (S-1 of ST-043).
- **A sliver list builds its first row even when it is far below the screen**, so a list of one row can't say "the end is
  near". The next page is asked for by the last five rows.
- **A page reached by `restorablePush` checks its saved arguments** and shows `NotAvailableScreen` for any other shape,
  without asking the API.
- **A page with prices or hours mixes in `ReadAgainOnReturn`** and names all its reads in `invalidateReads`; "open now" on any page
  is `openStateOf`.
- **A provider's name in a line with other words goes through `isolated()`** (S-84, S-17); a test then finds it with the
  same function.
- **`OffersApp` (`test/support/offers_app.dart`)** opens any of these pages; `offers.dart` has the answers.

### ST-060 offers (slices 1–6 merged in PRs #143, #146, #147, #149, #152, #153; 2026-12-20)

- **Migrations 0062 to 0064 (slice 6, the exact-model path).** 0064's BRAND list is approved (DEC-057), "anchor"
  included, though it is also an alias of the category "Magicians & anchors"; a later change to the list is a new
  migration or the admin editor. The deploy steps, the `datcollate` check among them, are in
  `Docs/ops/runbooks/st-060-offer-search-deploy.md`.
- **The exact-model read needs Npgsql to prepare nothing** (`Max Auto Prepare` 0): each `LIKE @modelPrefixN` is
  planned with its value, which turns it into a range of `ix_sd_identity_prefix`. A generic plan would scan instead,
  silently; `ExactModelSearchTests.The_api_prepares_no_statement_so_each_prefix_is_planned_with_its_value` fails if
  the data source enables it.
- **A model key is a prefix ending in `|`** (`ItemIdentity.ModelPrefixOf`): `havells|hs1200|` never matches
  `havells|hs12000|`. A change to `ItemIdentity.KeyOf` or `ContactText` compaction changes stored keys and must keep
  `ModelPrefixOf` its prefix (`ItemIdentityTests`) and the corpus keys equal (`RelevanceSeedTests`).
- **`Search:Match:Title` is 0.95 and `Identity` 1.0** (slice 6, design §23.14 item 7), and the cursor purpose is v2:
  a test or a corpus judgment that assumed a title match scores 1.0 must use `SearchMatchScores.Title`. A later
  change to the scores that a cursor holds moves the purpose again (`SearchTokens.CursorPurpose`).
- **Open from slice 6:** search-relevance's sign-off of `Match.Title` 0.95, which moves every title match, not only
  model queries (architect review of slice 6); a provider's own brand spelling
  ("Havells India") is keyed as typed and missed by the arm until ST-065 (DEC-058).

- **A copy (slice 5, `OfferCopier`) is a create of each source**: `OfferCopier.InputOf` builds the `OfferInput` a
  create would send, and `OfferService.Checked` and `OfferPlanner` check it. A new create rule therefore applies to
  copies too; a new offer column must be added to `InputOf` (copied) or left out on purpose (design §23.12 item 6),
  and `OfferCopyTests.A_copy_makes_drafts_of_the_same_items_without_the_branchs_own_facts` extended.
- **Open from the slice 5 security code review** (C-21): create (`POST /v1/provider/offers`) and confirm have no
  test that a replay after the caller's role is revoked answers 404, as copy now has; for ST-084's BOLA matrix.
- **`ICatalogBranchAccess.LockAsync` reports the business it found through the branch before locking the branch**
  (Provider's `CatalogBranchAccess`). `branches.business_id` is never updated today, so they agree; a later path that
  moves a branch must lock the business it leaves and re-read the branch's business after the branch lock, or a
  write waiting on that branch would see the old business (found while building slice 5).
- **The public offer reads (slice 4) read only the public views** (`PublicOfferStore`): `catalog.v_public_offers`
  and `provider.v_public_branches`. A new field in `OfferCard` or `OfferDetailDto` (or their nested records) fails
  `ArchitectureTests/OfferContractTests` until it is added to that test's list, on purpose (ARC-02.5); check it
  against LOC-05 and the security review before adding it.
- **Provider reads offers through `Catalog.Contracts.IOfferCardSource`** (the profile's and the provider preview's
  `offersPreview`), after its own reads, so one request holds one pooled connection at a time. Provider must never
  reference the Catalog implementation project: Catalog already references `Provider.Contracts`, and the
  architecture tests forbid it.
- **API-21.2 orders by the first 200 characters of the shown title** (`PublicOfferStore.MaxSortTitleChars`), and the
  cursor cap is computed from it. A change to the title limits (0056, `OfferFieldRules`) or to the cursor's JSON
  must keep `PublicOfferApiTests.A_cursor_longer_than_any_this_endpoint_writes_is_refused` true at its boundary.
- **Open from the slice 4 security code review** (`Docs/security/reviews/ST-060.md`): C-18, no test fails if the
  guest offer reads lose the global guest limiter (for ST-084: a test that no anonymous endpoint but health and
  metrics disables rate limiting, or S-10's 429 on the 61st read a minute); C-20, `OfferCard.Images` and
  `PublicBranchDto.Media` are `IReadOnlyList<object>` until the media story gives them named records with
  contract-test rows.
- **The provider's public preview shows `offersPreview` only once the branch is public** (`v_public_offers` lists no
  offer of a draft branch): "exactly what customers see". ST-053's preview screen should say "Offers appear here once
  the branch is published" rather than "No products listed yet".

- **Migration 0060** (slice 3: four card price columns on `search_documents`, `ix_sd_business`,
  `search.branch_offer_reindex`, the one-off delete of orphaned `search_index_state` rows; 0059 until 2026-12-19).
  Until it merges, a local database that ran an earlier copy must be recreated (section 2).
- **The worker now indexes real OFFER documents** (`OfferDocumentSource`, slice 3), so a `search.rebuild` of the OFFER
  kind deletes every OFFER document whose id isn't in `catalog.v_public_offers`, seeded perf and relevance documents
  included (B-2). Don't start an OFFER rebuild against a stack that holds `perf/data` or `perf/relevance` seeds until
  dataset v5 seeds matching Catalog rows. Search tests that seed OFFER documents use a test source, not the worker.
- **A branch's offer documents follow it through jobs, not the delivery** (design §23.4.2, §23.9): `BranchUpdated`
  with `status`, `location` or `serviceAreas`, `ProviderVerified` and `BusinessOperationalStatusChanged` queue
  `search.reindex-branch-offers`, coalesced on `search.branch_offer_reindex`. A location or status change also makes
  the branch's offer documents unsearchable in that delivery until the job rewrites them, so offers briefly leave
  search after such an edit (accepted, S-16). A test that checks an offer document after a branch change must run the
  reindex job (`OfferIndexingTestBase.RunReindexJobsAsync`).
- **Search writers lock in one order** (`IndexLocks`, §23.9): generation row → index state rows (key order) →
  availability rows (branch order) → documents. A new writer of search documents follows it, or two writers can
  deadlock.
- **A deleted search document takes its index state row with it** (§13.4). A test that read the state row of a
  removed document now finds none (`SearchIndexerTests`).
- **A business event finds its branches through the view and the documents** (security review C-13): both search
  sources add the branches the business's documents are on to `v_public_branches`'s, because the view leaves a
  SUSPENDED business out. A new source that fans out per business must do the same, or a suspension leaves its
  documents searchable.
- **A dead branch offer reindex chain leaves the branch's offers hidden** until the branch's next qualifying event
  (security review C-15): the stale restart runs only on a request. It fails closed (offers missing, nothing leaked).
  ST-084 should alert on failed or dead `search.reindex-branch-offers` jobs; the runbook
  (`Docs/ops/runbooks/st-060-offer-search-deploy.md`) lists the hidden branches and the fix. Open from the architect
  review of slice 3: a race test of two `BranchUpdated` deliveries for one branch while a batch holds its generation
  row (only the sequential coalescing is tested), and search-relevance to confirm that offer documents carrying the
  business's badge and management status don't change how branches and offers mix in ranking.
- **Slices 3 and 4 deploy together** (slice 3 is merged and waits for slice 4), with the OFFER rebuild and count check
  of `Docs/ops/runbooks/st-060-offer-search-deploy.md` (A-4, B-12).
- **Still open from slice 3:** search-relevance's corpus queries (Q6; design §23.10 R-2 and R-3). ST-060 stays open
  until they are recorded.
- **A perf or relevance run on the shared stack replaces the containers another session uses.** Give it a project and
  ports of its own (slice 7, design §23.16): `COMPOSE_PROJECT_NAME`, `API_HOST_PORT` and the other `…_HOST_PORT`
  variables of `infra/docker-compose.yml` (the command is in `perf/README.md`). 0 takes a free port, but not for the
  API, whose address the scripts must know. Take the project down with `-v` afterwards. The two stacks still share
  the processor, so note what else ran.
- **The stocked shops of the perf harness have catalog rows, and a clean-up can take offers away only as the purge
  does** (slice 7): 0056's guards let an offer and its histories go once it was REMOVED over 30 days ago, so
  `perf/lib/stack.sh`'s `catalog_removal_sql` first dates them so. A new table that refers to an offer must be added
  there. The 100 shop owners' accounts stay in the database, as consents are append-only; they are found again by
  phone.
- **`provider-offer-update` runs by itself** (slice 7): the worker indexes its writes while it runs and after it.
  `run.sh` waits for an empty outbox and index queue before each scenario, five minutes at most, so a stack whose worker is
  stopped measures nothing and says so.
- **Search holds 20 req/s over full catalogs, not 40** (slice 7, 2026-12-31, design §23.17; again on 2027-01-02, BUG-090): a
  place search no longer checks every service area, and most other kinds are over 500 ms at 40 too, cause not looked into. The stocked seed is at shape version 2 since; the recorded runs are of version 1.

- **Migration 0059** (slice 2: `catalog.v_public_offers`, `management_changed_at` appended to
  `provider.v_public_branches`, BRIN indexes on the histories' times, `ix_offers_removed`). Until it merges, a local
  database that ran an earlier copy of the file must be recreated (section 2). Renumbered from 0057, then
  0058, on 2026-12-19, as ST-053 slices a2 and b0a merged their own; ST-060 slice 3's migration is now 0060.
- **`catalog.v_public_offers` depends on `provider.v_public_branches`** (design §3, B follow-up). `CREATE OR REPLACE
  VIEW` may only append columns, which keeps Catalog's view working; a Provider migration that drops, renames or
  retypes a column of `v_public_branches` must drop and recreate `catalog.v_public_offers` in the same file, or the
  migration fails on the dependency.
- **Every write to an offer that is PUBLISHED before or after it sends `OfferingChanged`** (EVT-15) in its
  transaction, through `OfferRecorder`. A new offer write goes through it too, or Search (slice 3) never hears of the
  change. Nothing consumes the event before slice 3: the dispatcher marks it published, so slice 3's deploy rebuilds
  the OFFER documents once (design §20, B-12).
- **The offer jobs run in the worker** (`CatalogModule.RegisterJobs`): `catalog.expire-offers` every
  `Catalog:Expiry:IntervalMinutes` (5) and the daily `catalog.purge-offers`, both on the `default` queue (concurrency
  1), so a long purge chain delays the queue's other small jobs between its batches. Host start refuses a removed-offer
  retention under 31 days or a history retention under 91: a day above the floors migration 0056's triggers hold as
  constants, since the job's cut-offs use the worker's clock and the triggers the database's (security C-10).
- **The purge deletes rows other tests may leave** (unreferenced provider items, removed offers past 180 days, old
  confirmations), across the whole shared test database. A test that needs an orphaned item or an old history row to
  stay must not run the purge, and `OfferJobTests` reads only its own rows.
- **Offers and their histories can't be deleted** (0056's guard triggers, §23.4.1 of the design): only a REMOVED offer
  past 30 days that was never suspended, with its histories first. Tests make their own business and branch each time
  (`OfferApiTestBase`) and never clean offers up; a schema test that needs a row writes it in a transaction it rolls
  back (`CatalogSchemaTests`).
- **Every write under `/v1/provider/` now counts against a per-user bucket** (`RateLimits:WritesPerUserPerMinute`,
  120, in each API process; S-5). A test that makes more provider writes than that as one user within a minute must
  raise it in its host's settings, as `OfferAccessTests` lowers it.
- **The test host's clock stands still** (`AuthTestHost.Clock`, a `TestClock`): every write of one test shares one
  `now`, so confirmations and histories of several requests carry the same time. Advance the clock between requests
  when a test reads their order (`OfferPatchTests`).
- **The draft creator's access is one rule** (`ProviderScope`, S-13): a never-published business, neither VERIFIED nor
  REVOKED, nobody owning it, and never on a PUBLISHED branch. A test that wants a creator to keep access must leave the
  business as a draft; anything else needs an OWNER role.
- **`ProviderPermissions` lives in `Provider.Contracts`** (B-6), with the two catalog permissions Catalog passes to
  `ICatalogBranchAccess`. CATALOG_EDITOR holds only those, on its own branch.
- **Offer endpoints read their JSON body themselves** (`OfferBodies`, 64 KiB counted as read, S-11), after the
  permission check. A new offer endpoint takes no bound body parameter, or a stranger's bad body would answer 400 before
  the 404 (architect lesson "on a resource id, check permission before anything else answers").
- **The freshness rule is `OfferFreshness` in `Taxonomy.Contracts`** (B-6). Search's in-stock filter states FRESH again
  in SQL; `SearchFilterTests` pins that both agree at the window's end. Change both together.
- **`ContactText` joins digits across anything that is not a letter** (security code review C-1, two architect
  reviews, 2026-12-18): every punctuation mark, dash, space and invisible character between digits counts, in the
  detector and in `Mask` alike, so no unlisted separator lets a number through. The cost is accepted and stated
  (design §23.7): ten or more digits joined only by punctuation read as a phone, so "1,500, 2,000, 3,500" and
  "10:00-13:00, 16:00-20:00" are refused in public text of every module; written with words ("1,500 to 2,000",
  "10:00-13:00 and 16:00-20:00") they pass. ST-053's editor should say so beside the refusal (`BusinessClaimRulesTests`
  pins both sides). An audit note's date followed by a time is masked whole, and a punctuation-separated number list
  in an audit note becomes one `[phone]` (ST-090's reader should know).
- **Text saved before this rule may be refused on its next save** (architect review of e35b9ca, MINOR, 2026-12-18): a
  business or branch text that passed the older separator list (a description with "10:00-13:00, 16:00-20:00") is
  checked again only when that field is sent again, and is then refused with `contact_details_not_allowed`. No
  stored row is rewritten or hidden. Before launch, a one-off query over the public texts (business and branch names
  and descriptions) with the new rule shows whether any exist; the provider screens (ST-053) explain the refusal with
  the "write numbers with words between them" hint (ux-localization).
- **C-8 of the slice 1 security review is accepted**: an existing but foreign offer id costs a few more queries than a
  missing one (ids are UUIDv7 and not public before slice 4). C-4, C-5 and C-7 are fixed in slice 2 (design §23.8).
- **Open from the slice 2 security code review, for slice 4** (`Docs/security/reviews/ST-060.md`): C-9
  `v_public_offers` still returns stock for a business that isn't MANAGED (and confirmations older than
  `management_changed_at`) and the `name:` form of `identity_key`. Slice 3 applies both rules in search (the offer
  source and the cards), and slice 4's public reads apply the first (`PublicOfferApiTests`, S-9 and the unmanaged
  business) and expose no identity key at all (`OfferContractTests`). C-12 is met for archived branches in slice 3
  (their `BranchUpdated` removes the offer documents); a public business's archive comes with ST-081 and its
  event. C-11 (the Idempotency hash leaves out If-Match) is accepted,
  for ST-086.
- **An offer past its `valid_until` is hidden by `v_public_offers` before the expiry job marks it** (up to one
  interval, 5 minutes, plus any skew between the worker's clock and the database's). Search's offer documents carry
  `valid_until` and the candidate SQL filters on it at read time (`SearchSql.PassesFilters`, 03 §3.13), so they don't
  wait for the EXPIRED event (architect review of slice 2).
- **Architect follow-ups of slice 2, not done:** a partial index on the archive dates for `ArchivedBranchSource` once
  archived branches are many (ADR-02); a PATCH of a PUBLISHED offer may set a past `validUntil` only if field rules
  allow it (they require a future date, S-11), so the expiry job is the only path that ends an offer.
- **Offer tests that make a business public archive it when they end** (`OfferApiTestBase.DisposeAsync`): a public
  business left behind showed in other tests' public lists and duplicate checks.
- **The `freshness` list filter is SQL now** (C-7): `OfferRows.ListAsync` states `OfferFreshness`'s "not FRESH" again,
  with each category's windows passed as arrays. Change both together; `OfferListTests` pins them at the window's end.
- **The category-rule pause (design §23.4.3, Q18) is not built**: `TaxonomyChanged` has no producer yet. ST-081's
  taxonomy edit builds it with the screen (DEC-116); until then category rules change only by migration,
  and such a migration must say what happens to the PUBLISHED offers it makes refusable (design §23.8).
- **Slice 3 carries search-relevance's Q6 conditions** (design §23.7): BRANCH documents keep the business's own
  categories (they do: `BranchPlaces` reads the business's `category_ids`), and three corpus queries (an
  out-of-category service offer against real plumbers, many offers of one branch in a category, "toothbrush") are
  added before slice 3 closes. They wait with the perf work (the relevance run uses the same stack).

### ST-082 observability (slices 1 to 3, in progress, 2026-12-17)

- **Settings (`Telemetry:*`).** `OtlpEndpoint` (base URL; `v1/traces`, `v1/logs`, `v1/metrics` are added),
  `OtlpHeaders` (the OTLP auth header, `Authorization=Basic …`, from the secret store), `TraceSampleRatio` (1.0 by
  default, 0.2 in Production), `UserIdHashKey` (at least 32 bytes). With no endpoint nothing is exported. In
  Production the API refuses to start without the endpoint and the headers, and **both hosts** refuse to start
  without `UserIdHashKey` (the worker logs user ids too). ST-084 must set all three in the API's and the
  worker's configuration. Elsewhere a missing key becomes a random key per process (hashes don't join across
  restarts). `TelemetryHostingTests` cover each refusal.
- **Spans (slice 3, S-13, S-14):** `SpanHygieneProcessor` passes every text tag and the span name through
  `LogRedaction` (drop by name, coordinates, phones, emails), drops `url.path` on client spans and names database spans
  `postgres`. A tag a package bump adds therefore leaves redacted, not raw; `TelemetryTests` and `TraceContextTests`
  send a real outgoing `?q=` call and a real Npgsql query through it, and `ApiTraceExportTests` a real search through
  the API's own exporter path. OpenTelemetry's ASP.NET Core instrumentation also masks `url.query` values itself, so a
  test of our removal only fails with `OTEL_DOTNET_EXPERIMENTAL_ASPNETCORE_DISABLE_URL_QUERY_REDACTION=true` set. Only
  text tags are redacted and watched: a number or an array tag leaves as it is.
- **Logs.** Outside Development both hosts write one JSON object per line (`JsonLogFormatter`); Development keeps
  the plain console, unredacted. Every value goes through `LogRedaction`: fields named like an address, a contact,
  `q`/`query`, `code`, `otp*`, a token or a secret become `[redacted]`; `*UserId` fields become HMAC-SHA256 hex;
  `lat`/`lon` fields are rounded; text is masked for phones, emails and coordinate pairs. One exception
  (`LogRedaction.HostFields`): `Microsoft.Hosting.Lifetime`'s `address` ("Now listening on") is kept, still
  passed through the text masks. The message is rendered
  again from the redacted values. A log template may not name a phone, an email or a dropped field
  (`LogTemplateTests`); name a masked value `{MaskedPhone}`.
- **Exceptions leave as text only:** `exception.type` on an exported log record is `RedactedException` (the
  original type starts its message). A `PostgresException` keeps its SQLSTATE and constraint, never `Detail`
  or `Where`. Vendor failures are logged with `VendorFailures.Describe` (type and HTTP status), never the
  exception.
- **Traces.** A request's inbound `traceparent` and baggage are ignored (`UntrustedInboundPropagator`); each
  request starts its own trace. `X-Correlation-Id` still comes from the client, so investigations key on the
  trace id (S-6). A database or HTTP call with no span around it is never traced (the worker's polls), so an
  outbound call from a background loop needs a span of its own to be seen. Npgsql adds a failed command's
  exception to its span with Postgres's text; `ExceptionEventRedaction` (an `ActivityListener`'s
  `ExceptionRecorder`) supplies redacted tags instead. `Sdk.SetDefaultTextMapPropagator` is set process-wide
  when telemetry is on.
- **Trace context in the outbox and jobs:** migration 0053 adds `traceparent` to `platform.outbox_events` and
  `platform.jobs`; `OutboxWriter` and `JobScheduler` fill it from the current span, a delivery job takes its
  event's. Worker spans (`outbox dispatch`, `job <type>`) link to it, never become its child.
- **Local:** `docker compose -f infra/docker-compose.yml --profile observability up -d otel-lgtm`, Grafana on
  http://localhost:3301 (anonymous admin, loopback only), OTLP/HTTP on `http://localhost:4328/`. Set
  `Telemetry__OtlpEndpoint` on a host to send there.
- **Metrics (slice 2, design §12).** Meters are named `ItsNearby.<Module>` and made through `IMeterFactory`;
  register a class that owns instruments with `AddInstrumentsAtStart<T>()` so its zero-valued series exist before
  the first event. A database gauge is an `IDatabaseGaugeSource` registered in the worker only; the
  `DatabaseGaugeSampler` reads it every 60 s in a read-only transaction with a 5 s statement timeout, and its
  callback reads memory. Never query the database from an instrument callback. Tests read instruments with
  `MetricCapture` (UnitTests, linked into IntegrationTests), scoped to one host's `IMeterFactory`.
- **Counters at 0 go out in the host's start (slice 3).** A class whose counters must exist at 0 implements
  `IStartsAtZero` and is registered with `AddInstrumentsAtStart<T>()`; never write zeros in a constructor: hosted
  services are all built before the OpenTelemetry provider starts, so those zeros never reached the exporter (seen
  against the local Prometheus). `MetricsTests` reads a real in-memory exporter to prove it.
- **Metric labels (S-19):** a label's value is a constant or comes from a fixed set in code (schedule types, queue
  names, enums), never a request, a row or an exception. `MetricTags.Of` turns anything that isn't a short lower-case
  word (`a-z 0-9 _ . -`, up to 64), or that holds a uuid or more than 4 digits in a row, into `refused`. So a test's job
  type must be letters only (`JobRunnerTests`), not `test.{Guid:N}`.
- **Stuck job periods:** `job_runs_total` carries `period` (`10m`, `1h`, `1d`) for scheduled types; a schedule with any
  other period stops the worker at start until a rule for it is added to `infra/observability/alerting/rules.yaml` and
  `JobMetrics.AlertedPeriods`.
- **Alerts and dashboards (slice 3):** `infra/observability/` holds Grafana provisioning files only (rules,
  notification policy, placeholder contact points, P2 mute timing, template, dashboards); slice 4 applies them with
  Terraform and replaces `datasourceUid: prometheus` and the placeholder webhooks. Check a change with
  `bash infra/scripts/observability-check.sh` (throwaway container on 127.0.0.1:3398; needs Docker and Python 3).
  Runbook: `Docs/ops/runbooks/alerts.md`.
- **Privacy canary (slice 3):** `PrivacyCanary:*` settings, seeding and rotation are in the alerts runbook. Off
  unless `Marker` is set; the worker's job needs `BaseUrl` too. The API also needs `Marker` (log and trace watch)
  and `RequestKey` (to keep canary searches out of search data). Migration 0054 adds
  `platform.privacy_canary_session`.
- **Canary watch (S-20, S-21, 2026-12-18).** `CanaryLogWatch` reads each text of a log record or a span in
  `LogRedaction.RedactText`, just before the patterns, so a marker an email or phone mask would hide is still
  counted (`log` or `trace` surface). Text that leaves the process goes through `RedactText`, never
  `LogRedactor.Redact` directly, or the watch doesn't see it. Each text holding the marker counts once: an exception
  on a span counts twice (its message, and the head of its stack trace). `ExceptionEventRedaction` watches only
  recorded spans. The start refuses a marker the patterns would change and a `SearchText` holding the marker
  (S-26). The added cost is below a timing's noise: 4.9 µs bare against 4.6 µs watched per 152-character text with
  digits, 1,000,000 calls, Release (a throwaway timing test).
- **An id goes through the phone mask whole (BUG-077, 2026-12-29),** in one shape only: 8-4-4-4-12 hexadecimal characters with hyphens, as
  `Guid.ToString()` writes it. An id written without hyphens (`N`), or one that touches another letter or digit, may still be broken: about
  1 in 30 of random ids holds ten digits that read as a mobile number. So write ids into messages in the usual shape.
- **Canary answers (S-22, S-23, 2026-12-18).** A profile must name the branch (its `id`) and a search answer must
  hold an object naming it (`branchId`), or the surface errs ("branch not in answer"): a renamed field or a search
  text that no longer finds the branch shows as errors and pages P2, never as clean runs. Suggestions never name a
  branch (API-20.2), so that check reads only the marker, once the answer holds its `suggestions` list. Any
  property whose name holds `distance` in the branch's object is a hit (LOC-05.1, S-28), and a point written with
  a space (`POINT(lon lat)`) is read like one with a comma.
- **Open (slice 2):** OTP spend in INR needs the vendor's per-message price (`otp_sends_total{result="accepted"}`
  × price); the push sender is a fake, so no notification metric; one API process measured 590 active
  series under a short load (design §12), the worker's figure is still an estimate; no perf run was recorded (the change is counters on the search path,
  and the perf stack is the shared compose project).
- **Open from the architect review of slice 2's merged code** (the pre-commit hook read it when main was merged into
  `st-051-slice4b-search`, 2026-12-17; APPROVE WITH CHANGES, left for ST-082 to fix):
  - [MINOR] `PlatformGauges.cs:66`: `job_queue_depth` and `job_oldest_age_seconds` take their `queue` label from
    the rows (`GROUP BY queue`), against design §5's rule that labels come from code. Report only
    `ConcurrencyByQueue.Keys`, plus one `other` series summing unknown queues, so the series stay bounded.
  - [MINOR] `ClamAvScanner.cs:60`: a scan that throws anything but `SocketException`, `IOException` or the
    deadline's cancellation (a malformed reply, `ObjectDisposedException`) isn't counted. Use
    `ExternalCallMetrics.MeasureAsync` as the other adapters do, or add a last `catch` that records `failure` and
    rethrows (ARC-06.1).
  - [NIT] `DbIpDatabaseRefresher.cs:52`: the call's `ct` sits alone on a wrapped line; a local for the lambda fits
    it on one.
  - Follow-ups: check whether the worker registers the Taxonomy module, or its `taxonomy_snapshot_age_seconds`
    reports from both hosts and the alert must filter by service; `AuditPartitionGauge` reads 1 after a month
    starts until that day's maintenance, so slice 3's alert needs `for: 1h`. `MetricCapture.ForStaticMeter` reads
    the process-wide `external_calls_total` meter: a test that reads it filters by adapter labels only it uses, or
    runs in a serial collection.
- **Open from the architect review of slice 3's merged code** (the pre-commit hook read it when main was merged into
  `st-051-slice4b-search`, 2026-12-18; APPROVE WITH CHANGES, left for ST-082 to fix):
  - [MINOR] `infra/observability/alerting/rules.yaml`, `itsnearby-privacy-canary-silent`: `noDataState: OK`, so where
    the canary isn't configured (no `PrivacyCanary:BaseUrl`, no `privacy_canary_runs_total` series) or the worker
    exports nothing, the rule never fires and the LEG-03/T-11 control goes quiet. Set `noDataState: Alerting`, as
    `itsnearby-api-down` and `itsnearby-database-gauges-stale` do, and exempt environments without a canary in the
    notification policy or Terraform (design §11).
  - [NIT] `itsnearby-security.json`'s description says "no log lines", but panel 11 is a Loki logs panel: say the
    panel is limited to the security folder's roles (S-9).
  - Follow-ups: `CanaryLogWatch` counts one leak once per output (console and OTLP), so the runbook should say a 2
    on the "log" surface is one leak; decide whether `SearchEndpoints` should skip `RecordPhonesShown` for canary
    searches; an architecture test that every job type and queue name passes `IsWordFromCode`, since a value with
    capitals becomes the label "refused"; the stuck-job rule needs the old process's series inside its 2-day window
    after a deploy (revisit if instance labels or retention change in slice 4).
- **Open (later slices):** Grafana Cloud (slice 4, after the owner's region, DPA and retention choices): datasource
  uid, contact points, the probe (api-down has no data until then and is set to alert on no data), the security
  folder's role, Cloudflare's bypass for the canary header, DB saturation and cost alerts. The Next.js server's OTel SDK (NFR-09) is not built, so its logs are not watched by the canary. No
  log scan for personal data existed to wire into CI; the T-11 scan over a full test run's log output is still to
  be built.

### ST-051 branch creation (in progress, 2026-12-16)

- **Slice 1 (create, read, patch; design §13.1).** Migration 0051 (it was 0049, then 0050, until main
  took those numbers, 2026-12-16): a local database that ran this branch's 0049 or 0050 must be recreated
  (section 2), and so must one where the file changes before the merge.
- **Slice 2 (the geocode endpoint, Photon; design §14).**
  - Photon is used only when `Adapters:Geocoder:Provider` is `Photon` and `Adapters:Geocoder:Photon:BaseUrl` is
    set. Until ST-084 deploys it (DEC-046), every environment runs the fake. Production refuses to start with
    the fake (ARC-06.3), so ST-084 must set both, in the API's and the worker's configuration alike.
  - `ItsNearby.Adapters.Resilience.ExternalCall` is the timeout, retry, circuit breaker and
    `external_calls_total` for any adapter that calls out. Use it for the OTP and push senders when they get real
    vendors. Its circuit is per process, which is accepted. Only transient failures move it. No test yet races
    `RecordFailure` against `AllowsCall`; the architect asked for one when a second adapter uses `ExternalCall`
    (CS-48).
  - ST-084 should also add a Photon alert on `external_calls_total{adapter="geocoder.photon"}` (architect
    review of slice 2).
  - `IProviderRoles.HoldsLocationRoleAsync` is the "may set a shop's location somewhere" check. It counts
    BRANCH_MANAGER, which security S-7 didn't name; the security delta on this slice should confirm it.
- **Slice 3 (service areas, contacts, the phone rule; design §15, DEC-050).** Migration 0052.
  - **LOCALITIES areas are refused in practice** (422 `locality_boundary_missing`) until locality boundaries are
    loaded (DEC-014). The web offers a distance only, and shows the localities of a branch that has some (BUG-025,
    DEC-084): once boundaries are loaded, show them to every branch again (`hasLocalities`).
  - **`provider.branch_contact_changes` is append-only** too, and keeps `previous_phones` (public numbers) and
    `actor_user_id`. ST-086 adds both columns' table, the `BRANCH_PHONES_CHANGED` action and the `BRANCH` audit
    target to 03 §2/§3.11, and the table to the DB-01.4 retained-records list.
  - **`previous_phones` are blanked after 90 days** by the worker's daily `ContactHistoryRetentionJob`
    (`BranchContacts:PreviousPhonesKeptDays`; BUG-065, DEC-102), not while `contact_review_reason` is set. The row stays:
    the 30-day count reads it. Under 30 days the worker doesn't start, as the guard of 0082 would refuse the update.
  - **API-40.9's and API-40.8's error copy is English only** and some messages name enum values (`PHONE`,
    `WHATSAPP`). Hand the messages to ux-localization for client copy keys (EN + KN, DEC-031) when the provider
    screens for areas and contacts are built.
  - **The contacts' read order is fixed** (phones, WhatsApp, email; primary first; then value), and fully settled
    only while a branch has no repeated `(kind, value)`. The request rules refuse repeats, but the table has no
    unique constraint, and report corrections or staff edits (sources other than `PROVIDER`) could add one. A
    unique index on `(branch_id, kind, value)` would make it a guarantee (architect NIT, 4582177, optional). A new
    contact or area kind must also be added to the `array_position` lists in both reads, or it sorts last.
  - **The branch-phone OTP** (`verifiedAt`, API-40.9) is ST-053's; every contact is saved unverified.
  - **The radius follows its anchor** inside `BranchService.UpdateAsync` (`ServiceAreaWrites.FollowAnchorAsync`).
    Any other code that moves a branch's public point or locality must call it as well, in the same transaction,
    as slice 5's staff decision does.
- **Slice 4a (publish, hide, archive; design §16.2, DEC-051).** No migration.
  - **`BranchUpdated` (EVT-09)** is written on every write to a branch that is published before or after it.
    Slice 4b's search indexer and availability consumer take it; slice 4c's web revalidation is still to come.
  - **Publishing the first branch publishes a DRAFT business** (`businesses.publication_status`), as
    `v_public_branches` needs both. Nothing sets a business HIDDEN or ARCHIVED yet; when something does, the
    publish check already refuses its branches (`business_not_publishable`).
  - **An archived branch answers 404 on every provider endpoint** (`BranchRows` reads `archived_at IS NULL`) and
    its private address row is deleted (S-3). Its other rows stay as history; ST-081's Business 360 is where staff
    will see them (DEC-053).
  - **Lock order (CS-45):** publish locks the business `FOR NO KEY UPDATE` from the start, because it may write
    the business; every other branch write takes it `FOR SHARE`. Code that writes the business while a branch
    write may wait must keep business-then-branch order.
  - **`hours_missing` is always a warning** (API-40.13). Older tests insert `provider.branch_hours` rows directly;
    new ones can use API-40.10 (ST-053 slice a2).
  - **Tests that need a published branch** use `BranchPublicationTestBase.PublishedBranchAsync` (verified
    business, owner, phone, area, then API-40.13); it hides each test's businesses when the test ends, because
    `BranchAvailabilityRefreshTests` expects only its seeded branches in `v_public_branches` of the shared
    database. Any new test that leaves a branch public must do the same. `BranchLocationApiTests` still sets `status = 'PUBLISHED'` with
    SQL on an unverified business, which the publish check would refuse; since ST-060 (A-19) a creator can't edit a
    PUBLISHED branch, so that test grants its creator OWNER first. Move it to the base class when it changes next.
  - **A raw SQL `UPDATE` of a branch in a test moves its `version`** (`platform.touch_row`): read the branch again
    before sending `If-Match`.
  - **An owner can't archive a branch staff SUSPENDED** (DEC-076, which replaced DEC-051 item 4). ST-081's Business 360
    still shows an archived branch's history (DEC-053).
  - **A re-save of the same service areas still sends `BranchUpdated`** (`serviceAreas`): the coverage is rebuilt
    and compared nowhere. The reindex it causes is idempotent; contacts compare before and after.
  - **`Error.Errors`** (SharedKernel) puts a 03 §4.2 `errors[]` of `{field, code, message}` in problem+json only
    when set. Any endpoint that lists several failures can use it.
- **Slice 4b (the BRANCH search document, open now on publish, approximate distances; design §17–§21).** Migration
  0054 appends `category_ids`, `is_location_approximate`, `branch_version` and `business_version` to
  `provider.v_public_branches`. A local database that ran it must be recreated if the file changes before the merge.
  - **Run a BRANCH rebuild once after deploying 4b** (architect §20). The dispatcher hands an event only to the
    consumers that exist when it dispatches it, so 4a's `BranchUpdated` events never reached the indexer. Use the
    SQL under "The search indexer" (section 4) with `"docKind":"BRANCH"`.
  - **A business suspended, hidden or archived leaves search only on its branches' next event or a rebuild.** The
    source leaves out what `v_public_branches` no longer lists, but nothing sends an event for a business-level
    change yet. ST-081 must send one the source hears (its backlog row says so).
  - **A document's quality score is how much of the listing is filled in** (`ListingCompleteness`, 01 §3.6 f_quality;
    ST-119, 2026-12-28). A database filled before migration 0083 keeps 0 on every document until it is indexed again:
    run the rebuild above for BRANCH and for OFFER, or equal listings rank as if none were complete. When photos come,
    add their share there and run the relevance corpus.
  - **Coverage is simplified at 500 m in UTM 43N, then clipped to `BLR`** (§17.3). Douglas–Peucker inscribes, so a
    document covers a little less than the declared area. Measured in §18: a 2 km circle keeps 11.3 of 12.5 km²,
    its nearest edge at 1.85 km; a 25 km circle's nearest edge is at 24.52 km. The relevance seed's circles aren't
    simplified, so the corpus doesn't see that fringe. A missing `BLR` region fails the delivery, which retries,
    instead of deleting documents.
  - **`PERMANENTLY_CLOSED` and `TEMPORARILY_CLOSED` businesses now reach real documents**, but nothing sets those
    statuses yet. The story that sets them checks their ranking and labels (search-relevance §18).
  - **Corpus queries to add once BRANCH documents come through the source** (search-relevance §18): a branch named
    after its locality against a nearer provider of the same category, a misspelt business name finding each
    branch, a Kannada business name typed in Latin letters, the seed's circles generalised as the source does.
  - **The card's name** is `BranchNames` (Provider.Contracts), shared with the document's title; both clients show
    `name` as sent. In Kannada the rule picks the parts in one script (design §21).
  - **`isLocationApproximate`** is sent on a card only beside a distance; the profile has
    `publicLocation.isApproximate`. ST-053 decides whether the profile says "Approximate location" beside
    Directions (UX §19 follow-up).
  - **Open now right after publishing:** `BranchAvailabilityConsumer` (`search-availability`, the search-index
    queue) rewrites the branch's `search.branch_availability` row on `BranchUpdated`. ST-053's hours and live-status
    writes either send `BranchUpdated` or call the same writer (its backlog row).
  - **Tests that publish or index a branch must remove its search rows:** the search tests share the database.
    `BranchPublicationTestBase.DisposeAsync` deletes its businesses' documents, availability rows and
    `search_index_state` rows.
  - **A new writer of `provider.business_categories` must update the business row in the same transaction.** A
    branch's document version is the branch's and the business's versions added, so a categories change that
    left the business row alone would never reach search. `SearchSourceVersionTests` (architecture) fails for any
    file but `BusinessDraftService` that writes the table: check the new writer, then add it there. A SQL data fix
    in a migration isn't scanned and must do the same. Today only drafts' categories change; the story that lets a
    published business change them adds a test that the change rewrites its branches' documents (architect review
    of e8ee69b).
  - **One batch of 200 branches reindexes in under 2 s** (search-relevance §18, measured 2026-12-17 on the laptop):
    200 SERVICE_AREA_ONLY branches with 25 km radii, loaded by the source and written by the writer in one
    transaction, took 1.3 to 1.7 s over three rounds. Each document covered 1,743 km² in 95 cells. The index-lag
    target is 60 s and the job lease 5 minutes.
  - **The 4b perf runs on the laptop failed the gate, from the machine's load, not the slice (2026-12-17).**
    The relevance run passed (98.2 %, nDCG@10 0.784, as the reference). Both `--control` runs of the four search
    scenarios, after the reset in section 2, are recorded with verdict `fail` (+35 to +189 %). They are not
    evidence of a slowdown:
    - One commit's control runs within one session differ by 2 to 4 times (search p95 316 ms, then 112 ms), and so
      does Postgres CPU per request (35 to 76 ms for main, 46 to 135 ms for the slice).
    - The change ran slower than both controls in the second run, and faster than the first control in the first.
    - Every statement's plan shape is the same for main and the slice. The branch-card statement reads 120 shared
      blocks in both (it only adds the plain column `is_location_approximate`).
    - CI's perf job, on a clean runner, has the PR at search p95 35.7 ms and main at 40.3 ms.

    The first run's note says it is the slice; the second's says the stack had settled. Neither note names the load,
    as the records were written before it was understood. Rerun the four scenarios on a quiet machine (no other
    session's test suite, not near Defender's 02:00 scan) before trusting a local 4b number. The seeded-run check
    did not trip: no seeded document was reindexed in either run.
  - **The gate stops when a change run has no usable control run** (`perf/lib/gate.mjs` `controlRuns`): in the
    second 4b run both search-filters controls had more than 1 % probe fallbacks, so the change run of
    search-filters threw and was never recorded, and the other scenarios went on. On a loaded machine expect it;
    the run still exits 1. Whether it should record the change run as failed instead is open (found 2026-12-17).
  - **`BranchNames` is a contract of both modules:** Search's document title and Provider's card use it. Changing the
    rule is a contract change (ARC-08.4): change `BranchNamesTests` first, and run a BRANCH rebuild after the deploy,
    since stored titles keep the old rule until each branch's next event.
- **Slice 4c (the web profile refresh; design §22–§25, DEC-046, security S-8, S-10 to S-12).** No migration.
  - **The worker alone calls the web.** `WebRevalidation.Register` (Provider) runs in the worker's `Program.cs`:
    `WebRevalidationConsumer` (`provider-web-revalidate`, default queue) queues one `provider.web-revalidate` job
    per branch on `BranchUpdated`, and per public branch on `ProviderVerified`, with no dedup key (architect §23).
    The jobs run on their own queue, `web-revalidate`, with one runner: the worker refuses to start unless
    `Jobs:Queues:web-revalidate` is a whole number of at least 1. That check copies `JobQueues.Read`'s rule because Provider can't reference
    the worker; once a shared building block can hold it, one helper should serve both (architect, d781e7d).
  - **A refresh that fails completes the job.** The adapter (`HttpWebRevalidator`, `ExternalCall`) tries 3 times
    at 5 s on a 5xx, a 429, a timeout or a lost connection; a 401 or 400 fails at once and leaves the circuit
    closed. The job then logs one warning (branch id and failure type only) and completes: the web's 300 s cache
    catches up by itself. Any other exception is a defect and fails the job. Watch
    `external_calls_total{adapter="web-revalidate"}` for a web that refuses the secret; an alert on its failure rate
    is still to add to ST-082's alerts as code (architect review of 651ff107, 2026-12-18).
  - **Every environment runs the fake** (`Adapters:WebRevalidator:Provider=Fake`); Production refuses it. To try
    the real call locally, set the same 32-byte-or-longer value as `REVALIDATE_SECRET` in the web's `.env.local`
    and as `Adapters__WebRevalidator__Http__Secret` on the worker, with `Adapters__WebRevalidator__Provider=Http`
    and `Adapters__WebRevalidator__Http__BaseUrl=http://localhost:3000`. A secret starting `local-dev-` is refused outside
    Development, and Production needs an https `BaseUrl` (S-10).
  - **The web without `REVALIDATE_SECRET` keeps serving pages** and answers every refresh with 401, logging one
    configuration error per process. ST-084's deploy check must set it (backlog row).
  - **One web instance only (R0).** `revalidateTag` clears the cache of the instance that answers. A second web
    instance needs a shared Next.js cache handler, or a refresh call to each instance, first. Cloudflare must not
    cache profile HTML, and `/api/revalidate` stays off the public edge (S-11; ST-084's backlog row).
  - **The route is `web/src/app/api/revalidate/route.ts`**, with its checks in `web/src/lib/revalidate.ts`: the
    header compared through SHA-256 digests and `timingSafeEqual` before any body is read, at most 1 KiB of body
    (S-12), a UUID branch id lower-cased to match the profile's `branch:{id}` tag, `Cache-Control: no-store`. A
    secret must be ASCII: a header can't carry other characters.
- **Slice 5 (the staff lists of flagged branches; design §26–§31, DEC-053, security S-13 to S-20).** Migration
  0055 (`0055_branch_review_since.sql`): a local database that ran it must be recreated if the file changes before
  the merge.
  - **Every status but DRAFT now waits** (F1): a far move of a HIDDEN or SUSPENDED branch goes to the pending
    columns like a published one's, so unpublish, move, publish no longer skips the check. A DRAFT is still flagged
    in place. Clearing or rejecting a HIDDEN branch's waiting point sends no `BranchUpdated`: only a PUBLISHED
    branch's decision does (`BranchEventWriter.ChangedByPatch`).
  - **The flag's time is kept on a re-flag.** `location_review_since` and `contact_review_since` are set with
    `coalesce(…, now())`, so a branch keeps its place in the oldest-first list. Every writer of either reason must
    set or clear its time too: the 0055 checks refuse a reason without its time (and the reverse).
  - **0055 replaces `ck_point_by_type`:** a DRAFT or an ARCHIVED branch may have no point. Rejecting a draft flagged
    in place removes its point, address, source, accuracy and `location_confirmed_at`, and keeps its locality and
    pincode; publishing it then needs a new point, as before.
  - **The pending columns move together** (`ck_branches_pending_together`: point, locality, pincode and source, all
    or none), and a SERVICE_AREA_ONLY branch has none of them and no location flag. Archive clears both flags, both
    times and the six pending columns.
  - **Clearing a waiting point moves the radius** (`ServiceAreaWrites.FollowAnchorAsync`) and re-checks the region
    and the pending locality under the lock: 422 `coverage_outside_service_region` when either is gone.
  - **Conflict of interest is checked in the decider, not by role** (S-13): staff with an ACTIVE role on the
    business, a pending claim on it, or a location or phone change of the branch in the last 30 days get 403
    `conflict_of_interest`, before the version check.
  - **Three new events with no consumer yet** (`BranchLocationFlagged`, `BranchLocationReviewDecided`,
    `BranchPhonesChanged`; Provider.Contracts). ST-070 adds the owner's notices on them (DEC-053 item 5, S-15);
    until then they are dispatched to no one. They carry ids, counts and codes only, never a phone or a point.
  - The staff list shows the numbers of the last 5 changes, and "No longer kept" for one whose numbers are blanked.
  - **A service-area-only branch has no location review rule** (01 §4.5): its locality and radius change freely.
    Only its phone changes reach a staff list.
  - **`actorRole` is the role held now, read once per page** (`IProviderRoles.HoldingsAsync`), never who made the
    change (S-17): `OWNER`, `BRANCH_MANAGER` of this branch, or `NONE` (no role, another branch's manager, staff).
  - **The item pages read `GET /v1/admin/branch-{locations,contacts}/{branchId}`**, the list's own SQL filtered
    by id, so an item and its list row can't differ.
  - **A point saved before 0051 may have no `location_source`:** the console shows "Not recorded".
  - **The note is stored with phones masked** (`[phone]`) in `admin.audit_events.reason_text`.
  - **The console copy for HIDDEN and SUSPENDED branches and the reason codes' labels are the web's own**, not yet
    reviewed by ux-localization, and English only like the rest of the admin console.
  - **Open from the architect hook on 1b4351f (optional NIT):** `ActorRoles.Of` scans the page's holdings for every
    change (50 items × 5 changes × the holdings); fine at this size, a lookup keyed by user and business would make
    the cost plain. Events with no consumer are marked published by the outbox and pile up nowhere. 0055's columns
    and checks, and the changed `ck_point_by_type`, go into 03 §2 with ST-086.
- **`provider.branch_location_changes` is append-only** (`platform.forbid_mutation`): a test can't delete its rows,
  so tests never delete the branches or businesses they make. Use new users and businesses in each test, as
  the branch API tests (`BranchApiTestBase`) do.
- **The locality check without a geocode is a 300 m circle** around the locality's centre
  (`ShopLocation:AddressMismatchReviewMeters`), because localities have no boundaries yet (DEC-014). While the
  geocoder is down most GPS saves away from the centre are flagged `GPS_UNCHECKED`; they are saved, only checked
  later. It becomes the boundary itself once boundaries are loaded.
- **`FakeGeocoder` matches only five locality names**, so a local `GEOCODED_ADDRESS` save almost always finds
  nothing and takes the locality's centre (approximate). Tests set the answer through
  `TestHostOverrides.Geocoder`.
- **The pending location is tested on a branch set PUBLISHED in SQL**; publish comes in slice 4, which should
  replace that step with the API.
- **The 503 code is `dependency_unavailable`** (03 §4.2), not a new `geocoder_unavailable`: on the branch form the
  web and Android show `provider.branch.error.geocoderUnavailable` (design §12) for it.
- **Over the daily geocode limit the answer is 429 `rate_limited`** for an address-only save. The design §12 copy
  has no key for it yet: the clients need one ("You can look up 20 addresses a day…") with its Kannada draft
  (DEC-031) when the branch form is built.
- **`provider.geocode_request_counts` holds a user id and a count**, one row per user (the counting upsert drops
  earlier days), and `ClaimantDeletion` deletes it on a deletion request. The count is per geocoder call, so a save
  that then fails (or a GPS save that also geocodes its address) still uses one of the day's look-ups.
- **Architect follow-ups from the slice 1 review (2026-12-16), not done here:**
  - security-privacy to confirm the permission-first order and the geocode limit, as a delta on S-2 and S-5;
  - ST-086 to add `taxonomy.v_public_localities` (with `boundary`) and `taxonomy.v_public_service_regions` to 03 §2;
  - slice 4: publishing a draft that still has a `location_review_reason` needs staff to clear it first (or the
    publish check sends it to them).

### ST-043 Android profile (in progress, 2026-12-15)

- **Slice 1 (c6a4b18): the session fixes.** The consent gap and clock skew are fixed ("The mobile session" above).
  Architect follow-ups, not taken:
  - A restored session now makes one more request at start, `GET /v1/me/consents`, after the refresh. It
    doesn't hold up search. If start-up time is ever measured as too slow (search speed first), the refresh
    answer (API-10.4) could carry a `consentsComplete` flag instead. That is an API change, so it needs an
    architect review.
  - security-privacy (S-3, S-5) and ux-localization (§10, the draft Kannada `consentAgainIntro`) to confirm the
    built consent step with the rest of the story's review.
  - `session.dart` imports `dart:io` (`HttpDate`), so it stays out of any web build.
- **Slice 2: the profile screen** (`lib/core/profile/`, `lib/features/customer/profile/`).
  - `branchProfileProvider` reads with the session only for a `SignedInSession`; it watches the signed-in user's
    id, so a token refresh doesn't read again. The screen shows the skeleton whenever the provider `isLoading`,
    also while reading again: Riverpod keeps the previous value then, which after a sign-out is the last
    user's answer with contacts (security S-1). Keep that if the screen ever shows the old answer while
    refreshing.
  - `readAnswer` (`lib/core/api_answer.dart`) is the session's former `_read`: read every answer through it, or
    through `readSignedIn`, so a body of another shape is an `ApiProblem`, never a `TypeError`.
  - The profile route is restorable (`BranchProfileScreen.route`, `@pragma('vm:entry-point')` on the class and
    the builder): without the pragma a restored route fails only at run time, and the test hangs.
  - Open now and the next change are the API's, never worked out on the phone. A profile left open past its
    next change reads again when the app comes back (`AppLifecycleListener.onResume`), not on a timer.
  - intl's `DateFormat.jm` puts a narrow no-break space (U+202F) before AM/PM; tests compare with it replaced.
  - Not on Android yet: the web's "Is this your business? Claim it" link on an unmanaged listing, until the
    provider claim flow exists on the phone.
  - The contact and Share keys (`contact*`, `profileNoPhone`, `profileNoDirections`, `profileShare`) were added
    with the profile's and are used from slice 3 on (architect NIT, e6b0010).
  - Architect follow-up, not taken: coming back past the next change shows the skeleton while reading again, as
    every read does (S-1). If UX objects, keep the user id each answer was read for and hide only an answer of
    another user.
- **Slice 3: Call, WhatsApp and Directions** (`lib/core/profile/contact_*.dart`, `lib/core/search/card_contact.dart`,
  `lib/features/customer/profile/contact_bar.dart`, `contact_runner.dart`,
  `lib/features/customer/results/card_contact_buttons.dart`).
  - One runner, `runContactAfterSignIn`, serves every tap that needs the signed-in branch: a guest's Call or
    Directions on the profile or a card, and a card's Directions (a card carries no point). It signs in, reads the
    profile again (kept alive with `listenManual`, since a card has no screen watching it), checks `mounted`, then
    opens. A card's buttons never open the profile (UX review §10), so a card's Directions reads the profile in
    the background instead of opening it, unlike the web, whose card links to the profile.
  - `recordContactClick` and `openContact` take a `ProviderReader` (`ref.read` of a widget's or a provider's ref),
    since widgets hold a `WidgetRef`. Clicks go only with the token held now, are never awaited, and a failure is
    dropped unreported (S-5).
  - The url_launcher channel is mocked with `test/support/url_launcher.dart`.
  - A tap with no app to take the link (a tablet with no dialer) does nothing visible; no copy exists for it. If
    UX wants a message, it needs a new key.
  - The manifest's `<queries>` lists VIEW for `tel`, `geo` and `https`. Check a real phone opens each in the
    release build: package visibility only shows there. The `https` entry lets the app see every browser; it is
    needed for wa.me and the maps fallback, so don't narrow it (architect, b63b6f3).
  - Unfixed review finding (architect NIT, b63b6f3): check `context.mounted` before the snackbar after
    `openContact`. Not taken: `noPhone` and `noDirections` return before anything is awaited, so the screen can't
    leave in between, and the check would be a branch no test can reach (the 100 % rule). Add it if
    `openContact` ever awaits before saying there is nothing to open.
- **Slice 4: Share** (`lib/core/profile/share_text.dart`, `lib/features/customer/profile/share_button.dart`).
  - `share_plus` 13.3.1 (BSD-3-Clause) brings `share_plus_platform_interface` 7.2.0 and `cross_file`. Its Android
    manifest adds a non-exported file provider and a non-exported receiver, and no permission.
  - `shareTextOf` takes only the name, one category, one locality, the slug and the id (security S-2): keep it that
    way, so the share text can never pick up a phone, an address or a point.
  - The API sends no storefront locality, so a storefront's share text has none. If API-21.1 ever sends the
    branch's locality, add it to the text.
  - The link's locale is `en` or `kn` (what the web routes); any other app locale links to English. The list
    (`_siteLanguages` in `share_text.dart`) copies the web's routed locales by hand: update it when the web adds
    one (architect follow-up, 26d3cd4).
  - A failed share (no share target) is reported by the error's type only. Unfixed review finding (architect NIT,
    26d3cd4, optional): the report could also name a `PlatformException`'s code; settled by ST-088: it can't, since a
    plugin writes that text.
  - Tests set the origin with `testContainer(overrides: [shareOriginProvider.overrideWithValue(...)])` and mock
    `dev.fluttercommunity.plus/share`.

### ST-042 web profiles (in progress, 2026-12-13)

- **Locality slugs (migration 0043):** `taxonomy.localities.slug` (citext, unique) is filled from `name_en` by
  `taxonomy.slug_of`. Of places with one name, the broadest kind keeps the plain slug and the rest are numbered
  (`beguru`, `beguru-2`), skipping a number another name already has as its plain slug; the order is fixed by the
  backfill. An insert with no slug gets the next free number from the `trg_localities_fill_slug` trigger, which
  fires on insert only: a renamed locality keeps its slug and URL, by design. The backfill ran with
  `trg_localities_touch` disabled, so `version` didn't move. A slug is a URL: don't rename one by hand; if an admin
  edit ever needs to, keep a redirect (not built).
- **Sitemap pairs (migration 0044, `search.sitemap-pairs-refresh`):** counted once a day, so a new branch reaches
  the sitemap and its pair page loses `noindex` up to a day late. The gazetteer has no locality boundaries, so a
  branch is in its own `locality_id` and in each locality whose centre its service area covers; when boundaries are
  loaded, revisit the job's SQL. Tests that write search documents must delete them: the job counts the whole table.
  The count walks the category tree through active categories only, as the search's category filter does. Its
  coverage join is a scan (no coverage index since 0025): **measure the job's run time on Bengaluru-scale data
  before ST-084** and set `Search:Sitemap:RefreshTimeoutSeconds` from it (launch readiness D7).
- **0043 and 0044 were edited on this branch before merge, and were first numbered 0037 and 0038.** Main took
  0037-0042 (ST-050, ST-090) while ST-042 was open, so the merge of main (2026-12-15) moved them after main's. A
  local database that ran this branch before then recorded `0037_locality_slugs.sql` and `0038_sitemap_pairs.sql`
  (the local stack did, for the run of 2026-12-14). After the merge it would run main's 0037-0042 and then 0043 and
  0044 again, which fail on objects that exist: reset it (`infra/scripts` reset, as for ST-040 slice 2). ST-042's
  decisions were renumbered the same way: DEC-035/036/037 on this branch before the merge are DEC-041/042/043 (main
  took 035-040); the commit messages before the merge keep the old numbers.
- **Unfixed review finding (architect, ae7e8a6, MINOR):** `VocabularyCategory.Slug` and `VocabularyLocality.Slug`
  default to `""` so the many test vocabularies need not set them; Taxonomy always sets them from NOT NULL, checked
  columns, so the sitemap can't get an empty slug in production. If a vocabulary is ever built elsewhere, make
  `Slug` required.
- **`Base64Url.TryDecodeFromChars` throws** on a character outside base64url instead of returning false; use the
  `OperationStatus` overload (`DecodeFromChars(..., out consumed, out written)`) for user input (ST-042 cursor).
- **`TaxonomySnapshotTests.cs` is 456 lines** (436 before ST-042; limit 400): its fixture rows gained the required
  `Slug`. Split it by responsibility when it next grows.
- **Open now exists twice:** the API's `OpeningHours` and the web's `web/src/lib/opening-hours.ts` (the profile
  works open now out in the browser, DEC-041). Both test against `backend/tests/fixtures/opening-hours-cases.json`
  (xUnit `SharedOpeningHoursCasesTests`, Vitest `opening-hours.test.ts`). A rule change goes into the JSON first,
  then into both ports in the same PR, and both tests' minimum case count goes up by hand.
- **`WEB_CLIENT_IP_HEADER` (web server):** the header the trusted edge writes with the visitor's address (for
  example `cf-connecting-ip`). Unset, the web forwards no address, so the API counts every guest read from the web
  server's own address and the guest limit falls on the web server. Set it in ST-084 only where the edge
  overwrites that header and the firewall lets only the edge reach the web (security review ST-042 S-2); add the
  web server's network to the API's `TrustedProxies` at the same time.
- **Server reads use `guestRead` (`web/src/lib/server-api.ts`), not `fetch` with `next.revalidate`:** a fetch that
  sets a per-visitor header is cached per visitor. `guestRead` caches per URL for 300 s (`unstable_cache`, which alone
  would answer with an expired entry of any age; `guestRead` reads it again first, BUG-023) and
  throws inside on a failed answer, so an unavailable API isn't cached.
- **The profile's open now trusts the API until `hours.nextChange`** (`web/src/lib/profile-state.ts`) and only
  then recounts with the port: the profile lists special hours from today, so a holiday that ended yesterday (whose
  overnight hours the API closed) isn't in the answer. Don't switch the page to recount from the start.
- **Web settings added (`.env.example`):** `WEB_SITE_URL` (canonical, hreflang and sitemap URLs; production must
  set its https address, or every canonical points at `http://localhost:3000`) and `WEB_CLOSED_NOINDEX_DAYS`
  (DEC-042, default 90).
- **Profile title gap:** 02 §4.2 wants `{Business} – {Primary category} in {Locality}, Bengaluru`, but API-21.1 has
  no locality name for a storefront, so the title is `{name} – {category}, Bengaluru`. Adding the branch's locality
  name to the DTO would complete it (product owner to decide).
- **Copy added after the UX review (draft, both languages):** `profile.unavailable`, `profile.metaTitle`,
  `profile.metaDescription`, `hours.allDay`, `hours.emergencyOnly`, `hours.opensToday`, and `category.byArea`
  (DEC-043, from the UX review §17; check its Kannada word order with a category that has no Kannada name). Ask
  ux-localization to review them with the rest of ST-042's copy before the native-speaker pass (ST-106).
- **The claim link goes to `/provider`:** the design named `/provider/onboarding`, which doesn't exist yet.
- **Profile contacts are read only in the browser** (`web/src/components/profile/use-branch-contacts.ts`, security
  review S-1/S-4): the server page never holds a phone. The answer is kept with the user id it was read for, so a
  sign-out or another user never sees it; a newer read wins over an older one finishing late (an `isCurrent` flag in
  the effect's cleanup, since `getWithSession` takes no `AbortSignal`).
- **`?action=call|directions` runs once** after sign-in (`ContactActions.tsx`, a ref against React's double effect),
  then leaves the URL by `history.replaceState`, so reload or Back doesn't dial again. A guest's `?action` stays until
  they sign in. A permanently closed branch reads no contacts and runs no action. Call with no usable phone says "This
  business hasn't shared a phone number" instead.
- **Testing the contact actions:** a mocked `Response` body can be read once, and StrictMode reads twice: mock with
  `mockImplementation(async () => new Response(...))`, not `mockResolvedValue(response)`. A link can show before
  React flushes the effect that runs the pending action: wait on the effect's result (`waitFor`), not on the link.
- **Result cards (`CardActions.tsx`, `card-contact.ts`):** the title links to `/b/{slug}-{branchId}` (by id alone
  when the answer has no slug or one that isn't a slug), so no redirect. Call dials from the card with the search
  answer's `primaryPhone` and counts the tap with `resultKind` and the 1-based rank in the answer's order (across
  pages, not within a group). Directions opens the profile with `?action=directions`, since cards carry no point;
  that tap is counted by the profile, without a rank. A guest's taps go to sign-in, back to the profile with the
  action. The card shows no phone number (the profile does). A potential seller or a permanently closed business has
  no actions; a temporarily closed one keeps them.
- **Category pages (`/{locale}/c/{category}`, `/{locale}/c/{category}/{locality}`;
  `web/src/lib/category-page.ts`, `category-page-api.ts`):** the city page searches from `WEB_CITY_CENTRE`
  (LOC-01.3's provisional point by default) at 50 km; a pair page searches from the locality **only when the pair is
  in the daily table** (its category's list, `/v1/sitemap/category-localities/{category}?lang=`), else it shows "No
  places listed here yet", runs no search and is `noindex` (architect §11: about 1.2 million pair URLs). A pair page
  is indexed only when counted and still showing at least 3 places (the table may be a day old); the city page when
  it shows at least 3 places or lists an area (DEC-043). First-party only, one card per branch; an offer card keeps
  its offer's title. 20 places a page, with `?page=2` to `?page=10` for the rest (ST-119 slice 6): the first page asks
  the search once, a further one reads up to 4 answers (`guestReadPages`), so the two can be up to 5 minutes apart and
  a place may move between them. The cards have no Call or Directions here: the page is the cached
  guest render, so a signed-in visitor would otherwise see "Sign in to call"; actions are on the profile. Every read
  goes through `guestRead` (5 minutes): a category's areas once per category and language, the whole pairs list
  only for the sitemap.
- **The city page lists its areas (DEC-043, design §15-§17):** "{Category} by area", up to 60 counted areas, busiest
  first, names only (a count from the daily table could disagree with the area's own page). A city page searches
  from one point, and a service-area provider matches only where it serves, so for service categories the areas
  carry most of the page. When the areas read fails the places still show; a page with under 3 places is then
  `noindex` for up to 5 minutes while the sitemap lists it (accepted, architect §16).
- **Unfixed nit and follow-ups from the DEC-043 review (architect, b4e27a7, 2026-12-15):**
  - `SitemapPairReader.ReadCategoryAsync` builds a dictionary of the whole gazetteer (about 1 600 localities) on
    every call. That's cheap next to the SQL, and the answer is cached an hour at the edge and 5 minutes in Next.
    If the endpoint shows up in a profile, look up only the returned ids, or keep a map per vocabulary version.
  - Pair pages used to share one cached read of the whole pairs list; now each category and language is its own
    read. After launch, check the data cache's hit rate if crawl bursts raise the origin's load.
  - The 60-area limit lives only in the web (`CITY_PAGE_AREA_LIMIT`, design §15). The API returns every counted
    area; change both together if the API ever pages them.
  - "ಪ್ರದೇಶವಾರು Plumbing" mixes scripts when a category has no Kannada name (D013 fallback). It's in the draft copy
    entry above, for the fluent reader.
- **Perf on ST-042 (90e1d34, 2026-12-15):** the gate passed against the merge-base, but the architect noted that
  the first control run was cold (the control image was built just before it). The warm-up per scenario covers the
  first scenario only partly after a fresh build, so read a first control run that is much slower than the rest as
  noise, not as a gain. The run measured 62cbf6a, before DEC-043; DEC-043 adds no search work (a separate,
  cached, non-search endpoint).
- **The sitemap's pairs list has a size limit on the web (architect, bcf91c0 and §16):** the sitemap reads the whole
  `/v1/sitemap/category-localities` answer through Next's data cache, which refuses entries over 2 MB (about
  28 000 pairs at ~70 bytes each); past that, every sitemap request fetches it uncached. Pair pages no longer read
  it (DEC-043: they read their category's list). **Trigger:** when the table passes 20 000 pairs, have the sitemap
  read the pairs by category or page through them. Check the count in the sitemap job's logs.
- **Follow-ups for the category pages (architect, bcf91c0):** search-relevance to check that a no-query category
  search from the city centre at 50 km gives a fair first 20.
- **Sitemap (`/sitemap.xml` index, `/sitemaps/{n}.xml` parts, `/robots.txt`):** route handlers, not Next's
  `generateSitemaps`, which in production asks for its parts at build time and so would call the API during `next
  build` (CI has none). The entries aren't cached as one item (Next refuses items over 2 MB, about 20 000 branches):
  each request walks the branch pages, each cached 5 minutes by `guestRead`, and the answers carry `Cache-Control:
  public, max-age=3600` for the edge. A crawl of the index and k parts walks k + 1 times, from the cache. The API
  being unavailable answers 503 with `Retry-After`, never an empty sitemap. Each page is listed in both languages with
  hreflang alternates, 25 000 pages (50 000 URLs) a part. City pages are listed only for categories with a counted
  pair (others are under 3 places, so noindex); a counted pair stays listed even if its page now shows under 3 places
  and is noindex (the owner was asked, 2026-12-14; architect on 856f55d: accept and record, a lag of up to a day). The
  branch walk stops at 200 pages of 1 000 with a warning. `WEB_SITE_URL` must be the production address, or every URL
  in it points at localhost.
- **Server pages must not import the results page's modules that use hooks.** `search-url.ts` imports `location.ts`
  and `auth.ts`, which call `useSyncExternalStore`; a server component importing them fails `next build` only (Vitest
  doesn't notice). `PRICE_TYPES` now lives in `web/src/lib/price-types.ts` so `search-answer.ts` stays server-safe.
  After adding a server page, run `npx next build`.
- **Copy added for the category pages (draft, both languages):** `category.countOne`, `category.countOther`,
  `category.metaDescription`, `category.unavailable`. Review with the rest of ST-042's copy (ux-localization).
- **To check with ux-localization (architect, 0decaf9):** the actions' accessible names put the business name after
  the action ("Sign in for directions Sharma Hardware", "ಕರೆ ಮಾಡಿ ಶರ್ಮಾ ಹಾರ್ಡ್‌ವೇರ್"); Kannada word order may want
  the name first, which needs a `{name}` in the copy instead of the hidden suffix. Also check on a narrow phone that
  the card title's 48 px link (`margin: -12px 0` in `globals.css`) doesn't overlap the line under it.
- **Architect NIT not fixed (48c06c8):** `useBranchContacts` answers `waiting` when reading is off (a closed
  branch); the only caller hides the bar then. If another caller appears, give it an `off` status.
- **The contact bar is fixed to the bottom on screens up to 640 px** (`profile.css`, above
  `env(safe-area-inset-bottom)`), and the profile keeps 96 px of room under it while the bar shows something
  (`:has`; a browser without it gets no room and the bar may cover the last lines). Check on a real phone with large
  text and Kannada before launch (manual row in the coverage map).
- **E2E stub API (`web/e2e/stub-api.mjs`, 127.0.0.1:5999):** Playwright starts it next to `next start` and points
  `WEB_SERVER_API_BASE_URL` at it. It answers the ST-042 server reads (branches, slugs, `/v1/search`, both sitemap
  endpoints) from fixtures and 503 for anything else, so the older specs keep their "couldn't load" states. Its
  service-area answer and card **wrongly carry a point, an address, a phone and a distance on purpose**: the privacy
  scanner (`web/e2e/privacy.spec.ts`) and the category spec prove the pages drop them; don't "fix" the fixture.
  **After changing a fixture, delete `web/.next/cache/fetch-cache`**: `guestRead` keeps answers 5 minutes in Next's
  data cache, which survives a server restart, and a stub left running locally is reused (`reuseExistingServer`).
  The browser's calls to 5080 are still scripted per test; the sign-in script is shared in `web/e2e/scripted-api.ts`.
  Follow-up (architect, 5724148): the fixture ids are written in both `stub-api.mjs` and the specs; move them into
  one shared module when the next spec needs them. The sitemap spec expects exactly one part; change it when the
  fixtures grow past one.
- **Real-API run (2026-12-14, local stack with the relevance seed):** profile, category, pair, sitemap and the
  signed-in Call all worked; the scanner's patterns found nothing. To repeat it: rebuild the compose `api` and
  `worker`, load the seed and its branches as `perf/relevance/run.sh` does, queue one more
  `search.sitemap-pairs-refresh` job (it ran at the worker's start, before the seed), clear
  `web/.next/cache/fetch-cache` (it may hold the E2E stub's answers for the same URLs), and serve the web on port
  3000: the API's CORS allows only `http://localhost:3000` locally. Remove the seed and re-run the job afterwards.
- **A Kannada pair title keeps an English locality name** where the gazetteer has no Kannada name ("ಬೆಂಗಳೂರಿನ
  Sidhartha Colony ಬಳಿ ಕೊಳಾಯಿ"). Expected fallback; check with ux-localization with the rest of ST-042's copy.
- **Headless Chromium ignores `location.assign("tel:…")`:** the E2E of a guest's Call checks the counted click and
  the URL without `?action`, not the dialer; the dialer stays a manual check on a phone.
- **Unfixed review finding (architect, e20e166, MINOR):** each branch page of the sitemap is cached on its own
  (`guestRead`, 5 minutes), so pages cached at different moments can briefly miss or repeat a branch that moved
  between them; the next refresh corrects it. **Follow-up:** every part rebuilds the whole entry list, so past about
  50 000 branches cache one part's entries instead (measure first).
- **`web/src/lib/auth.test.ts` is past 400 lines:** new auth tests go in their own `auth.<topic>.test.ts`
  (`auth.current-token.test.ts`).
- **Running Prettier on a glob rewrites every file's line endings** in a Windows checkout with `core.autocrlf`
  (CRLF in the working copy, LF from Prettier): git then lists them as modified with no content change. Format
  only your files by name; `git checkout -- <file>` undoes the others.

### ST-041 contact gating (PR #85 merged 2026-12-13; in test)

- **Scope is the API side only (DEC-033):** phones and Directions for signed-in users with consents on profiles and
  search cards, and `POST /v1/events/contact-click`. The buttons, the sign-in on a guest's tap and the click events
  the clients send come with ST-042 (web) and ST-043 (Android). ST-043 fixed the Android consent gap and clock skew
  (ST-014's open items) before its buttons.
- **Who sees contacts is one check, `ContactViewers` (Infrastructure).** A guest costs no query. Anyone else runs the
  default policy under `ContactGate:CheckTimeoutMs`; a failure or timeout is logged and answers the guest variant. A
  new endpoint open to guests that shows a contact must use it, never its own check.
- **Search starts the check beside ranking** and passes the task into `ISearchService.SearchAsync`; the service awaits
  it before the cards' read, which reads the phones in the same round trip. The endpoint awaits the task in a
  `finally`. The history recorder takes the check's user id: a failed or slow check also skips the history write.
  A guest's read makes no check. Since BUG-035 it learns which branches have a phone (`hasPhone`, the profile's and the
  card's, listed for 03 §4.7 and API-21.1 in ST-086), by a statement that gives the number only when it may be shown.
- **`primaryPhone` is null for a guest even when there is one**: ask `hasPhone`, never `primaryPhone is null` (BUG-035).
  An answer without `hasPhone` (a release before) is read as "may have one".
- **"Showed {n} phones to user {id}"** (Information) is the count DEC-034 asks for, so harvesting can be seen before a
  cap is added; it never holds a number. A profile counts PHONE and WHATSAPP contacts.
- **`analytics.analytics_events` is partitioned by month (0036).** There is no default partition: an insert outside
  the attached months fails (the click answers 500). The worker's daily `analytics.partition-maintenance` keeps three
  months ahead, so a worker down for over two months would break clicks. Its drop waits at most 1 s for its lock and
  then fails the job (tried again the next day). Tests that run the job do it in a transaction they roll back, so the
  migration's months stay for the other tests.
- The per-user click limit is per API replica (30 a minute each), until the limits move to Valkey (ADR-08).
- Security review S-4 is on ST-042's row: server-rendered and cached profile pages must never fetch with the visitor's
  token.
- **Cards take Directions from the profile's `location_type`** (`BranchCard.LocationType`), not the document's, so a
  branch that became a service area is one before its document is rebuilt (architect review of 1d1eba1).
- **Open from the architect's review of 1d1eba1** (not fixed in the story):
  - **devops:** a signed-in search holds two pooled connections at once (the check beside ranking); size the API's
    pool for it (10 today, DEC-025) or record that it is accepted. Nothing may write the search response before the
    check ends (it reads the `HttpContext` from another task; comment in `SearchEndpoints.SearchAsync`).
  - **devops:** alert when the newest attached month of `analytics.analytics_events` is less than two months ahead
    (no default partition; design §12).
  - **security-privacy:** confirm S-1..S-3 are closed by the tests, and the retention of the "Showed {n} phones"
    log line, which holds a user id.
  - NITs kept: `Task<Guid?> contactViewer` in `ISearchService` shows the endpoint's concurrency (an `IContactViewer`
    if a second caller appears); the phones log line is Information on every signed-in page (a metric tagged by
    user, or Debug plus a metric, if the volume hurts).

### ST-040 profile API (PR #75 and #83 merged 2026-12-13; in test)

- DEC-030: slice 1 (`st-040-profile-api`) builds the provider read tables (0032), `provider.v_public_branches` and
  `GET /v1/branches/{id}`, `GET /v1/businesses/{id}`. Nothing in the product writes the tables until ST-050..ST-053;
  the tests seed their own rows (`IntegrationTests/ProfileSeed`, ids starting `0194c040-`, deleted after each test).
- **The view holds public branches only**: a branch is public when it and its business are `PUBLISHED`, neither is
  archived and the business isn't `SUSPENDED`. The business endpoint states the same rule for businesses in its own
  SQL (`ProfileStore.BusinessSql`): change both together. Slice 2's search hydration reads the view (ARC-02.3).
- Slice 2 (`st-040-search-hydration`, design `Docs/design/ST-040-slice2-search-hydration.md`): search cards are
  hydrated from the view (`IBranchCardSource`, one batch per page). A card whose branch the view no longer holds is
  dropped; the page can then be short, and the cursor still goes on from the last ranked result (security review
  S-6).
- **How `openNow`/`liveStatus=AVAILABLE` filter (design §11, after the 5 lakh measurement).** Each search document
  carries its branch's `hours_pattern_id` (a shared row in `search.hours_patterns`: the minutes of an IST week the
  weekly hours keep open, from `OpeningHours.WeeklyOpenMinutes`), `hours_override_dates` (the special-hours dates
  in the 8-day window; null for nearly every branch) and `live_available_until`. The filter hashes the open patterns
  once per query; only a document whose special hours touch yesterday or today reads its branch's `open_periods`
  in `search.branch_availability`. A per-document probe of that table cost 95–123 ms of Postgres CPU per filtered
  search at 5 lakh documents and failed the 500 ms target at 10 req/s, so **don't put a correlated subquery per
  candidate back into `SearchSql.PassesFilters`**: carry what a filter needs on the document.
- **Write order (CS-45, architect review §12):** every writer locks a branch's `branch_availability` row before any of
  its documents. The availability writer: rows `FOR UPDATE` in branch id order, then patterns (one sorted insert),
  then the row, then the documents whose values changed (`IS DISTINCT FROM`, so a day without changes writes none).
  The indexer (`SearchDocumentWriter`): after its `search_index_state` locks, placeholder rows and `FOR SHARE` for
  every branch of the batch in one sorted step, then it copies the three values onto the documents it writes. A new
  writer of either table must keep that order. The pattern insert runs in the writer's transaction, not in one of
  its own as the review suggested: the job runs in the platform job's transaction, and one global order (row, then
  patterns) leaves no cycle.
- **Until ST-050..053 publish provider events, the daily job is the only writer of availability**
  (`search.branch-availability-refresh`, worker, `Search:Availability`): an hours, live-status or business change
  reaches the filters up to a day later, though the card (read live) already shows it. So a card can disagree with
  the filter for up to a day: clients show the card's values. A page can be short, even empty, with `nextCursor` set
  (cards dropped): clients page until `nextCursor` is null. An hours or live-status change rewrites every document
  of the branch: a write cost the owner's rule accepts (search first).
- **A document with no pattern is filtered out (fails closed)**: a branch published after the last refresh doesn't
  pass `openNow` until the next one; the indexer's placeholder row for it holds no pattern. The refresh's "rows run
  out" warning counts rows by `computed_at`, so those placeholders don't trigger it. `hours_patterns` rows are never
  deleted: revisit when there are 10 000 (each query scans them; 2000 cost 1.2 ms).
- **Reset a local database that applied ST-040 slice 2's migrations before 2026-12-13** (they were edited on the
  unmerged branch, then renumbered 0034 and 0035 when ST-050 merged its own 0033): a database that recorded the
  search migration as 0033 skips ST-050's `0033_provider_claims`. Run `docker compose -f infra/docker-compose.yml
  down -v`, or drop what they made (`search.branch_availability`, `search.hours_patterns`, the three
  `search_documents` columns, `ix_sd_branch`, `ck_zero_result_filter_names`) and their `platform.schema_migrations`
  rows. CI builds fresh databases.
- **0034 builds `ix_sd_branch` without `CONCURRENTLY`** (architect review of 8ca0439): its `lock_timeout` bounds only
  the wait for the lock, not the build, which blocks the indexer's writes while it runs. That is fine before launch,
  with no production data. Once `search_documents` is production-sized, an index on it goes in its own migration with
  `CREATE INDEX CONCURRENTLY` (outside a transaction), like the CHECK split above.
- **The refresh clears a leaving branch's copies.** For each batch it hands the writer the rows of branches no
  longer public, with the public ones, so the writer deletes those rows and nulls their documents' copies under the
  same row locks. Before that fix the probe counted cards that hydration then dropped.
- The indexer writes a placeholder for any branch in its batch, public or not. A non-public branch's placeholder
  has no pattern and is deleted by the next refresh. That holds only while the refresh hands leaving ids to the
  writer, so keep the two in step if the batching changes (architect follow-up on cef46ac).
- **Perf runs need a quiet laptop (2026-12-13).** Other sessions' worktrees (for example `itsNearby-6-st050`) run
  test suites and Flutter tests on the same machine. A run that overlaps them slows every query kind together, and
  the API's CPU per request rises with Postgres's: on cef46ac, `search` came in at 185 and 345.7 ms against about
  90 ms when quiet. Before a perf run, check for `testhost.exe`, `flutter test` and Testcontainers' `postgis`
  containers, and repeat any control run that overlapped them.
- Open NIT (architect hook on 234b456, 2026-12-13): the comment in the test
  `The_branch_batch_keeps_no_row_of_a_branch_that_is_not_public` points at `ProfileSeed` for the storefront's
  25 December special day. Say what the seed holds there, so a reader sees why the read window ends on that date
  without opening the seed.
- **`perf/run.sh --control` can't use a ref older than BUG-006 (2026-12-13).** This checkout's worker waits for
  the API's healthcheck (`service_healthy`), and an older control's API has none. After the control phase, the swap
  back fails with "container itsnearby-api-1 has no healthcheck configured", and the run ends having measured only
  the control. Use a control at or after 62627ec (BUG-006), or teach the swap to start the worker `--no-deps`.
- **ST-040 slice 2 costs plain search about 10 % (quiet controls, 2026-12-13).** Against its base 68a4c01:
  - At 0c85678: `search` p95 84.4 ms against 75.0 / 74.8 (+12.7 %, gate fail); `search-filters` +10.4 %. The cause
    is the card hydration after ranking: a second pooled connection and four statements, each of which planned
    `provider.v_public_branches` (about 2.4 ms of planning warm, 0.3 ms of execution).
  - At 864ae47, where only the first statement reads the view: `search` p95 82.2 ms against 75.3 / 74.3 (+9.8 %,
    warn; p50 19.7 to 25.5 ms; Postgres CPU 25.3 to 29.1 ms a request), `search-filters` +4.4 % (ok). The gate
    passes.
  - The owner accepted that cost on 2026-12-13 (PR #83). If search needs it back later: read the cards on the
    search's own connection (no second checkout and reset), which changes the `IBranchCardSource` contract.
- **CI's docs-only shortcut (2026-12-16), open items:** `ci-paths.sh` reads gh's stderr into the list of passed
  commits (`2>&1`), so a gh warning on a good call adds words that just fail the ancestry check (harmless, noisy;
  architect NIT, not fixed). And the first real docs-only push on a PR must show `ci-passed` green with every job
  skipped; then delete the "Still to confirm" sentence in `Skill/devops/references/ci-paths.md`.
- **Open review items on ST-080 slice 1** (architect hook on the merge of main into ST-051, 2026-12-16; the code is
  main's):
  - MAJOR `GrievanceLookup.cs:31,40,95`: a lookup with a blank contact (or a blank ticket) uses one shared key, so
    all such lookups run one at a time, and 10 misses in an hour make every signed-in owner's lookup answer 404 for
    the rest of that hour (LEG-01). Skip the contact lock and the contact count when the contact is blank, and the
    ticket lock when the ticket is blank; a test sends a blank-contact miss burst and the owner still gets through.
    Security-privacy to sign off (S-1, S-2, S-11).
  - `GrievanceLookup.cs:41`: a malformed ticket skips the select, so it answers faster than an unknown one. Run the
    select on every path, or narrow the doc comment.
  - `0050_support_grievances.sql:65`: `support.grievance_history` has no `platform.forbid_mutation()` trigger.
  - `Idempotency.cs:69,110` resolves `GuestKeys` from `IServiceProvider`; make it a visible optional dependency.
  - `GuestKeys.cs:24` reuses `Security:OtpPepper`: rotating it breaks finding tickets by contact. Record it, or give
    guest keys their own pepper.
  - NITs: `GrievanceValidation.cs:88` copies Identity's Indian-mobile regex; `GrievanceRetention.cs:72` resets
    `personal_data_removed_at` on a redelivered AccountClosed.
- **Open review items on ST-080 slice 2** (architect hook on the merge of main into ST-051 slice 2, 04f2853,
  2026-12-16; the code is main's, #123):
  - `StaffGrievanceActions.cs:37-41`: assigning a RECEIVED ticket sets `acknowledged_at` but writes no
    `GrievanceAcknowledged` event, so ST-070's complainant notice gets no "acknowledged" signal. Emit it on that
    assign, or say in design §10 that the notice watches the move to IN_PROGRESS.
  - `StaffGrievanceActions.cs:72`, `GrievanceActionWriter.cs:52`: `LinkedModerationCaseId` accepts any GUID. Check
    it through a contract (422 when unknown), or record a deferral until moderation cases exist.
  - Migrations: main has two files numbered 0051 (`0051_branch_locations.sql`, `0051_grievance_contact_reveals.sql`).
    Both run, in name order, but rename the grievance one before any environment applies it.
  - NITs: `AdminGrievanceEndpoints.cs:77` answers 428 to an If-Match it can't parse (`W/"2"`, `*`); 412 fits.
    `GrievanceRow.cs:77`'s phone mask assumes `+91` and 4 characters: point a comment at the intake rule.
  - Follow-ups: say in design §10 that any moderator may take a held ticket with `reassign=true`; ST-086 picks up
    migration 0051's table for 03 §3.
- **Open review items on ST-080 slice 3a** (architect hook APPROVE on the merge of main into ST-051 slice 2,
  2026-12-16; the code is main's, #124):
  - `web/src/lib/auth.ts:209`: `postAsGuestOrUser` fails the grievance when a signed-in session's refresh fails,
    though guests may file one. Fall back to sending it as a guest with the device id, with a test.
  - `grievance-copy.ts:5`: the copy bypasses `t()` (fine for R0 under DEC-047 Q1); add a TODO with release and ID.
  - NIT `GrievanceForm.tsx:118`: narrow with `if (grievance === null) return;` instead of `as NewGrievance`.
  - Follow-ups: a UX review of the new screens (a `<main>` inside a layout that may have one; WCAG on the forms), a
    security check of S-2, S-4 and the device-id guest limits, and the LEG-01 and LEG-04 coverage-map rows.
- **Open review items on ST-080's DEC-048 and slice 4** (architect hook APPROVE on the merge of main into ST-051
  slice 3, 979736f, 2026-12-17; the code is main's, #127 and #128):
  - `mobile/lib/l10n/app_en.arb`: the Legal screen's 7 keys (`legal`, `legalUnavailable`, `policyVersion`,
    `policyVersionSince`, `grievanceOfficer`, `raiseGrievance`, `checkGrievanceTicket`) have no `app_kn.arb`
    entries. Add Kannada drafts (DEC-031), or record that the legal screens are English only under DEC-047 Q1.
  - `GrievanceContactReveal.cs:41`: the new `FOR UPDATE` on the ticket has no race test. Hold the row from a
    second connection, reassign, and check the reveal is refused `grievance_not_held` (CS-48).
  - NIT `web/src/lib/grievance-admin-api.ts:241`: one `switch (error.code)` instead of an `if` and a ternary.
  - Follow-ups: ux-localization on the Legal screen's copy; security-privacy sign-off of the holder rule (S-8).
  - From the merge of #129 and #131 (architect hook, 5e6bf19, 2026-12-17): `legal_screen_test.dart:54` no longer
    opens the links in `kn`, while `legal_screen.dart:91` still builds the URL from the app's language, so nothing
    checks a Kannada user's link (the web sends `/kn/legal/*` to `/en/` by 308, slice 3a). Keep a `kn` case, or
    build English URLs on purpose and say so. NIT `GrievanceRow.cs:77`: move `ContactMasks`' two constants to the top.
- **Open review items on ST-052 AD-03** (architect hook on the merge of main into ST-051, bafbb9b, 2026-12-16; the
  code is main's):
  - `CaseEscalation.cs:23-29` reads the claim's business before taking the business lock. A link in between is
    caught today only by the claim's If-Match version (412). Check `locked.BusinessId` after `LockRowsAsync`, or say
    in a comment that the version check carries it.
  - `ClaimLinked` has no consumer until ST-070. Confirm the dispatcher treats a type with no handler as delivered,
    with a test, or record the gap in the ST-052 design.
  - `ClaimLinking.cs:126-129`: the audit diff adds `caseId` and `queue`. Check the audit key list and its tests
    cover them, or drop `queue`.
  - NITs: in `StaffFactorService.cs:129-133`, `ClaimantDeletion.cs:58-62` and `RetentionTests.cs:370-374`, move the
    anonymous parameter object to a local (the formatter places its brace oddly). `page.tsx:330` uses
    `key={index}` for staff notes. `LinkCandidates.FindAsync` spells out `Npgsql.` types. `CaseActions` trims the
    note twice.
- **Open review items on BUG-004 and BUG-006** (architect hook on the merge of main into ST-040 slice 2, a5540aa,
  2026-12-13; the code is main's):
  - `infra/scripts/api-port-owner.sh`: when neither `powershell.exe` nor `ss` exists (macOS, a slim Linux), the
    check finds no listener and passes silently. It should refuse, as it does for a non-numeric port.
  - `infra/scripts/local-stack-smoke.sh`: the fixed `sleep 5` before reading the worker's log can pass vacuously on
    a slow machine. Wait, within `status_wait_timeout_seconds`, for the worker's first poll.
  - `infra/docker-compose.yml`: `start_interval` needs Docker Engine 25+ (Compose 2.20.2+); say so in the comment.
- **Open review items on ST-050 slice 1** (architect hook on the merge of main into ST-040 slice 2, c4f4c61,
  2026-12-13; the code is main's):
  - `BusinessDraftService.UpdateAsync` fetches the vocabulary while holding the draft's row lock and a pooled
    connection. Fetch it before the transaction.
  - `ClaimService.ListAsync` builds its 400 inline; add `ProviderErrors.InvalidCursor`.
  - `0033_provider_claims.sql` creates indexes without `SET LOCAL lock_timeout`. Harmless before launch, but it isn't
    the pattern to copy.
  - NITs: the 428 for a missing If-Match carries `validation_failed`, and `BusinessStatuses` should move out of
    `DuplicateFinder.cs`.
- **Open follow-up (architect, cef46ac):** the refresh's leaving-branch test covers a single batch. Still to add: a
  test with a leaving id after the last public id of a full batch, to cover the `batchEnd` bound of
  `LeavingBranchIdsSql`.
- **The privacy scan's phone check skips ids (2026-12-13).** `SearchCardPrivacyTests` failed CI on 351b225 because
  a random UUIDv7 offer id (`…-674227146296`) holds ten digits that start with 6-9. That was likely also the one
  unexplained coverage-run failure seen before cef46ac. `JsonScan.HoldsAPhone` now skips values that parse as a
  GUID; a scan that adds other random values needs the same care.
- Tests write availability through the real `BranchAvailabilityWriter` with a fixed source
  (`SearchAvailabilityFilterTests.WriteAvailabilityAsync`).
- There is no metrics pipeline yet, so "rows run out within `WarnWithinDays`" is a log warning from the job's first
  batch, not an alert. Wire it to the alerting with the OTel work (ST-034 devops items).
- The worker registers only the availability reader (`ProviderModule.RegisterBranchAvailability`): the card reader
  needs the search vocabulary, which the worker doesn't load.
- Perf: `perf/data/provider-branches.sql` puts a business and a branch behind every synthetic and relevance
  document (without them hydration drops every card), about 2000 weekly patterns, and the documents' copies; its one
  `UPDATE` of the documents is followed by `VACUUM FULL`, since an update of every row doubles the table and slowed
  even unfiltered search by about 40 % in the lab. `PERF_OPEN_PERCENT` sets the share open and `PERF_SPECIAL_PERCENT`
  the share with special hours today (`search-availability`; versions `<n>-open-<p>`, `<n>-special-<p>`). The dataset
  shape is version 4 from this slice, so earlier history isn't compared: judge with `--control`.
- `serviceArea.summary` is locality names only ("Indiranagar, HAL, Domlur…"); the client adds the words ("Covers"),
  in its language (ST-042, ST-043).
- Review items left open (architect, code review of slice 1): the branch DTO's `slug` is the business's slug (the
  design's answer 1; the web URL carries the branch id), not renamed; `OpeningHours` builds about 368 days of
  periods per branch (a 50-branch business is about 18,000 dates a request): stop at the first change, or cache
  hot profiles in Valkey, if the profile's p95 rises; `business_categories.category_id` and
  `primary_category_id` have no foreign key across the module boundary, so ST-050's writes check them.

### ST-036 Android results (in progress, 2026-12-12)

- Design note `Docs/design/ST-036-android-results.md`, reviewed by the architect (APPROVE WITH CHANGES). Three PRs:
  the list (slice 1), filters and the query's place (slice 2), offline results and coming back after Android ended
  the app (slice 3). Slice 1 is built on `st-036-android-results`: search, suggestion, recent search and category
  all open `ResultsScreen` through `openResults`, which asks for an area first when there is none and nothing was
  typed. Slice 1 merged (PR #67), slice 2 (filters, chips, `queryPlace`; design §11) merged (PR #69). Slice 3 comes
  as two PRs: 3a the offline results (design §12, merged in PR #70), 3b coming back after Android ended the app
  (design §13, `st-036-results-restoration`).
- **The last results kept for offline are removed by the session, not by the results screen**
  (`SessionNotifier._forgetLocked` and `_adoptLocked`, `LastResults.forgetAccountResults`). Anything new that ends a
  session must go through `_forgetLocked`; account deletion on Android, when it comes, must too (security review
  ST-036 S-7). `testContainer` gives every test an empty `FakeLastResultsStore`, so a test that searches also keeps
  its first page; pass `lastResultsStore:` to look at it (ST-036, 2026-12-12).
- **24 hours is provisional** (`keptResultsFor` in `last_results.dart`, design §7): it waits for the product owner's
  confirmation with OD-13. Not taken from the architect's review (slice 3a, optional): `SearchAnswered.answer` could
  be null for a next page, which is never kept; it holds only the map Dio already decoded (2026-12-12).
- **A screen on the way to the results must be pushed with `Navigator.restorablePush`** and a static `route`
  builder, the class and the builder both marked `@pragma('vm:entry-point')`. Flutter restores a route only when
  every route under it is restored, so one plain `push` on the way drops the results' restoration. The picker,
  sign-in and the filter sheet stay plain pushes (nothing restorable goes above them) (ST-036 slice 3b, 2026-12-12).
- **`tester.restartAndRestore()` keeps the live providers**, so a restored screen finds its old controller and makes
  no request. Use `restartFromSavedState` (test/support/test_app.dart). Removing the `UncontrolledProviderScope` also
  stops autoDispose (Riverpod disposes on the scope's frames): keep the scope and empty what is inside it
  (ST-036 slice 3b, 2026-12-12).
- **Saved state is sent to the engine only after a frame**, and Flutter stops frames once the app is hidden or
  paused: write restorable values at `inactive` and ask for a frame (`ResultsScreen.didChangeAppLifecycleState`).
  Checked with "Don't keep activities" on an emulator, 2026-12-28 (ST-036 slice 3b).
- Unfixed review NITs (slice 3b, optional, 2026-12-12): the comment on `_restoreUpTo`'s reset in
  `ResultsController._apply` could read more plainly (the suggested "or comes back empty" is wrong: an empty answer
  is a shown page); `results_restoration_test.dart` takes the retry's request with `.skip(2).first`, `.last` would
  say what is meant.
- **`tester.pageBack()` fails in a Kannada app**: it looks for the tooltip "Back". Use
  `tester.binding.handlePopRoute()` (ST-036, 2026-12-12).
- **The filter sheet fills a test's 800×600 screen**, so there is no barrier to tap: close it with
  `tester.binding.handlePopRoute()` (Android's Back), and `ensureVisible` before tapping Apply. A Material 3
  `InputChip`'s delete icon is `Icons.clear`, not `Icons.cancel` (ST-036, 2026-12-12).
- Unfixed review NIT (slice 2, optional): the filter sheet's price fields call `setState` on every keystroke even when no
  message shows; `if (_isPriceInvalid) setState(...)` would save the rebuild (`filter_sheet.dart`, 2026-12-12).
- **The approximate area is now sent as a point** (`originPoint`): the API doesn't resolve the caller's IP itself, so
  the phone sends the area's centroid rounded to 3 decimals, never its locality id (as the web, DEC-026 item 3).
- The Kannada drafts of the results screen (`results*`, `card*`, `trust*` in `lib/l10n/app_kn.arb`, most copied from
  the web's) wait for the ux-localization review, as the web's do; new on the phone: "ಪ್ರದೇಶ ಬದಲಾಯಿಸಿ", the offline
  line, the offline banner ("ನೀವು ಆಫ್‌ಲೈನ್‌ನಲ್ಲಿದ್ದೀರಿ. {time} ರ ಫಲಿತಾಂಶಗಳನ್ನು …") and the "confirmed … ago" forms.
- Not on the phone yet, as on the web: Call, Directions and a card that opens a profile (ST-040, ST-051); analytics
  events (no pipeline); the deep link `/s` (no deep links yet).

### ST-035 web results page (PR #47 merged 2026-12-11; IN_TEST since 2026-12-12)

- `queryPlace` (DEC-026 item 4, design note section 4c) is merged (PR #56, 2026-12-12): "Use my location instead"
  takes a place the words name off, and a place's "Did you mean" is a link that takes it. While a place from the words
  applies, "These results are for another place" isn't said: the words chose it. Pressed before the visitor's own
  place is known, the search waits for it, as any search without a place does. The relevance corpus pair eh-053 and
  eh-054 (the Sarjapura fan) fails without the choice; a corpus change starts a new baseline for the gate (513ebdc:
  89.5 %).
- The owner approved DEC-026 items 5-12 on 2026-12-11. Items 4, 5 (Verified only on, In stock only off for R0;
  PR #60), 7 and 12 are built: a saved place's or a fix's point is
  kept with the history entry, not in the URL, and a category "Did you mean" offers is searched from the same place.
  Left to ST-037: the minimum count in the zero-result report (item 11: a row under 10 is shown without its area, not
  hidden). Left for others before launch: the ux-localization review (below) and the first card on a real mid-range
  phone (DEC-026 item 10).
- DEC-027 (owner, 2026-12-11): the search page with nothing typed shows the home page's shortcuts and recent
  searches (step 1, built). The server sends the shortcuts after the page's frame (`StartSuggestions` under
  `Suspense`). The frame must never wait for them: the browser can't send a search before it has the frame, and
  Next.js keeps only a 200 answer, so every search would wait for a slow or failing taxonomy call. Seen on the
  production build with that call taking 3 s and nothing kept: the frame's first byte after 0.12 s, the shortcuts
  at 3.2 s. ST-037 counts searches from launch day, for "Most searched near you" after launch (future backlog).
- A taxonomy request that a render waits for is given up after 5 s (`api.ts`); the page then says it couldn't
  load. The limit doesn't hold for a renewal: Next.js renews a kept answer behind a request and drops our signal for
  it. A request with a signal also isn't shared within one render. No page asks for one taxonomy URL twice today; it
  will matter when a page and its `generateMetadata` ask for the same category (SCR-WC-03).
- The recent searches are read when the search box mounts, when the session changes and when their section comes
  back; not when it goes, so that its going adds no request to the search starting then. So the list under an
  emptied box on the results page can lack the searches made since, while results show. Putting the submitted text
  first in the list on submit would keep it current without a request. A signed-in visitor's history is still read
  when the box mounts, which on a results page is beside its first search (since ST-033): measure before moving
  that read to when the box is emptied or focused.
- devops, with ST-084: while the API fails, every home and search render asks it again from the web server's one
  address, which shares the API's guest limit for that address: decide whether the web server gets a budget of its
  own. While the API hangs, each such render also starts a renewal with no limit of ours, which can hold a socket
  for Node's default 300 s: the web server's own requests need a limit on headers and body before the first
  deployment. And nothing between Next.js and the browser may hold a response back until it is whole (nginx does by
  default): the frame would then arrive with the shortcuts, up to 5 s late. Check it on staging through Cloudflare, by
  slowing the taxonomy call and timing the search page's first byte.
- **First card on a cold load:** 4.0 s with the CPU slowed 4x on Fast 4G, against this story's own 2.5 s; 2.0 s for a
  search from the home page (design note, section 8; DEC-026 item 10). The time is script, not network, and a calmer
  laptop gave the same. Measure on a real mid-range phone before launch. The tool is a Playwright script kept
  outside the repository; the design note says what it does.
  - Again on `main` after PR #50 (2026-12-11, the laptop at about 23 %): 3.1-3.2 s on a cold load and 1.6 s from
    the home page, so these figures move with the laptop's load and compare only within one session.
  - The shortcuts don't hold a search back: with the taxonomy call failing after 3 s and nothing kept, the search
    left the browser at 2.8 s and the first card showed at 3.1 s, while the document stayed open until 3.0 s. With a
    fast call it was 2.7 s and 3.1 s.
- Security review (`Docs/security/reviews/ST-035.md`): S-1 is built, with addenda for items 12, 4b and 4 (above);
  S-2 is accepted; S-5 is fixed (PR #49, 2026-12-15): the lockfile resolves `cross-spawn` 7.1.1 and `minimatch`
  11.0.10, with no override, as the lint tools' own ranges allow them. That PR waited until 2026-12-15: the
  repository adopts a release only once it is 14 days old (`.github/dependabot.yml`; `pnpm view <package> time`
  shows when a version was published).
- ux-localization: the page, its Kannada drafts, the card's accessible name, and with a screen reader that a refused
  search is announced at the start and the end of its wait only. Also the empty search page on a slow connection:
  the shortcuts arrive after the frame, under the recent searches, with nothing in their place before. The heading
  and "All categories" need no API and could stand there meanwhile (architect, 2026-12-11).
- Cards link to their profiles and have Call and Directions since ST-042 (see its section).
- The API's 503 for a busy search is on `main` since PR #39 (DEC-025 item 2): the page's handling is still tested
  against a stub only.
- The new Kannada texts are drafts (NFR-11, ST-106), "ಬದಲಿಗೆ ನನ್ನ ಸ್ಥಳವನ್ನು ಬಳಸಿ" ("Use my location instead") too.
- To see an e2e test fail on a broken guard, build the broken code into a clean `.next` (`rm -rf web/.next` first)
  and rebuild clean after: a build that failed half way (lint stops it) leaves `next start` crashing on a missing
  chunk ("Cannot find module './367.js'"), which Playwright reports only as its web server timing out after 120 s.
- Review nit not taken (architect, 89a5cd4): `rupees()` in `result-text.ts` lost its comment on why Kannada pages
  group digits with `en-IN`; the comment is on `RUPEES` above it. Move it back with the next change to that file.
- Locally, `e2e/categories.spec.ts` "the home offers All categories last" fails while the compose API runs on port
  5080: the test expects no API there, as in CI.
- While the entry's kept point isn't known (between two pushes), a radius or sort click does nothing and says
  nothing (`useSearchActions`, PR #54). If the e2e race tests ever show that window lasting, disable the controls or
  queue the search until the point is known (architect, 0c4aeae).
- `offered-categories.ts` keeps its names in a module-level map that no test resets: `use-search-actions.test.ts`
  is the only reader so far. A second test there that uses an offered category needs another category id, or a
  test-only reset (architect, f3fa66c).
- From the architect's review of `queryPlace` (53fcb4a, 2026-12-12):
  - Not a defect: "the history keeps a stray `queryPlace` on a category browse". `SearchHistoryRecorder.RecordAsync`
    keeps only searches with words (it returns first when `q` is empty), the reader's own rule. It keeps the value
    as sent, so an id in capitals stays in capitals; `search-url.ts` lowercases it when the search runs again.
  - A place "Did you mean" offered and the visitor took is applied with its own confidence, under 0.7: the
    response's `interpretedLocation.confidence` and the interpretation sample show it. Nothing ranks on it, and no
    tool reads the samples yet. When the place thresholds are tuned from the samples (A-09), leave out or count
    apart the rows whose `queryPlace` is set (`OFF` or `OFFERED`): the visitor decided those, not the interpreter.
  - Nits for the next change to those files: `"OFFERED"` in `QueryInterpretationLog.ChoiceNameOf` wants a constant
    beside `SearchRequestReader.QueryPlaceOff` (CS-14), and `QueryPlaceOf`'s comment should say `OFF` is matched in
    capitals only while an id may be in any case, as `SearchRequestReaderTests` shows (CS-20).
  - ux-localization to review "ಬದಲಿಗೆ ನನ್ನ ಸ್ಥಳವನ್ನು ಬಳಸಿ" with the page's other Kannada drafts.
  - eh-053 failed on 53fcb4a only because it never graded a city-wide fan installer that OFF brings to the top;
    e7efe36 grades it 1 in both fan queries, as the other 15 fan queries do. Compare the queryPlace runs only from
    that corpus version on: the a56ef70 and 53fcb4a records judge the pair without it.
- From the architect's review of `main`'s merge into ST-034 (d9bca0a, 2026-12-12), still open:
  - `StartSuggestions` asks for the clusters on every `/search` render, typed searches too, so while the API is slow
    each results page's document stays open up to 5 s and asks it again. Check it with UX-WEB-10's measurement; if
    it shows, send the shortcuts only when nothing is typed.
  - Development only: the `popstate` listener is added again on each hot reload (a guard on `window` would stop it).
  - With scripts off the shortcuts stay in the hidden streamed `<div>`: crawlers follow them (DEC-027 item 1),
    visitors don't see them. ux-localization to confirm.

### ST-034 relevance corpus (in progress, 2026-12-09)

- **Running it:** `bash perf/relevance/run.sh --note "..."` (from Git Bash on Windows) starts the perf stack, loads
  the seed, warms up (every query once, nothing kept), runs the 217 queries, counts the API log's probe fallbacks and
  records the run, then removes the seed (`perf/relevance/README.md`). Run it before and after every change to
  ranking, query understanding, aliases or the search SQL, on clean commits, and commit its history file separately,
  as for perf runs. It shares `perf/run.sh`'s lock, and each script refuses to load next to the other's documents
  (the relevance seed `00000000-0000-7000-9100-*`, the perf run's `...-9000-*`), checked inside its load under a
  shared advisory lock, so two loads from different shells can't both pass (`perf/load-lock-check.sh` races both
  against Postgres in CI, under the run lock; locally it needs the stack up and `search.search_documents` empty, or
  it exits 2; about 30 s): a killed run of the other script leaves them, so delete them by hand once no run is
  going. A refused `seed.sql` exits `run.sh` with 3. Queries that find nothing land in
  `search.zero_result_searches`, as the perf mix's do.
- **Bash coprocesses in the perf scripts:** bash closes a coprocess's pipe in every subshell, so `(printf ... >&fd)`
  fails there with "Bad file descriptor" (silently with `2>/dev/null`, as `load-lock-check.sh`'s gate COMMIT did
  until 2026-12-09). Write to a coprocess from the main shell, with `write_to_coprocess` (`perf/lib/coprocess.sh`).
  A write to one that ended but isn't reaped yet raises SIGPIPE, which would end the script without its EXIT trap
  (a run lock left held), so the function ignores SIGPIPE meanwhile. Once bash has reaped it (at the latest at its
  next `wait`) the descriptor is closed and the write fails with "Bad file descriptor" instead, which only `2>/dev/null`
  placed before `>&fd` silences: redirections apply left to right. Define every function the EXIT trap calls before
  the first command that can exit: `load-lock-check.sh` exited 127 instead of 2 under a held run lock until then
  (ST-034).
- **A run with a probe fallback isn't recorded:** a probe slower than `Search:ProbeTimeoutMs` (200 ms) makes the
  search fall back to 10 km (07 SR-7), and a sparse-area query then misses what it should, so the pass rate would
  depend on the machine. `run.sh` exits 1 and records nothing; run it again when the machine is quieter. Watch the
  first nightlies: a refusal looks like a regression in the job status. If refusals recur on GitHub's runners,
  measure once more after a fallback before refusing; don't raise `Search:ProbeTimeoutMs` for perf only, which
  would change what is measured.
- **Every corpus version needs a committed reference:** the nightly job runs with `--require-reference` and fails
  when the history holds no clean, unfailed run of the current corpus version. Commit a clean run's record whenever
  `documents.json` or `corpus.jsonl` changes (a552be4cb7b3's is e05e37e's, committed 2026-12-09;
  a3d2c7728e5f's is 3dd13049's, 2026-12-24, after four nightlies had failed for want of it). To run it beside the shared
  database, set `COMPOSE_PROJECT_NAME=itsnearby-relevance`, and take that project down with `-v` afterwards. The reference is
  the best such run, so a ranking change that trades a fair judgment away fails for good: there is no way to accept a
  deliberate drop yet. Before the first deliberate
  trade, add `--accept-drop "DEC-nnn: ..."` as perf's `--accept-regression` works (an APPROVED decision, verdict
  `accepted`, the reference restarting at that run).
- **First 5-lakh baseline (dd818a3, 2026-12-09): search fails NFR-01; suggestions pass (p95 2.6 ms).** At 50 req/s
  search p95 was 30.9 s, 28.7 % errors, 86.8 % probe fallbacks; only 13.8 req/s went out (k6 ran out of its 100 VUs).
  The cost is in the query design, before any queueing (plan pass, one request at a time): a query of only a place reads
  every document near it and sorts them (55,962 blocks, 2.2 s; 132 ms on 40,000), keyword candidates take 190-330 ms (a
  BitmapOr over the text indexes with distance only as a filter, so a broad word reads matches city-wide; no BitmapAnd
  with the location index, which answers 07 SR-3's open gate question), and no ring probe finished within 200 ms. Under
  load the API's pool then exceeded Postgres's default `max_connections` (100): "53300: sorry, too many clients
  already", and statements ran into Npgsql's default 30 s command timeout. The search p95 > 400 ms trigger fired (both
  notes in section 4 on the probe). **Decided (DEC-023):** tune the search SQL first, in a second ST-034 PR (the
  architect's scaling table: a nearest-first read for a place, a location-bounded keyword candidate); the OpenSearch
  shadow (ADR-05) only if tuned search still misses NFR-01 on 5 lakh. The harness merged first (PR #32); the gate stays
  as it is, so the weekly baseline fails until search passes. **Tuned (DEC-024, second ST-034 PR):** location cells and
  nearest-first place reads; one request at a time "whitefield" takes a 15 ms probe and 61 ms of candidates (was 2.2 s),
  and the slowest statement without a filter 88-192 ms in the baselines' three plan passes; relevance unchanged. **The
  5-lakh baseline still fails** (458dae1: p95 9.3 s at 22.3 of 50 req/s): a search costs about 90 ms of Postgres CPU,
  more as the cores fill, so a 4-core laptop runs out at about 30 req/s and then collapses into probe fallbacks
  (DEC-024, "Under load"). A plan's duration leaves planning out (17 ms a search): for the cost of a search, compare its
  CPU time in `perf/run.sh search --rates` (below), and run Postgres with `pg_stat_statements` and `track_planning` to
  see which statement it goes to. A place query with a filter almost nothing passes took up to 9 s, until its reads
  ended at the radius, the filters and kinds got indexes (migration 0026) and the probe looked through a capped number
  of documents: now its probe takes 2-45 ms, 92 ms in the slowest plan pass (DEC-024 item 6 has each filter). Since then
  a record keeps the share of iterations k6 dropped, and the gate fails a run over 1 %: that run sent less than its
  rate. The API's pool and a search's time have limits since the tuning round (DEC-025 item 2; under ST-032 below).
- **How much load a scenario holds (2026-12-10):** `bash perf/run.sh search --rates 10,20,30,40,50` holds each rate for
  45 s over 5 lakh documents, records each and prints what it cost with the highest rate held (`perf/README.md`). Run it
  on the commit before a tuning step and on the step, the same day, and compare the CPU time per search at the rates
  both hold: it moved about 2-4 % between steps at 10 and 20 req/s, while near the limit a step passes or collapses by
  chance (DEC-024). Repeat a step there before you conclude anything: without one slow query the first step at 40 req/s
  held, and then two of four more collapsed. When the tuning step has a migration, run the earlier commit first: the
  migration stays in the local database (the `pgdata` volume), and `--control` swaps only the API and the worker. To run
  the earlier commit later, undo the migration by hand (0027: `ALTER TABLE search.search_documents ALTER COLUMN
  trigram_text SET STATISTICS -1`, and 10 again afterwards; the load's `VACUUM (ANALYZE)` applies either). A failed step
  doesn't fail the run. One kind of query over the p95 target
  fails a step, as it fails any run; at 10 req/s most kinds have only about 40 requests, so check whether that kind is
  also the slowest at the other rates. **First run (9e33eca): guests and signed-in users hold 20 req/s and fail at 30.**
  Kannada queries fail first, and only because of one of the three, "ಸೀರೆ ಅಂಗಡಿ" (206 ms alone, the others about 40): it
  also causes the fallbacks at 30 req/s (DEC-024).
- **The filters under load (DEC-026 item 5, 2026-12-12; design note ST-035 section 4d):** the scenario `search-filters`
  sends the search mix with `inStockOnly`, `verifiedOnly` or both in turn (tag `filterSet`) and records each set's p95,
  its share of answers with no results and its radius (`byFilterSet`); a set over the p95 target fails the run, as a
  query kind does. Run it beside `search`, the same day: `bash perf/run.sh search search-filters --rates 10,20,30,40,50`.
  The synthetic stock confirmations are all fresh, so about half the offers pass `inStockOnly`; `PERF_STALE_STOCK=1`
  ages every offer's confirmation to 8 days after the load, so none passes and every filtered search reads the whole
  ladder, and records the dataset version as `<n>-stale-stock`, which keeps those runs out of the others' baselines.
  The aged documents go with the run's clean-up, as every run's documents do. The scenarios
  that count probe fallbacks and skipped work are listed in `perf/gate.json` (`run.sh` reads them there).
  Not changed after the architect's review (MINOR): `noResultRate` is stored unrounded, as `errorRate`,
  `probeFallbackRate` and the other shares already are; round them all together if the history diffs get noisy.
  Nor the later NIT: in `search-filters.js` the answer check passes the request's tags and the status check doesn't.
  **First runs (2026-12-12, 5 lakh documents, local laptop):**
  - Fresh stock (6b34537): `search` and `search-filters` both hold 50 req/s. `search` p95 73-148 ms;
    `search-filters` 164-242 ms, with In stock only 183-266 ms, both 162-251 ms and Verified only 92-148 ms; probe
    fallbacks 0.1-0.9 % (0.9 % at 50, close to the 1 % limit); Postgres CPU 56-74 ms a request against search's 38-44.
    Under In stock only about 70 % of answers are empty and the median radius is 50 km, even with fresh stock: most of
    the mix is service, place and zero queries, which no offer answers, so they read the whole ladder.
  - All stock 8 days old (fd6a6ee, `PERF_STALE_STOCK=1`): **fails at 10 req/s**, the lowest rate. In stock only has
    p95 512 ms at 10 req/s and 984 ms at 50, every answer empty; 5.8 % of searches fall back at 10 and 17.6 % at 50,
    and the place kind goes over 500 ms (523-896 ms). Verified only stays under the target at every rate (133-201 ms
    up to 40 req/s, 355 ms at 50), but a step is judged as a whole and fallbacks aren't counted per set.
  - So the turn-on rule of design 4d is not met. At launch few providers will have confirmed stock in the last few
    days, so the stale case is the likely one. **Owner, 2026-12-12:** In stock only stays off for R0 and is tuned
    after launch; Verified only is on alone (design note, section 4e). Its Kannada label, "ಪರಿಶೀಲಿತ ವ್ಯಾಪಾರಗಳು ಮಾತ್ರ",
    is a draft, like the page's other copy, for the fluent reader's review.
- **ST-034's tuning round (DEC-025 item 1, 2026-12-10):** three steps, estimated to take the mix's database time from 58
  ms a search to 52, then 47, then 32 on 5 lakh documents.
  1. Built: `SearchSql.Matches` tests `category_ids` before the similar title, and `SearchSql.Relevance` skips the word
     similarity (about 9 µs a row) of a document in a category that no similarity can outscore: `CategoryScale` times
     the category's confidence is at least `SimilarScale`. With the defaults that takes a category understood for sure
     (confidence 1): raise `SimilarScale` above `CategoryScale` and every category match is compared with the words
     again.
  2. Built: migration 0027 keeps fewer statistics of the titles, so planning a statement takes 4.3 ms instead of 6.9
     (section 2). No plan of the mix changed.
  3. Built: `CandidateFinder` reads a ring up to 10 km at once and counts the candidates it read, so a search whose
     first ring is enough, as most are, reads its matches once, not twice (how a search finds its radius, under ST-032
     below).
  4. Built: the API works out a ring's cells (`LocationCells`) and sends them as values, about 2 ms less planning a
     statement (section 2). It also fixes BUG-013.
  5. Built (DEC-025 item 2): an API process opens at most 10 database connections (measured, below), and a search it
     can't answer in time is refused (both under ST-032 below).

  **Measured on 2026-12-12, 01:09-03:42** (the records of 048eb21; DEC-025 has the table). A run counts only once the
  laptop has stayed under 12 % of its CPU for five minutes: it did, at about 8 %, once the owner had RAV Endpoint
  Protection removed (2026-12-11; its engine had held one of the 8 logical cores the night before, and by day up to
  1.8). Defender is the antivirus now, with Docker's WSL disks excluded; its daily scan runs at 02:00, so move it for a
  night run (only the owner changes its settings). The base (d1d3c7c) used 69.5 and 71.1 ms of Postgres CPU a search at
  10 and 20 req/s, under the reference's 79 and 88 (9e33eca), and held 30 req/s; 5241301 used 39.4 and 37.0 and held
  every rate up to 50, guest and signed in. Step 3 brought most of it. The same searches gave the same answers as
  `main`'s build (817 searches, 58,528 results) and the corpus the same 89.4 %. Run again at the end, 5241301 used about
  5 % more CPU (the night's drift), and a step's p95 differed by up to 47 % (145.2 against 98.8 ms at 40 req/s):
  run-to-run noise at the same CPU, not a regression, though that record's note ("once more") doesn't say so. Records
  are never edited; read p95 at one step with that in mind, and compare steps by CPU. `place` is now the slowest kind at
  every rate (p95 about 190-250 ms, the others 30-110): the next target, if search must get faster still.
- **Finding which query is slow, and why (2026-12-10):** a kind's p95 can be one query of it. Load the documents as
  `run.sh` does (`perf/data/search-documents.sql` with `document_count`, then `VACUUM (ANALYZE)`) on the perf stack and
  time each query of the mix alone. For its plans, switch `auto_explain` on with `ALTER SYSTEM` as `run.sh`'s plan pass
  does, with `log_format = text` and `log_parameter_max_length = -1`: the log then holds the statement and every value,
  enough to run it again in psql with a change. Compare variants in one psql session, in turn: a new connection adds
  about 30 ms each to planning and execution until its caches are filled. Check that the results are the same, and don't
  read times from plans logged with `log_timing` on: it doubles a place query's. Reset the settings and remove the
  documents after.
- **A k6 script with a `setup()`** must wrap it in `timedSetup` (`perf/k6/lib/summary.js`, which refuses one that
  doesn't say how long it took), and a new profile's k6 scenario must be named `default`: records take their latency,
  rate, errors and number of requests from those k6 tags with that name, so a setup's sign-ins and searches stay out
  (2026-12-10). Skipped work is counted in the API log from just before k6 starts, so what a setup's searches skip is
  still in it. Signed-in records from before (62d4963 and older) include the setup's requests. It shows in the baseline
  of `suggestions-signed-in`: p95 8.9 ms where each kind has 8.1-8.6, and p99 51.5 ms where each has about 10.
- **The nightly corpus and the weekly perf baseline** (`.github/workflows/nightly.yml`, `weekly-perf.yml`, Sunday 03:37
  in Bengaluru) run only once they are on `main`: GitHub schedules workflows from the default branch; start one by hand
  with "Run workflow" (`workflow_dispatch`). Each job writes its run's TRENDS rows to the job summary. GitHub didn't
  start the nightly at its first scheduled time (2026-12-10, 03:07): check that it runs the next night. Started by hand
  it passed in under 2 minutes, with the local run's result (89.4 %, nDCG@10 0.702). **Devops:** run every night, the
  two jobs came to about 2,700 runner minutes a month, over the 2,000 free minutes of a private repository on the Free
  plan, so the 5-lakh baseline runs weekly (DEC-023); ST-084's staging can still take it. The 2,000 minutes also cover
  `ci.yml` (7 Linux jobs a push): check the actual use once the repository is private again (architect, DEC-023 review).
  Counted on 2026-12-11: 4,161 billable minutes from 2026-11-27, about 300 a day in December, nearly all `ci.yml` at
  about 28 a run (Android 7, perf 7, emulator 6, backend 4); a private repository on the Free plan would run out in
  about a week. The owner is weighing it: running the Android, emulator and perf jobs only when their files change
  would take a web-only push to about 5-8 minutes.
  The baseline's relative change (DEC-022: reported, not gated) isn't computed on runners: their records aren't
  committed, so no run has a baseline; it needs history kept between runs on a stable environment.
- **The run lock covers one shell environment** (its temp folder): Git Bash and WSL on one Docker engine don't see
  each other's lock, for relevance runs as for perf runs. The scripts refuse rather than delete each other's documents,
  so a run from the other shell can't empty the read model under a measured run; it can still restart the stack under
  it. A lock on the engine itself, such as a named container, would cover both.
- **Still open from ST-034's reviews** (2026-12-10; they were in its backlog row):
  - **Plan gate (07 SR-3):** nothing fails when a search statement stops using the combined index. Since DEC-024 that
    is one GIN scan of the text and the location cells, not SR-3's BitmapAnd. A failed plan pass only warns, and
    TRENDS.md doesn't show that a record has no plans. Give the statements stable names first (an SQL comment such as
    `/* search.probe */`): a statement's id changes with every edit of its text.
  - **No signed-in scenario in the PR's `perf` job** (devops): a broken k6 `setup()` shows only when someone runs one
    by hand or in the weekly run. One more smoke scenario costs about 2 runner minutes a push.
  - **`--control` with a signed-in scenario** needs a control from 62d4963 or later: the `compose.perf.yml` of an older
    one stops the sign-ins.
  - **The 5 % interpretation sample** is written before the answer goes out, and before the history and the count: one
    first page in 20 waits for it, up to 200 ms on a slow database. Write it after the response.
  - **`Search:ReadTimeoutMs` must stay under `Database:CommandTimeoutSeconds`**, and `ConnectionWaitMs` under the
    connection string's `Timeout`, or a slow search answers 500 instead of 503. Only comments say so: check it at
    startup, as `ProbeTimeoutMs` is checked against `ReadTimeoutMs`.
  - **An `Idempotency-Key` can be freed after its action committed:** if storing the answer fails or passes the 5 s
    (`IdempotencyFilter.TryStoreAsync`), the key is released and a retry runs the action again. Its one endpoint
    (`POST /v1/me/deletion-requests`) is safe by its own `ON CONFLICT`. Fix it before another endpoint uses the filter.
  - **The document id prefixes** (`...-9000`, `...-9100`) are spelled out in `perf/lib/stack.sh`, both load files and
    `perf/lib/relevance.mjs`: pass them with `psql -v`.
  - **The worker during runs (ST-051 design §18, 2026-12-17):** the worker now writes BRANCH documents, and a
    rebuild, a category reindex or an event waiting in the outbox would rewrite seeded documents from their thinner
    provider rows mid-run. Just before recording, `perf/run.sh` and `perf/relevance/run.sh` count the
    `search.search_index_state` rows in the seed's id range (`refuse_reindexed_seed`, `perf/lib/stack.sh`). A row
    means the run measured other documents, so it exits 1 and records nothing ("The indexer rewrote N seeded search
    documents…"). The scripts delete those rows on loading and on exit. If a run fails this way, let the worker
    finish its waiting jobs (`platform.jobs` on the `search-index` queue), then run again. Don't start a rebuild or
    a category change during a run.
  - **`perf/record.mjs` doesn't round the median it compares with** (review of 048eb21, 2026-12-12): a TRENDS row can
    say "median 212.10000000000002", and so can the record (`2026-12-11T201323Z_0e854a0.json`). Round
    `medianP95Ms` and `changePercent` to a tenth before they are written, as the other figures are; the records
    already written stay as they are.
  - **The pool's default is written twice** (review of 8eed2bf, CS-15): `ApiDatabaseLimits.DefaultMaxPoolSize` and
    `Database:MaxPoolSize` in `appsettings.json`. Change both, or keep one, or add a test that they agree. If the
    signed-in writes lost past the limit (5.5 % at 75 req/s with 10 connections) come to matter for product metrics,
    raise it with the product owner once there is real traffic.
  - **From the review of `main`'s merge into ST-035 (adfc83e, 2026-12-12):**
    - `ZeroResultLog.cs` reads `vocabularies.Latest` outside `BestEffortWriter`'s try. If it ever threw, an answered
      search would end in a 500. It can't throw today: the same singleton has just served `GetAsync`. Read it inside
      the write lambda, or catch the throw and skip the count (CS-15).
    - The 5 s `CommandTimeout` (`ApiDatabaseLimits`) holds for every API statement, admin reports such as
      `ZeroResultReport` too: they had 30 s. Time them on the 5-lakh dataset, or give them their own
      `commandTimeout`, and record it in DEC-025.
    - NIT: `CandidateFinder.cs:72` packs the lookup, the fallback and the read into one line. Name the chosen radius
      (`enoughRadiusKm`, CS-11).
    - A `pg_advisory_lock` around `ApplyPendingMigrationsAsync` would serialise two API replicas migrating at once,
      which only the `schema_migrations` key does now, after a file's DDL has run (CS-46; older than ST-034).
  - **For search-relevance, on the corpus:** units as admin-managed UNIT synonyms (now `QueryText.Units`); the intent
    confidences (`QueryInterpreter`), `PlaceFinder.MinNameLength` and `QueryScan.MinSimilarKeyLength` in config once
    tuned; places or categories tie only on exactly equal scores, so a longer name doesn't win over one scored a
    thousandth higher; a HYBRID shop that declares city-wide coverage (geo 0.8 wherever it serves) must not push nearby
    storefronts down; and the candidate cut (under ST-032 below).
- **The judgments are drafts** (`status: DRAFT`), made by the build with the distance rules in the README; launch item
  A6 needs 500 judged by a person. Edit `corpus.jsonl` by hand from now on; every edit is a new corpus version, so
  record a run on the new version before comparing.
- **First run (corpus a552be4cb7b3, 2026-12-09): 89.4 % pass, nDCG@10 0.702**, under the 90 % target. By language:
  en 91 %, kn 92.6 %, kn-Latn 84.9 %, mixed 88.4 %; electrical and hardware 78.8 %, home services 98.2 %; typo 50 %,
  sparse 77.8 %. The 23 failing queries, by cause (for search-relevance; ST-031 and ST-033 own the behaviour):
  - typos that match no title find nothing, because similarity covers titles only, not category names and aliases:
    "refrigirator repair", "led blub", "grocry store", "bakary", "eletrishiyan", "simentu" (`plumbr` passes through
    titles that contain "plumbing");
  - Kannada typed in Latin letters other than a curated alias finds nothing: "friju ripeari", "tivi ripeari", "fyaan
    angadi", "paint angadi", "neerina tank" (the ST-031 note on sound keys below);
  - every keyword must match, so a word that matches nothing empties the answer: "laptop repair maadtare", "chicken
    ಅಂಗಡಿ", "mobile screen ಬದಲಾವಣೆ", "Asian Paints ಬಣ್ಣ", "LED ಬಲ್ಬ್", "Exide ಬ್ಯಾಟರಿ";
  - Kannada suffixes: "ವೈರ್" against "ವೈರ್‌ಗಳು", "ನೀರಿನ ಟ್ಯಾಂಕ್" against "ನೀರಿನ ಟ್ಯಾಂಕ್‌ಗಳು" (it finds only tank
    cleaning), "ಹಣ್ಣಿನ ಅಂಗಡಿ" against "ಹಣ್ಣು";
  - ranking: for "grocery store" and "ದಿನಸಿ ಅಂಗಡಿ" from Hesaraghatta, offers 20 km away rank above the village store
    0.4 km away (every offer came first then; DEC-110 and DEC-117 changed that); "electrical shop" finds only shops whose
    description says "electrical shop", since "electricals" in a name doesn't match "electrical" and "shop" is
    required.
- **The vocabulary round (migration 0030, 2026-12-12): 89.5 % → 98.2 %, nDCG@10 0.703 → 0.784** (corpus 2552b1153e21,
  219 queries; no query got worse). 22 `taxonomy.search_synonyms` rows, no code: "ಅಂಗಡಿ", "angadi" and "maadtare" are
  fillers; Kannada in Latin letters ("ripeari", "friju", "tivi", "fyaan", "simentu", "neerina", "eletrishiyan"),
  English words in Kannada script ("ವೈರ್", "ಬಲ್ಬ್", "ಬ್ಯಾಟರಿ", "ಟ್ಯಾಂಕ್") and Kannada words ("ನೀರಿನ", "ಬಣ್ಣ",
  "ಬದಲಾವಣೆ", "ಹಣ್ಣಿನ") expand to the English a document holds; four misspellings ("blub", "bakary", "grocry",
  "refrigirator") to their word. By language kn-Latn and mixed went to 100 %, kn 96.3 %, en 97.1 %; typo 53.8 % to
  100 %. Read the typo figure with care: those rows are the corpus's own misspellings, so the corpus no longer
  measures typo tolerance; new typo queries the rows don't name would. The Kannada forms are drafts for the fluent
  reader (launch item A6).
  - A query of only "ಅಂಗಡಿ" or "angadi" is now empty and finds nothing, as "near me" alone does; before, it found
    the documents whose Kannada name holds "ಅಂಗಡಿ".
  - Still failing then, all ranking: "grocery store", "ದಿನಸಿ ಅಂಗಡಿ" and "electrical shop" (BUG-011 and BUG-012, since fixed: DEC-110), and
    "ಹಣ್ಣಿನ ಅಂಗಡಿ" (a supermarket ungraded above the fruit shop).
  - Recorded on 4377407 (`perf/relevance/history`). Search speed unchanged: `search` smoke p95 72.7 ms against 73.6
    ms for main (16f5b4b) in the same session, with the rows and the migration's journal row deleted for main's run
    (`--control` swaps only the code, and the rows were already in the local database).

### ST-033 suggestions, search history, zero-result report (in progress, 2026-12-08)

- `GET /v1/search/suggestions` (DEC-020: SRCH-01.2 over API-20.2) answers from one `SuggestionIndex` per taxonomy
  snapshot (built with the query vocabulary) plus the user's recent searches. A guest answer is
  `Cache-Control: public, max-age=300` with `Vary: Authorization`; a signed-in answer and every error are
  `no-store`. **Devops (ST-084):** Cloudflare ignores `Vary` other than `Accept-Encoding`, so any CDN cache rule for
  this path must bypass requests that carry `Authorization`, or a signed-in user gets the guest answer without their
  recents. A taxonomy change shows within `Taxonomy:CacheSeconds` + 300 s; 07 SR-6 says the cache is cleared on
  `TaxonomyChanged`, and the owner accepted the delay (DEC-020 item 6; SR-6 wording on ST-086).
- **The default policy now also needs a live session** (`LiveSessionRequirement`, ST-033): every gated request
  reads the session (one more query, besides the consent query), so a logged-out or deleted account's access token
  gets 401 `unauthenticated` at once instead of passing the gate for up to 15 minutes. The result handler answers a
  dead session first, then missing consents (403 `consent_required`), then a missing staff role (403 `forbidden`).
  Account-management endpoints (`AllowBeforeConsents`) still check the session themselves. The session and consent
  checks are two handlers with a pooled connection each, so two round trips per gated request; they stay separate
  (each requirement is reused on its own) unless the perf runs show the second one matters (architect, ST-033).
- Search and suggestions are open to guests, so the gate never runs for them. Anything they offer only to signed-in
  users (recording history, recent-search suggestions) asks `SignedInUsers.ConsentedIdOfAsync`, which runs the
  default policy (session and consent queries) with a token the caller can bound (`CancellableAuthorization`). A
  signed-in caller without the consents is served as a guest, but never with a cached guest answer. Recording checks
  only on a first page with typed text; suggestions check per keystroke and, if the check fails, log it and answer
  without recents. Suggestions skip the check for text too short to suggest anything, and bound the check, then the
  recents read, by `Search:Suggestions:RecentsTimeoutMs` (50 ms each; NFR-13). A timeout is logged at Warning
  without the exception (expected when the database is slow, so no stack trace), any other failure at Warning with
  it. **Devops:** a slow database therefore logs a Warning on every signed-in keystroke; an alert on the Warning rate
  should expect it. The architect asked for a metric counting these timeouts (ARC-06): the backend has no metrics
  yet, so it comes with ST-082's OTel wiring (a `search.best_effort_skipped{work}` counter for recents, history,
  zero-result counts and interpretation samples); until then the perf gate counts the log lines (below; not those of the
  samples). Known quirk: the search depth cap (`SearchQuery.IsSignedIn`, SRCH-X4) counts any authenticated caller, so a
  signed-in user without consents still pages to 1,000 results.
- Recording a search (`SearchHistoryStore.RememberAsync`) takes the user's advisory lock for its transaction, so
  two replicas recording for one user take turns (the trim never deletes an entry just searched again, and two
  trims can't deadlock). Clearing the history and the account-deletion purge take the same lock. The hourly purge
  (`SearchHistoryCleanup`) takes no lock and deletes with `FOR UPDATE SKIP LOCKED`, so it never waits on (or
  deadlocks with) any of them; skipped rows go with that delete or the next hour.
- **What an answered search writes is best effort** (`BestEffortWriter`, DEC-025 item 2): the history, the zero-result
  count and the 5 % interpretation sample. Each waits at most `Search:RecordTimeoutMs` (100 ms) for a connection and may
  then take as long again, for the history with its session and consent checks. One that fails or takes longer is logged
  and the search answers. The history and the count run together, so a search waits for the slower one; a sample (5 % of
  first pages) is written before them, so such a page can wait for both. A write uses only the connection it is given:
  if it held one and waited for a second, enough such searches would hold the whole pool while they all wait (CS-45). So
  the two checks and the history's insert share one (`CancellableAuthorization.Connection`,
  `ISearchHistory.RememberAsync`), and the count reads `QueryVocabularyCache.Latest`, which never loads the taxonomy.
- EVT-04 (`SearchHistoryPurge`) deletes the user's history and sets `is_recording_enabled = false` for good, so a
  search still recording under a token that outlives the request isn't kept. If an account deletion can ever be
  withdrawn, the user must turn recording back on (or the withdrawal must). The history keeps the
  query as typed (spaces collapsed), which may hold whatever the user typed; only they can read it, and they can
  clear it.
- Zero-result counts (`search.zero_result_searches`, migrations 0023 and 0024; DEC-020 part 4 and item 7): a typed
  first page that found nothing adds one to (Indian day, normalised query, locality, filters). Runs of 7 or more
  digits become `#`, and a search whose text holds an email address is not counted at all (security review).
  `filters` holds the names of what narrowed the search (`ZeroResultLog.NarrowingFilters`: RADIUS, NO_AUTO_EXPAND,
  CATEGORY, RESULT_KINDS, PRICE_TYPES, MIN_PRICE, MAX_PRICE, MIN_RATING, IN_STOCK, VERIFIED), never their values;
  `{}` for none. The owner chose this on 2026-12-09 over skipping narrowed searches (the first build): "verified
  plumbers" or "something cheaper" nobody offers guides which providers to recruit or verify. The names are written
  in that list's fixed order, so one set of filters makes one row; the key is (day, query, locality, filters). A sort
  narrows nothing. A new filter (as OPEN_NOW and LIVE_STATUS, ST-040: 0034 and 0035) needs a name in `NarrowingFilters` **and** in
  0024's CHECK (a new migration): a unit test fails when a `SearchFilters` property has none, and
  `Every_filter_name_the_log_can_write_is_allowed_by_the_table` fails when the CHECK refuses one of
  `ZeroResultLog.FilterNames`. Widen the CHECK in two migration files, because `SqlMigrator` runs each file in one
  transaction and `ADD CONSTRAINT` holds a lock that blocks reads and writes until commit: file N adds the wider
  CHECK `NOT VALID`; file N+1 runs `VALIDATE CONSTRAINT` on it (a weaker lock that lets reads and writes go on), then
  drops the old CHECK. Both start with a short `SET LOCAL lock_timeout`, so a long report query can't queue every
  count behind the `ALTER`, and both deploy before the code that writes the new name (architect, ST-033). If the
  lock timeout fires, that file's transaction rolls back and `platform.schema_migrations` doesn't record it, so
  running the deploy again is safe: a timed-out file isn't a broken migration. Rows are
  finer now (query, locality, filters, day), so a rare row is likelier to be one person's search; the security
  re-check stays LOW (DEC-020 item 7) and the owner is asked to re-confirm "no k-anonymity floor" (backlog, ST-033
  row). The locality is the query's place, else the chosen
  `localityId`, else the nearest gazetteer centroid within `Search:ZeroResults:MaxLocalityDistanceKm` (5 km), else
  none (one row, `NULLS NOT DISTINCT`). No user, session, device or coordinates.
  `GET /v1/admin/search/zero-results?from&to&localityId&filtered&limit&lang` (moderator or platform admin; not in
  03 §4.15 yet, ST-086) sums them per query, locality and filters: 7 days and 50 rows unless asked, at most 90 days
  and 200 rows; `filtered=true` shows only searches with filters, `false` only those without. The worker deletes
  rows older than `Search:Retention:ZeroResultDays` (90) Indian days. A query longer than the column's 200
  characters (normalising can lengthen one) is cut between whole characters.
- **0023 was edited after commit e69f1ce** (still unmerged): the extra `ix_zero_result_day` index is gone, because the
  unique key's btree already starts with `day`. A local database that ran the first version keeps the extra index;
  it is harmless, or recreate the database (section 2).
- Open question from the architect review: the nearest-locality pick scans every centroid (1,632 today) per
  zero-result search: fine for Bengaluru, index it before ADR-14's multi-city stages.
- **Security-privacy review (2026-12-08, APPROVE WITH CHANGES):** emails are no longer counted (fixed). Accepted as
  LOW: a name or street typed into a search that found nothing is kept (no link to anyone, staff only, 90 days; no
  k-anonymity floor, as single searches are the signal: add one if the report ever goes beyond moderators); after
  the EVT-04 purge the user's `search_history_settings` row stays (user id and `false` only), so it belongs on the
  DB-01.4 list of retained records (ST-086); a settings `PUT` in the seconds between the deletion request and its
  processing could re-enable recording, but the live-session gate shuts the token once processing deletes the
  sessions, and any row it kept is purged at 90 days and points at the anonymised user. Still open, before launch:
  staff grants without an audit row and OTP-only staff sign-in (ST-052),
  and the CDN rule for suggestions (ST-084, above). Architect follow-ups for the same reviewers: the revocations
  made by an account deletion belong in ST-082's ACCOUNT_ANONYMISED audit event (ARC-05); the revoked, pseudonymous
  `role_assignments` rows go on the DB-01.4 retained-records list (ST-086); before ST-050 adds OWNER roles, decide
  what deleting a business's only owner does (block the deletion, or transfer ownership; ID-05.2).
- **Staff roles (DEC-020 part 5)**: `identity.role_assignments` (migration 0022, the 03 §3.1 DDL). Admin endpoints
  use the `StaffAccess.ModeratorOrPlatformAdmin` policy (gate + an ACTIVE MODERATOR or PLATFORM_ADMIN row, read on
  every request, so a revoke works at once); `GET /v1/me` and sign-in list the user's ACTIVE roles, and
  `hasProviderAccess` is true for OWNER, BRANCH_MANAGER or CATALOG_EDITOR. Until invitations (ST-102) and the staff
  screens (ST-081), ops grant and revoke staff roles with the worker command (ST-052 slice 2b), which writes
  `ROLE_GRANTED` or `ROLE_REVOKED` (SYSTEM actor, the reason code) in the same transaction. Don't use SQL for
  this any more: it writes no audit row.

  ```sh
  dotnet ItsNearby.Worker.dll staff-role grant  <userId> MODERATOR      NEW_MODERATOR
  dotnet ItsNearby.Worker.dll staff-role revoke <userId> MODERATOR      LEFT_TEAM
  dotnet ItsNearby.Worker.dll staff-role revoke <userId> PLATFORM_ADMIN LEFT_TEAM --force   # the last admin
  ```

  Only an ACTIVE account is given a role. Revoking the last Platform Admin needs `--force`, and `--force` is
  refused anywhere else (exit 2), so the audit's `forced` is only true when it overrode something. Then run
  `staff-factor issue` for a new staff member (below). A new command of the worker is one line in `OpsCommand`,
  which finds it by its first word and registers what it needs (ST-083, 2027-01-01).

  Deleting an account revokes its ACTIVE assignments (`revoke_reason` `ACCOUNT_DELETED`) in the anonymisation
  transaction.
- **Staff second factor (ST-091, DEC-040)**: staff sign in with OTP and then a TOTP code. Every `/v1/admin`
  endpoint also needs `StaffFactorRequirement`: this session verified in the last 12 h, used in the last 30 min,
  and an ACTIVE row in `identity.staff_factors` (migration 0043). Only the three `/v1/admin/auth/totp` endpoints
  use the narrower `staff-factor-enrolment` policy, and `ConsentGateTests` checks that nothing else does. A refresh
  carries `staff_verified_at` to the rotated session; a new sign-in starts without it. After granting a role, ops
  run the worker command, which prints a one-time enrolment code (24 h) to hand over in person or by phone, never
  in the same channel as the sign-in OTP:

  ```sh
  dotnet ItsNearby.Worker.dll staff-factor issue  <userId> NEW_STAFF        # a code to enrol with
  dotnet ItsNearby.Worker.dll staff-factor reset  <userId> LOST_DEVICE      # revoke the factor, and a new code
  dotnet ItsNearby.Worker.dll staff-factor revoke <userId> LEFT_TEAM        # staff access ends at once
  ```

  Each runs in one transaction with its audit row (SYSTEM actor, the reason code). A second admin checks the
  person before a reset (DEC-040: there are no recovery codes). Revoking the last Platform Admin's factor needs
  `--force`, which is recorded in the audit diff. Revoke and reset also clear the verification on all the user's
  sessions, and a session counts as verified only after the ACTIVE factor's `confirmed_at`. The `staff-factor`
  command needs `Security__OtpPepper` (it hashes enrolment codes), so run it with the API's secrets; the worker
  registers it only for that command, so a worker that only runs jobs needs no pepper. Every start of the worker, a
  command's too, needs `Security__FieldEncryption__*` (ST-115). The hourly identity purge deletes used and
  expired codes. Every command takes the user's row lock first (`FOR NO KEY UPDATE`), then factor rows, then sessions and code rows;
  keep that order in any new staff-factor path. A staff member has at most one open enrolment code (`ux_staff_enrolment_codes_open`,
  migration 0045), and enrolments take turns on that code's row, so the factor's unique index never refuses one
  (`StaffFactorRaceTests`). The user lock is `FOR NO KEY UPDATE`, not `FOR UPDATE`: the stronger one blocks the
  foreign-key check of an enrolment's factor insert and deadlocks with it. The race tests' `WaitUntilBlockedAsync`
  counts every session of the test database waiting on a lock, which holds only while `PostgresCollection` runs
  its tests one at a time; keep that, or filter by the calls' own connections. Unfixed review finding (architect NIT, e12861a, optional): filter it by
  the calls' own backend PIDs so it no longer depends on that. Tests that only need a staff caller use
  `StaffFactorSteps.VerifiedAsync`; `StaffFactorTests` enrol for real.
  On the web, `/admin/authenticator?returnTo=/admin/...` asks for the code, or runs the set-up (set-up code, an
  SMS step-up, the QR code drawn as SVG by `qrcode-generator` so the key never leaves the page, the first code).
  An admin page that gets `staff_factor_required` links there (`authenticatorHref`); `safeAdminReturn` only returns
  to `/admin` paths. The SMS field alone uses `autocomplete="one-time-code"`: on the authenticator field a phone
  would offer the SMS code, a wrong code that counts towards the lock.
- Dapper gotchas met here: it has no mapping for `DateOnly` parameters (add them with
  `DynamicParameters.Add(name, value, DbType.Date)`; Npgsql reads `date` back as `DateOnly`), and it can't build a
  positional record from a `text[]` column (the field type is `Array`): read into a class with init properties.
- Integration tests that sign in several users from one `AuthTestHost` need `RateLimiting:Guest:BurstRequests`
  raised (the sign-in calls are guest requests); `StaffAccessTests` and `ZeroResultSearchTests` set 500.
- The 90-day purges (`SearchHistoryCleanup`, `SearchRetentionCleanup`) are one unlimited `DELETE` in the job's
  transaction; split them into batches when volume grows.
- **Web (SCR-MC-03/04):** `SearchBox` (home and results page) is an ARIA combobox: suggestions 250 ms after typing
  pauses, grouped Recent searches / Categories / Products (the API's `BRAND`) / Places, "Did you mean" first, arrow
  keys in the order shown. It calls `restoreSession()` itself (the results page has no header). A guest's searches
  stay in `localStorage` `itsnearby.recentSearches` (version 1, newest 20) and their matching ones are merged into
  the suggestions; a signed-in user's come from the API. Merging a guest's into the account on sign-in is ST-072.
  `/admin/zero-results` is the report page, English-only like the rest of the console (ST-053). The input's role
  is `combobox`, so e2e specs find it with `getByRole("combobox", { name: "Search a product, service or shop" })`;
  the first push of PR #31 still looked for a `textbox` and failed CI's e2e step. Run `pnpm e2e` the way the "Web
  end-to-end tests" notes above say before pushing a change to shared web components.
- **Android (SCR-MC-03/04):** the home's search box is read-only and opens `SearchScreen` (suggestions 250 ms after
  typing pauses, the same groups and "Did you mean"; leaving or typing past cancels the ask). A guest's searches stay
  in secure storage `itsnearby.recentSearches` (the web's JSON, version 1, newest 20); the home lists the newest 5
  under the location chip. `SessionNotifier.readSignedIn` / `sendSignedIn` are the public signed-in calls (history
  GET and DELETE). Dart has no Unicode normalisation built in, so matching a guest's phone searches compares lower
  case and single spaces only (the web adds NFKC). `testContainer` now overrides the recent-search store too; a test
  that builds its own container must do the same, or the real Keystore plugin is called. `SessionNotifier` sets a
  new `SignedInSession` on every token refresh (the class has no `==`), so anything that reads the server for the
  signed-in user must watch `sessionProvider.select(...)` on who is signed in, not the session itself: watching it
  re-reads on every refresh, and a request that refreshes its own token then loops (the recents and suggestions
  tests with a zero-lifetime token catch it). The home's read-only box is a button to screen readers
  (`Semantics(button: true, excludeSemantics: true)`): nothing is typed there.
- **Perf:** the signed-in scenarios sign in one user per virtual user (the profile's most: 5 smoke, 100 baseline)
  with test-range phones `+9199999xxxxx`; one shared user would queue every history write on one lock. Signing in
  100 users sends and verifies 100 codes from one IP, so `compose.perf.yml` raises the OTP limits (sends per phone and
  IP, verifications per IP) and the k6 `setupTimeout` is 5 minutes (`signInSetupTimeout`). The first signed-in
  baselines (458dae1) stopped at the verification limit and were recorded with the sign-ins' p95; `record.mjs` now
  refuses a run in which no iteration finished. Tokens are not refreshed during a run, so `compose.perf.yml` makes them
  last 30 minutes (`Identity__Sessions__AccessTokenMinutes`): setup (5 min at most) plus the longest profile (baseline,
  12 min). An expired token would not fail anything: search and suggestions answer it as a guest, so the run would
  quietly measure guest requests. `signIn` in `k6/lib/session.js` therefore refuses a token with under 25 minutes left,
  which also catches an override that doesn't bind (a longer profile must raise both). API timestamps carry 0 to 7
  decimal places of a second (trailing zeros dropped), and JavaScript's `Date.parse` is only guaranteed to read exactly
  3, so `perf/lib/api-timestamp.mjs` (unit tested) pads or cuts the fraction to 3 first. `web/src/lib/auth.ts` parses
  `accessExpiresAt` as it comes: browsers read longer fractions, but that is outside the spec. `suggestions-signed-in`
  clears each user's history first and checks the seeded recents were kept, so it measures suggestions with recents,
  not without.
- **Perf skipped-work gate:** answers made fast by skipping best-effort work would pass p95 while measuring less.
  `run.sh` counts the API log lines "…suggestions answer without…", "Could not keep a search" and "Could not count a
  search" (failures and timeouts alike: the work is skipped either way; each call site says so) during `search`,
  `search-signed-in` and `suggestions-signed-in`, and the gate fails a run above `gate.json` `skippedWorkRateFail`
  (1 % of requests), as it does for probe fallbacks. The lines are Warnings, so a quieter log level for Search must
  keep Warning, or the count drops to 0. A log line's wording is therefore part of the gate: change both together.
  `run.sh` writes a unique marker line into the API log (`/proc/1/fd/1` of the container) just before the measured
  run and counts only after it, in one `awk` pass; a log that no longer holds the marker (rotated, or the container
  was recreated) fails the scenario. The first smoke run on 9f23024 met exactly that: Npgsql's command logging
  (BUG-005) filled the `local` log driver's 100 MB and the old before/after counts went down, so the gate
  refused to record `suggestions-signed-in`. Both hosts' appsettings now log Npgsql at Warning (BUG-005's fix, which
  removed the same setting from `compose.perf.yml`). On smoke runs the change showed no gain
  beyond the host's noise: on ca28793 the same binary as 9f23024 first failed the gate (search p95 299 ms, +12.6 %;
  every query kind slower, guest suggestions too) and passed on the rerun minutes later (240 ms, -9.5 %). A run
  that does show `improved` after it should name Npgsql command logging as the cause in TRENDS.md.
  On dbad05f (2026-12-09) both runs failed (+12-18 %) although no request in the mix reaches the changed code,
  and ca28793's API, run after them on the same stack, was 28-30 % slower than on 2026-12-08. The baseline is the
  median of passing runs only, so with this host's drift (about 30 % between days, about 9 % within a session,
  against a 10 % fail) it sinks toward the fastest runs. When a smoke run fails on code that can't explain it, run
  a control: `bash perf/run.sh <scenarios> --control "$(git merge-base main HEAD)"` (ST-034, DEC-022; the ref must
  be an ancestor of HEAD) measures the parent, the change, then the parent again on one stack and judges the change
  against the two control runs (`perf/README.md`). It needs `../<repo>-perf-control` free. A run killed outright
  (SIGKILL, a stopped background task) skips its clean-up: it leaves that directory, the synthetic documents and
  possibly `api` and `worker` running the control's code (a control swaps only those two since the plan pass; before
  it, `object-storage` too, and Docker recreated `infra/seaweedfs/s3.json` in the deleted worktree as an empty
  directory, so git no longer listed it). Restart the stack from this checkout (`docker compose -f
  infra/docker-compose.yml -f perf/compose.perf.yml --profile app up -d --build`) before deleting the directory; the
  next run removes the documents itself. Killed during a plan pass, it also leaves the worker stopped (the restart
  starts it) and `auto_explain` logging every statement's plan into the Postgres log, which slows every query: the
  next run switches it off before measuring, or run `ALTER SYSTEM RESET auto_explain.log_min_duration; SELECT
  pg_reload_conf();` in the compose Postgres. A control older than the branch's
  migrations runs on their schema: ca28793's zero-result count fails on 0024 (42P10). A killed run also leaves
  the lock `$TMPDIR/itsnearby-perf-run.lock` (Git Bash: `/tmp`, the Windows user temp folder; it holds the run's
  process id): remove it once no run is going. It covers one shell environment: Git Bash and WSL on one Docker
  engine don't see each other's lock, so start perf runs from one of them (a lock on the engine itself, such as a
  named container, is a possible follow-up); a run from the other one could also be measured while the plan pass
  has `auto_explain` logging on. Perf runs leave their zero-result searches (the mix's `zero` kind) in
  `search.zero_result_searches`, so the local admin zero-result report shows them. Switching between the plain dev
  stack and the perf stack recreates Postgres (its command and log options differ): the data stays in the volume,
  but the first queries after a switch run on a cold cache. `perf/test/run-sh.test.mjs` spawns `bash perf/run.sh`
  and `perf/test/log-readers.test.mjs` runs `perf/lib/log-readers.sh` in `bash`, both with `D:/...` paths, so on
  Windows run the perf tests from Git Bash (a PowerShell `bash` can be WSL's). If the change still fails only as the
  control does, the owner accepts it in the decision log (with a line `` Accepts perf slowdown: `search` ``) and the
  next run carries `--accept-regression "DEC-nnn: ..."`. Even the controls are noisy on small numbers: with the
  same API code, localities (p95 about 14 ms) came out +11.9 % against its controls, and search's probe fallbacks
  were 0.56 %, 1.02 % and 0.11 % (ST-034 harness check, 2026-12-09). Architect, ST-033 and ST-034.
  Open NITs from the architect review of a02face (ST-034): the `mark_api_log` comment could map exit codes to their
  cause (127: no `sh`; 2: can't open the output), and the counting step still prints one message for both "the
  marker is gone" (awk exits 3) and "`docker compose logs` failed": capture its exit code as the marker step does.
- **Npgsql cancellation is soft:** every time limit on a query (50 ms for a keystroke's recents, `RecordTimeoutMs`, a
  search's probe and reads, a taxonomy reload) cancels it by opening a new server connection for the cancel request,
  then waits up to the connection string's `Cancellation Timeout` (2 s by default; not set anywhere in the repo) for
  Postgres to confirm. So a stalled database can still hold a keystroke for about 2 s, and every timeout adds a
  short-lived server connection, on top of the pool's limit, on every replica. Without a confirmation in that time the
  query still ends as cancelled, but its connection is broken: the pool drops it, and the next query on the same
  `NpgsqlConnection` opens another by itself.
- **A pooled connection that has stopped answering doesn't keep to those limits** (found 2026-12-10). With a reused
  connection's first statement Npgsql sends a reset, and until that is answered it ignores a cancel. The statement then
  runs until the command timeout: 5 s in the API (`Database:CommandTimeoutSeconds`; Npgsql's own is 30 s), plus the
  `Cancellation Timeout` (`SearchOverloadTests.A_connection_that_stops_answering_costs_one_search`). When the whole
  server has stopped answering (tried with `docker pause`), the cancel request also takes the connection string's
  `Timeout` (15 s by default), and so does opening a connection, which `ConnectionWaitMs` doesn't stop then: one search
  took 20 s (503), the next ones 15 s (500). Searches worked again as soon as the server did. **Devops (ST-084):** try a
  failover on staging, and set `Timeout` and `Cancellation Timeout` by it.

### ST-032 search API (PR #30, merged 2026-12-08; in test)

- `GET /v1/search` (API-20.1, guests allowed, `Cache-Control: no-store`) runs: `SearchRequestReader` (01 §3.2
  step 1: parameters, control characters stripped, `q` at most `MaxQueryLength` 200) → `QueryInterpreter` (ST-031)
  → `SearchPlanner` (each keyword with its forms, the named categories with every category below them, the filters)
  → `CandidateFinder` (07 SR-2: the radius, and at most `RankCandidateLimit` (1,000) candidates within it) →
  `SearchRanker` (tiers, then 0.40 match + 0.20 geo + 0.15 freshness + 0.15 trust + 0.10 quality) → `SearchResults`
  (cards, the `query` block with rounded confidences, the location, the notices). Every setting is under `Search` in
  the API appsettings (provisional, A-09).
- DEC-019: a card carried only what `search_documents` holds until ST-040 slice 2, which hydrates the branch's name,
  locality, hours, open now and live status and turns on `openNow` and `liveStatus`; `savedLocationId` answers 400 until
  saved places are on the server (ST-072). No Valkey page-one cache (later, DEC-025 item 3); the unused `Search:Cache`
  settings are gone.
- `Search:StateSigningKey` (at least 32 bytes) seals cursors and `searchStateId`s for 30 minutes: AES-256-GCM, with a key
  derived from it and the purpose bound in. Encrypted since ST-119, not only signed: a cursor holds a result's exact score,
  which would tell that a listing is under serious report. `appsettings.Development.json` has a local value; outside Development the API refuses to start without
  a key or with that one (`SearchSecretsGuard`, as for the OTP pepper). **Devops:** add the key to the staging and
  production secret stores before ST-032 is deployed (ST-084). Changing the key ends every open search: clients get
  400 `invalid_cursor` and search again, and so do searches that reach replicas holding different keys during a
  rolling deploy. Follow-up (ST-084): accept the previous key for 30 minutes after a rotation.
- `/health/ready` answers 503 `{"status":"starting","preparing":["search vocabulary"]}` until the query vocabulary
  is prepared at startup (`QueryVocabularyWarmup`, retried every `WarmupRetrySeconds`), so a deploy waits for it and
  a failed preparation shows as not ready instead of as 500s. The warm-up logs each failure's cause as a warning:
  at startup it is the only log of a failed taxonomy load, and a stuck replica logs it every 5 s (ST-084 may
  quieten it). `perf/run.sh` and the local-stack smoke already wait for `"ready"`. A taxonomy that can't load
  (for example a missing platform-default `freshness_policies` row, which now fails the snapshot) keeps every new
  replica out of rotation. Follow-ups: alert when readiness stays
  `starting` for more than a few minutes (ST-084); the admin taxonomy tools must not delete the platform-default
  freshness rows (ST-081).
- **How a search finds its radius** (`CandidateFinder`, over one connection; ST-034, DEC-024 and DEC-025). A query with
  something to match, or a category browse, reads each ring up to `Search:Expansion:CellBoundMaxKm` (10 km) at once,
  through the ring's location cells (`LocationCells`), counts the relevant candidates it read, and stops at the first
  ring that is enough. The wider rings are counted together city-wide (the probe), from the relevant matches within the
  largest (as ST-032 counted every ring), and the one that is enough is read, else the last. When a ring's candidates
  were cut at `RankCandidateLimit`, relevant ones may be missing (the cut takes offers first), so the probe's SQL counts
  the ring before the search passes it. Don't give a ring count a `LIMIT`: with one the planner started from the
  location index and tested the match on every document in the ring (1.3 s for "plumber" on 40,000 documents). A query
  of only a place (`SearchPlan.IsPlaceBrowse`), where everything matches, reads its first ring at once and counts the
  others in one probe. That looks through a capped number of the nearest documents with a storefront (KNN on the point
  index) until `MinCount` pass the filters, and reads as many service areas covering the origin from its cells; only
  when that isn't enough does it read everything the filters pass in the largest ring, unordered. On 5 lakh documents
  the slowest statement without a filter takes 88-192 ms with no load (three plan passes); DEC-024 has the filters (item
  6) and the cost under load. EXPLAIN any new probe or candidate SQL on the perf data, for a keyword query, a category
  browse and a query of only a place, with and without a selective filter.
- **A search that counts for too long falls back** (07 SR-7). It may count rings until `ProbeTimeoutMs` (200) after it
  got its connection, the time its reads took included. Past that it answers with the widest ring it has read, or at
  `ProbeFallbackKm` (10 km) if that is wider, with a warning in the log. A ring being read isn't abandoned for it: the
  ring is the answer, or what the search falls back to. So only a search that needs more than 10 km falls back, or a
  query of only a place that needs more than its first ring. The wider count still grows with the matches across the
  city: when search p95 passes 400 ms, that is the ADR-05 trigger for the OpenSearch shadow. The perf gate fails a
  `search` run above 1 % fallbacks (`probeFallbackRateFail`; a `search` run without the count is refused), counted from
  the API log's "Search probe passed" (`perf/lib/log-readers.sh`; keep that text). Follow-up: count fallbacks as an OTel
  metric so production alerts on them (ST-084).
- **A search the database can't answer in time is refused** (DEC-025 item 2): 503 `dependency_unavailable` with
  `Retry-After` (`Search:BusyRetryAfterSeconds`, 5). It waits at most `ConnectionWaitMs` (1 s) for a connection. All its
  reads and counts together may then take `ReadTimeoutMs` (2 s), which must be more than `ProbeTimeoutMs`, or the API
  doesn't start. One request in every 300 s (30 s while reloads fail) also reloads the taxonomy first, for about 2 s at
  most (section 4). A connection that has stopped answering holds its search, or that reload, for about 7 s, and a
  server for up to 20 s ("A pooled connection that has stopped answering", under ST-033). A narrower ring it has already
  read is no answer: that ring wasn't enough, and a page with little on it would say that little is near. The limits are
  there for an overloaded database: without them searches queued until Npgsql's own (15 s for a connection, 30 s for a
  statement), long after their users had gone. A database that refuses the connection (down, or 53300) still answers
  500. k6 counts a refused search as an error, so an overloaded run fails on errors and p95, and can have few fallbacks.
  ST-035 and ST-036 show it as "busy, try again", never as "no results". **Measured on 2026-12-12** (5241301, 5 lakh
  documents, pools of 10, 16, 20 and 30 at 40, 50 and 75 req/s, guest and signed in; DEC-025): no search was refused,
  no statement reached its 5 s, and with a reload every 5 s none failed its 2 s (`Taxonomy:ReloadTimeoutMs`). The
  writes' 100 ms kept all but at most one a step up to 50 req/s; signed in at 75, a pool of 10 left 187 of about 3,375
  unkept (5.5 %), 16 left 23. These limits stay as they are.
- **The API's connection pool** holds at most `Database:MaxPoolSize` connections (10) for each API process
  (`ApiDatabaseLimits`, DEC-025 item 2), whatever the connection string says; everything the process does shares them,
  the readiness check too. It was 20 until the round was measured (2026-12-12): 10 answered as many searches a second as
  16, 20 and 30, with the lowest p95 at 75 req/s (198 ms, against 248-383), and leaves more of a managed plan's
  connections free (DEC-025). Measure again before raising it. Postgres refuses connections past `max_connections` (100
  locally), which all API servers and the worker share, and with many more statements running than it has cores, each
  takes longer and none finish sooner. Past the limit a request waits its turn, first come first served. A search gives
  up after `ConnectionWaitMs`, so other requests queue behind waiting searches for at most that long, then get the next
  free connection. A request must never hold one connection while it waits for another (CS-45): a pool full of such
  requests waits until they time out. A signed-in first page that finds nothing holds two at once, for two writes that
  don't wait for each other. Nor may it hold one during an external call (`OtpDispatch` sends the SMS after its
  transaction). A statement may take `Database:CommandTimeoutSeconds` (5 s), then it is stopped and the request answers
  500. Npgsql counts that time for each read from the server, so a statement that keeps sending rows may take longer. A
  migration file has no time limit, but waits at most 30 s for a lock (`SqlMigrator.LockWait`; its own `SET LOCAL
  lock_timeout` changes that), then fails, and the next run applies it: locally the API stops and compose starts it
  again, and in production the deploy's migration step has to run again (ST-084). While a file waits, the table's
  queries wait behind it until they pass their own limit. As many slow ones as the pool has connections stop the process
  for that long, so a query that can get heavy needs a shorter limit (`TimeLimit`), as search, suggestions' recents and
  the taxonomy reload have (security review ST-034, S-3). The worker keeps Npgsql's default (100): `JobRunner` holds a
  connection for as long as a handler runs, and the handler opens others, so a limit could leave every job waiting for
  one. With today's queues it uses at most 12 (5 job slots with two each, the dispatcher and the scheduler). **Devops
  (ST-084):** the managed plan's connections must be at least API servers × `MaxPoolSize` (with one server more during a
  rolling deploy) + 12 for each worker + some for cancel requests and people's own sessions. The readiness check waits
  in the same queue, up to about 5 s at worst, and takes about 7 s over a connection that has stopped answering (then it
  answers 503). So the load balancer's probe must allow more than that, and one failed probe mustn't take a server out:
  a busy server that leaves the rotation overloads the others.
- **Location cells (migration 0025, DEC-024).** `search_documents.location_cells` is a generated column: writers never
  set it, and an update that moves a point or coverage regenerates it. Cells are geohash5 (about 4.8 km square): 'p' +
  the storefront's cell, 'co' or 'cb' (offer or branch) + each cell the service area touches. Migration 0025's functions
  name the documents' cells and `LocationCells` the cells a search sends (section 2 says why), so a change of the cell
  size or a prefix changes both. `SearchLocationCellTests.The_api_names_a_rings_cells_as_the_database_does` compares
  them through 0025's `search.ring_cells` and `search.covering_cell`, which only tests call now. The text,
  trigram and category GIN indexes include the cells as a second column, so one index scan finds a ring's matches. A
  ring's cells cover its circle's bounding box, so they are a superset: the radius check (`ST_Distance`, planar
  `ST_Covers`) still decides. Changing the cell size or the prefixes is a new migration that rewrites the table. An
  indexer rewrite stays HOT (07 SD-7) while the row's cells are stored uncompressed: storefronts and service areas up to
  about 10 km radius (measured: every one of 4,500). From about 70 cells (an area some 40 km across) Postgres compresses
  the array, so every rewrite of that row enters its cells in the three GIN indexes again (none of 500 areas of 30 km
  radius stayed HOT). Before 0025 a large coverage polygon did the same through `gx_sd_coverage`. If large service areas
  make those writes matter, write coarser cells for them or keep the array uncompressed (DEC-024 revisit). The array's
  size is bounded only by 07 SD-3 clipping coverage to the service region, and the writer trusts its input. ST-051's
  BRANCH source clips every coverage to `BLR` (slice 4b), which bounds an area's cells to the region's, about
  12 × 12. A later source must clip too.
- **Nearest-first reads (DEC-024).** The place reads order by `public_point <-> origin` alone, end at the box around
  their radius (`search.reach_box`, an index condition the point index stops at, migration 0026) and check the
  radius after their `LIMIT`. Adding a second sort key (such as `id`) or an `ST_DWithin` beside them makes Postgres
  16 read the whole radius and sort: the candidates went from 61 ms to 2.2 s on 5 lakh documents. To order by more than
  distance, read with `FETCH FIRST n ROWS WITH TIES` and sort what comes: it walks the index as `LIMIT` does and adds
  those at exactly the last one's distance, such as the other offers of one branch (BUG-089). A filter
  that passes few documents would make such a read walk every storefront in the box (4-9 s city-wide), and an index
  for the filter doesn't prevent it under a small `LIMIT`: the planner expects the few rows soon and prices the walk
  just under the index. So the probe (`PlaceProbeSql`) looks through at most `Search:Expansion:NearestLookLimit`
  documents and then reads everything the filters pass, unordered. The candidates' larger `LIMIT` makes the planner
  take the filter's index (rating, verified and price type in 0026, the price range in 0025). A filter only an offer
  passes leaves branches unread (`SearchPlan.IncludesBranches`). A new search filter that can pass few documents
  needs its own index, unless freshness updates change its column (section 2, 0026): EXPLAIN a place query with it
  on the perf data. Slowest now on 5 lakh documents: `resultKinds=PROVIDER`, 199-224 ms of candidates, then
  `inStockOnly`, 134-138 ms (it has no index of its own and reads the ring's offers), which falls back to 10 km when no
  stock in the city is fresh (0.7 s in all). `verifiedOnly` falls back too (0.4 s in all) where the 2,000 nearest
  documents are offers of unverified shops, which takes two shops of 1,000; a verified provider beyond 10 km is then
  not found until the user widens the radius. Measure both under load before a client offers the filters (the web
  page doesn't, DEC-026 item 5),
  `verifiedOnly` with 2, 5 and 20 such shops, from an origin whose verified providers are all beyond 10 km, and with
  `NearestLookLimit` at 2,000 and 5,000.
- **A read of the service areas that cover a place stops when it has enough (BUG-090, `PlaceSearchSql.CoveringPart`).** It
  puts the documents in order first and checks each area in that order, from a numbered array (`unnest … WITH ORDINALITY`).
  Don't make it a plain sub-query or a common table expression: the rows stay the same, but Postgres 16 then walks an
  index by id or checks every area and sorts again. `PlaceCutTests.Areas_are_checked_only_until_the_list_is_full` fails.
- **A limit worked out inside the statement makes the planner guess (BUG-089).** With `LIMIT (SELECT …)` it expects to read a
  tenth of the rows, so it takes an index that gives the first ones soon, and a rare filter then walks most of it (13 →
  189 ms). With the parameter as the limit it can go wrong the other way, where it expects fewer rows than there are: it
  reads and sorts all of them (56 → 255 ms). `PlaceSearchSql` has one read of each kind; time both forms for yours. To
  skip a read, use a condition (`WHERE (SELECT …) > 0`): Postgres checks it once, before the read.
- **An index by kind for a filter can slow every other read with it (BUG-089).** The planner takes `location_cells &&` to be
  nearly free, so with `ix_sd_verified` it read every verified document to find those of one cell (450 ms, 27 ms without).
  The verified ones are indexed by cell (0097).
- **Time a changed share of documents only after `VACUUM (FULL, ANALYZE)`.** Updating 1.5 lakh rows in the transaction that
  measures leaves their old versions in every index, and made both sides up to ten times slower (BUG-089, 2027-01-02).
- **A kind's point index only for reads by place (DEC-024).** `gx_sd_offer_point` and `gx_sd_branch_point` keep a read
  for one kind from walking past the other: a shop's offers share its point, and a new city has many branches and few
  offers. The planner may use a partial index wherever the query implies its predicate, so a `doc_kind = 'BRANCH'` in a
  read by words or cells made it AND all 3.6 lakh entries in (12 to 140 ms). `PassesFilters` therefore says
  `doc_kind <> 'OFFER'`, and only `OfSearchedKind` and the nearest parts say `=`. The perf documents hide both shapes
  (every offer has its own point, 72 % are branches): after changing a place read, also measure with about 1,000
  offers at one shop's point, and with few offers.
- **A cancelled probe looks fast.** `auto_explain` doesn't log a statement cancelled at `Search:ProbeTimeoutMs`, and
  the search then answers quickly from the 10 km fallback. Before calling a search fast, look for "Search probe
  passed" in the API log, or measure with a long limit (`Search__ProbeTimeoutMs=60000` on the api container). The
  first search after the API starts often falls back: leave it out.
- **A contradiction isn't free.** Postgres doesn't notice that `doc_kind <> 'OFFER' AND doc_kind = 'OFFER'` can't
  hold (`constraint_exclusion` is `partition`), so it reads and tests every row. A read for one kind starts with its
  switch (`@includesOffers AND …`), which folds to false, and `PassesFilters` starts with "some kind is searched for".
- The search statements, like the reindex query below, are planned with their values only because Npgsql doesn't
  prepare them: `@isBrowse OR …`, `@ringCells IS NULL OR …`, the kind switches and the filters fold away, and
  the place reads' boxes become constants the point index can use. If auto-prepare is ever turned on, set
  `plan_cache_mode = force_custom_plan` for search (or write each case as its own statement), and EXPLAIN again.
- Service areas are checked with planar `ST_Covers` on the generalised polygon (DEC-024): about 1 µs a row against
  31 µs for geography, differing by metres along the polygon's edges. The relevance shortcut (a text match skips
  the similar-title and category scores when they can't beat it) assumes each part is at most its scale times 1:
  word similarity is, and `maxCategoryConfidence` bounds the category part; keep it so if a part gains a factor.
- Typo matching (07 SD-5) needs every typed keyword to resemble the title (one trigram condition per keyword,
  written out by `SearchSql.WithSimilarTitle`; the match scores the least word similarity × `SimilarScale`), as a
  text match needs every keyword. Resembling the whole query let "ac repair" match every "... repair" title (word
  similarity 0.7: 2,777 of 40,000 documents scored, a 270 ms probe, and laptop repair shops counted as relevant).
  A keyword matched only through another form (a synonym, the other script) and a misspelt keyword in one query
  match neither way; spelling suggestions (ST-033) and the corpus (ST-034) decide whether that needs more. The
  similar-title score compares the least similarity with `current_setting('pg_trgm.word_similarity_threshold')`
  (DEC-024), the setting `<%` itself reads, so a value set per role or per database applies to both.
- A test that searches but isn't about search's time limits starts its API with `UnhurriedSearch.Settings(...)`
  (integration tests): limits so long that a slow CI container never takes the 10 km fallback, refuses a search or skips
  what it records.
- Depth caps (SRCH-X4): a guest still gets a cursor at 200 results, and using it answers 401 `sign_in_required`
  (the client asks to sign in); signed-in users stop at 1,000 with `nextCursor` null. The cursor holds the last
  position (tier, sort value, score, distance, branch, id) and a hash of the request without `cursor`, `limit`,
  `lang` or sign-in. Each page ranks the documents again, so a document whose freshness or rating changes between
  two pages can move across the cursor: shown twice or skipped. Card freshness is also judged at the first page's
  `rankedAt` while the SQL filters use the current time. Acceptable for now; the page-one cache should look at both.
- **When the page-one cache (07 SQ-6) is built** (later, DEC-025 item 3; found while planning it, 2026-12-10):
  `nextCursor` holds a hash of the request's exact coordinates and text, so a cached page needs a cursor signed for each
  caller, or page two answers 400 `invalid_cursor`. Search from the centre of the caller's geohash-7 cell, on every page
  and with or without the cache (at most about 106 m off). Otherwise the first caller's distances and order go to the
  next one (up to 213 m off, past SQ-6's 150 m), and page two, ranked from the caller's own point, can repeat or skip
  results. Keep the query text and the origin out of the entry (07 §5) and rebuild `query`, `location` and the notices
  for each caller. Don't keep a page that fell back to 10 km for the full 60 s. Measure it with origins spread over the
  city: the perf mix has 90 pairs of query and origin and would be about 97 % hits.
- `inStockOnly` keeps exactly the offers whose card says `availabilityConfirmed`: MANAGED, IN_STOCK or LOW_STOCK,
  and confirmed within the shortest stock window of their categories (the default window when the offer has no
  category). An UNMANAGED offer never passes (01 §4, 01 §3.8).
- The 1,000-candidate cut orders the way the relevance sort ranks: by place (DEC-117, `ResultPlaces`), then
  the match score, then distance with a service area covering the origin counting as 0 km. The place is written twice,
  in C# (`ResultPlaces.PlaceOf`) and in SQL (`SearchSql.Place`): change both, and
  `The_cut_and_the_ranking_give_every_document_the_same_place` compares them. A change of what a place means also needs a
  new cursor version (`SearchTokens`), or a page two asked for across the release repeats or skips results. The DISTANCE and
  PRICE_LOW sorts use the same cut, so in a dense area with more than 1,000 matches the nearest or cheapest can be
  cut before ranking (ST-034 makes the cut follow the sort). A HYBRID branch whose coverage includes the origin takes
  the larger of its storefront geo and its coverage geo. Both depart from the 07 text (§3.3, §4.5, SR-2 step 3);
  they are architect calls from the ST-032 review that search-relevance confirms on the corpus (ST-034) before
  ST-086 rewords 07.
- **A sub-query in a `CROSS JOIN LATERAL (SELECT (SELECT …) AS words)` is copied to every mention of `words`,** and each copy
  is planned. In `SearchSql.Relevance` that was 12 copies of the keywords' sub-query a read (`EXPLAIN` numbers them as
  InitPlans); `OFFSET 0` keeps the lateral whole, so it is worked out once (ST-060 design §23.18, 2026-12-31). The cost is
  in the planning, so it shows on searches that find little (`search-models`), not on the broad ones.
- To compare versions of one statement on a laptop whose speed changes, give `pgbench` a file for each (`-f a.sql -f b.sql`,
  one client): it picks one at random for each transaction, so all see the same laptop. One version after another gave
  22 ms and 66 ms for the same statement (ST-060, 2026-12-31).
- For a keyword query or a category browse, a search does both things 07 SR-2 rejects. Past 10 km it is "one 50 km
  query with ring bucketing": the probe matches everything within 50 km once and counts the rings from that set, so
  SR-2's "each ring count stops after 10 rows" holds only for a query of only a place. Measured on 40,000 documents, the
  per-ring `LIMIT` form took 1.3 s ("plumber") and 240 ms (the largest category tree), the one-pass form 10–70 ms. Up
  to 10 km it is "the full search at each radius in turn", for at most two rings, because a count would read the same
  matches (DEC-025). The first is an architect call for R0 (review of a93b39f), with search-relevance and devops
  informed through this note and the backlog, the second the owner's; ST-086 rewords SR-2, its "Rejected" line and
  SR-7. Revisit when search p95 passes 400 ms, or when the ST-034
  EXPLAIN on 5 lakh offers shows the probe over 200 ms for a broad word or the largest category tree: either means
  starting the OpenSearch shadow (ADR-05). **Fired 2026-12-09** (ST-034 section below).
- When the query only offers a place ("plumber near whitfield", SRCH-03.2), its words stay keywords but the marker
  ("near", "in", "alli", "hatra") is dropped, so it never becomes a required word.
- Sampling: `InterpretationSampleRate` (0.05) of first pages with a `q` write a row to `search.query_interpretations`
  (no user, session or origin), awaited before the response, best effort (a failure is logged, the search answers).
  So 5 % of first pages pay one more insert. The worker's hourly `search.retention-cleanup` deletes rows older than
  `Search:Retention:QueryInterpretationDays` (30) in one statement (about 54,000 rows an hour at 300 QPS); batch it
  when volume grows, as the platform purge does.
- **Signed off in ST-085** (`Docs/security/reviews/ST-085.md`): what a sampled search keeps, `searchStateId`, a signed-out token and deep
  paging. Two rules stay: clients keep `searchStateId` out of links and analytics, and "signed in" in search is any valid token, so it may
  decide how far one can page and nothing more. What needs a live session asks `ContactViewers` or the policy.
- **Which request limit counts a call is `RequestLimits`' to say** (BUG-030, DEC-087): the person on `/v1/provider`, `/v1/admin`,
  `/v1/me` and `/v1/media`, else the address. A new read under those four fails `ApiTests/RequestLimitTests` until it is on its
  list: keep anything with another person's phone off them. A test host that lifts `RateLimiting:Guest` for one person's many
  calls lifts `RateLimiting:SignedIn` too. The changes' limit is `RateLimits:WritesPerUserPerMinute` (was `ProviderWrites…`).
- ADR-05: `ISearchService` is bound straight to the Postgres implementation. Wire the `search.engine` flag
  (postgres, shadow, opensearch) before an OpenSearch provider arrives.
- Migration 0019 adds the `search.tsquery_any` / `search.tsquery_all` aggregates (each keyword's forms OR-ed, the
  keywords AND-ed) and `search.query_interpretations`.
- Migration 0020 (ADR-16) turns JIT off as the database default: PostGIS's function costs pushed search statements
  over `jit_above_cost`, and a 43 ms query took 1.7 s, nearly all of it compiling (place-only searches took about
  2 s). It applies to sessions opened after the migration: the API's migrator closes its pooled connections after
  migrating, but a worker started before the API migrated keeps JIT on until it restarts. Compare perf numbers
  only with runs after 0020. **Devops (ST-084):** deploys apply migrations before starting the new API and worker
  replicas; the production migration role must be allowed to `ALTER DATABASE`, and if it isn't, set `jit = off`
  in the managed database's configuration first (0020 then changes nothing; it skips only a `configuration file`
  value, not one from the role or client); a restore without `--create` loses the setting, so check `SHOW jit`.
  EXPLAIN with JIT off too (`SET jit = off` in a psql session opened before the migration).
- `SearchQuery` and `SearchFilters` are records with list properties, which compare by reference: tests compare
  them as JSON (`SearchTestKit.Json`).
- Doc conflicts, noted on ST-086: a manual `radiusKm` may be 1, 2, 5, 10, 20 or 50 (01 §3.3, which the build
  follows) where 03 API-20.1 lists 5|10|20|50; `q` up to 200 characters with `validation_failed` (03, 07, built)
  versus 120 with `QUERY_TOO_LONG` (01 §3.2); the response adds to 03 §4.7 `intent`, `intentConfidence`,
  `interpretedBrand`, a `didYouMean` object (`kind`, `id`, `name`, `confidence`), `notices` and
  `location.radiusMode`; the card is one flat type with `categories`.
- `SharedKernel.SearchRadius.LadderKm` repeats `Search:Expansion:RadiiKm` and only its own test reads it. Remove it
  together with the CS-12 example in `Skill/developer/references/coding-standards.md` that cites it.
- Perf: the `search` scenario runs over 40,000 synthetic documents (`perf/data/search-documents.sql`) that
  `run.sh` loads for every run and deletes on exit. Their count started a new baseline series in every scenario.
  The file repeats `SearchDocumentWriter`'s document shape and can drift from it; retire it once ST-051 and ST-060
  write real documents (or ST-034's perf dataset replaces it).

### ST-031 query understanding (PR #29, merged 2026-12-08; in test)

- Preparing the vocabulary is slow: on the seed (375 categories, 1,632 localities, 4,728 terms) about 300 ms and
  24 MB (Release, Windows), and one query takes about 4.6 ms. ST-032 prepares it at startup; after that a new
  snapshot is prepared in the background and queries keep the previous vocabulary until it is ready. Taxonomy builds
  a new snapshot every `Taxonomy:CacheSeconds` (300 s) even when nothing changed, so each API replica re-prepares
  every 5 minutes (about 0.1 % of a core, plus the garbage), and replicas can disagree for up to that long after an
  admin change. A failed reload is logged and not retried until the next one. Follow-up (ST-034): measure
  interpretation and a reload under load, and skip re-preparing when the taxonomy didn't change.
- A word in another script (Devanagari, Tamil) is `TokenScript.Other`: kept as a keyword, never matched, and the
  detected locale is null unless the query also has Latin or Kannada letters.
- Not built, by decision: step 7's spelling suggestions when results are few (ST-033); brands and models from the
  catalog and the item component of SRCH-03.3 (ST-060; only BRAND synonyms today).
- Settings in `Search:Query` (API appsettings, provisional, A-09): `MinConfidence` 0.7 (01 SRCH-03.2, 03; 02
  §SRCH-03.2 says 0.6: ST-086 note), `MinSuggestionConfidence` 0.4, `MinSimilarity` 0.5, and the scores: exact 1,
  same sound key 0.9, similar keys similarity × 0.85; a place × 0.8 with no marker ("near", "in", "at", "around",
  "alli", "hatra", "ಹತ್ತಿರ", a Kannada locative suffix), × 0.5 when its words also name a category, × 0.9 when
  several localities share the name. So a misspelt place with no marker is at most offered, never applied.
  `MaxWords` (20, DEC-097): the words after it aren't read at all, also a place. Understanding costs about 2 ms of
  processor time a word (400 runs of words against the whole vocabulary for 100 words), outside `Search:ReadTimeoutMs`.
  search-relevance tunes these against the corpus (ST-034).
- The query normaliser (`QueryText.Normalize`) does more than `search.normalize_search_text` (0017): it drops
  punctuation (keeping `- . /` inside words with a digit: "hs-1200", "1.5"; "self-drive" is "self drive"), accents,
  symbols and emoji, and joins a number to its unit ("1200 mm" is "1200mm"; ST-032 also searches the split form).
  to_tsvector's parser splits words its own way: check "hs-1200", "1.5ton" and Kannada keywords against indexed
  titles in the relevance corpus (ST-034).
- The indexer writes `search_text_translit`: the Kannada title in Latin letters (`KannadaTransliterator`), also in
  the A-weight text and `trigram_text`, so "phyaan" typed in Latin finds "ಫ್ಯಾನ್". Other spellings ("fyaan") don't:
  queries meet vocabulary through `SoundKey`, but documents don't store it. search-relevance decides with the corpus
  whether `search_text_translit` should also hold the sound-key form (ST-034).
- Weak spots for search-relevance (ST-034), seen on the seed: a generic word close to a longer category name is
  offered ("bike repair" → "Did you mean AC repair?", because "repair" and "ac repair" share 70 % of their
  trigrams); a query word inside a longer name matches by similarity only ("mixer grinder repair" for "Mixer,
  grinder & wet grinder repair" scores 0.71); English plurals by rule only; a Kannada word with no alias ("ಫ್ಯಾನ್"
  for Fans) finds nothing. Fix vocabulary gaps with aliases (data, CURATED), not code.
- Migration 0018 adds what 01 §3.2's examples name and the seed lacked: the `pakka` filler (step 5a) and the
  `ನಲ್ಲಿ` / `nalli` aliases for Plumbing (step 6).
- The place finder runs before anything else takes words, so markers around a name are always free.
- `QueryInterpreterSeedTests` (integration) checks that about 20 common queries name no place in the 1,600-locality
  gazetteer: add a query there when a new gazetteer import or alias could turn an ordinary word into a place.

### ST-030 search documents and indexing (PR #28, merged 2026-12-08; in test)

- Not built yet, by decision: `SearchIndexUpdated` (EVT-29: its only consumer is ops metrics, and there is no
  metrics pipeline yet), indexing metrics and index-lag alerts (05 §7, with observability), a rebuild endpoint
  (admin, later).
- `SearchIndexJobsTests.A_rebuild_rewrites_every_document_of_a_kind_and_deletes_those_its_source_lacks` empties
  the search tables first: no test may rely on search documents another test wrote. The search tests share
  `SearchIndexingTestBase` and the in-memory `TestDocumentSource`.
- The category reindex query (`category_ids && @categoryIds AND id > @afterId ORDER BY id LIMIT 200`) on 5 lakh
  documents (ST-034, 2026-12-09, before migration 0025 added `location_cells` to that index as a second column): one
  category (1,389 documents) reads `ix_sd_categories` and sorts, 4–6 ms for
  the first batch and 15 ms for a late one; a tree of 30 categories (41,670 documents, about 210 batches) walks the
  primary key and filters, 32–45 ms a batch. Those are custom plans, which Postgres makes at every run because
  Npgsql sends unprepared statements (no `Max Auto Prepare` in any connection string). A generic plan, which a
  prepared statement can get after five runs, ANDs the categories bitmap with a primary-key bitmap of every row
  when `@afterId` is the zero uuid: the first batch takes 139 ms for one category and 336 ms for the tree (later
  batches 17–58 ms). If auto-prepare is ever turned on, leave the `id >` condition out of the first batch or set
  `plan_cache_mode = force_custom_plan` for the job. Measured with `EXPLAIN (ANALYZE, BUFFERS)` under each
  `plan_cache_mode`, from a one-off script that took the run lock and loaded the perf dataset (not committed).
- `TaxonomyChangedPayload` is defined in Taxonomy's contracts, but nothing publishes `TaxonomyChanged` until the
  admin taxonomy console (API-90.10).

### ST-024 location chip and picker (PR #27, merged 2026-12-07; in test)

- Web storage: `localStorage` `itsnearby.location` (`{version: 1, lastUsed, savedPlaces}`; anything else is dropped
  and rewritten at the next choice) and `sessionStorage` `itsnearby.location.chosenAt` (this visit's choice, per
  tab). A version 2 must read version 1 or the visitor loses their saved places; and before any version 2, make
  this build leave a newer version alone (today it reads it as empty and the next choice writes version 1 over it,
  wiping the places; architect, review 3). Blocked storage logs a warning
  and the choice lasts only while the page is open. Saved places use the API-30.1 names (`label`, `customName`,
  `localityName`) so ST-072 can send them to `POST /v1/me/sync` as they are.
- Every change re-reads storage first, and the first chip on a page reads it again: a tab that was on a page
  without the chip must not write its old list of saved places over another tab's (architect, ST-024 review 1).
  Saving a place checks the name and the limit against storage too, not against the list on screen (review 2);
  a refused save shows the list it just read, so the place another tab saved explains the refusal (review 3).
  Two tabs saving in the same instant can still lose one write: `localStorage` has no lock and the race window is
  one synchronous read and write (CS-46, accepted for guest data).
- Reading storage drops only what can't be used (an Other place with an empty name, or a chosen Bengaluru
  centre kept by a build before DEC-016). The limits, 10 places (provisional) and 40 characters (DEC-015), are
  checked when saving, not when reading, so a build with other limits sharing the storage (another tab, a
  rollback, an Android update) never deletes the places the other allowed (review 3).
- A fix whose reverse geocoding failed is kept with `isInServiceRegion: null`: no outside notice, and it can't be
  saved (LOC-02.1 keeps saved places near Bengaluru).
- A fix outside Bengaluru is kept with `nearestServedArea` (ST-119 slice 5), named in the language it was taken in, as a
  locality chosen by name is. It may be missing: from the API of the release before, and from what an older page kept.
- Both clients check the shape of every location answer (localities, reverse geocode, approximate area) and
  treat an odd one as a failure (CS-17). On Android a body that isn't a JSON object fails inside Dio's typed
  `get<Map<String, dynamic>>` as a `DioException`, which isn't reported (the API has its own telemetry); only an
  object of the wrong shape is. To report those too, use `get<Object?>` and match `Map<String, dynamic>` in all
  three calls together (architect, 9bc17db review, optional).
- Each location request has a 10 s limit as well as the caller's abort; the approximate-area request is aborted
  when the chip unmounts (React StrictMode sends it twice in development otherwise).
- The approximate area (LOC-01.7) is asked from the browser on every page view, and by the phone at every app
  start (owner, DEC-016), while nothing is chosen; it is never stored (LOC-01.7 forbids it). Once a user chooses,
  later visits use last used and never ask, and a choice cancels a lookup still on its way (Android's
  `approximateAreaProvider` is auto-disposed). While it is on its way the chip says "Bengaluru" and the picker
  still opens. With no area (an IP outside Bengaluru or unknown, a failed lookup) the chip says "Choose your area":
  there is no default origin (DEC-016). On mobile data the operator's gateway is often in another city, so a phone
  in Bengaluru may well get "Choose your area"; that is expected, not a bug. When the IP area is needed is
  `needsApproximateArea`, next to `activeOrigin`: when ST-072 adds the default saved place to the precedence,
  change both (architect, 2246e52). Android doesn't retry a failed lookup (the provider never fails, so Riverpod's
  retry doesn't run): a timeout while mobile data connects leaves "Choose your area" until the home rebuilds; add
  one retry if analytics show it happens often. Follow-ups: an `attributionUrl` in the API's answer, so a change
  of IP vendor needs no client release (both clients hard-code db-ip.com); ux-localization to confirm "Bengaluru"
  on the chip while the lookup is on its way, which may now read as a chosen origin.
- A remembered locality keeps the label in the language it was chosen in (a Kannada page after an English choice
  shows "Koramangala · last used"). Follow-up: look the name up again by `localityId` (needs a
  `GET /v1/localities/{id}` or the chosen locale's name kept with the choice).
- The chip's `aria-label` is "{visible text}, search location" so the name starts with what is seen (WCAG 2.5.3);
  a visually hidden span gave "Koramangala , search location" in Chromium.
- The search form sends `lat`/`lon` (rounded to 3 dp) only for an area chosen by name. A saved place and a fix send
  none (DEC-026 item 7: the results page keeps their point with its history entry). The approximate area sends none
  (LOC-01.7: it never goes in a URL or the browser's history), and nor does nothing chosen. The results page starts
  from the area itself and sends its centre in the API request only; with no area it
  asks for one (DEC-016, DEC-026 item 3). The API never looks an address up for a search. ST-036 does the same on
  Android, whose home search box doesn't submit yet.
- Not built yet, by design: "Clear location data" and clearing location on sign-out on a shared device (no settings
  page yet; with the account settings story); the default saved place (LOC-01.9 step 4) and the guest merge offer
  at sign-in (ST-072, ARC-07.2); the `location_set` and `location_permission_result` events (analytics pipeline);
  the web has no "Open settings" link after a refusal (browsers have no such link; the message says to choose an
  area instead).
- ux-localization: review the new `location.*` copy and the draft Kannada (NFR-11, ST-106), the outside-Bengaluru
  notice, whether "Approximate area: … · Change" reads well to a screen reader, and whether focus should move into
  the picker when it opens. Review nit not taken (owner of the rule): an Other place may be called "Home" or "ಮನೆ",
  which then reads like the Home entry; compare with the Home/Work names in the page's language, or accept it.
  Also to review: saving Home or Work replaces the one already saved without asking; LOC-04.1's "nearest supported
  area" isn't shown with the outside notice (no API for it yet). Fixed in review 2: the name field is marked
  invalid only for a name problem, not for "too many places".
- ST-072 (architect, review 3): storage keeps every place it can show, so a guest list can go beyond the server's
  LOC-02.1 / API-30.2 limits after a rollback (more than 10 places, names over 40). The merge at sign-in must
  handle that place by place (ask, or say what wasn't merged), never fail the whole `POST /v1/me/sync` or drop
  places silently. Accepted for now: no sanity cap when reading (a tampered store only slows this browser).
  ux-localization: with more than 10 stored, "Remove one to add another" undercounts; accept or reword.
- Owner, 2026-12-07, built here: a place's name is 1–40 characters (DEC-015); SCR-MC-02's "Other max 10" is read
  as LOC-02.1's 10 per user. No Bengaluru centre, no default origin and no banner; the IP's area on the phone too
  (DEC-016). ReqSec still describes the centre default and a web-only IP area: DEC-016 lists the lines to align
  (LOC-01.3, LOC-01.7, the "No permission" row, SCR-MC-02, the OD-02 rows, `IIpGeolocator`), with ST-086's
  document alignment.
- Product owner: SCR-MC-02's sub-bullets LOC-01.2–.4 (ReqSec/02) reuse ReqSec/01's IDs with other meanings:
  .2 permission denied vs no background location, .3 one foreground fix vs denied GPS and the centre default, .4 the
  "Approximate location" label vs no stored raw coordinates. The code already cites them both ways (e.g.
  `mobile/lib/core/location/location.dart` uses LOC-01.4 for the label and for 3 dp rounding), and the note above
  uses ReqSec/01's .3. Renumber SCR-MC-02's bullets (e.g. `SCR-MC-02.n`), then sweep the code's LOC-01.2–.4
  citations. Until then the one-fix rule is cited as D029, UX-INV-12 and ARC-07.6 (architect, 2026-12-07).
- security-privacy: guest saved places are in plain `localStorage` (LOC-02 guest storage, ARC-07.2), readable by
  anyone using the browser profile and by any script on the origin; they are rounded to 3 dp. A sign-out takes the area
  last chosen and leaves the saved places (DEC-101).
- The clients' constants (the 24 h, 10 places, 40 characters, 1 km) are provisional and copied in web and
  Android; they could come from the API.
- devops (with ST-034): a reload-failure counter or a snapshot-age gauge for the taxonomy and locality snapshot.
- Android storage: `flutter_secure_storage` key `itsnearby.location` (Keystore, like the session), the web's JSON
  and version 1. The choice made since the app started is held in memory only. A read that fails (a Keystore
  refusal, a missing plugin, anything) is reported and starts afresh, so the chip and picker still work; writes run
  one after another (CS-45), a failed one is reported without stopping the next, and one still queued when the app
  closes runs (architect, ea2b29a review).
- Android asks for location only on the tap: `ACCESS_COARSE_LOCATION` and `ACCESS_FINE_LOCATION` (D029), one
  `getCurrentPosition` at balanced accuracy with a 10 s limit, no stream. Android 12+ "Approximate" gives about
  2 km and is shown as "Approximate location". After a refusal or with location off it offers "Open settings"
  (the app's settings, or the phone's location settings). A fix, failure or region arriving after the picker
  closed is dropped: closing the picker cancels the region lookup, and none is asked for a late fix. The flow is
  `currentLocationChoice` in `core/location/current_location.dart`, not in the widget (coding standards §4).
- `geolocator_android` declares `GeolocatorLocationService` (`foregroundServiceType="location"`) in its own
  manifest and binds it at every engine start, but never makes it a foreground service. On Android 9 and later
  that needs `FOREGROUND_SERVICE` (and `FOREGROUND_SERVICE_LOCATION` from 14), which the permission check refuses;
  Android 7–8.1 need no permission, so there it rests on the app only calling `getCurrentPosition`, never a
  position stream or a foreground notification (a test checks the settings carry none, and a CI step fails on
  `getPositionStream` or `ForegroundNotificationConfig` under `mobile/lib`). It is kept because
  removing it with `tools:node="remove"` can make the plugin's unbind throw. devops, at Play submission: check the
  declared location-type service doesn't trigger the Play Console foreground-service declaration.
- CI's `tool/check_release_permissions.sh` compares the release APK's permissions (`uses-permission` and
  `uses-permission-sdk-23`) with `tool/release-permissions.txt`, leaving out androidx's
  `DYNAMIC_RECEIVER_NOT_EXPORTED` permission, and fails when it reads none. Adding a line needs a reason and an
  architect review. Locally it was run only against sample `aapt2` output (no Android build-tools here): its first
  real run is in CI.
- The Android name field limits UTF-16 code units (`Utf16LengthLimitingTextInputFormatter`), not characters, so
  a Kannada name stops where the web's `maxLength` does; it shows no counter.
- The location prompt, both refusals, location off and approximate location were checked on an emulator (2026-12-28);
  TalkBack reading the chip and the prompt on a real phone were not.
- iOS, when it is built: add `NSLocationWhenInUseUsageDescription` (EN and KN) to `ios/Runner/Info.plist`, which
  lacks it (without it `requestPermission` fails and the user sees "Couldn't get location"), and pass
  `AppleSettings` instead of `AndroidSettings` in `device_location.dart`. Extend the CI location guard to iOS
  then: no `location` in `UIBackgroundModes`, no `NSLocationAlways*` strings, and
  `allowBackgroundLocationUpdates: false` (D029, UX-INV-12).
- The CI guard (`getPositionStream` / `ForegroundNotificationConfig` under `mobile/lib`) doesn't see plugins: when
  a dependency that uses location is added, check it can't start its own foreground location service on
  Android 7–8.1 (D029).
- ux-localization: "Choose your area" is both the chip's text with nothing known and the picker's title, in
  both languages; DB-IP's credit is in English in the Kannada app too (the licence's wording). security-privacy:
  the app asks for `ACCESS_FINE_LOCATION` though it keeps only about 100 m (Android 12+ lets the user give
  approximate only); location kept in the Keystore. To sign off (DEC-016): the phone now sends its IP for the
  approximate area, as the web does; the call is unauthenticated (no bearer token, so the IP isn't tied to an
  account), nothing is kept on the phone, and the answer is `no-store`. That rests on `dioProvider` having no
  interceptors: `session.dart` adds `Authorization` and `X-Device-Id` per call. `api_client_test.dart` fails when
  one is added; an auth interceptor must then leave `/v1/geocode/*` alone, with a test that the lookup carries
  neither header. ReqSec/05's data inventory row still says the IP-derived area is web only.
- ST-072 (architect, a1a0039 review): any failed read starts afresh, and the next choice then writes over the
  saved places still in the Keystore. Right when the Keystore key was reset; data loss when the failure was
  passing. Decide by ST-072: accept it, or write no saved places until a read has succeeded.
- Branch history: commits 446b22b to 80b3f44 on `st-024-location-picker` don't compile the mobile app
  (`notice_text.dart` moved before its imports did; ea2b29a fixes it). Squash-merge the PR, or skip them when
  bisecting.
- Widget-test gotchas met here: `pumpEventQueue()` never returns inside `testWidgets` (a real timer under fake
  time; use `tester.pump()`); `find.widgetWithText(SegmentedButton, 'Home')` finds the whole button and taps its
  centre segment (tap the label inside it); reading an auto-disposed provider with no listener cancels it at once.

### ST-014 Android sign-in (PR #26, merged 2026-12-07; in test)

- security-privacy, with the DEC-009 sign-off:
  - Sign-out with the API unreachable only forgets the session on the phone; the refresh token stays valid on the
    server until it expires. Accepted (DEC-097 item 4): the token is gone from the phone.
  - iOS keeps Keychain items after an uninstall, so a reinstall restores the previous session. When iOS ships
    (R1), clear the session on the first start after an install.
  - Android auto-backup copies the plugin's encrypted preferences but never the Keystore key, so a restored backup
    can't be read; the plugin resets it (`resetOnError`) and the user signs in again. If that is not wanted, exclude
    the preferences in backup rules rather than turning backup off.
  - The per-install `X-Device-Id` (random, in secure storage) belongs in the Privacy Notice with the web's (ST-080).
  - A refresh whose answer is lost after the API rotated the token (Dio's 10 s receive timeout, a dropped
    connection) makes the next refresh a replay, which revokes the family: the web's open question about a reuse
    grace period applies here too.
  - The same happens when the Keystore refuses to store the rotated token: the old one stays stored and the next
    start replays it. That fails safe (the user signs in again), but list it.
  - A sign-out the Keystore refuses leaves the refresh token on the phone. The API revoked it first when reachable;
    with both the API and the Keystore failing, the session stays live until the user tries again.
- security-privacy may want the route template sooner: `_read`'s report context is the full request path, with the
  challenge id, and the fallback print sends it to logcat if a reporter ever fails.
- Review nit not taken (optional, 2026-12-06): two tests in `sign_in_flow_test.dart` write out the same tear-down
  (dispose the flow, then `pumpEventQueue()` for the sign-out `dispose()` starts); a `closeAfterTest(flow)` helper
  would say why once.
- Product owner with ux-localization: Android signs out a half-finished sign-in (code worked, consents not saved)
  when the user leaves; the web keeps it. Record the decision under ID-02.0/DEC-006 and align the other client.
- Same as the web, for ST-086 with ux-localization: a 4th resend gets 422 `invalid_state_transition`, which marks a
  still-valid code as spent, says "Code expired" and turns Verify off.
- **A 503 `dependency_unavailable` from a request for a code has two meanings** (DEC-005, BUG-064, web and Android): with
  `Retry-After`, codes to that number are paused, and the button waits; without it, one send failed, and trying again
  is right. The wait is capped at a day, and typing another number ends it.
- ux-localization: review the Android copy (the web's keys; "{n} attempts left" is one ICU plural message), the
  always-visible "+91", and the draft Kannada (NFR-11, ST-106). The number box ignores an 11th typed digit, where
  the web drops the first; align the web if that is preferred.
- The `otp_requested/verified/failed` analytics events wait for the analytics pipeline (as on the web).
- Android fills the code through the keyboard's one-time-code autofill only. Reading the SMS (SMS Retriever) needs a
  new package (owner approval) and the app hash in the DLT template.
- SCR-MC-15 Account screen is later; until then the home app bar has Sign in / Sign out.

### ST-021 location backend (PR #25, merged 2026-12-06; in test)

- Product owner to confirm DEC-014: the 10 km region, the cleaning rules, the area rule, the ranking, and the
  additive API fields (`area`, `lang`, `isInServiceRegion`) and the new `GET /v1/geocode/approximate-area`.
  Architect to fold them into 03 §4.
- The Kannada locality names are OSM's and unreviewed; some are wrong (Richmond Town's is
  "ಮಿರ್ಜಾ ಇಸ್ಮೈಲ್ ನಗರ"). Native review before launch, with the catalog's (NFR-11).
- ST-024 shows the attributions: "© OpenStreetMap contributors" where localities are shown, "IP Geolocation by
  DB-IP" (linking db-ip.com) with the approximate-area chip.
- ST-084: the shared IP-database directory, `Provider = DbIp`, and a check that the job's download reaches
  download.db-ip.com from the worker's network.
- The DB-IP download has no `external_calls_total` metric or circuit breaker yet (ARC-06), like the OTP adapter;
  the job's retry and the daily schedule cover failures meanwhile.
- No locality has a polygon (OSM's place areas are few and rough), so reverse geocoding answers with the nearest
  centroid; the polygon-first path is tested with a temporary row. Admin locality management (LOC-01.5) is later.
- Owner decided (2026-12-06, DEC-014): DB-IP Lite is city-level, so nearly every Bengaluru visitor's approximate
  area is Richmond Town, the suburb nearest the city point. Keep it, and let the visitor change it from the chip
  (ST-024); no LOC-01.3 banner for a city-level answer.
- security-privacy: sign off LOC-01.7 (the IP and its point are neither stored nor logged); check that edge and
  load-balancer access logs don't keep reverse geocoding's `lat`/`lon` query string (LOC-01.4); add ODbL (OSM)
  and CC BY 4.0 (DB-IP) to 05 §1.
- search-relevance to review the locality ranking (DEC-014 §5), including ST-024's last tie-break (the lower-case
  English name, ordinal) and its broader matching (the shared normalisation; Kannada zero-width joiners ignored).
- Before a second city: key the in-memory locality index by `region_code` (ADR-14), so replicas don't hold a
  national gazetteer and a short query's sort buffer stays below the large-object heap (about 3,500 matches).
  Architect to list it among ADR-14's stage-2 triggers, so it isn't only here.
- Before Production: check the adapter once against a real DB-IP Lite file (staging, after the first download);
  the tests use a generated MMDB. ST-084 lets only the worker reach `download.db-ip.com`.
- Unfixed review nit (optional, author's choice): `LocationEndpoints.ReverseGeocodeAsync` takes 5 parameters; an
  `[AsParameters]` record for `lat`, `lon` and `lang` would bring it to 3 (CS-13).
- Unfixed review follow-up: `backend/tests/ItsNearby.UnitTests/IpGeolocationTests.cs` is over 600 lines (CS-10:
  400). In the next story that edits these tests, move the refresher tests, `StubServer`, `StalledStream` and
  `StubHttpClientFactory` into `DbIpDatabaseRefresherTests.cs`, with a shared helper for the MMDB fixtures and the
  `ManualClock` (already copied in `TaxonomyCacheTests.cs`; CS-15).
- Reverse geocoding's plan (`LocalityDirectory.NearestSql`, checked 2026-12-05 after `ANALYZE`, custom and generic
  plans alike): the polygon step is an index scan on `gx_localities_boundary` (`boundary && point`, then
  `ST_Covers`), the fallback a KNN index scan on `gx_localities_centroid` (`Order By: centroid <-> point`), then two
  primary-key lookups; 0.4–0.7 ms warm in psql. The old single query sorted by "covered" first and read all 1,632
  rows (3.5–9 ms). Recheck the plan when localities get polygons.
- Architect follow-ups (second review, not done):
  - `DbIpGeolocator.Dispose` disposes its `ReaderWriterLockSlim`; a lookup still inside it at shutdown would throw.
    The host stops serving requests before it disposes singletons, so this needs a lookup outliving the server.
    Leave the lock undisposed, or have lookups answer null once disposed, if it ever shows up. Raised again in the
    9edcf59 review: a lookup waiting at the read lock makes `Dispose` throw `SynchronizationLockException`, and one
    holding it fails at `ExitReadLock`; requests still running past the host's shutdown timeout could hit it.
    Choose one: a test of disposal during lookups (CS-48), or lookups that skip the lock once disposal started.
  - `JobRunner.RunAsync` opens a pooled connection and transaction before calling the handler, so the DB-IP
    download holds a connection for up to 240 s (no server-side transaction: Npgsql sends `BEGIN` with the first
    command). Revisit with lease renewal (ARC-04.6).
  - A lookup that raced a reload check may check again once: usually it finds the same file; at worst it loads a
    newer one a little early. Re-reading the due time inside the gate would stop it, but no test can force that
    race, so the comment says so instead.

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

### ST-023 launch catalog (PR #24 merged 2026-12-05, IN_TEST)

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
- devops (ST-084): `SqlMigrator` takes no advisory lock. Two API replicas starting on an unmigrated database both run
  the same file, and the second fails on `schema_migrations`, or, while the first is inside a long file (0025: 128 s),
  on its lock wait (55P03) at every restart until the first commits. Run migrations as one deploy step, or take
  `pg_advisory_xact_lock` in the migrator (CS-46). `MigrateAsync` reloads the types and clears the pool only when every
  file went through: fine while a failure stops the process, but a step that retries inside one process must do both
  once any file was applied (BUG-002, ADR-16).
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
  (a bigger `localities` table) starts new series for every scenario; their first records are 3284d1d's.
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
  API-90.10 write validation, ST-084 Cloudflare rules. (The ST-023 perf baseline is
  recorded: see the ST-023 backlog row.)
