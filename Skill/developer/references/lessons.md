# Lessons: developer

Mistakes this role has made on this project, each as a rule and a check. Read the list before you start a task, and
go through it against your work before you hand over. Before you add or change an entry, read "Learning from
mistakes" in [Skill/README.md](../../README.md#learning-from-mistakes).

A fact about how the system or a tool behaves belongs in `Docs/guides/developer-notes.md`. This list is for what the
developer got wrong, and the check that would have caught it.

- **A rule that is counted from stored rows must survive every job that deletes rows.** Check: a test runs the rule
  together with each purge or clean-up job that touches its table, over the rule's whole period.
  *(BUG-014, 2026-12-11)*
- **Test a format check with input that looks right to a person.** Check: each pattern for a phone, a code or an id
  has tests with a line break, a space and a tab at either end, digits of another script and full-width characters;
  in .NET the pattern ends in `\z`, not `$`. *(BUG-015, 2026-12-11)*
- **A loop that polls or retries slows down and stays quiet while what it depends on is down.** Check: a test keeps
  the database or the service away for many rounds, and asserts the pace and the number of log entries, not only
  that the loop survives. *(BUG-016, 2026-12-11)*
- **A test starts the code the way production does.** Check: when the real host does two things with one object (it
  migrates, then serves with the same data source), a test or the stack's smoke test takes that same path.
  *(BUG-002, 2026-12-11)*
- **A load script checks the shape of an answer before it reads a measure from it.** Check: every field a k6 script
  reads from a response body goes through a function in `perf/k6/lib/` that returns null for a body that isn't JSON
  or lacks the field, with a test for each, and the script counts the null as a failed check. *(architect review,
  ST-035 search-filters, 2026-12-12)*
- **When an order is part of the output, the test asserts the order.** Check: `assert.deepEqual` on objects ignores
  key order, so a test of a sorted record or table also compares `Object.keys(...)` (or the printed lines) with the
  expected order. *(survived mutant, ST-035 search-filters, 2026-12-12)*
- **Run each CI format check on the files you touched, not only the tests.** Check: before pushing perf changes, run
  `npx --yes prettier@3.10.1 --check --end-of-line auto <your perf files>` (CI's `perf` job runs it with LF; the
  Windows checkout's CRLF makes the plain check flag every file). `self-check.sh` lists unformatted perf files too since
  the second time. *(PR #58's perf job, 2026-12-12; again PR #300's, 2026-12-30)*
- **A wait or a size the server names is bounded on the client.** Check: every `Retry-After`, expiry or count read
  from an answer is clamped to a named limit, with a test that sends a value far above it. *(architect review,
  ST-036 slice 1, 2026-12-12)*
- **A switch arm that can't be reached is a wrong statement about the code.** Check: when an early return already
  handles a value, the switch has no arm for it; better, the switch handles it first in its own arm, so every arm is
  reached by a test. *(architect review, ST-036 slice 1, 2026-12-12)*
- **A message about an input goes once the input changes.** Check: for each validation message, a test changes the
  field after the message shows and asserts the message is gone. *(architect review, ST-036 slice 2, 2026-12-12)*
- **Sibling methods that build the same value list every field the same way.** Check: when a class gets a group of
  `without…`/`with…` methods, each passes every field explicitly, so a field added later shows in all of them.
  *(architect review, ST-036 slice 2, 2026-12-12)*
- **Data kept for a user is written only while that user's session is still the app's.** Check: for each write
  tagged with whose data it is, a test signs out while its request runs, lets the request answer after, and asserts
  nothing was kept. The same holds for a call retried after a 401, and for state a notifier writes after its await:
  check the account, since Riverpod's `ref.mounted` stays true when a provider rebuilds for another one. Machine
  check: `today_providers_test` and `provider_api_test` each sign in another account while a call waits.
  *(architect review, ST-036 slice 3a, 2026-12-12; security review of ST-054 m1, S-1 and S-2, 2026-12-21)*
- **A state's `copyWith` can clear every nullable field it carries.** Check: each nullable field takes the
  `_unchanged` sentinel, and the state test clears it with null. *(architect review, ST-036 slice 3a, 2026-12-12)*
- **A mode that changes later requests ends on every way out, not only on success.** Check: for each field that
  changes what later calls ask (a page size, a target, a retry flag), list the outcomes that end the operation
  (shown, failed, offline, cancelled) and where each resets it; a test fails the operation, tries again, and asserts
  what the next request asks. Reset related saved values together. *(architect review, ST-036 slice 3b, 2026-12-12)*
- **An e2e test that needs a service to be absent makes it absent itself.** Check: a journey that asserts an "API
  unreachable" state starts its server with an address nothing listens on (`playwright.config.ts`), and passes with
  the compose stack up. *(BUG-017, 2026-12-12)*
- **A status that outranks others hides every field that would contradict it.** Check: for each status with a
  priority rule (closed before open now), list every field of the answer that it should silence (open now, live
  status, next change) and give each a test with that status set. *(architect review, ST-040 slice 1, 2026-12-12)*
- **Every statement of a read batch applies the same visibility rule, written once.** Check: a subquery or id list
  used by more than one statement is one constant, and each statement reaches the rows through the public view, not
  the base table. *(architect review, ST-040 slice 1, 2026-12-12)*
- **A library that logs per call starts at Warning in the shipped settings.** Check: when a host gains a library that
  logs each request, query or poll (Npgsql, HttpClient, EF), its category is set in both hosts' `Logging:LogLevel`,
  and an idle stack's log is read for a minute before the change is handed over. *(BUG-005, 2026-12-12)*
- **A filter's test gives the rows it must drop the state the filter reads, not no row at all.** Check: for each
  filter over a joined row, the excluded cases include one that has the row with a failing value (closed hours, an
  expired status) as well as one with no row; break the condition and see the first case fail. *(guard breaks,
  ST-040 slice 2, 2026-12-13)*
- **A step that removes results after ranking says what a short page means, everywhere a page is counted.** Check:
  when results can be dropped after the page is cut (no longer public, filtered late), the design says a short or
  empty page with a cursor is not the end, and every reader of "no results" (the zero-result count, clients) is
  checked against that page. *(architect review, ST-040 slice 2, 2026-12-13)*
- **A test name claims only what holds between requests.** Check: a test spanning two requests (pages, retries)
  names the condition under which they agree (the same moment, nothing changed between), unless the code pins the
  moment. A fake that is given the moment and ignores it shows only that it was asked. *(architect review, ST-040
  slice 2, 2026-12-13; architect hook on ST-119 s2, 2026-12-28: reports of a fraud that changed between two pages)*
- **A change to the search path is measured on the baseline's data before its PR, not only on smoke.** Check: for a
  change to `SearchSql`, a search index or a filter, run `perf/run.sh <scenario> --rates 10,20,40` on 5 lakh documents
  next to the scenario it extends, and compare Postgres CPU per request; a gap that grows with the candidates
  means per-row work. *(ST-040 slice 2, 2026-12-13: smoke passed at 104–154 ms while 5 lakh failed at 10 req/s)*
- **Every path that removes a row also clears what was copied from it.** Check: for a column copied from another
  table (a denormalised value), list every statement that deletes or empties the source row, including a job's
  range sweep, and show a test where each one leaves the copies cleared. A test that calls the writer directly
  does not cover the job that bypasses it. *(architect review, ST-040 slice 2, 2026-12-13: the refresh deleted a
  leaving branch's row, but its documents kept passing the filters)*
- **A test of a probe or fallback path makes that path run.** Check: when the code skips a step if an earlier one is
  enough (the first ring, a cache, a fast path), the test's data makes the earlier step fall short, and a guard break
  in the later step fails the test. *(ST-040 slice 2, 2026-12-13: with 3 open offers in the first ring, the place
  probe never ran and a broken probe went unseen)*
- **A service that reads tables starts after the service that creates them is ready.** Check: in compose, a
  dependant of the API waits for `service_healthy` (the API's healthcheck is `/health/ready`, which covers the
  migrations), and the smoke test reads its log for errors after a cold start. *(BUG-006, 2026-12-12)*
- **A script that tests "the stack" proves it reached the stack.** Check: a script that calls a published port first
  checks who owns it (or calls inside the compose network); `localhost` reaches whichever process listens first.
  *(BUG-004, 2026-12-12)*
- **Browser tests run against the build of their own folder.** Check: when anything else on the computer may run them,
  set `E2E_PORT` and `E2E_STUB_API_PORT`; a failure on a page the change didn't touch, or a refused connection halfway,
  means asking whose server answered before reading the code. *(ST-119 slice 6, 2026-12-28: the run took another
  folder's server on port 3100, and lost it when that run ended)*
- **A holder may not dispose what it holds: a wrapper its parts, a framework what you give it.** Check: for each
  limiter, timer or client built from parts or handed to another object (a chained limiter, a decorator,
  `RateLimiterOptions.GlobalLimiter`), read whether the holder disposes it, and if not, who does. Enforced by:
  `ApiHostReleaseTests` (ApiTests, IntegrationTests), which fail when a disposed test host stays in memory.
  *(ST-050 slice 1 architect review, 2026-12-13; BUG-018, 2026-12-18: two undisposed rate limiters kept every API
  test host alive, about 18 GB in a full run; architect review of the Android walkthrough, 2026-12-28: a
  `ProviderContainer` doesn't close the Dio handed to it, and a test helper set `HttpOverrides.global` for good)*
- **A test that turns off a database safeguard turns it off for one transaction only.** Check: a `SET` that relaxes
  triggers, constraints or roles in test code is `SET LOCAL` inside an explicit transaction, so a failure can't
  return a pooled connection without it. *(ST-050 slice 1 architect review, 2026-12-13)*
- **A partial update recomputes the fields that depend on the one it changes.** Check: for each PATCH field that
  another stored field is derived from or contains (a primary inside a list), a test changes it alone and asserts
  the dependent field. *(ST-050 slice 1 architect review, 2026-12-13)*
- **What a client can still write is never what was checked.** Check: for each file or record that is validated
  after a client wrote it with a credential that is still valid (a presigned URL, a token), the check runs on a copy
  the client can't reach, and reads at most the size it expects plus one byte. *(ST-050 slice 2a architect review,
  2026-12-13)*
- **Whatever a live credential can still create has an owner that removes it.** Check: for each upload or write
  credential, list what it can still create after the flow is done with it, and name the job or rule that deletes
  that, with a test. *(ST-050 slice 2a architect review, 2026-12-13)*
- **A deadline set by another system is passed only with a margin.** Check: a job that acts once something has
  expired (a URL, a lease, a token) waits past the expiry by a margin that covers signing delay and clock skew, or
  compares against the expiry the other system was given. *(ST-050 slice 2a architect review, 2026-12-13)*
- **A secret is checked when the host starts, not when it is first used.** Check: each new key or secret is read
  and validated while services are registered, and every test host supplies a test value. *(ST-050 slice 2b
  architect review, 2026-12-13)*
- **A value marked PROVISIONAL lives in configuration.** Check: grep the diff for PROVISIONAL, OD- and A- next to a
  `const`; each one becomes an option with its default and a validation test. *(ST-050 slice 2b architect review,
  2026-12-13; architect review of ST-051 slice 2, 2026-12-16: Photon's retry and circuit values)*
- **A write to someone else's row bumps its version too.** Check: every UPDATE of a versioned table sets
  `version = version + 1` and `updated_at`, including side effects on rows the caller doesn't own. *(ST-050 slice
  2b architect review, 2026-12-13)*
- **A race test proves both sides waited.** Check: hold the lock from the test, count the waiters (a second
  row-lock waiter waits behind the first, so follow the chain), then release; `Task.WhenAll` alone doesn't overlap
  anything. *(ST-050 slice 2b architect review, 2026-12-13)*
- **No storage or network call while a lock is held, unless it must be.** Check: in each transaction that takes an
  advisory or row lock, list the calls that leave the process; move each one after the commit, or bound the batch
  so the lock lasts a few calls. *(ST-050 slice 2a architect review, 2026-12-13)*
- **A stored attestation is checked before it is stored.** Check: for each column that records that the user
  confirmed something (rights, consent, age), the request's flag is required and a test sends it false.
  *(ST-050 slice 2a architect review, 2026-12-13)*
- **A privacy decision on a hydrated result reads the hydrated source, not the index copy.** Check: for each field
  that hides or allows something (Directions, a location, a contact), name where its input comes from; when the
  profile is read for the page, use the profile's value, and a test gives the two sources different values. *(architect
  review of ST-041, 2026-12-13: Directions followed the search document's location type)*
- **A pattern check on a `citext` column casts to `text`.** Check: every `CHECK (… ~ …)` or `LIKE` on a citext
  column reads `column::text`, and a test inserts a value in the wrong case and expects the constraint's name.
  *(architect review of ST-042, 2026-12-13: the slug check let capitals through)*
- **A backfill that numbers duplicates probes for a free value, as the insert trigger does.** Check: when a
  migration builds unique keys as `base-n`, it skips a key another row already has as its plain value, and a dry run
  with a planted clash ("Beguru 2") shows the unique index still builds. *(architect review of ST-042, 2026-12-13)*
- **A count that rolls up a tree follows the reader's visibility.** Check: when a job aggregates over a hierarchy
  (categories, areas) for something a reader filters, it walks the same visible subtree the reader's filter uses,
  and a test deactivates a node in the middle and expects nothing above it counted. *(architect review of ST-042,
  2026-12-13: inactive categories counted for their parents)*
- **A comment that names an index, a table, a setting or a test is checked against what exists.** Check: before
  writing "uses <index>", grep `infra/db/migrations` for its CREATE and any later DROP; for a test class or method a
  comment names (in C#, SQL or a script), grep `backend/tests` for it after the last rename. *(architect review of
  ST-042, 2026-12-13: a comment named an index dropped in 0025; architect review of ST-060 slice 6, 2026-12-20:
  `seed.sql` named `RelevanceDocumentKeyTests`, renamed `RelevanceSeedTests` while building)*
- **Appending to a file starts with a look at its last byte.** Check: before `cat >>` or a script's append, see that
  the file ends with a newline (`tail -c1 file | od -c`); if not, add one first, and read the joined lines back after
  writing. *(architect review of ST-042, 2026-12-13: `.env.example` had no final newline, so a new comment joined
  `# WEB_SERVER_API_BASE_URL=`)*
- **A component's early return doesn't stop its hooks.** Check: when a React component returns null for a state
  ("closed", "hidden"), every hook above that return that reads, writes, navigates or counts takes the same flag and
  does nothing, and a test renders that state with every trigger present (signed in, a pending action) and expects
  no call. *(architect review of ST-042, 2026-12-13: a closed branch still read contacts and ran `?action=call`)*
- **A list renders in linear time: no search of the list inside its own render loop.** Check: in a component that
  maps over a list that can grow (results pages hold up to 1 000 cards), grep the loop body for `indexOf`, `find`,
  `filter` or `includes` on the same list; compute what each item needs once before the loop (pair each item with
  its index, or build a `Map`). *(architect review of ST-042, 2026-12-14: the card's rank came from `cards.indexOf`
  inside the per-group loop)*
- **A gate decided from a precomputed table also checks the live data the page shows.** Check: when a page's
  indexing, visibility or a promise rests on a daily or cached count, the page still applies the rule to what it
  renders now (for example at least 3 places), and a test has the table say yes while the live read says no.
  *(architect review of ST-042, 2026-12-14: a counted pair page with 2 places would have been indexed)*
- **A value cached as one item stays under the cache's item limit at the growth target.** Check: before wrapping a
  list in `unstable_cache` (or any one-key cache), estimate its size at ADR-02 growth; Next's data cache refuses
  items over 2 MB and only logs it, so a list that can pass that is cached by page or not at all, and the limit and
  its trigger go in the developer notes. *(architect reviews of ST-042, 2026-12-14: the pairs list, then the
  sitemap's entries)*
- **A move that ends a claim also ends what hangs on it.** Check: for each new status change, list the rows that
  follow the claim (its verification case, its evidence's retention) and name the test that sees each one change.
  *(ST-050 slice 3b, 2026-12-13: a withdrawn submitted claim left its case OPEN in the moderators' queue)*
- **A comment that says "fails closed" names the test that stops what it depends on.** Check: for each
  fail-closed claim, a test makes the input stale or missing (the refresh stopped, the row gone) and sees the
  closed answer on every path of the filter, not only the first. *(architect review of ST-050 slice 2a,
  2026-12-13: the open-now pattern path kept matching after the refresh's window ran out)*
- **A deletion consumer also runs when the deletion is done, not only when it is asked for.** Check: for each
  EVT-04 consumer, a test makes the user act between the request and the account's closing, and sees the consumer
  of AccountClosed undo it. *(security review ST-050 S-10, 2026-12-13: a claim made in that window stayed open)*
- **Every file a user can upload has a way to be deleted, whether or not it is ever used.** Check: for each upload
  purpose, name the job that deletes a file nothing uses, and the age; and what happens to it when the account
  closes. *(security review ST-050 S-11, 2026-12-13: unattached evidence files were kept for good)*
- **A batched sweep moves past rows it chose to keep.** Check: when a sweep takes the first N of something and may
  leave some of them as they are, a test fills a page with rows that stay and sees a row after them handled (keyset
  cursor, or one job per item). *(architect review of ST-050 S-11, 2026-12-14: owners whose old files were all held
  filled every daily batch of 50, so later owners were never swept)*
- **Under a lock, a call into another module uses the caller's connection.** Check: in a transaction that holds a
  lock, every contract call takes the caller's connection and transaction; none opens a pooled connection of its
  own. *(architect review of ST-050 S-11, 2026-12-14: attach held the claimant lock while Media's lookup waited for
  a second pooled connection)*
- **An allowlist of names checks the values too.** Check: where a filter keeps PII out by property name, a test
  puts a nested object and free text under an allowed name and sees both refused. *(architect review of ST-090
  slice 1, 2026-12-14: the audit diff checked only top-level names, so a phone number nested under `to` would have
  been stored)*
- **A mask changes only what it matches, and matches all that its detector does.** Check: a test runs ordinary text
  through the mask (a date, a reference number, a price list, batch times) and sees it unchanged, and runs every
  spelling the detector's tests refuse through the mask and sees each masked; when a detector is widened after a
  review, the ordinary text next to the new rule gets a test, passing or pinned as an accepted refusal, in the same
  change. *(architect review of ST-090 slice 1, 2026-12-14: removing separators across the whole note turned
  "12/12/2026 10:30" into a phone number; the fix then stopped masking "98450/12345", which the detector still refused;
  architect review of ST-060 slice 1, 2026-12-18: the C-1 fix joined digits across any comma or colon, so
  "1,500, 2,000, 3,500" read as a phone, untested; BUG-077, 2026-12-29: the log's phone mask broke about 1 random id in 30, and no
  test gave it one)* Enforced by: `LogRedactorTests.No_random_id_is_taken_for_a_phone_number`, 20,000 ids.
- **A security filter's denylist is not swapped for an allowlist without re-running every bypass.** Check: when a
  filter that refuses "anything but X" is narrowed to "only these", run every refused spelling the reviews named plus
  the characters next to them (an en dash, ", ", a middle dot) and see each still refused; if ordinary text must pass,
  record the accepted cost instead of narrowing. *(architect review of the ST-060 slice 1 fix, 2026-12-18: an allowlist
  of separators let "98450, 12345" and "98450–12345" through again)*
- **A clean-up after a cut removes only what the code itself put there.** Check: when a value is cut and a partial
  marker trimmed, a test puts the same character in the writer's own text and sees it kept. *(architect review of
  ST-090 slice 1, 2026-12-14: trimming from the last "[" would have dropped a moderator's note from their own "[")*
- **A secret is checked where it is used, not only where another module reads it.** Check: a module that reads a
  secret (a pepper, a key) refuses an empty or weak value itself with `SecretRules.EnsureStrong`, never defaults it
  to `""`, and a unit test feeds it an empty value; a startup check in another module doesn't run in every host.
  *(architect review, ST-090 slice 2a, 2026-12-14)*
- **A test reads what a child process leaves behind before the child can end.** Check: a bash `coproc` (or any
  child) in a test blocks on its input until the test has taken its descriptors and PID; one that exits at once
  lets bash reap it and unset them first, which fails only on a fast runner. *(perf CI, PR #96, 2026-12-14)*
- **A fallback screen is built from the same frame as the screen it stands in for.** Check: a second way to show
  a state (a restored route with a bad argument, an error page) reuses the screen's own scaffold widget, and a
  test finds the same app bar and Back on both. *(architect review of ST-043 fb9d56e, 2026-12-15: the restored
  route's "not available" screen had no app bar, where the profile's has one)*
- **A value that goes into a link is limited to what the link's target accepts.** Check: a locale, a slug or an id put
  into a URL is checked against the set or pattern the site routes (a locale outside it falls back to the default),
  and a unit test puts one outside the set (`en_IN`, `../x`) through and sees a link the site serves. *(architect
  review of ST-043 0a0cf71, 2026-12-15: the app's locale went into the share link's path as it was, so a regional
  locale would have shared a link the web doesn't route)*
- **A verification belongs to the credential that made it.** Check: when a session is marked as verified by a
  factor, key, device or grant, revoking or replacing that credential ends the mark; a test revokes it, sets up a
  new one, and sees the old session refused. *(architect review of ST-091 slice 1, 2026-12-15: the staff check asked
  only for "some ACTIVE factor", so a session verified with a reset device's factor came back once a new one was
  enrolled)*
- **One action is one audit event.** Check: every audit row one request or command writes takes the same
  correlation id, made once at the start, and each record it ends (a revoked or replaced row) gets its own row; a
  test reads the ids back. *(architect review of ST-091 slice 1, 2026-12-15: a reset gave its revoke and its new
  code different ids, and a replaced set-up ended with no row)*
- **A claim about what a host is configured with is checked against that host's configuration.** Check: before
  answering "that host already has the secret" or making a host need a new one, grep its compose service,
  deployment config and the registration it calls (`Register…` versus `RegisterJobs`); a host-only command
  registers its needs only when it runs. *(PR #100 local-stack CI, 2026-12-15: the worker was made to need the
  OTP pepper on every start; the architect review flagged it, and I wrongly answered that the worker already had
  it)*
- **A lock on a parent row to make callers take turns is `FOR NO KEY UPDATE`, unless it must stop child rows.**
  Check: before adding `FOR UPDATE` on a row other tables reference (`identity.users`), list every path that inserts
  a row pointing to it while holding another lock the locker then needs; a foreign-key check takes `KEY SHARE` on the
  parent, which `FOR UPDATE` blocks. A race test holds the parent's row, releases the locker and the inserter
  together, and sees both finish. *(architect review of the ST-091 follow-up, 2026-12-15: the staff-factor command's
  `FOR UPDATE` on the user's row deadlocked with an enrolment inserting its factor, which held the code's row;
  again in the ST-093 design, 2026-12-22: the retention stamp's `FOR UPDATE` would have blocked a view's foreign key)*
- **A lock design is tested for every pair of paths that lock the same rows, and for its early returns.** Check:
  list each path that locks the rows (the ops command's verbs, the API's calls), write one gated race test per pair
  that can run at once across processes, and one test where a path returns early after taking the lock and the next
  call for the same key still finishes. *(architect review of the ST-091 follow-up e12861a, 2026-12-15: the tests
  covered issue + issue, enrolment + enrolment and issue + enrolment, but not reset + enrolment or a refused command;
  again in the ST-093 design, 2026-12-22: a removal that locks a row before refusing, and a decision's multi-row
  update against the job's)*
- **A new path that locks rows takes them in the order every existing path uses.** Check: before a design or code
  locks two kinds of row, list every path that locks either kind (grep `FOR UPDATE`, the advisory locks and the
  `UPDATE`s inside transactions), write the one order in the design, and add a gated two-connection test against
  the path most likely to cross it. Machine check: paste the output of
  `grep -rnE "FOR (NO KEY )?UPDATE|FOR SHARE|pg_(try_)?advisory" backend/src --include=*.cs` for the touched module
  into the design's lock table, one row per hit, before review. *(ST-052 design, 2026-12-15: the decision locked the
  business row before claim rows, while claimant deletion locks claims then businesses; the architect found the
  deadlock. Again in the ST-093 design, 2026-12-22: two rejections over the retention job's locks)*
- **A background job that holds rows never waits on another lock.** Check: in a job transaction that has updated or
  locked rows, every later lock is taken by trying (`pg_try_advisory_xact_lock`, `SKIP LOCKED`) and what it skips
  is left for the next run, with a gauge of the oldest work left; a multi-row `UPDATE` locks through a
  `MATERIALIZED` CTE with `SKIP LOCKED` over only the rows it changes. *(ST-093 design, 2026-12-22, BUG-022: the
  retention stamp held rows while the purge waited on claimant locks)*
- **Lock rows of two tables in two statements, in the documented order.** Check: no `FOR UPDATE OF a, b` over a
  join where the order matters; the first table is locked by its own statement, then the second, and a gated test
  holds the first row as another path does and shows the new path waits and finishes without `40P01`.
  *(ST-052 slice 1, 2026-12-15: assign locked the claim and its case in one join, in the plan's order; the
  architect review found it)*
- **When a write ends a record, it ends every record that hangs off it.** Check: for each row a change moves to a
  final state (a claim rejected, a case closed), list the tables that reference it with their own open status
  (appeals, responses, requests) and close them in the same transaction; a test starts each dependent one open and
  sees it closed. *(architect review of ST-052 slice 2, 2026-12-15: an approval rejected a rival claim that was
  under appeal and left its appeal OPEN)*
- **A rule that guards how a record starts also guards every path that reopens it.** Check: for each refusal at
  create (a status, an owner, a limit), list the paths that bring a closed record back (appeal, respond, restore,
  undo) and see the same rule there, tested; and where the reopening path reads without the lock the deciding path
  holds, the deciding path checks the rule again. *(architect review of ST-052 slice 2, 2026-12-15: a claim on a
  VERIFIED business was refused at create, but a rejected claim could still be appealed after another claim
  verified the business)*
- **A command or job is tested as the host that runs it is built.** Check: a test starts the real host program
  (the worker's `dotnet ItsNearby.Worker.dll <command>`) against the test database, so its own registrations and
  configuration build the service; a test that registers services by hand doesn't count. *(architect review of
  ST-052 slice 2b, 2026-12-15: the worker never registered `IDbConnectionFactory`, so `staff-factor` from ST-091 and
  the new `staff-role` failed on first real use; their tests built their own containers; CI's local stack on PR #146,
  ST-060 slice 2, 2026-12-19: the worker refused to start, as no stuck-job rule read the expiry job's 5-minute
  period, and the registration test never built `JobMetrics`). Enforced by: `CatalogJobRegistrationTests` builds
  `JobMetrics` from the shipped schedules, and checks the stuck-job rule reads every accepted period.
- **A test of a rule over a set has a set where the rule's answer differs.** Check: for "only", "last", "all" or
  "any" rules, the test data holds at least two members and one case where a looser rule ("any" for "all") gives
  another answer; and a test that changes shared rows puts them back in a `finally` and checks one of its own rows
  came back. Run the break: if the loosened rule or the missing restore still passes, add the case. *(architect
  review of ST-052 slice 2b, 2026-12-16: the last-admin test ran with one admin, so "any admin is this user" passed
  as well as "all", and its restore check passed with nothing set aside)*
- **A screen that opens something moves focus into it, ties each error to its field, and styles what it overlays.**
  Check: a test sees focus on the opened panel's first control and back on the opener after close; a form error
  sets `aria-invalid` and `aria-describedby` on the field it is about, and a test reads it with
  `toHaveAccessibleDescription`; every class an overlay relies on has a rule in the stylesheet (grep it).
  *(ux-localization review of ST-052 slice 3, 2026-12-15: the evidence viewer left focus behind, the decision
  form tied its error to the whole form, and the watermark had no CSS, so it showed under the file, not over it)*
- **A stored file is shown in the browser only for an allowlisted type, and a URL made for it is freed on every
  path.** Check: before `URL.createObjectURL` the type is in an explicit list (PDF and raster images; never HTML or
  SVG, which run script in the page's origin); an async opening that ends after unmount revokes its own URL; a
  test covers a refused type and an unmount while the opening is pending. *(architect review of ST-052 slice 3,
  2026-12-15: any non-image went into an iframe from a same-origin blob URL, and a slow opening leaked its URL)*
- **A follow-up request answers the state that sent it.** Check: for every "show more", retry or refresh that
  builds on an earlier answer, find what can change while it waits (a filter, the page, the user) and drop the
  answer when that changed; a test changes it while the request waits and sees the late answer ignored.
  *(architect review of ST-052 slice 3, 2026-12-16: the queue's "Show more" for one filter, answered after the
  reviewer changed the filter, replaced the new list)*
- **A code two modules match on lives once, in a contract, and a type switch over untrusted input fails closed.**
  Check: grep the new string codes (bands, statuses) across modules; each is a constant in one `*.Contracts` class
  that both sides use. A `switch` on a file or content type ends in a branch that refuses (null, blocked), never
  one that passes the input through, with a test for an unknown type. *(architect review of ST-052 slice 4,
  2026-12-16: the band codes were literals in Provider, and the metadata strip passed any unknown type through
  unchanged)*
- **Proof checked against one record stops counting when the claim moves to another.** Check: when a change moves
  a claim, a case or evidence to a different business (a link, a merge, a transfer), list every item of evidence and
  every risk signal that was measured against the old one (a phone, a geotag, a document name) and either measure it
  again or stop counting it; a test moves a claim whose proof would have lowered its review and sees it not lowered.
  The form that offers an action and the action itself ask one shared predicate. *(architect review of ST-052 AD-03,
  2026-12-16: a link kept the draft's phone OTP as proof for the listing, so a standard case stayed standard; the case
  view offered a link on a conflict case that the API refused)*
- **A guard that coverage calls dead is proved dead before it goes.** Check: when the coverage gate shows a
  guard's branch unreached, list every input that could reach it (here: who created the target listing, an escalation
  by hand) and write the test that reaches it; delete the guard only when no input can, and say why in the code.
  *(architect review on ST-052 AD-03, 2026-12-16: the link's "keep HIGH_RISK" guard looked dead once a linked phone
  OTP stopped counting, but a listing the claimant created still routes STANDARD)*
- **Every limit counted from rows is counted under a lock, failure limits included.** Check: for each "N an hour"
  or "N a day" that the code counts with `count(*)`, name the advisory or row lock taken before the count. A test
  holds that lock from a second connection and sees the request wait. *(security code review of ST-080 slice 1,
  2026-12-16: the status lookup counted misses with no lock, so a burst of guesses got past the limit)*
- **A "who" filter must survive anonymisation.** Check: for each query that tells one kind of caller by a column
  being NULL (guest = no user), list the jobs and consumers that set that column to NULL, and filter on a column
  only that kind ever has. *(architect review of ST-080 slice 1, 2026-12-16: the guest cap counted
  `user_id IS NULL`, which a closed account's rows also become)*
- **Run coverage on the files you changed before you push.** Check: before the first push of a slice, run the unit
  tests and the integration tests of the changed areas with `--collect "XPlat Code Coverage"`, and list every line or
  branch of the changed files that isn't covered. Test each one, or remove the branch. Run it again after each round of review fixes (ST-080 slice 2: a
  fix made after the coverage run added a branch that could never be taken). *(ST-080 slice 1,
  2026-12-16: CI's 100 % gate failed on missing-input and no-address branches and an untested retry path)*
- **A purge that runs early must not stop the later purge.** Check: for each column that a deletion or retention
  step clears, list the writes that can fill it again after that step (a decision after an account closure), and
  make sure a retention pass still finds the row, not one that skips rows already marked as purged. *(security code
  review of ST-080 slice 2, 2026-12-16: a note written after the closure purge was skipped by the yearly retention)*
- **Code that reads stored values must not assume the checks made when they were written.** Check: for each
  formatter or mask applied to a decrypted or stored value (`IndexOf`, `[^4..]`, `Split`), name its result for a
  value with no separator or one that is too short, and give a safe fallback with a test. *(architect review of ST-080
  slice 2, 2026-12-16: an email mask threw on a value with no `@`, which would have turned a bad row into a 500)*
- **A failing self-check stops the commit.** Check: run `self-check.sh` as its own step and read its last line before
  `git commit`, never in the same command. *(ST-080 slice 2, 2026-12-16: a line over the limit was committed because
  the commit ran right after the check that reported it)*
- **On a resource id, check permission before anything else answers.** Check: for each endpoint that takes another
  tenant's id, list what runs before the permission check (validation, a 412, a call out); none may, so a test sends
  a stranger a bad body and a body that would call out, expects 404 for both and sees no call made. *(architect
  review of ST-051 slice 1, 2026-12-16: a stranger's bad patch got 400, so the branch's existence leaked, and a
  stranger's address made the server call the geocoder)*
- **A lock is named for what it blocks, from Postgres's conflict table, and a test makes the blocked writer wait.**
  Check: for each `FOR …` clause, name the statements it must hold off and look up that they conflict
  (`FOR KEY SHARE` doesn't stop an `UPDATE` of non-key columns); a test opens that writer's transaction and asserts
  the reader waits (`DatabaseLocks.WaitUntilBlockedByAsync`). *(architect review of ST-051 slice 1, 2026-12-16)*
- **Every configured limit has a test that reaches it.** Check: grep each new options property for a reader other
  than startup validation; a limit with none is either applied, with a test past it, or removed. *(architect review
  of ST-051 slice 1, 2026-12-16: `GeocodeRequestsPerUserPerDay` was validated at startup and applied nowhere)*
- **Run the formatter on the changed files before the first push.** Check: run `dotnet format whitespace
  ItsNearby.slnx --include <changed files> --verify-no-changes` and read its errors, ignoring ENDOFLINE ones from Windows line endings.
  *(ST-080 slice 2, 2026-12-16: CI's format check failed on hand-wrapped lines that self-check had passed)*
- **A test's client IP is unique to it, not just to its file.** Check: before giving tests a range of addresses,
  grep the tests for that range (`198.51.100`, `203.0.113`, `10.`) and pick one no other test uses. A random
  `2001:db8:<random>:<random>::1` gives each host its own /64. *(ST-080 slice 1, 2026-12-16: the grievance tests'
  IPs overlapped the sign-in test's random IP, and their sign-ins used up its limit of 20 an hour, so it failed on main)*
- **Test data says what is sent.** Check: no test body swaps a placeholder for the value it really sends; data an
  attribute can't hold goes in `TheoryData`/`MemberData`. *(architect review of ST-080 slice 2, 2026-12-16: a
  "too long" placeholder became a 2001-character note inside the test)*
- **Copy promises only what is built.** Check: for each sentence that says we will tell, send, notify or reply,
  name the code that does it today. If none does yet, say where the user can see it instead (the status page), or
  leave the sentence out until the story that sends it ships. *(UX review of ST-080 slice 3a, 2026-12-16: the
  officer page and the Terms promised to tell complainants the outcome and the reason, which only ST-070 will send;
  UX review of ST-053 slice b, 2026-12-19, U7, U9, U14: copy sent providers to an app flow not built, promised typed
  text survives a sign-in that drops it, and said verification shows the listing)*
- **A sentence that speaks to everybody is true for each kind of reader.** Check: for each sentence of a page that invites people,
  go through the kinds that read it (a shop, a home that customers visit, who goes to customers; outside Bengaluru; a kind of
  business that can't join) and name in the sentence the condition it needs. A condition is
  the one the code checks, not the example the change was asked for with; a test holds the sentence. *(UX review of BUG-051, 2026-12-29: "Work from home?
  Your address stays private" also to those whose address is shown; "customers can find you" to a business outside Bengaluru;
  UX review of ST-120, 2026-12-29, UX-1 and UX-2: "if you work from home" left out who goes to customers, though the API takes
  anyone without a shop)*
- **A form's errors move focus, and a result that replaces the form takes it.** Check: after a failed submit, focus
  is on the first invalid control, and its error is in that control's `aria-describedby` (not only a fieldset's).
  After a success that removes the form, focus is on the new heading (`tabIndex={-1}`). A test asserts `toHaveFocus`.
  *(UX review of ST-080 slice 3a, 2026-12-16; UX review of ST-053 slice b, 2026-12-19, U10: a permanent closure
  removed the form and left focus nowhere)*
- **"One message for every miss" covers every status a miss can get.** Check: list each status the API can answer
  for a lookup that doesn't match (404, 400 for a malformed key, 403) and map them all to the same text, with a test.
  *(architect review of ST-080 slice 3a, 2026-12-16: a malformed ticket number got "check the details", a second
  kind of miss answer)*
- **A test's expected text must not already be on screen.** Check: when a step expects the same message an earlier
  step showed, render the case fresh or wait for the old one to go, and also assert the wrong text is absent.
  *(architect review of ST-080 slice 3a, 2026-12-16: a 400 check could pass on the 404 alert left from the step before)*
- **A circuit breaker counts only the dependency's own failures.** Check: a test sends more 4xx or bad-body
  failures than the threshold and the next call still goes through; only timeouts, lost connections, 5xx and 429
  move the circuit. *(architect review of ST-051 slice 2, 2026-12-16: every failure counted, so one caller's bad
  input could shut the geocoder for everyone)*
- **Ask once for a set, not once per row.** Check: grep the diff for an `await` inside a loop over query rows; each
  becomes one set query (another module's contract takes the ids), and the rows' `LIMIT` cites the bound it shares
  with a list the user sees, with a test where the row that decides is past the first. *(architect review of
  ST-051 slice 2, 2026-12-16: up to 10 owner checks, one per draft, behind an unexplained cap of 10)*
- **An action's answer belongs to the record that sent it.** Check: on a page whose route id can change, every
  awaited action (not only the read) drops its answer when the id has changed, the effect on the id clears the
  loaded record and the sending flag, and a test resolves a held action after the route changes and asserts nothing shows and the new record's buttons work.
  *(architect review of ST-080 slice 3b, 2026-12-16: a late contact reveal could show one ticket's unmasked contacts
  on another)*
- **Wait for focus that an effect moves.** Check: grep tests for `toHaveFocus()` straight after `findBy…`; when the
  component focuses in `useEffect`, the assertion goes in `waitFor`, since finding the text proves only the render.
  *(CI on PR #126, 2026-12-16: ST-080 slice 3a's receipt focus check failed on a loaded runner)*
- **A coverage check proves itself by its exit code, not by silence.** Check: run vitest with `--coverage` and read
  its exit code; a filtered grep that prints nothing proves nothing, since the table lists only files short of 100 %.
  And a race test that clicks twice must check that the guard let the second click through. *(CI on PR #126,
  2026-12-16: a "busy" guard swallowed the second click, the late-action branch never ran, and an empty grep looked
  like a pass; ST-053 b0b, 2026-12-19: the whole web suite's `--coverage` before push exited non-zero on two branches
  of the rename item page that its own test run hadn't shown, so the run that counts is the whole suite's, by its
  exit code)*
- **A permission that reads the row decides under the row's lock.** Check: when an action allows or refuses on a
  column another action can change (the holder, the status), the read that decides is `FOR UPDATE` in the same
  transaction as the effect, and every new refusal's test pins its error code. *(architect review of DEC-048,
  2026-12-17: the holder check read the ticket unlocked, so a reassignment could commit between check and reveal)*
- **Reading a list into a map refuses a repeated key.** Check: where an answer's list becomes a map by a field, a
  repeated key throws `FormatException` and the parse test has that case; a spread or `[]=` that keeps the last one
  hides a malformed answer. *(architect review of ST-080 slice 4, 2026-12-17: two TERMS entries kept the second)*
- **A link across clients is pinned where the target lives.** Check: when one client links to another's anchor,
  route or id, the owning side has a test asserting it and a comment naming the linking file. *(architect review of
  ST-080 slice 4, 2026-12-17: Android linked to the web's `#check-title` with nothing on the web side to keep it)*
- **Who a ticket is about includes who raised it.** Check: a rule that keeps staff off a case about staff looks at
  the raiser as well as the target, with a test for a staff member's own case that names no target. *(security
  review of ST-080, C-7, 2026-12-17: a moderator's own account complaint with no target went to their peers)*
- **A calendar date is read as a date, never as a timestamp.** Check: a field the API sends as `yyyy-MM-dd` is
  parsed by its parts and rebuilt to check it exists (no 31 February), with tests for a timestamp and an impossible date; a timestamp in UTC can show the day
  before in India. *(architect review of ST-080 slice 4, 2026-12-17: `DateTime.parse` took any ISO text)*
- **A scrubber that removes a fixed list lets every new key through.** Check: a processor that cleans exported
  spans or logs passes every remaining value through the same redactor, and a test sends an unlisted key holding a
  phone and a `?q=` path. *(security review of ST-082 slice 1, S-13/S-14, 2026-12-17: span tags removed only a
  fixed list, so Npgsql's span name and future tags would leave unredacted)*
- **A phone has more spellings than ASCII digits.** Check: the phone masking test has full-width digits and plus,
  spaces, dashes and the 0, 91 and 0091 prefixes, and `PostgresException.Message` is never logged (it includes the
  DETAIL row values; log `SqlState: MessageText`). *(ST-082 slice 1 build, 2026-12-17: both leaked in the first
  redactor tests)*
- **A fallback changes what a doc promised.** Check: where a value falls back (`given ?? current`), the doc of every
  caller that passes it says what happens when it is missing, and a test pins that case. *(architect review of
  ST-082 slice 1, 2026-12-17: a delivery with no stored traceparent linked to the dispatch span, unlike its doc)*
- **One request moves a row's version once.** Check: in each transaction, count the UPDATE statements on every
  table with the `touch_row` trigger, which bumps `version` per statement; fold a flag or side column into the one
  touch, and a test asserts the version moved by exactly 1 on the path that sets the flag too. *(ST-051 slice 3,
  2026-12-16: the 4th phone change set its staff flag and touched the branch in two UPDATEs, so the answer's ETag
  skipped a version; found by its integration test)*
- **A check made before the transaction can be stale inside it.** Check: for each fact a service checks on an
  unlocked read and then relies on in SQL under the lock, ask what the SQL returns when that fact is gone (a NULL
  from an aggregate, an empty join); make that answer a refusal with `coalesce`, and a test calls the write directly
  with the fact missing and asserts the refusal, not a 500. Dapper reads a NULL into a non-nullable property as its
  default (`false`, `0`), so a NULL flag passes silently. *(architect review of ST-051 slice 3, 2026-12-17: a
  locality boundary cleared between the check and the clip gave a NULL shape that read as "not outside")*
- **A UUIDv7 id or `created_at` doesn't order the rows of one save.** Check: grep the diff for `ORDER BY id` and
  `ORDER BY created_at`; rows written in one transaction share `now()`, and `Guid.CreateVersion7()` is ordered only
  to the millisecond, so order by a column that says the order (a position, a kind's rank), and a test sends the
  rows out of that order. The self-check lists each added `ORDER BY` that ends in an id after a time. *(CI on PR #130,
  ST-051 slice 3, 2026-12-17: contacts came back in a different order on the runner; the local runs had passed by luck;
  again in ST-071, 2026-12-26: a report case's history, green on #226 and red on #227 with the same code)*
- **Count an event once its transaction commits.** Check: for every metric recorded inside a `DbScope` or an
  open transaction, ask what the count says when the caller rolls back; record after `CommitAsync` (return what to
  count to the caller), and a test rolls one back and asserts no count. *(architect review of ST-082 slice 2,
  2026-12-17: `otp_verifies_total` counted a verified code whose sign-in was rolled back)*
- **"Log once per outage" is per thing that fails.** Check: where a loop logs only the first failure, ask what a
  second part that starts failing during the outage logs; key the "already said" state by source, and a test makes
  a second source fail mid-outage and asserts its error. *(architect review of ST-082 slice 2, 2026-12-17: the
  gauge sampler logged nothing when a second source failed while the first still did; the next review found the
  connection's key could clash with a source's name, so the constructor now refuses that name)*
- **An exception to redaction is a security change.** Check: any new allowlist entry in `LogRedaction` (a field
  kept that a rule would drop) goes to security-privacy before merge, and the commit says so. *(architect review
  of ST-082 slice 2, 2026-12-17: the "Now listening on" address was kept without a security sign-off)*
- **Random test data obeys the same rules as user input.** Check: a test value made unique with a random id (a name,
  a description) is letters only, or is checked against the field's validation; a hex GUID holds ten digits in a row
  about one time in five, which DEC-032 refuses as a phone number. *(CI on PR #135, 2026-12-17:
  `OwnerRoleGrantTests` failed with 422 in about one full run in three; it had been passed off as unrelated twice)*
  The same holds for a name that reaches a metric label or a span name: `MetricTags` refuses a digit run and span
  names are redacted. *(ST-082 slice 3, 2026-12-17: `JobRunnerTests` and then `TraceContextTests` built job types
  from a uuid; the second was missed after the first was fixed, and failed in the full run)*
- **A test of telemetry reads what reaches an exporter, not what a listener sees.** Check: for each counter an alert
  needs at 0, or each attribute that must not leave, one test builds a real OpenTelemetry provider (in-memory exporter
  or the API's capture) and asserts on the exported data; a `MeterListener` test alone passes while the zeros are
  written before the provider listens. *(ST-082 slice 3, 2026-12-17: slice 2's zeros, written in constructors, were
  missing from the local Prometheus; `MetricCapture` had shown them)*
- **A detector reports "clean" only when it saw what it checks.** Check: for each check that can report "no leak"
  or "healthy", ask what it reports when its subject is missing from what it read (the item absent, the field
  renamed, the text masked before it looked); count that as an error, and a test feeds an answer without the
  subject. *(security review of ST-082 slice 3, 2026-12-17: S-20 and S-22, the privacy canary counted a run clean
  when the branch was not in the answer, and a marker the redactor masks would never be seen)*
- **Keep what the other side has already done, through a shutdown.** Check: after each remote call that changes
  state there (a token rotated, a payment taken, a message sent), the steps that read its answer and record it take
  `CancellationToken.None`. A test cancels inside the stub's answer, buffered so the client hands it over, and asserts
  the result was kept. *(architect review of ST-082 slice 3, 2026-12-18: a shutdown after the refresh answer lost the
  rotated token, and the next run's replay broke the canary account's chain)*
- **A size limit holds on the bytes read, not on the length an answer declares.** Check: every limit on an answer's
  size is applied while reading (a capped read, or `MaxResponseContentBufferSize` for a call the client reads whole),
  and a test sends an answer that declares no length. *(architect review and security review S-25 of ST-082 slice 3,
  2026-12-18: `MaxAnswerBytes` was checked against `Content-Length` only, so a chunked answer was read whole)*
- **No pooled connection waits on the network.** Check: between `OpenConnectionAsync` and the connection's disposal,
  no `await` calls HTTP or another remote service: read, return the connection, call, then open one to save. A test
  gives the code a one-connection pool and opens a connection inside the stub's answer. *(architect review of ST-082
  slice 3, 2026-12-18: the canary held its connection across the refresh call, CS-45)*
- **A step that runs for every request, span or log record is a hot-path change.** Check: the change records what
  the step costs, set against the NFR budget: a perf run when the perf setup runs the step, otherwise a timing of the
  step itself in the design. *(architect review of ST-082 slice 3, 2026-12-18: span redaction was added to every span
  with no measurement; perf runs keep tracing off, so only a timing of the step shows its cost; ST-119 slice 4a, 2026-12-28: every
  keystroke's suggestions read the whole query, unmeasured until another session asked, so the self-check now asks for a record)*
- **Every process that can stop has a rule that fires on no data.** Check: for each process that exports metrics, at
  least one rule on a series only it exports has `noDataState: Alerting`; a rule on a counter's increase reads a
  stopped exporter as no data, not as zero. *(architect review of ST-082 slice 3, 2026-12-18: every worker rule read
  no data as OK, so a dead worker paged nobody)*
- **A failure is called unrelated only once it is explained.** Check: when a test fails in a full run and passes
  alone, read its error, then the test process's memory over the run (Task Manager or `dotnet-counters`) and the
  machine's free memory, before running it again; a timeout after minutes is starvation first, a flake last.
  *(CI on PR #135, 2026-12-17: a random name read as a phone; BUG-018, 2026-12-18: sign-in tests timed out after
  minutes in a full local run, and the next full run's test process reached about 18 GB)*
- **A "never leaves" test feeds the value where only the guard under test stops it.** Check: break the guard (drop
  the tag removal, keep the statement as the span's name) and see the test fail; if it still passes, the value
  never reached that path (a parameter is not SQL text), so assert the guard's own effect too (no SQL tag, every
  database span named `postgres`). *(security review S-31 of the ST-082 canary hardening, 2026-12-18: the S-13 test
  searched a literal that Dapper sends as a parameter, so no break of the span clean-up could fail it)*
- **A checker of our own answers is tested on our own types, serialised as the API serialises them.** Check: a test
  that reads an answer by field names (a canary, a scanner, a contract check) builds that answer from the real DTO
  with the API's JSON options, clean and with the field that must trip it, besides hand-written JSON. *(security
  review S-30 of the ST-082 canary hardening, 2026-12-18: the scanner's tests were hand-written JSON, so a renamed
  field would show only as production errors)*
- **A detector matches every spelling of what it looks for, not the one in use today.** Check: for each name or
  pattern a detector matches, list the other spellings (a prefix inside a longer name, another separator, a WKT
  `POINT(lon lat)`) and test each. *(security review S-28 of the ST-082 canary hardening, 2026-12-18: only
  `distance…` at the start of a name and comma-separated pairs were read; security code review C-1 of ST-060 slice 1,
  2026-12-18: `ContactText` joined digits only across spaces, dots, dashes, slashes and brackets, so `98450_12345`,
  `98450,12345` and a zero-width space in the number passed every public text field)*
- **A detector that fails closed says where it does, at the line that does it.** Check: where a check counts more
  than its rule names (a whole answer read, a wider pattern), a comment there names the rule, says it is deliberate
  and names the test that shows a new field the day it arrives. *(architect review of the ST-082 canary hardening,
  2026-12-18: the profile's distance check read the whole answer with no word that this was on purpose)*
- **A limit that two hosts share is held by a test of both shipped settings.** Check: where a value in one host's
  appsettings must stay under a value in another's (an API limit that feeds a worker limit), a test loads both
  shipped files and asserts the relation; a doc comment on each side holds nothing. *(architect review of ST-051
  slice 4b, 2026-12-17: `MaxBranchesPerBusiness` had to stay under `MaxDocumentsPerEvent`, and only comments said so)*
- **A rule a later story must follow is a test, not a comment.** Check: grep the diff's comments for "must", "a
  later story" and "keep"; each rule there gets a test that fails when the next writer breaks it, such as an
  architecture test that lists the files writing a table, and a line in that story's backlog row. *(architect review of
  ST-051 slice 4b, 2026-12-17: 0054 relied on every writer of `business_categories` also updating the business row, and
  only its comment said so; architect hook on ST-121, 2026-12-29: 0058 and 0086 asked it of whoever takes VERIFIED away,
  now `BusinessVerificationWritesTests`)*
- **Test cleanup removes every row the code under test writes.** Check: for a test base's cleanup, follow the code
  under test into every table it writes, its state and bookkeeping tables included, and delete from each; a row left
  in the shared database changes what the next run sees. A test that adds rows or statistics for itself alone
  removes them in a `finally`, so a failing step doesn't leave them for the next test (architect review of ST-060
  slice 6, 2026-12-20: the EXPLAIN test's 5,000 rows; again, architect hook on ST-115 slice 1b, 2026-12-26: 501 role rows
  and a claim's seed. Grep a new test for `DELETE FROM` and `DeleteAsync` outside a `finally`). *(architect review of ST-051 slice 4b, 2026-12-17: the
  publication tests left `search.search_index_state` rows behind; full coverage run of ST-060 slice 2, 2026-12-18: the
  offer tests left PUBLISHED businesses named as another test's draft, which then met them in its duplicate check and
  in the availability refresh's public branches; `OfferApiTestBase` now archives them when a test ends)*
- **A race test waits on its own sessions, with the helper that exists.** Check: a race test waits with
  `DatabaseLocks.WaitUntilBlockedByAsync` (sessions blocked by the first connection's PID), never for any lock wait
  in the shared database, where a parallel test's wait passes it; grep the test project for a helper before writing
  one. *(architect review of ST-051 slice 4b, 2026-12-17: the fix first added a private copy of that helper)*
- **A startup check reads the value, not only that the setting exists.** Check: for each setting a startup check
  guards, a test gives it `"0"`, a negative and a non-number, and each must stop the start, as the setting's own
  reader would. *(architect review of ST-051 slice 4c, 2026-12-18: the refresh queue's check passed a concurrency of
  "0", whose jobs would never run)*
- **A job that tolerates a vendor's failure catches only the failures its adapter lets through.** Check: a
  `catch` that turns a vendor failure into a warning names the exception types (`HttpRequestException`,
  `TimeoutException`, `ExternalCallRejectedException`), and a test shows another exception still fails the job.
  *(architect review of ST-051 slice 4c, 2026-12-18: `catch (Exception)` would have logged a coding error as the
  web's failure)*
- **A number a provider types into a public field can be a phone number.** Check: each free numeric value that is
  shown publicly (an attribute, a quantity that becomes public) has a range and a decimal limit, and a test sends
  `9845012345` and expects a refusal. *(security code review C-2 of ST-060 slice 1, 2026-12-18: NUMBER attributes took
  any decimal)*
- **An error names the field only by a name the server chose.** Check: where a field name in `errors[]` is built from
  the request (a map key), use it only when it matched a known name; otherwise name the parent field, and a test sends
  a key holding a phone number and finds it nowhere in the answer. *(security code review C-3 of ST-060 slice 1,
  2026-12-18: an unknown attribute key came back as `attributes.<key>`)*
- **Text from JSON may be unreadable.** Check: a body read as a `JsonDocument` is checked for strings and names
  `GetString` can read (an escaped lone surrogate parses, then throws), and a test sends an escaped `D800` as a value
  and as a name and expects 400, not 500. *(security code review C-6 of ST-060 slice 1, 2026-12-18)*
- **A rule narrowed in one place is narrowed wherever its condition is written.** Check: when a permission or a
  "this is a draft" condition changes, grep the SQL and code for the old condition (`verification_status <>
  'VERIFIED'`, `publication_status = 'DRAFT'`) and change or list each copy, with a test per copy. *(security code
  review C-4 of ST-060 slice 1, 2026-12-18: the creator rule was narrowed in `ProviderScope`, but the geocode
  look-up's draft query kept the old one; architect hook review of ST-053 b0a, 2026-12-19: API-40.1's draft query
  left out "nobody owns it")*
- **A stricter validator meets the rows the old one let in.** Check: when a shared validation rule gets stricter, or a
  list it checks against loses an entry, name what happens to stored values that passed the old rule (refused on
  their next save, flagged, or rewritten), write it in the developer notes, query the stored data for them before the
  change ships, and have a test that saves something else on such a row. *(architect review of the ST-060 slice 1
  contact-text fix, 2026-12-18; architect hook on BUG-103, 2027-01-01: a business in a category that gets hidden could
  save nothing at all)*
- **A test of a filter by id has another row the filter must leave out.** Check: a test that reads one item by id
  (a single-item GET, a lookup) arranges a second row that would also match without the id condition, and asserts
  the right one comes back. *(guard break of ST-051 slice 5, 2026-12-18: the item GET's test still passed with
  `branch.id = @branchId` removed, because the database held one flagged branch)*
- **A parameter that may be null carries its type in the SQL.** Check: grep the diff's SQL for `@name IS NULL`
  and `coalesce(@name`; each reads `@name::<type>`, so the statement doesn't depend on another use of the
  parameter for its type. *(architect review of ST-051 slice 5, 2026-12-18: `TouchAsync`'s `CASE WHEN @reason IS
  NULL` was typed only by the `coalesce` beside it)*
- **A test helper that hands out unique values has room for every run to come.** Check: a helper that makes "new"
  phones, names or ids from a counter with a modulus or a short range asserts (or comments) its range against the
  number the full run uses today, with a wide margin; a slice that adds many tests checks it. *(full coverage run of
  ST-060 slice 1 merged with main, 2026-12-18: `AuthTestHost.NewPhone` wrapped after 1,000 numbers and 13 account
  tests found another user's consents)*
- **A cut-off one clock computes and another clock checks keeps a margin between them.** Check: where a job selects
  rows by a cut-off from the app's clock and a trigger or constraint refuses rows by the database's `now()` (a
  retention floor, an expiry), the configured value is refused at start unless it sits a margin (a day) away from the
  database's limit, with a test at the limit itself. *(security code review C-10 of ST-060 slice 2, 2026-12-18: a
  retention equal to the trigger's floor would have stalled the purge on a few seconds of clock skew)*
- **What a filter hands its handler is read as possibly missing.** Check: a handler that reads `HttpContext.Items`
  (or any value an earlier filter or middleware leaves) uses `TryGetValue` and a type test, answers as the filter
  would (the 404) when it is missing, and a test calls the handler with empty items. *(architect review of ST-060
  slice 2, 2026-12-18: the confirm and create handlers cast `Items[...]!`, a 500 if the filter were dropped or
  reordered)*
- **A job that queues its own next batch says what two overlapping chains do.** Check: for a recurring job whose
  continuations carry no dedup key, the class comment states what happens when a chain outlives its window and the
  next starts (idempotent steps, `SKIP LOCKED`, nothing taken twice), or the window is carried in the payload and an
  older chain stops. *(architect review of ST-060 slice 2, 2026-12-18: the daily purge's chains could overlap with no
  word on why that is safe)*
- **A row type's field for a `date` or `time` column is `DateOnly` or `TimeSpan`, and a test reads it with a value.**
  Check: for each new Dapper row property, look up its column's type in the migrations; a `date` read into
  `DateTime` fails only when the value is set, so a test reads a row where it is. *(coverage run of ST-053 b0a,
  2026-12-19: `BusinessProfileRow.ReopensOn` was `DateTime?`, and API-40.4's GET of a business closed with a reopening
  date answered 500; no test had set the date)*
- **A rule keyed on one status value says what every other value does.** Check: for each `status == X` that picks a
  path (`== VERIFIED` for "reviewed"), list the enum's other values, say which path each takes and why, and test the
  one a later story can produce (REVOKED). *(architect hook review of ST-053 b0a c5ce6afc, 2026-12-19: a REVOKED
  business with an active owner took the draft path, so a rename went public unreviewed and unaudited)*
- **A comment that a field "may be cleared" names how a client clears it.** Check: for each PATCH field, a test sends
  JSON null and asserts what is stored; when null means "keep", no comment, migration header or doc says the field
  can be cleared. *(architect hook review of ST-053 b0a c5ce6afc, 2026-12-19: 0058 said the owner clears the Kannada
  name, and API-40.4 had no way to)*
- **A test that runs one bounded batch first empties what other tests leave in it.** Check: for a test that calls a
  batch step once (the dispatcher's 100 oldest events, a job's page) and asserts on its own row, its setup removes or
  marks done every other pending row the shared database may hold, and a check with more leftovers than the batch
  size fails without that setup. *(CI on ST-060 slice 2 after merging main, 2026-12-19:
  `OutboxDispatcherTests.A_consumer_receives_the_whole_envelope_once...` found its event outside the batch, behind
  the `OfferingChanged` and other events earlier API tests leave pending; the full coverage run of ST-053 b0b found
  the same, 150 seeded events made 8 of its 16 tests fail; architect hook review of ST-053 b0b cba4c659: the clear is
  global, so it is safe only while one test runs at a time, which `PostgresCollectionTests` now checks)*
- **A fan-out through a public view also reaches what has left the view.** Check: where an event's handler finds the
  rows to rewrite or delete through a `v_public_*` view, the lookup also takes the rows already written from them
  (the documents, the cache entries), and a test makes the parent leave the view (suspend, archive, unpublish) and
  sees the derived rows go. *(security code review of ST-060 slice 3, 2026-12-19, C-13: a SUSPENDED business's
  branch and offer documents were never deleted, because the view no longer listed its branches)*
- **Reads run side by side multiply the connections a request holds.** Check: before a `Task.WhenAll` over reads that
  each open a pooled connection, count the connections one request then holds against the admission limit and the
  pool size (DEC-025), and run them one after the other unless a measurement says the latency matters. *(security
  code review of ST-060 slice 3, 2026-12-19, C-16)*
- **A condition the design gives a slice is a test in that slice.** Check: before review, list each numbered
  condition the design sets for the slice (§23.7's Q6 conditions here) and name the test that holds each, even when
  today's code meets it without trying. *(search-relevance review of ST-060 slice 3, 2026-12-19: no test held Q6's
  first condition; BUG-043, 2026-12-27: two items of ST-042's design, the home's data and the shared picture, were never built)*
- **What an event hides comes back without waiting for the next event.** Check: for each state a delivery sets that
  takes something out of view until a job finishes (hidden, paused, locked), the design or runbook names how it
  comes back when the job dies: a sweep, or an alert with the operator's query and fix. *(architect review of ST-060
  slice 3, 2026-12-19: a dead branch offer reindex left a quiet branch's offers hidden with no limit)*
- **An index built without `CONCURRENTLY` names the deploy order that keeps it short.** Check: a migration's plain
  `CREATE INDEX` on a table that can grow says, in the migration and the runbook, which step it must run before, and
  what an environment past that step does instead. *(architect review of ST-060 slice 3, 2026-12-19: 0060's
  `ix_sd_business` is quick only before the first OFFER rebuild)*
- **A value read back from a client's token is untrusted input to every layer it reaches.** Check: a cursor, a
  state token or any value the server wrote and the client returns is checked against what the server could have
  written (length, character set, well-formed text) and against what the store refuses (a NUL in Postgres `text`),
  with a test for each that answers 400, never 500. *(security code review of ST-060 slice 4, 2026-12-19, C-17: a
  forged cursor title with `\u0000` reached Postgres)*
- **A rule that discounts a value discounts everything computed from it.** Check: where a reader treats a stored
  value as none (S-9's confirmations before a management change), every ORDER BY, filter and count over that value
  applies the same rule, with a test where the discounted value would otherwise win. *(security code review of
  ST-060 slice 4, 2026-12-19, C-19: the profile's preview was ordered by confirmations it showed as none)*
- **A new guest endpoint is named in the list of guest endpoints.** Check: a change that adds `AllowAnonymous` adds
  the route to `ConsentGateTests.Only_account_management_skips_the_gate_and_only_guest_endpoints_are_public`, with
  its story and API id, and runs that test before the full gate. The same for a new write under `/v1/provider`, in
  `SuspendedProviderWriteTests`, and for a new read of a signed-in person, in `RequestLimitTests`. The self-check lists
  new routes when these tests didn't change. *(ST-060 slice 4, 2026-12-19: the full run failed on the two offer reads
  missing from the list; again in ST-071, 2026-12-26: CI failed twice, on each list in turn, so the check is now a
  machine's)*
- **Before a push, run every test project that is quick, whole.** Check: `ApiTests`, `ArchitectureTests` and `UnitTests` take
  a few minutes together, even on a busy laptop; only the integration tests are run by name. *(ST-071, 2026-12-26: `ApiTests` wasn't run for a
  story that added eight routes, and CI found the missing list)*
- **A refusal that changes state is a privileged write: it audits and announces like a decision.** Check: for each
  error path that commits (a drop, a clear, an expiry found on the way), the same transaction writes the audit row
  (ARC-05) and the event a later story needs, and its test asserts both. *(architect hook review of ST-053 b0b
  cba4c659, 2026-12-19: a decision on a business no longer VERIFIED cleared the owner's rename with no audit row and
  no event, and the test asserted there was none)*
- **Two refusals with one status get two codes when the client does different things next.** Check: for each status
  an endpoint answers for more than one reason, list what the client does for each; when they differ, each reason has
  its own problem `code` and the client test maps each. *(architect hook review of ST-053 b0b cba4c659, 2026-12-19:
  a dropped rename and a changed one were both 409 `conflict`, so the console told staff to reload a rename that no
  longer existed)*
- **A new value of an event field goes into the contract as a named constant.** Check: when a payload field gains a
  value, the `*.Contracts` project lists every value as a constant with a summary of what a consumer does for it,
  and the design's event entry names them all. *(architect hook review of ST-053 b0b 7b104bf1, 2026-12-19:
  `BusinessRenameDecided.decision` gained `DROP`, written only in a comment, so ST-070 could have read it as a
  REJECT)*
- **A reflection guard says what it cannot see.** Check: a test that scans the assembly for a rule (a collection, an
  attribute) matches subtypes (`IsAssignableTo`) and inherited members, and its summary names what it misses.
  *(architect hook review of ST-053 b0b 7b104bf1, 2026-12-19: `PostgresCollectionTests` matched the fixture type
  exactly and didn't say which classes it would miss)*
- **A web test of a changed state renders again, into a receiver that is still there.** Check: each `rerender` in
  a component test gets a newly built element (`rerender(tree())`, never a constant), and each "drops a late answer"
  test leaves mounted whatever the answer would have changed, then asserts its old value. Break the guard and watch
  the test fail. A branch page's details are dropped, and the page kept, by a move to another branch; a person's
  sign-in remounts the whole page. *(self-check of ST-053 slice b, 2026-12-19: a late-save test re-rendered a
  constant element and two late-answer tests unmounted the whole tree, so none of the three tested what it named;
  ST-053 follow-ups, 2026-12-21: a late-reload test switched the person, which remounted the page, and passed with
  the old code until a mutation showed it)*
- **A new web screen meets the screen checklist in every state, not only when loaded.** Check: for each state
  (signed out, loading, slow, refused, empty, loaded) a test or a look at 320 px confirms a header with the language
  switch, its own `<title>`, a skeleton rather than a word while loading, 48 px targets (`globals.css`), and no
  control that navigates on change (WCAG 3.2.2: a select waits for a button). A status line's `role="status"` region
  is in the page before its text arrives. *(UX review of ST-053 slice b, 2026-12-19, U11, U12, U16–U19, U21)*
- **Copy that shows a number, a time or a name handles each value it can get.** Check: a test for 0, 1 and many of
  each count (in both languages' plurals), a time from `Intl` in the page's language with no wait made up when the
  API sends none, and a name in the page's language, with the API asked for that field if it lacks it.
  *(UX review of ST-053 slice b, 2026-12-19, U13, U15, U22, U23: "all 1 branches", every old status counted, raw
  seconds, English names on a Kannada page)*
- **Every field and code the API can refuse has a place on the form.** Check: list the `errors[].field` values the
  endpoint's rules can send; each is shown under its control, and any other is said by the general line, with a test
  for one of each. *(UX review of ST-053 slice b, 2026-12-19, U20: a refused reopening date showed nothing)*
- **A change to a shared helper is tested through every caller.** Check: before running only the story's tests, grep
  the helper's callers (`grep -rn "Helper(" src`) and run the test classes of each. *(ST-053 slice b, 2026-12-20:
  `ProviderErrors.ContactDetails` gained `errors[]` for the business form, and the special-hours note's tests,
  which expected none, failed only in the full coverage run)*
- **A field or code a client reads is written into `ReqSec/03` in the same change.** Check: for each property added
  to a response DTO and each new code in `errors[]` or `code`, grep `ReqSec/03` for its name; a name found only in a
  design doc is added to the endpoint's row or to §4.2. *(architect hook review of ST-053 slice b, 2026-12-20:
  `nameKn`, `publishedBranchCount` and the provider field codes were only in the design and the coverage map)*
- **A list that reads one item per call is a decision, written down.** Check: for each loop or `Promise.all` that
  calls the API once per item, the developer notes name the bound and the batch read that would replace it.
  *(architect hook review of ST-053 slice b, 2026-12-20: the profile names up to 10 categories one call each)*
- **A second way to write a row runs the first way's checks.** Check: a path that writes rows another path already
  validates (a copy, an import, a template) builds the same request and runs the same field and category rules on
  the locked rows, with a test where a rule changed after the source was written. *(architect review of the ST-060
  slice 5 design, 2026-12-19, finding 1: the draft copied stored columns as they were, so a source written before a
  category or rule change would make a draft that create refuses)*
- **A check across two resources reads both before it answers.** Check: when a request names two rows that must
  belong together (two branches of one business), the first unlocked check reads both on one connection and
  compares them before any key or shape check, and the transaction compares again before the second lock. *(architect
  review of the ST-060 slice 5 design, 2026-12-19, finding 2: the draft checked each branch on its own, so two
  businesses' rows could reach the transaction and be locked against §14's order)*
- **A new limit bounded by another setting has a default that follows it.** Check: when a start-up rule ties one
  setting to another (`MaxOffersPerCopy ≤ MaxOffersPerBranch`), lowering the other alone still starts the host, with
  a unit test of that case, and the bounded one isn't fixed in appsettings. `self-check.sh` lists every added rule
  that bounds a setting by another, to confirm. *(ST-060 slice 5, 2026-12-20: the full gate failed in two tests that
  set `MaxOffersPerBranch` below the copy default of 50. Repeated in slice 6, 2026-12-20: `MaxModelCandidates` (50)
  was validated against `RankCandidateLimit` and three integration tests that lower it failed to start the host)*
- **A test that compares the app's clock with the database's moves the app's clock first.** Check: in an
  integration test where one row's time comes from `TestClock` (frozen at host start) and another's from SQL
  `now()`, the test calls `host.Auth.Clock.Advance(...)` before the second write, and the test fails when the guarded
  comparison is removed. *(BUG-019, ST-053 f0, 2026-12-20: the denied-appeal regression test passed with the bug in,
  because the frozen clock put the appeal before the decision)*
- **A Dapper positional record lists its parameters in the order the SQL selects its columns.** Check: when a column
  is added to a query read into a positional record, it is added at the same place in both, and a test reads the
  row. *(ST-053 f0, 2026-12-20: the new `ClaimRow` fields sat in another order than their columns in the SELECT,
  and every claim read answered 500)*
- **A design that runs on data checks the data exists.** Check: for every vocabulary, seed or setting a new path
  depends on (BRAND synonyms, a corpus field), the design names the migration or seed that holds it, found by a
  search of `infra/db/migrations`, `perf/relevance` and the test seeds, or adds one. *(search-relevance review of
  the ST-060 slice 6 design, 2026-12-20, SR-1 and SR-2: the exact-model arm needed BRAND synonyms and corpus
  identity keys, and neither existed, so the arm could never run)*
- **A value read once for many rings is recomputed for each ring.** Check: when a read moves from per ring to once
  a search, every column that depended on the ring's radius (`distanceKm`) is worked out again for each ring, with a
  test of a document on the ring's edge. *(architect second-round review of the ST-060 slice 6 design, 2026-12-20,
  R2-1)*
- **A backslash in code is written by the editor, not through a script's string.** Check: code that holds a
  backslash (an escape, a pattern, a path) is written with the Edit tool or a raw string, and before the commit
  `git diff | grep '^+' | grep -F '\'` lists every added backslash, each compared with the intent; every escape has a
  test that fails without it. *(ST-060 slice 6, 2026-12-20, found in the self-check: a Python string turned
  `ESCAPE '\'` into `ESCAPE ''`, which turns escaping off and which no test saw, since compaction leaves no wildcard
  in a key; earlier in the slice one turned `\b` into a backspace)*
- **A public method checks the input its callers guard today.** Check: for each new public or internal method that
  indexes, divides or casts by a parameter, the method itself refuses the values that would throw something less
  clear (`ArgumentOutOfRangeException.ThrowIfLessThan`), with a test, rather than relying on one caller's `if`.
  *(architect review of ST-060 slice 6, 2026-12-20: `RecordExactModel` read `KeyCounts[-1]` for 0 keys, stopped
  only by `CandidateFinder`'s `HasModelSearch`)*
- **A broken guard counts as caught only when the build passed.** Check: a mutation that writes `if (false)` (or any
  constant condition) is caught by the compiler's unreachable-code error, not by a test; break a guard with a
  condition the compiler can't fold (`claimId == Guid.Empty`, another user's id), and read the run's output for
  `error CS` before calling it caught. *(ST-053 f0, 2026-12-20: three guards were first reported caught by a build
  error; redone, one of them survived until its test used a name nothing else matched)*
- **A check added in front of another leaves the other a test of its own.** Check: when a new guard runs before an
  existing one (a probe before a lease, a status check before a lock), name the case where only the later one
  fires, usually a race, and give it a test that holds the gap open with a database lock. *(full coverage gate of
  ST-053 f0, 2026-12-20: S-40's probe left the create's lease refusal reachable only in a race, so one branch was
  missed; a `DateTime?` that SQL could never send null was the other)*
- **Two times that are compared come from one clock.** Check: for each new comparison of two stored times, find where
  each is written; when one is the app's clock and the other the database's `now()`, write both from the database
  (`clock_timestamp()` when the write follows a lock wait), with a test where the second write waits on a lock
  while the first is made. A margin is the fallback, never an argument that the times are far apart. *(architect
  hook review of ST-053 f0 1b062b2a, 2026-12-20: an attach's app time was compared with a request's database time,
  so an attach seconds after a request could count as before it)*
- **A lock added to a path says, beside it, what the path locks after it.** Check: for each new `FOR SHARE`,
  `FOR UPDATE` or advisory lock, the comment names the locks the same transaction takes later and the paths that
  take this one, and says why no cycle forms (CS-45). *(architect hook review of ST-053 f0 1b062b2a, 2026-12-20: the
  viewer's new `FOR SHARE` gave no reason it couldn't deadlock against the removal)*
- **A local format check proves something only when it can fail.** Check: run `dotnet format --verify-no-changes`
  from `backend/` with `--include` paths relative to `backend/` (`src/...`, `tests/...`), and once per task, put a
  stray space in one file and see the check fail. *(CI on PR #156, ST-053 f0, 2026-12-20: every local check had
  passed because the `--include` paths began `../backend/` and matched no file, so CI found 9 WHITESPACE errors)*
- **A read that failed is "unknown", never "none".** Check: where a screen combines two reads, for each choice it
  makes from the second (offer an action, skip a step, redirect), write the test where that read failed; the
  choice that a missing item would allow must not be offered. *(ST-053 slice f, found while writing tests,
  2026-12-20: home turned an unread claims list into `[]` and offered "Start verification" for a business that
  might have an open claim)*
- **A hook's "one at a time" guard is a ref, not the state it renders.** Check: for each `if (isSending) return` in
  a React handler or hook, call it twice in one `act` before a re-render and see the second refused; state read
  in a closure is the last render's. *(ST-053 slice f, found while writing tests, 2026-12-20: `useClaimAction`
  let two calls through before the button re-rendered disabled)*
- **A reload keeps what is on screen until its answer comes.** Check: for each `reload` or refetch a component
  starts, test the whole page (not the child with a mocked callback) through it, and see the child's status line
  and focus survive; never set the read to `null`/loading for a reload of the same item. *(UX review of ST-053
  slice f, U49, 2026-12-20: every reload of the claim unmounted the view, so "Added" and "File removed" were
  never announced and focus fell to `<body>`; J03 hit it as an upload that "timed out")*
- **A refused send is said to the person who can't see it.** Check: for each form with a client-side refusal,
  a test asserts where focus goes (the first `aria-invalid` field, or a summary); an error that only appears is
  silent to a screen reader. *(UX review of ST-053 slice f, U51, 2026-12-20: six forms showed their errors
  with focus left on the button)*
- **A path rule written for one router matches the way the other router does.** Check: for each path list kept in
  two places (`next.config.ts` `headers()` and the middleware matcher, or a regex), test a path in another letter
  case and with a trailing slash in both. *(security review of ST-053 slice f, S-45, 2026-12-20: `headers()`
  ignored case and the matcher didn't, so `/Provider` got no policy at all)*
- **Only the answers that mean "done" count as done.** Check: for each outcome mapped to success (removed, sent,
  saved), list the statuses that reach it and write a test for each status that must not, e.g. 403 next to 404.
  *(security review of ST-053 slice f, S-49, 2026-12-20: a 403 on removing a file said "File removed")*
- **A test that lists a config is changed with the config.** Check: after editing a matcher, a route table or a
  header list, grep the tests for its old entries before running only the tests you added. *(ST-053 slice f,
  2026-12-20: the S-45 matcher change left `middleware.test.ts`'s matcher listing failing until the full run)*
- **A write that a person change must stop takes the person as a required argument.** Check: the API module's
  write functions have a required `guard: CallGuard`, so `tsc` refuses a call without one; a test changes the
  signed-in person between the click and the send and sees nothing sent. *(security review of ST-053 slice f,
  S-48, 2026-12-20: only the upload chain had the guard, so a create during a token refresh could land in another
  person's account)*
- **Every path frees what it adds, a fallback and an effect's cleanup too.** Check: `git diff | grep addEventListener`;
  for each hit a test spies `addEventListener` and `removeEventListener` on the target and finds nothing left once the
  result settles or the component goes. `{ once: true }` frees it only if the event comes. *(architect hook review of
  ST-053 slice f 5d777f1f, 2026-12-20: `firstSignal`'s fallback left one listener per call on the page's signal; again,
  architect hook on BUG-050 fbd47c9f, 2026-12-29: `readOut`'s cleanup took its line away and left the listener)*
- **A dialog closes on success, not on any ending.** Check: for each `.then(() => close())` after an action, a
  test makes the action refuse and sees the dialog still open, with the refusal inside it. *(architect hook
  review of ST-053 slice f 5d777f1f, 2026-12-20: the withdraw sheet closed on a refusal, leaving the line behind
  an inert page)*
- **A status line is cleared by the next action, whichever control starts it.** Check: for each `role="status"`
  line, a test runs a different action after it and sees the line go, and the same action twice and sees the line
  cleared between (a MutationObserver's records). *(architect hook review of ST-053 slice f 5d777f1f, 2026-12-20:
  "File removed" stayed beside a later "Added")*
- **A form that switches between a private and a public kind keeps a value per kind.** Check: for each choice that
  makes a field public (a location type, a visibility toggle), a test types into the private kind, switches, and
  sees the public field empty, then switches back and sees the private value kept. *(security review of ST-053
  slice c1, S-61, 2026-12-20: a home address typed under "Service area only" became the shop's public address)*
- **After an Idem write commits, the answer is stored whatever happens on the way to it.** Check: in each Idem
  handler, every await after the write's service call takes a bounded token of its own (not `RequestAborted`,
  and not `CancellationToken.None`, which can wait for ever) and falls back to a smaller answer when the bound
  ends, and on any other failure of that read (a throw, a cancel from inside it); one test hangs the request up
  after the commit, one makes the read stuck and one makes it throw, and each sees the retry with the same key
  replayed, not written again. *(architect hook review of main's c1 code, 2026-12-21: only the bound's cancel was
  caught, so a taxonomy reload that threw freed the key; security review of ST-053 slice c1, S-62, 2026-12-20: naming
  the localities with `RequestAborted` freed the key on a hang-up, so a retry made a second branch; architect
  hook review of 49fa32c7, 2026-12-21: the first fix, `CancellationToken.None`, could hold the key IN_PROGRESS
  behind a stuck reload)*
- **A test of a stored shape goes through the endpoint and reads the store.** Check: a replay-shape or redaction
  test sends the request and reads the stored row; calling the shape function directly is a unit test of that
  function, not of its wiring. *(security review of ST-053 slice c1, S-63, 2026-12-20: removing the shape from
  `PublishMyBranch` still passed)*
- **A field added to a DTO is filled on every endpoint that answers it.** Check: grep `Produces<TheDto>` and every
  service returning `Result<TheDto>` across all endpoint files, not only the one being changed, and run the
  module's full integration tests before the commit. *(ST-053 slice c1, 2026-12-20: the locality names were added
  in `BranchEndpoints` but not to API-40.10's answer in `BranchScheduleEndpoints`, so its answer no longer equalled
  API-40.7's read; the full suite caught it)*
- **A protection an endpoint opts into gets a test that lists every endpoint needing it.** Check: when a guard is
  an argument or a metadata entry a new endpoint can leave out (a replay shape, a permission, a cache header), a
  test walks `EndpointDataSource` for every endpoint that needs it by what it answers, fails on one without it,
  and fails on one it can't classify (no declared answer), so an undeclared endpoint isn't skipped in silence.
  *(architect hook review of ST-053 slice c1 49fa32c7, 2026-12-21: `IdempotencyReplayShape` was opt-in, so the
  next Idem endpoint answering a private address would have stored it; review of 7d02aa5a: the first test
  skipped an endpoint that declared no `.Produces<T>()`)*
- **A design's claim about an existing API is checked in its code.** Check: for each built endpoint a design
  leans on (Idem, If-Match, a field, a limit), the design cites the file and line that does it, read for this
  design, not the requirement's table. *(architect review of the ST-054 design, 2026-12-20: the draft said API-40.12
  honours an Idempotency-Key; 03 marks it so, but the built endpoint reads no key)*
- **A file put back after a deliberate break is newer than the build that broke it.** Check: a break-and-test script
  touches each restored file (`os.utime`) and ends with a `--no-incremental` build, and the new tests pass on that
  build before any result is trusted. *(ST-054 backend, 2026-12-20: `shutil.move` restored files with their older
  time, MSBuild kept the broken binaries, and the later checks and a test run ran on them)*
- **A contract states the transaction it runs in.** Check: every new `*.Contracts` method that reads on a caller's
  connection takes the caller's `DbTransaction?` and passes it to each command, and a caller inside a transaction
  passes it; nothing relies on Npgsql running a command in the connection's open transaction by itself.
  *(architect hook review of the ST-054 backend, 2026-12-20: `IProviderOnboarding` ran inside a sign-in's
  transaction without being given it)*
- **A read added to a hot path names its index.** Check: each query added to sign-in, refresh, `/me` or search names
  in the developer notes the index it uses, read from the migrations, or adds one. *(same review: `/me` gained up to
  three reads)*
- **A token derived from a stored value says how it is derived.** Check: an opaque tag or cursor built from a column
  states, where it is built, the one form of the value it is built from, so another read path can't mint a different
  token for the same row. *(same review: the live-status tag from `DateTime.Ticks`)*
- **An "opaque" token is opaque.** Check: a tag, cursor or id the API calls opaque is hashed, signed or random, never
  a stored value in clear (a time, a counter, a row id), and a test asserts that value is not in it; when it reaches
  callers with less access than the value's own readers, it is hashed with the row's id. *(security review of the
  ST-054 backend, S-11, 2026-12-20: the live-status tag was `set_at` in ticks and reached a CATALOG_EDITOR)*
- **A precondition's answer is pinned behind the permission.** Check: for each new `If-Match` or other
  precondition, a test sends it, both stale and current, as every outsider of the BOLA matrix and as an unknown id,
  and expects the same 404 and no write; a refactor that checks it first must fail that test. *(same review, S-12)*
- **A flag computed from "the caller's rows" has an isolation test and one case per status.** Check: a test where
  another user holds every row that would make the flag true, on the same parent row too, and the caller's flag
  stays false; and a case for each status of the enum the rule reads, taken from the enum's own definition of
  "open", not from the design's list. *(same review, S-13; its tests found APPEALED left out of the onboarding rule,
  which `ClaimStatuses.Open` counts)*
- **A record number is taken when it lands on main, not when it is written.** Check: before a PR with a new
  `DEC-nnn`, `BUG-nnn` or `ST-nnn` merges, fetch `main` and search it for that number; on a clash, renumber in the
  branch every reference to the new record, and only those. *(ST-054, 2026-12-20: ST-054's DEC-059 and ST-053 slice
  f's DEC-059 were written the same day on two branches; ST-054's became DEC-060 at the merge)*
- **A screen that says "until {time}" changes at that time on its own.** Check: every widget that compares a stored
  end time with the clock (a live status, a countdown, an offer's end) rebuilds at the next such moment (a timer
  cancelled in `dispose`, as `RebuildAt`), and a widget test moves the clock past it and expects the ended wording
  with nothing else happening; reading `now` once per build is not enough. *(architect hook review of ST-054 m1,
  2026-12-20: Today kept "Busy until 2:00 PM" selected after 2:00 PM until something else rebuilt it)*
- **A new label that contains an old one breaks the old one's locators.** Check: when a control's name contains
  another control's whole name ("Sign out of all devices" and "Sign out"), search `web/e2e` and the tests for the old
  name, make each locator `exact: true`, and run the E2E specs of every page that shows the new control before
  pushing; Playwright's `name` matches a substring, Testing Library's doesn't. *(CI on ST-054 m1, PR #161,
  2026-12-21: the sign-in E2E failed on both projects)*
- **A store that a sign-out empties takes no write from the account that went.** Check: for each store the session
  clears (a queue, a cache), a test starts a write that resolves after the clear was asked for but before the
  session changed, and expects the store empty after the sign-out; "the account is still signed in" checked before
  the write is not enough, because the account ends only once the clear is done. *(ST-054 m2a, 2026-12-21, found
  while covering the notifier's guards: a tap that failed to connect during a sign-out was queued after the
  removal)*
- **A guard whose break fails no test is removed or given its test.** Check: break each new guard (an early return,
  a "still the same account" check) and run the suite; when nothing fails, find what already stops the case (a
  cancelled token, a rebuild) and either delete the guard or write the test that only the guard passes. *(same
  work: five account guards in the live-status notifier changed nothing, because the build's cancel token had
  already stopped the send)*
- **Who may write a per-account store is set by the session, not by its first reader.** Check: for a store that a
  sign-out clears, the session marks the account that may write it when it adopts one, and no read can mark one; a
  test reads it for a gone account after the clear and expects writes still refused. *(architect hook review of
  ST-054 m2a, 2026-12-21: the queue's first `entriesOf` made its caller the owner)*
- **A provider is watched in the state's `build`, never in a child's builder callback.** Check: search each new
  `ConsumerState` for `ref.watch` inside a `builder:` closure or a helper it calls, move the watch into `build`, pass
  the value down, and test that a change of the watched value shows. *(same review: SCR-MP-04 watched "offline"
  inside `RebuildAt`'s builder)*
- **"No test can tell them apart" is a claim, checked like any other.** Check: before writing that an order or a
  guard is untestable, write down each failure path it could change (a store write that throws, a second account)
  and try a test for each; only when every one passes both ways is the claim made, and the paths are named. *(architect
  re-review of ST-054 m2a, 2026-12-21: a refused Keystore write did tell the two orders of `ownedBy` apart)*
- **A check that uses the server's clock as last seen gets a fresh answer before it acts on its own.** Check: for
  each decision taken on a timer or on resume with "the server's time" (an offset from an earlier answer), a test
  sets the phone's clock back after that answer and expects the decision to wait for a new one; and code that runs
  inside a provider's change notification reads the changed state itself, not a provider derived from it.
  *(security review of ST-054 m2a, S-16, 2026-12-21: a change older than 15 minutes went without asking)*
- **Code that moves takes its regression tests with it.** Check: when a test file or a test is deleted with the code
  it covered, search the deleted tests' names for review IDs (`S-n`, `BUG-nnn`) and write each again against the new
  code, seen failing. *(same review, S-17: m1 S-2's test went with `QuickStatusNotifier`)*
- **A client component imports nothing that reaches the server.** Check: after adding an import to a
  `"use client"` file (or a module it imports), run `rm -rf .next && pnpm build` before the e2e; Vitest passes a
  client import of `next/headers` (through `server-api`), and only `next build` refuses it. Keep what a client needs
  in a module with no server import, as `lib/profile-names.ts`. *(ST-053 c2, 2026-12-21: `PreviewSection` imported
  the name helpers from `profile-api`, and the build failed after the unit suite passed)*
- **A web page that keeps an Idem write's answer knows what a replay leaves out.** Check: for each Idem endpoint
  whose replay is shaped (S-53's `WithoutPrivateAddress`), the page that takes its answer keeps the fields the shape
  drops from its own read, or reads again, and a test hands it the replayed shape. *(security review of ST-053 c2,
  S-65, 2026-12-21: a replayed publish emptied the page's private address)*
- **A scan for leaked fields judges by what the page knows, not by what the body says.** Check: a check that a body
  holds no private field takes its rules (the branch's type, the caller) from the page's own read, refuses a body
  that disagrees with it, and matches key names in any case and under their usual synonyms (`latitude`,
  `addressLine1`). *(same review, S-66)*
- **A refusal read as "maybe already done" names the codes that can mean it.** Check: a path that turns a
  refusal into a re-read (a 412, "not published") matches the status and the API's code for that one case, and a
  test sends another refusal of the same status (`forbidden`) and sees it said as it came, with no read. *(architect
  hook review of ST-053 c2, 2026-12-21: every refused hide said "changed by someone else")*
- **A cast a comment defends becomes a check.** Check: no `as` on a state or an answer that "can't be" another shape;
  narrow it, and when the other shape is unreachable from the UI, put the narrowing in a small exported function
  with its own unit test, so the 100 % gate still holds; a key built from a closed union is a `satisfies` map, which
  the build checks. `bash Skill/developer/scripts/self-check.sh` lists each added web cast. *(same review: `amend`'s
  `as { value: ProviderBranch }`; architect hook review of main's c2 code, 2026-12-21, a repeat: a search choice cast
  to a locality's and a contact kind cast to a copy key)*
- **A saved value the form can't hold is said, never dropped unsaid.** Check: for each field that reads saved data
  into a form, list the saved shapes the form has no place for (a WhatsApp number that is none of the phones) and
  give each a test that sees the form say it, and what the next save sends. *(architect hook review of main's c2
  code, 2026-12-21: such a number read as none, so the next contacts save deleted it)*
- **A character allowed inside a text is not a text on its own.** Check: for each character a rule lets through
  that shows nothing or nothing alone (a joiner, a mark, a dot), a test sends a value made only of it and sees it
  refused. *(architect hook review of main's ST-053 e0 code, 2026-12-21: a price unit of U+200C alone passed and
  showed as an empty unit)*
- **A notice about a field is that field's description.** Check: each message shown beside a form field (a
  warning, a note, an error) has an id the field names in `aria-describedby`, and its test reads it with
  `toHaveAccessibleDescription`, not from the section's text. *(architect hook review of 50a525b4, 2026-12-21: the
  unmatched WhatsApp notice was a bare paragraph, so a screen reader on the choice never said it)*
- **A write's effects on the page come after its late-answer drop.** Check: nothing inside the callback given to
  `writes.run` (or any guard that drops a late answer) changes the page's state; it returns what it found, and the
  caller applies it once `run` gives an answer. A test moves away mid-write and sees the next page kept. *(architect
  hook review of main's c2 code, 2026-12-21: a 412's reload called `onSaved` inside the callback, past the drop)*
- **While a section saves, every control that changes its draft is disabled.** Check: list each button and field
  that writes the section's draft, a notice's Undo included, and the "one write at a time" test asserts each
  disabled while the save is held. *(architect hook review of main's d code, 2026-12-21: the copy notice's Undo
  stayed enabled, so its draft was dropped by the save's answer)*
- **A retry sends what the page shows now, or isn't offered.** Check: for each "Try again" kept from an earlier
  attempt, a test changes the form after that attempt and expects the retry gone (or sending the new values), so an
  old body is never sent under a new key. Run `grep -n "onChange" ` on each component that shows a kept
  attempt's Try again: every input listed there drops that attempt (`forget`) or is named in the test.
  *(security review of ST-053 d, S-73, 2026-12-21: a retry published the note from before an edit; again in the
  security review of ST-053 e1, S-88, 2026-12-22: a lost stock save's Try again sent the stock chosen before)*
- **A page's mirror of a server rule takes the server's character set, and its test names the edges.** Check: for
  each pattern copied from a server validator (control characters, phones), a test sends the first and last
  character of every range the server refuses, and one just outside, against the page's check. *(same review,
  S-74: U+0080–U+009F passed the page and drew the wrong refusal)*
- **A comment that says what the API answers is checked against the handler.** Check: for each client comment
  naming a status code or an outcome ("a started row is 409"), open the endpoint's service and quote the line
  that answers it; when a review doubts one, the handler decides, and the comment cites it. *(architect hook review
  of ST-053 d, 2026-12-21: `removeSpecialHours` said a started row was refused, while the API ends it early)*
- **A list cut to a limit says it was cut.** Check: each `slice(0, MAX)` on something the user chooses from has a
  test with more than MAX and a line naming how many were left out. *(same review: other branches capped at 50
  silently)*
- **A page's rules for one screen hold on its sibling.** Check: when a new page copies a heading, a title or a name
  from a sibling (the hours and status pages), grep the sibling for `lang=` and the title's ending and repeat both,
  each with its test. *(same review: the status page's name lacked `lang="kn"`; the weekly-hours tests found both
  titles without " – itsNearby")*
- **A callback that outlives its screen goes when the screen goes.** Check: for each SnackBar action, timer or
  listener a `State` hands to something longer-lived (the app's `ScaffoldMessenger`, a provider), give it an owner
  with the screen's lifetime (a SnackBar on the screen's own `ScaffoldMessenger`, a timer cancelled in `dispose`)
  rather than cleaning up on one way out, and test each way out: Back with and without edits, a route replaced.
  *(architect hook reviews of ST-054 m2b1, 2026-12-21: the copy's 10 s Undo stayed on Today and would have called
  `setState` on a disposed editor; the first fix cleaned up on the pop, then cleared the app messenger's current
  SnackBar, which may be another screen's)*
- **A refusal is shown on a field the user can see, or under the button.** Check: for each mapping of an API's
  `errors[].field` to a form field, list the fields the form hides in some state (times for a closure, a section
  switched off) and the ones it has no field for; each goes under the submit button as the general refusal, with a
  test that sends it in that state and finds the text. Map the refusal from the form as it was sent, and show it
  on that field only if the form still shows it when the answer comes; a test edits the form while the request is
  held, both ways (a field shown since, a field hidden since). *(architect hook reviews of ST-054 m2b2,
  2026-12-21: an unknown field or a closure's `opensAt` went to the hidden times, so Add did nothing visible; then
  times sent and hidden by a switch to Closed before the refusal came)*
- **A test file is text.** Check: after writing test data with control or invisible characters through a script,
  `grep -cP '[\x00-\x08\x0b-\x1f\x7f]'` on the file finds nothing and `git diff --numstat` shows numbers, not
  `-`. Write such characters as escapes (`'\u0085'`), and write a script that holds backslashes to a file rather
  than through a shell heredoc, which can turn them into the characters. *(same review: raw C0, DEL and C1
  characters in the S-74 test made git store it as binary, so it couldn't be reviewed)*
- **A tool can write an escape as the character itself.** Check: `bash Skill/developer/scripts/self-check.sh` lists
  every added line holding a control or bidi character, a zero-width space or a byte-order mark; write each as an
  escape, from a script that builds it (`chr(92) + "u202E"`), and run `file` on any file sed touched (Git Bash
  `sed -i` turns CRLF into LF). *(ST-053 e0, 2026-12-21: the Edit tool wrote the `\u200E`, `\u202A`–`\u202E` and
  `\u2066`–`\u2069` of a new regex and its tests as the invisible characters, which is the "Trojan source" risk the
  rule exists to refuse; four mutations then found no pattern to break; again in ST-053 e1, 2026-12-22: the Write
  tool wrote the `\u202E` of a page test as the character, which the self-check found)*
- **A mutation that doesn't compile caught nothing.** Check: the mutation script tells a build error from a failed
  test and reports it apart; replace a condition with one the compiler can't fold (`text.Length < 0`), never with
  `false`. *(ST-053 e0, 2026-12-21: two "caught" were CS0162 unreachable-code errors)*
- **A filter that says "what the answer shows" has a case for each branch of the answer's rule.** Check: for each
  list filter that mirrors a DTO's rule, list the rule's branches (here: a service, a tracked category, an untracked
  one with a stored value, one without) and give each a row in the filter's test with its answer read beside it.
  *(architect hook review of ST-053 e0, 2026-12-21: an untracked category's stored stock had no case, so the claim
  went unproven)*
- **A shared message is read on the screen that reuses it.** Check: for each common string (`mpCommon*`,
  `wp.common.*`) a new screen shows, read its English for a noun of the screen it was written for ("this
  branch"); if it has one, give the new screen its own key (copy the web's wording and draft when there is one),
  and a test asserts the new screen's text without that noun. *(architect hook review of ST-054 m3a, 2026-12-21:
  a claim nobody could see said "We can't find this branch")*
- **A size test measures what is drawn.** Check: a test of a button's 48 dp height measures its `Material`, not
  the button widget, which Flutter pads to 48 dp for taps whatever it looks like; break the style and see the test
  fail. Give a screen's actions one shared style, so a new one can't be left out. *(same review: Send appeal and
  Go to Today were 40 dp tall beside 48 dp Withdraw; the first size test passed without the fix)*
- **A widget a second feature needs moves to a shared folder first.** Check: `grep -rn "import '\.\./[a-z]*/.*show"
  mobile/lib/features` lists no widget one feature takes from another's files; a shared one lives in
  `features/provider/common/` with a comment that names no single screen. *(architect hook review of ST-054 m3a's
  fix, 2026-12-21: the claim and special-days screens took `LoadFailed` from the hours editor, whose comment still
  said "a schedule read")*
- **A rights check reads the field the API fills.** Check: for each check of what a person may do, open the
  API's DTO builder for that field (`BusinessProfileRow.ToDto` for API-40.4) and see the values it can hold; a test
  builds the person from a fixture with those values only. *(ST-053 e1, 2026-12-22: the catalog read
  `permissions`, which 40.4 fills with `business.profile.edit` alone, so a catalog editor could edit nothing; the
  rights now follow the roles, as `ProviderScope.Grants` does)*
- **A "done" check compares a value that was read.** Check: for each `a === b` that decides success after a read
  that can fail, both sides are present first (`latest !== undefined && ...`); a test makes the read fail and sees
  no "done". *(ST-053 e1, 2026-12-22: a lost answer re-read nothing, and `TARGET_STATUS[part] === latest?.status`
  matched `undefined === undefined`)*
- **A guard whose removal changes nothing isn't written.** Check: for each guard (an isMounted flag, a check that
  an index still holds an id), break it and run its test; if no test can fail, because React already drops a state
  update after unmount or the caller never reaches the case, delete the guard rather than write a test that can't
  fail. *(ST-053 e1, 2026-12-22: three such guards and their tests were removed after mutation found nothing to
  catch)*
- **An e2e query is scoped to the page's own region.** Check: each `getByRole("status")` or `getByText` in a
  provider e2e is scoped to the region or row it means; the provider shell keeps its own status, and a row's
  select holds every stock word. *(ST-053 e1, 2026-12-22: two e2e checks that passed as unit tests met a second
  status and an `<option>`)*
- **Provider text inside a sentence is isolated where it is drawn.** Check: `grep -n "{title}\|{branch}\|{business}"
  web/src/lib/copy-*.ts` lists each copy that names provider text; each use draws it through `Titled` (a `<bdi>`) or,
  in plain text such as a document title, `isolated` (U+2068 and U+2069). A test with a U+202E name finds it
  isolated. *(UX and security reviews of ST-053 e1, S-87, 2026-12-22: the delete sheet, the More summary, the stock
  label and the status joined the title into the sentence)*
- **Every way into a page applies the page's own check.** Check: for each path helper a permission guards
  (`branchPath` for S-77), `grep -rn` its callers; each one checks the same rule (`canOpenBranch`) or links
  elsewhere, and the page itself makes no read the person would be refused. *(security review of ST-053 e1, S-86,
  2026-12-22: the overview's attention rows still sent a catalog editor to the branch page, which read API-40.7)*
- **A provider's "customers see" names what customers see, in their words.** Check: each provider copy that tells
  what a customer sees quotes the customer's own key (`card.stockStale` through a `{label}`), uses the same verb in
  Kannada as the customer site (`ದೃಢೀಕರಿಸ`), and a test reads both. *(UX review of ST-053 e1, 2026-12-22: "customers
  see this too" beside "In stock", when customers see "Stock not recently confirmed"; the catalog's Kannada used
  another verb, and another meaning of "On order")*
- **A control that can remove itself moves focus first.** Check: for each button whose action can unmount it
  (Clear filters, the last Show more, a sheet's confirm), a test reads `document.activeElement` after it and finds
  the list's title or the first new row, never `body`. *(UX review of ST-053 e1, 2026-12-22)*
- **A notice says only what holds for the case it is shown in.** Check: for each notice shown under a condition
  made of several (`isManaged` is verified and managed), each part gets its own words and test; for each notice that
  names actions ("pause it instead", "you can only confirm"), a case where that action isn't offered shows other
  words. *(UX review of ST-053 e1, 2026-12-22: "Until your business is verified" for a verified, unmanaged business;
  "pause it instead" on a draft)*
- **"Not sure" is a reading, never a value to save.** Check: a select whose choices come from an API enum leaves
  out the enum's unknown value, starts on a disabled "Choose" when the value is unknown, and its save waits for a
  choice. *(UX review of ST-053 e1, 2026-12-22: "Save stock" stamped UNKNOWN as confirmed just now)*
- **A number in copy takes its plural.** Check: `grep -n "{[a-z]*} [a-z]*s\b"` on the copy files lists each
  number before a plural noun; each has a form for one (`tp`'s plural, or a second key for `t`) and a test with 1.
  *(UX review of ST-053 e1, 2026-12-22: "Minimum 1 hours" on the customer card)*
- **A result is said for the request asked, once that request's own answer is in.** Check: each status that
  announces what a navigation found compares the key it waits for with the key of the data it reads; a test mocks
  `router.replace` so the URL stays behind, and expects nothing said until the URL and the read catch up.
  *(architect hook on ST-053 e1 d0ec8558, 2026-12-22: a select-only filter said the last filter's count)*
- **An append waits for the read that replaces the rows it appends to.** Check: for each list with a full re-read
  and an append (Show more), name which drops which; a test starts the re-read, presses the append, and finds it
  held back or the re-read's rows kept. *(same review: Show more dropped a focus re-read and added its page to
  stale rows)*
- **A guard is checked after every await that crosses the network, not only where a step starts.** Check: in a
  chain that sends for an account, list each `await` of a call and put the guard after it, before the next send;
  a run that a screen keeps for later takes its account once, when the screen starts, and the screen cancels it
  when the account changes; a test changes the account inside each call's answer. *(security review of ST-054 m3b,
  S-18, 2026-12-21: the PUT and the complete call ran after a switch while the ticket's answer was on its way)*
- **A file error is reported without its path.** Check: each catch around a file the user picked or named reports
  through one helper that empties the path (`PickCache._reportWithoutPath`), and a test throws an error holding a
  document's name and finds it in no report; the path holds the document's own name (ARC-09.1).
  *(same review, S-19)*
- **A run's bookkeeping happens whatever the run throws.** Check: where state says "busy" (a stage, a token, a
  kept file), the call it waits on sits in a `try` whose catch of `Object` reports it and ends the run like a
  failure; a test makes the call throw an `Error` and finds the form usable again. *(architect hook review of
  ST-054 m3b, 2026-12-21: an error the chain didn't read left the form busy for good and the copy undeleted)*
- **A child that tells its parent "busy" says "not busy" when it goes.** Check: for each `onBusy`-style
  callback, a test removes the child mid-run (the screen's state moves on) and finds the parent's buttons on;
  the parent's callback checks `mounted`. *(same review)*
- **Try again starts at the step that failed.** Check: for each step a retry repeats, ask whether the server
  already holds what an earlier step made (a completed upload, a used ticket); if so, keep its id and resume
  there, and a test fails only the last step and counts the earlier calls. *(same review: an attach that failed
  sent the whole file again under a used ticket)*
- **A new Android plugin is proven by CI's APK build before the PR is called ready.** Check: after adding a Flutter
  plugin with Android code, push the branch early and wait for CI's `mobile` job (its debug and release APK steps)
  before calling the PR ready; the workstation has no Android SDK, and the tests never compile or lint a plugin's
  Android sources. *(CI on ST-054 m3b, PR #172, 2026-12-21: AGP 9's lint crashed on `image_picker_android` under JDK
  17, as it calls Java 21's `List.removeLast`; CI moved to JDK 21)*
- **A post-frame callback checks `mounted` first.** Check: `grep -rn "addPostFrameCallback" mobile/lib` and read each
  callback: one that touches the state's controllers or focus nodes starts with `if (!mounted) return;`, and a test
  ends the screen in the next frame with `tester.pumpWidget(const SizedBox())` (a route removed by the navigator is
  still mounted in that frame, so removing it proves nothing). *(architect hook review of main's ST-054 m2b code,
  2026-12-21: the hours summary's callback jumped a disposed scroll controller)*
- **A refused save refreshes what a successful one does.** Check: for each screen whose save invalidates other
  providers, its conflict path (412) invalidates the same ones, and a test reads the other screen after the
  conflict. *(same review: after a 412, Today kept the old hours)*
- **A screen that watches a provider reads through it, never beside it.** Check: where a screen both watches a
  provider and calls the API for the same thing, it uses `await ref.refresh(provider.future)` instead, and a test
  counts the requests the refresh sends (one). *(architect hook review of the ST-054 m2b fixes, 2026-12-22:
  invalidating the watched schedule beside the screen's own read sent two GETs a 412, in either order)*
- **A screen that shows one account's data closes when the account changes.** Check: each screen pushed above
  provider mode's Today that reads account data listens to `providerAccountProvider` and pops to the first route;
  Riverpod 3's `AsyncValue.value` keeps the last account's data through the reload, and its 401 or 404. A test
  signs another account in while the screen is open and finds it gone. *(security review of ST-054 m3c, S-22 and
  S-23, 2026-12-22: the claim screen kept the last account's claim, its Remove buttons included)*
- **A stateful widget in a `ListView` whose earlier children come and go has a key.** Check: for each stateful child
  of a `ListView(children: …)` after a conditional child, give it a `ValueKey`, and a test inserts the condition
  mid-action and finds the action's ending. *(same review, S-24: "Needs a connection" coming in above the file
  list gave it a new state, and Send stayed off)*
- **A changed interface is analysed with its fakes.** Check: after adding a member to a class that tests
  `implements`, run `flutter analyze` on the whole package (`lib` and `test`), not `flutter analyze lib`. *(ST-054
  m3c, 2026-12-22: `FakeEvidenceApi` lacked `removeEvidence`, and the full run lost the chain's tests to a
  compile error)*
- **An action that re-reads stays busy until the re-read lands.** Check: where a child's action ends by asking the
  screen to read again and then turns other buttons back on, the callback returns a `Future` the child awaits
  before it says it is done, and a test holds the re-read and finds the other buttons still off. *(architect hook
  review of ST-054 m3c, 2026-12-22: after a removal Send came back on while the claim still listed the file)*
- **A comment that says no path waits names the paths.** Check: a remark or design line claiming a lock is safe
  ("no path holding such a row waits on the job") lists every writer of those rows found by
  `grep -rn "<table>" backend/src --include=*.cs`, with the order each takes its locks, and a gated test for any
  that takes a further lock after the row. *(architect hook review of ST-093 slice b, 2026-12-22)*
- **A gauge read every sample goes through an index.** Check: each new `IDatabaseGaugeSource` query's `WHERE`
  matches an index whose predicate a migration states (name it in the gauge's doc comment); the sampler's one
  connection serves every gauge, so a slow read delays them all. *(same review: the undated-evidence gauge scanned every closed
  claim each minute)*
- **A merge is committed only after its conflicts are gone.** Check: run the resolve step and the commit as one
  chain that stops on a failure (`resolve && git diff --cached --check && git commit`); `git diff --cached --check`
  fails on any conflict marker left. *(ST-053 e1, 2026-12-22: a resolve script failed, the next line committed the
  merge with markers in the backlog and README; caught before the push)*
- **What a page offers by role is read from the API's own checks.** Check: for each action a page shows, hides or
  explains by role or by the business's status, cite the API line that refuses it (the access check and the domain
  check, e.g. `OfferAccess`, `PublishChecks`), never a plan's summary of them, and test one role on each side of the
  line. *(architect and security reviews of the ST-053 e2 plan, 2026-12-22: e1 took D-E6 and showed "Only the
  business owner can publish" to roles that may publish, and hid confirm from a draft creator, BUG-020, BUG-021;
  the same slice first read rights from API-40.4's `permissions`, which lists one)*
- **One decision is made in one function.** Check: when a page and its rows both decide from the same role or
  status (a notice and a card's reason), both call one rule that returns the answer (a key or `null`), never two
  conditions that agree only by an invariant nobody wrote down; a test sets the case where the two would differ.
  *(architect hook review of the BUG-020/021 fix, 2026-12-22: the page's notice was gated on `isManaged` while
  the cards' reason followed the role)*
- **A page that holds typed state keeps it through every change the shell can make.** Check: a page test types
  into the form, switches the page's language (and, where it applies, signs the same person in again), and asserts
  every value is still there; a read hook that starts again for another language must not show a loading state
  over the form. *(ST-053 e2, 2026-12-22: the E2-UX6 test found that `useBusinessBranches`' loading state on a
  language switch unmounted the offer editor and dropped what was typed)*
- **Every e2e spec a change touches runs on a fresh build before the commit.** Check: `pnpm build`, then
  `npx playwright test <each changed spec> --trace off`; a role query doesn't see a control inside a closed
  `<details>`, so open it as a person would. *(ST-053 e2, 2026-12-22: the S-77 assertion changed for BUG-020 was
  written without a run and failed on the Publish button inside the row's "More"; ST-060, architect hook, 2026-12-31: a script put the
  card's new field into the scripted answers of nine files, and into what one test expects the page to send)* Enforced by:
  `unrun_browser_tests` in `self-check.sh`, which names each browser test changed after the last passing run.
- **A scripted edit that cuts text between markers is checked by its test count.** Check: before and after a
  script rewrites a test file, compare the number of `it(` lines (`grep -c`); a drop that wasn't meant fails the
  edit. *(ST-053 e2, 2026-12-22: a cut that ran to the first `});` after a marker removed the "gone category"
  test; the coverage run caught it)*
- **A live region is on the page before its words, and a repeat is a new node.** Check: every `role="status"` or
  `role="alert"` that says something after an action is rendered empty from the first paint, and a page test
  captures it empty, acts, and reads the words from that same element; words that can repeat sit in a child keyed
  by a counter. *(UX review of ST-053 e2, 2026-12-22, B2, B8, B9: the "Saved …" line and the picker's "none" were
  mounted with their text, nothing said "Saving…", and a second identical removal was silent)*
- **When the control pressed goes away, focus goes somewhere named.** Check: for each button whose press unmounts
  it or its section (choose, change, back, remove, close), a test asserts which element has focus afterwards, and
  the case where that target doesn't exist (an empty list) has its own test. *(UX review of ST-053 e2, 2026-12-22,
  B3: Choose, Change and Back to all categories each dropped focus to the body)*
- **What a reader must hear is in the focused control's name or description.** Check: a unit, a cluster, a group's
  hint or problem is in the input's `<label>`, its `aria-describedby`, or each radio's and checkbox's own
  `aria-describedby`, never only beside it or on the fieldset; the test asserts `toHaveAccessibleName` or
  `toHaveAccessibleDescription` on the control the summary focuses. *(UX review of ST-053 e2, 2026-12-22, B4 to
  B6: a number's unit, a search row's cluster and a radio group's problem were drawn but not read; UX review of
  BUG-050, 2026-12-29, F-1: again, on five forms' choices. `e2e/form-errors.spec.ts` now fails for a control that is
  marked wrong and names no message itself)*
- **The copy keys a plan lists are built, or dropped by a decision.** Check: grep the plan's copy table for each
  key (`wp.…`) and find it in `lib/copy-*.ts`; a key not built is named in the as-built section with why. *(UX
  review of ST-053 e2, 2026-12-22, B1, B12, B14, B19: §41.9's `summary.entry`, `attr.withUnit`, `stock.choose`
  and the details plural were left out, so the summary said "Fill this in." without its field)*
- **Every way out of a page that holds typed state asks first.** Check: list each link and button in the shell and
  the page that navigates (menu, switcher, Cancel, Back, sign-out) and test each with something typed; a new one
  goes through the same hook. *(UX review of ST-053 e2, 2026-12-22, B10: the business switcher's Open dropped what
  was typed)*
- **Every placeholder that takes a provider's or the Taxonomy's text is isolated, in every key that has it.**
  Check: grep each `tp(` call whose values hold a name (`branch`, `business`, `category`, `title`, `label`) and
  see `isolated(...)` or a `<bdi>`; the test expects the isolates. *(security review of ST-053 e2, 2026-12-22, S-97:
  "Back to {branch}" took the branch name bare on two pages while the page title isolated it)*
- **A late answer is dropped by the component that gets it, not only by an abort.** Check: a callback that runs
  after an await (`onSaved`, a push, a store write) checks that its page is still mounted, and a test lets the
  answer come after an unmount with a mock that ignores the abort. *(security review of ST-053 e2, 2026-12-22,
  S-98a)*
- **An answer cast with `as T` is shape-checked before it is drawn.** Check: for each value from `lib/api.ts`'s
  `getTaxonomy` (or any `as` cast of a body) that a component draws, a `…Of(items: unknown)` keeps only the items
  of the right shape, and a test draws a mixed answer. *(security review of ST-053 e2, 2026-12-22, S-99: the
  picker drew category rows and cluster names as the cast typed them)*
- **A pattern or table bound to a limit holds past the limit.** Check: a regex that reads an index or a count uses
  `\d+` (or the limit's constant), never a width that only today's setting fits; a test case one past the limit
  expects the same handling as one inside it. *(architect hook on ST-053 e2, 570b2329: `BATCH_INPUT`'s `\d` worked
  only because `MaxBatchesPerOffer` is 10)*
- **A value read once when a page opens is read in a `useState` initialiser, not an effect.** Check: no component
  takes a one-time value in a mount effect and then remounts a child with `key={value}`; read it in
  `useState(() => …)` with a read that changes nothing (a peek), take or clear it in a mount effect, and a test
  counts the child's reads on the way in. *(architect hooks on ST-053 e2, 570b2329 and 16c9a8db: the editor
  mounted twice with an "Add another" category and read the own categories twice; the first fix then took, and
  cleared, the store's entry inside the render)*
- **A clear that runs later clears only what was read.** Check: an effect or callback that removes a shared entry
  after reading it earlier compares it first (take only if it is still the entry read), and a test puts a new
  entry between the read and the clear and finds it kept. *(architect hook on ST-053 e2, b2543708: the editor's
  mount effect would have cleared an "Add another" start put after the render read its own)*
- **Code inserted before a function goes above its doc comment.** Check: a scripted insertion anchors on the
  comment's first line (`/**` or `//`) above the target, not on `function name`; afterwards each `/** … */` sits
  directly on the line above the declaration it describes. *(architect hook on ST-053 e2, ff3714b1: an insertion
  before `function taken` left its comment on top of the new hook's)*
- **Copy reused in a new flow is read again in that flow's states.** Check: for each string a plan reuses from
  another screen or flow (create's on edit, a draft's on a live record), the plan's copy table says, per status,
  what the reader is told, and a page test asserts the words for each status. *(UX review of the ST-053 e3 plan,
  2026-12-22, E3-UX1 BLOCKER: e2's "Save as draft" and "customers don't see it" would have been shown for a change
  to a published offer;
  UX review of ST-120, 2026-12-29, UX-3, and its security review, S-4: the privacy text beside the upload said of a new kind of photo that
  its location is compared with the shop's)*
- **An edit's base is checked against the rules as they are now, not as they were when it was saved.** Check: a
  plan for editing a stored record lists what the server re-checks on every write (the merged record, not only the
  keys sent) and, for each stored value today's rules refuse, how the page sends its correction with the first
  save. *(architect review of the ST-053 e3 plan, 2026-12-22, D-E3-1: a stored detail, stock, batch or price type the
  category no longer takes would have failed every save, even of a group nobody touched)*
- **What a save sends whatever is typed is drawn as changed wherever the page says what saving does.** Check: for
  each group a body sends without a change (a forced or cleared group), the stamp line, "Still correct" and the
  notice after the save agree on what is confirmed, and a page test saves another group only and reads all three.
  *(UX review of ST-053 e3a, 2026-12-22, E3-UX-B1 MAJOR: a service's dropped detail confirmed its service details
  on a price-only save, while the details fieldset still offered "Details still correct")*
- **A control that removes itself when pressed sends focus where the plan says.** Check: for each button whose
  press unmounts it (a flag's "Use the saved version", a dismissed notice), an effect keyed on a press counter moves
  focus, and the test asserts `toHaveFocus()` after the press, not only the values. *(UX review of ST-053 e3a,
  2026-12-22, E3-UX-B2 MAJOR: focus fell to `<body>`)*
- **A rule kept by hiding or dimming a control holds in its handler, and a dimmed control can never stay dimmed
  for good.** Check: for each condition the view uses to hide or `aria-disable` a write (no right to publish, a
  changed group, a lock), the hook's handler returns on the same condition, and a hook test calls the handler
  directly; a lock the view keeps drawn either lets its action through or the view stops drawing it. *(security
  review of ST-053 e3a, S-112 and S-113; UX review, E3-UX-B5: a closed category's "Still correct" was drawn but
  frozen)*
- **Every path that takes a newer version names what moved.** Check: in a rebase's switch, each case that ends on
  something other than the conflict summary first checks for groups that moved elsewhere, and a test per case
  moves a group the person did not touch and finds it named. *(security review of ST-053 e3a, 2026-12-22, S-111: a
  publish after a landed PATCH, a lost publish and a landed "Save and publish" took a moved price silently, and
  its "Still correct" stayed live)*
- **A heading written to lead into a list has its own sentence when the list is empty.** Check: for each heading
  that ends in a colon, the code that draws it with no items uses a full sentence with the next step, and a test
  draws it empty. *(UX review of ST-053 e3a, 2026-12-22, E3-UX-B3)*
- **A message on a page holding typed changes never says "reload".** Check: grep the keys a page with a leave
  guard can say for "Reload"/"ಮತ್ತೆ ತೆರೆದು"; a refusal says its own reason, or "try again". *(UX review of ST-053
  e3a, 2026-12-22, E3-UX-B4)*
- **A new class name and a new way in are styled when they are added.** Check: each `className` a diff adds has a
  rule in `globals.css` (or the reason it needs none in the commit), and each new link or button that opens a page
  meets the 48 px target; `e2e/accessibility.spec.ts` (axe) covers the page. *(UX review of ST-053 e3a,
  2026-12-22, E3-UX-B6 and B8: the list's title link and `.offer-flag`; axe, the same day: the legal pages' links
  to each other)*
- **A value in a known language carries `lang`; a count carries a plural in both languages.** Check: a typed value
  from a field with a language (`…Kn`, or its English twin) is drawn with that `lang`; each string with `{count}`
  uses `{count, plural, …}` in EN and KN alike, and a test draws it at 1. *(UX review of ST-053 e3a, 2026-12-22,
  E3-UX-B7 and B9)*
- **A section shown in a new state is read again for that state.** Check: when a diff renders an existing section in
  another status, list every line it can draw there (empty, full, count, hint) and test the ones that assume the old
  status. *(UX review of ST-093 slice w, 2026-12-22, W-UX4 and W-UX7: a claim closed for good said "No files added
  yet.", and one "full" line spoke for both a reply and an appeal)*
- **What a button sends is in its description.** Check: when a form sends things chosen elsewhere on the page (files,
  a selection), the line naming them is the button's `aria-describedby`, and the test asserts
  `toHaveAccessibleDescription`. *(UX review of ST-093 slice w, 2026-12-22, W-UX1)*
- **A screen that starts showing a field is checked for what the field tells.** Check: when a page draws data an API
  already returned, read the requirement on what may be disclosed for each status and reason of the record
  (PROV-03.1 here), and enforce it in the API from a source that later moves don't overwrite, with a test after such
  a move. *(security review of ST-093 slice w, 2026-12-22, S-5: a suspected-fraud rejection showed which file wasn't
  believed, and the claim's own reason is replaced when an appeal is denied)*
- **A line about what a value will do shows only while the value can do it.** Check: for each hint drawn from a
  field's value ("customers see it until {date}"), the condition includes the value being valid now (a date from
  today on), and a test loads a past value and finds no such line. *(UX review of ST-053 e3b, 2026-12-22,
  E3b-UX-M1: an ended offer's date promised customers would see it until a day long past)*
- **What describes a field sits in that field and in its `aria-describedby`.** Check: each line a diff adds about
  one field or group (an "ended on", a group's hint) has an id that every input it concerns names, and a test
  asserts `toHaveAccessibleDescription` on each input, and that an input outside the group doesn't. *(UX review of
  ST-053 e3b, 2026-12-22, E3b-UX-M2 and m3: "Ended on" sat in another group's header; the identity hint was loose
  text)*
- **A group has one name, the one its legend shows.** Check: for each group a summary or a status names
  (`GROUP_NAMES`), the key is the legend's key, by kind where the legend is; grep the copy file for a second key
  naming the same group. *(UX review of ST-053 e3b, 2026-12-22, E3b-UX-m2)*
- **An instruction never names a control that isn't drawn yet.** Check: each step or hint that says "press X"
  either draws with X or says when X appears. *(UX review of ST-053 e3b, 2026-12-22, E3b-UX-m1)*
- **A focus move has a target on every path.** Check: each function that moves focus to a looked-up element
  (`:checked`, a first input) falls back to an element that always exists, and a test reaches the fallback (a
  cleared value). *(UX review of ST-053 e3b, 2026-12-22, E3b-UX-m4: no price type chosen left focus on `<body>`)*
- **A link that leaves state for the page it opens leaves none for a click that opens another tab.** Check: an
  `onClick` on a link that writes a store returns on `button !== 0` or a modifier key, and a test clicks with each.
  *(security review of ST-053 e3b, S-116, and UX review, E3b-UX-m5)*
- **A new control on a crowded row, or a new box, gets the Kannada 200 % e2e.** Check: each diff that adds a
  control to a list row or a new section adds or extends a 360 px, Kannada, 200 % text e2e that finds nothing past
  the width. *(UX review of ST-053 e3b, 2026-12-22, E3b-UX-m6; UX review of BUG-051, 2026-12-29: a new page had 320 px alone)*
  Enforced by: `CUSTOMER_PAGES` in `web/e2e/accessibility.spec.ts`, for each customer page on it.
- **Words that stand in for another language are marked as their own.** Check: for each copy whose Kannada is the English text, the
  page puts `lang="en"` around it, and a test compares the two and fails once the Kannada is there. *(architect hook on BUG-051,
  2026-12-29; earlier W-UX9 of ST-093, still open)*
- **A list without markers says `role="list"`.** Check: for each `list-style: none` in the diff, the `ul` or `ol` it reaches has
  the role, as Safari takes it away with the markers; a numbered list needs it most. *(same review of BUG-051)*
- **A partial update over the current record carries only what belongs to the new identity.** Check: in a merge
  of sent fields over the current row (`DraftTarget`), each field tied to the old identity (a barcode, an external
  id) is not carried when the identity changes, and an integration test changes the identity and reads the field.
  *(security review of ST-053 e3b, 2026-12-22, S-115: a changed brand kept the old product's GTIN)*
- **A layout test holds in any font: its names are one long word.** Check: each e2e that finds nothing past the
  width gives every provider name on the page (branch, business, title) a single word too wide for its box, and
  was seen failing without the wrapping rule; text in a flex or inline-flex box needs `overflow-wrap: anywhere`,
  as `break-word` doesn't lower its minimum width. *(CI failure on ST-053 e3b, #181, 2026-12-22: "Jayanagar" fitted
  the heading in Windows' font and ran past 360 px in CI's)*
- **An age gauge starts at the latest event that began the wait.** Check: for each gauge of "how long has X waited",
  list what can start the wait (the parent's state, the row's own creation) and measure from the later one, with a
  test that adds a new row to an old parent and reads about 0. *(architect hook on ST-093 slice b, seen in ST-053
  e3b's merge, 2026-12-22: a file added on day 10 of an appeal window read as 10 days late)*
- **A cache's limit is proven past its end, not only inside it.** Check: for each cache with a stated age, a test asks
  once after the limit and finds the new answer on the **first** read; a stand-in for a library's cache copies what
  its source does with an expired entry. *(BUG-023, architect review of ST-066, 2026-12-23: `unstable_cache` answers
  with an expired entry of any age, and the stand-in never expired one)*
- **A wait for a write ends with the read that shows it, however the write ended.** Check: list each way the write can
  end (done, refused, cancelled, no answer, the read after it failing) and test that the action that depends on it
  stays off until a read succeeds. *(security review of ST-093 slice a, 2026-12-22, S-7: a cancel during the attach
  let an appeal go without a file the server had taken)*
- **A form or a running call isn't a child of a lazy list.** Check: grep `ListView(` in a screen the diff adds a form
  or an upload to; use a `SingleChildScrollView`, or keep the state in the screen, and test it scrolled far away and
  back. *(same review, S-8: a lazy list disposed the form out of sight, which cancelled its upload)*
- **A result is said where it can be seen.** Check: each place a screen sets its result line is one function that also
  brings the line into sight, and the test uses `hitTestable()`, not only `findsOneWidget`. *(UX review of ST-093
  slice a, 2026-12-22, A-UX3: one path scrolled to the top, the refused one didn't)*
- **An error mapped from what is shown changes when the page does.** Check: a refusal's meaning is decided from what
  was sent, when the answer comes, and a reload clears it, with a test that asserts no alert is left. *(same review,
  A-UX4)*
- **A screen that sends the person back keeps what they typed.** Check: for each "go back to…" line, a test types,
  goes back, returns and finds the text. *(same review, A-UX1)*
- **Breaks are tried with the shared script, never with one written for the day.** Check: `break-check.py` with a list of
  breaks: it starts from a clean run, reads the exit code, one run at a time, and puts the file back with a fresh time.
  In the list, break a condition with one that is false when it runs (`x && id == Guid.Empty`), since `if (false)` isn't built;
  and name Vitest's files by plain text, since a pattern matches none and the other files pass.
  Enforced by: `Skill/developer/scripts/break-check.py`. *(ST-041, 2026-12-13: a stale build hid a break; ST-093 slice a,
  2026-12-23, and ST-088 b, 2026-12-24: a failing baseline made breaks look caught; BUG-027, 2026-12-24, and ST-119,
  2026-12-28: a run that stopped left its break behind; ST-119: lines cut short made caught breaks look survived; ST-121,
  2026-12-29: three breaks weren't built and four survived tests that never ran)*
- **A rule for one screen holds on every screen that does the same thing.** Check: when a diff stops an action in some
  state (a failed read, files on their way), grep the providers it reads for every other screen that acts from them,
  and test each. *(architect hook on ST-093 slice a, 395e50e1: the claim screen held sending after a failed read, the
  appeal screen over it didn't)*
- **"None" is said only when the answer says none.** Check: where a parser leaves out items it can't read, "empty" and
  "see all" are decided from what was sent, and a test sends only unreadable items. *(UX and security reviews of ST-066
  s1, 2026-12-23, W1-U5 and S-8: an unreadable answer read as "No products or services listed yet")*
- **A cache key holds every argument that changes the answer.** Check: for each argument of a function that reads through
  a cache, ask whether another value gives another answer; it is in the key, or a test reads with both and counts two
  entries. *(architect hook on ST-119 s6, 2026-12-28: how many pages to read wasn't in the key)*
- **What each page of a list says about the whole list is worked out one way.** Check: when a page reads more than another
  (a count, "more than", the newest date), compare the sentence on page 1 and on page 2 in a test. *(same review: "50+
  places" on page 1, "200+ places" on page 2)*
- **A cache never keeps an answer that a made-up address can ask for.** Check: for each cache keyed by an id from the
  URL, a test asks for an unknown id and finds the cache empty. *(security review of ST-066 s1, S-7)*
- **Something fixed over the page leaves room for scrolling, for its real height and for the keyboard.** Check: an e2e at
  200 % text finds the last line, and a link reached by Tab, clear of it (WCAG 2.4.11). *(UX review of ST-066 s1, W1-U1)*
- **A list that grows handles a page with nothing new.** Check: tests for a page of repeats, with and without more after
  it: no count is said, and focus isn't lost with the button. *(same review, W1-U3)*
- **A page whose read fails is still a page.** Check: its test finds the h1, a title and a way on (Try again, back).
  *(same review, W1-U6)*
- **A new shared limit is checked for who can use it up on purpose.** Check: for each cap, quota or lock that all users
  share, write what one attacker spends to reach it, by IPv4 address, by IPv6 /64 and by made-up device id, and what
  stops for everyone then. *(design review of ST-094, 2026-12-23, D-1: the per-IP limit hashed the whole IPv6 address,
  so one machine could use up the day's sign-in codes)*
- **A dependency known to be down is asked about before the first write.** Check: where a circuit breaker or a health
  flag guards a call, the refusal comes before any row, counter or replaced secret, and a test shows each unchanged.
  *(same review, D-2: a refused resend would have replaced a code that worked)*
- **A gauge over a limit reads the limit from where it was applied.** Check: when one process counts and another
  reports, the limit is stored with the count, never read from the reporter's own settings. *(same review, D-3)*
- **A new outcome of a counter is added to every rule that divides by it.** Check: grep `rules.yaml` for the counter and
  decide, for each ratio, whether the outcome is in the numerator. *(same review, D-4: rejected calls would have
  silenced the vendor alert)*
- **A page that isn't found gives nothing away in its metadata.** Check: for each `notFound()` after a read, the lookup
  `generateMetadata` uses ends there too, and an e2e looks for the hidden name in the 404's HTML and RSC data, and in
  the `Location` of every redirect that leads there. *(security review of ST-066 s2, 2026-12-23, S-12: a hidden
  business's offer was named in its own 404; the architect hook: and in the redirect from another path)*
- **What a visitor can cause isn't logged once per request.** Check: for each log line or thrown error a request can
  reach, ask how often one visitor can make it; count it, with a test of 100. *(same review, S-13)*
- **Text a search engine keeps says only what stays true.** Check: each metadata field with a price or a time is tried
  with an ageing and a stale one. *(UX review of ST-066 s2, 2026-12-23, W2-U2)*
- **Each state of a hook is drawn.** Check: grep a hook's status union, and find each value in the component or a comment
  that says why it draws nothing. *(same review, W2-U1: a failed contacts read left an empty bar)*
- **A closed business hides everything that tells people to act.** Check: grep the page's words for "Call", "join" and
  "directions", and find each behind the same test as the actions. *(same review, W2-U3)*
- **Importing a helper into a server page is proven by the build.** Check: run `pnpm build` before calling a new page
  done. *(ST-066 s2: `isText` brought the browser's session with it; 3,991 unit tests passed)*
- **A rule added to several services is checked in the same place in each, and raced in each.** Check: list every service
  that takes its own lock; for each, a test where the write waits for the change, and one at a stale version. *(security
  review of ST-081 slice 1, 2026-12-23: two of five told the stale version before the suspension, and one of five was
  raced)*
- **What staff did shows why, where the next staff member undoes it.** Check: for each staff action, open the page the next
  one starts from and find the reason, the note and the date. *(security review of ST-081 slice 2, 2026-12-23, S-9: a
  branch's suspension could be lifted blind)*
- **A step skipped because of a state is done when the state ends.** Check: for each "skipped" outcome, a test that ends the
  state and finds the step done, or a command that does it. *(same review, S-10)*
- **"Two at once" in a test is forced, not hoped for.** Check: the test holds the lock until both wait for it, and fails
  when the lock is taken out of the code. *(ST-081 slice 2's break-checks: `Task.WhenAll` alone passed without the lock)*
- **A test that says "not in the log" first proves that it hears the log.** Check: it asserts one line it expects. *(ST-081
  slice 2: the test host's level had silenced the requests)*
- **A rule at the front door is also at the side doors.** Check: for each "only X may be Y", list every writer of the column
  that says Y (grep it), and test one that isn't the obvious one. *(ST-064, 2026-12-23: a check at verification would have
  left a verified shop free to add "Clinics & doctors")*
- **Refuse before you ask for something.** Check: walk the client's calls in order, and refuse at the first that knows the
  answer, above all before a person uploads papers. *(security review of ST-064 slice 0, C-1)*
- **A message says only what its reader can do.** Check: for each "ask them to…" or "you can change it later", find the screen
  that does it. *(same review, C-2, C-3)*
- **Check that nobody else is building the story, not only that its numbers are free.** Check: before starting and again before
  each commit, `git fetch`, then look for the story's id in every remote branch, open PR and worktree; push the claim on
  the backlog first. *(ST-081, 2026-12-23: two sessions built it for a day)*
- **A refusal says which one, also when it has no name.** Check: for each "one of its…" in a message, give the id, and a test
  reads it. *(architect hook on ST-064 slice 0, 9f4768d7: a category since hidden stopped an approval and nothing said
  which)*
- **Text a client may show says which languages it has.** Check: an error whose detail holds data in one language says in its
  comment that clients key on the code. *(same review)*
- **A page that changes something is looked at after the change, not only before.** Check: a screenshot of each state, read
  line by line. *(ST-081 slice 3: a suspended business's page still said "Shown to customers: Published")*
- **What a change did is said by something that outlives the next read.** Check: a test where the change succeeds and the
  re-read gets no answer. *(security and UX review of ST-081 slice 3, 2026-12-24, S-15: a suspension that was made read
  "Nothing may have been saved")*
- **A page open since before is a state too.** Check: for each state staff can set, a test where the owner's page was read
  before it, and a change is then refused. *(same review, S-17)*
- **A status line said twice in the same words is said twice.** Check: do the same thing to two rows, and expect focus or an
  announcement both times. *(same review, S-16)*
- **"No sideways scroll" is tested at 320 px, not only at the phone's width.** Check: the e2e measures each new page and open
  form at both. *(CI of ST-081 slice 3, 2026-12-24: a select's longest option passed with Windows' fonts and overflowed
  with Linux's)*
- **What a crawler reads is tested on a fresh load.** Check: each assertion on `<meta>` or JSON-LD follows a `page.goto` of that
  address, not a click. *(CI of ST-081 slice 3, 2026-12-24: the previous page's `robots` tag was still there, in CI only)*
- **A limit for each sender needs a limit for all.** Check: for each limit keyed by address, ask what a thousand IPv6 ranges
  do to its memory, its log lines and any shared room, and test with many. *(security review of ST-088 a, 2026-12-23, C-1,
  C-2)*
- **A pattern is tried with a name and a phone in its own alphabet.** Check: for each shape an outsider's text must match, the
  test includes the phone and the sentence spelt with exactly the characters it allows. *(same review, C-3:
  `ramesh-lives-on-mg-road` was a valid code)*
- **"Holds nothing about the person" covers what the pipeline adds.** Check: look at the whole log line, scopes included, with
  a signed-in caller. *(same review, C-4)*
- **A guard that no test can reach is removed.** Check: before adding a check, send the request it is for and see who answers.
  *(ST-088 a: the content type was already refused by routing)*
- **What one limit refuses doesn't count in the next.** Check: with two limits in a row, a test sends far too many from one
  sender and then one from another. *(architect hook on ST-088 a, d46c02a2: one sender's refused reports used up the total)*
- **The formatter runs before the push, not in CI.** Check: `dotnet format whitespace --verify-no-changes --include` on the
  files changed, reading past the ENDOFLINE lines that Windows adds. *(ST-088 a, #200: CI stopped at the format step, before
  any test, for one object initializer; #211: for the web, one e2e file, as only `src` had been formatted. `self-check.sh`
  now lists each web file that isn't)*
- **A mock that returns a rejected promise handles it.** Check: to prove a `.catch`, spy on the promise's own `catch`, or stub
  with a plain function. *(same story)*
- **A pattern for our own files is tried with a file from each part of the site.** Check: take the names from a real build,
  route groups and all, and expect the place itself in the e2e, not only that a report came. *(security review of ST-088 b,
  W-1: `(console)` never matched, and the console's e2e passed)*
- **What an error screen reads of the page is read while it is drawn.** Check: the test fails a mounted page through a real error
  boundary, not the screen alone. *(same review, W-2)*
- **A side request on the server is tried on a static page being redrawn.** Check: build, wait out `revalidate`, start with the
  API down, open the page twice, and read the log. *(same review, W-3)*
- **A listener for the page's first moments is tested on a first load.** Check: an e2e that causes the event before any click.
  *(same review, W-4)*
- **A scan for phone numbers reads past content hashes.** Check: a test of the scanner itself, with a hash that holds ten digits
  and with a phone beside one. *(ST-088 b: a new build's hash failed 18 privacy tests)*
- **A scan of a page's text first joins the pieces the page was sent in.** Check: the scanner's own test has a phone number and a
  file's name with a seam (`"])</script><script …>self.__next_f.push([1,"`) in the middle; a test of what a page sends that passes
  at one width and fails at the other is asked a few hundred times before it is called flaky. *(BUG-052's last full run,
  2026-12-29: a file's name cut in two failed two privacy tests at one width; a phone number cut in two would have passed)*
- **What a page says of its own address can be older than the browser's.** Check: an effect that acts on `usePathname`
  or `useSearchParams` by forgetting or writing something compares with `window.location` first, and has a test in which
  the hook still gives the page before; a browser test that presses Back after a reload waits for something the server's
  page doesn't have. *(BUG-072, 2026-12-28: a boundary that went live late told the address Back had just left, and the
  place in the list was forgotten; CI's second try hid it)*
- **State a module keeps is shared, all of it, when the framework loads the module twice.** Check: a test that imports a second
  copy (`vi.resetModules`) and expects one line, one timer. *(architect hook on ST-088 b, d808e610: the queue was shared, the
  once-a-minute rule wasn't)*
- **A timer has one owner and doesn't hold a stop up.** Check: a test that starts it twice and finds one, and `unref` called.
  *(same review)*
- **A change to the relevance corpus lands with its reference run, and the next nightly is read.** Check: after editing
  `corpus.jsonl` or `documents.json`, `TRENDS.md` has a row of the new corpus version; the morning after a merge, `gh run list
  --workflow nightly`. *(ST-060 slice 6, #153: the nightly failed from 21 to 24 December and nobody looked)*
- **Draw a screen, and have the owner agree to it, before building it.** Check: phone and computer pictures with real-looking
  content, approved, then the built page looked at beside them; on a phone the first thing a person came for (a result, open
  or closed, Call) shows without scrolling. *(owner, 2026-12-24: the search page's buttons filled a phone's screen before
  the first result, and its card didn't name the shop)*
- **A rename changes what we say, not what another system sends.** Check: for each replaced value, name who produces it; one
  that the API, a store or a provider makes keeps its own constant, and a test compares it with its source.
  *(architect hook on ST-097 slice 1, acf476a5: the staff page asked for the code of an authenticator entry that doesn't
  exist, and the test data had been renamed with it)*
- **A planted value that must never appear is one that chance can't write.** Check: match it as a whole value, or plant
  a word; then scan a moment and an id that hold its digits. *(browser suite of ST-097 slice 3, 2026-12-24: "4321" was
  found inside the page's time in milliseconds; again on BUG-054, 2026-12-30: "4321" was in the hash that names a script,
  so the owner's catalog plants six digits now, and `self-check.sh` lists a shorter one)*
- **A shorter label keeps its meaning for a screen reader.** Check: for each word taken off a link or a button, the
  accessible name still says where it leads or what it does. *(architect hook on ST-097 slice 3, 37519a50: "Sign in for
  directions" became "Directions" and led to sign-in unsaid)*
- **A part of a page refuses as the page does.** Check: for each read a new part makes, try a lost session, a 403 and an
  outage; each shows the notice the whole page would. *(architect hook on ST-097 slice 5, 06d2bebf: a lost session in the
  overview's products said only "couldn't load")*
- **A browser test's own clicks move the page.** Check: a test about the scroll position reaches its controls without a
  scroll, and runs 20 times before it is trusted. *(ST-097 slice 5, 2026-12-24: "never scrolled" had been scrolled to
  "Show results", and failed once in twenty runs after #204 was merged)*
- **One thing at a time uses the web build.** Check: before `playwright test`, no build of the same folder is still running,
  also one that a time limit moved to the background; after an overlap, build from an empty `.next`. *(ST-097 slice 6,
  2026-12-24: 106 browser tests failed without styles while a build ran beside them)*
- **A link to the next step is on the page the person lands on.** Check: for each step a person can leave, a test starts from the
  front page with that state and finds the way on. *(BUG-024: "Start verification" was on a list that a person with one
  business is sent past)*
- **A choice the server always refuses isn't offered.** Check: for each "refused until X" in the notes, look at the screen that
  offers it. *(BUG-025: the notes knew that no locality could be used)*
- **A status shown is one the server sets.** Check: for each status the copy words, find the write that makes it. *(BUG-026:
  nothing sets a business to PENDING)*
- **A read that can be asked for twice keeps the newest, and never lands over a save.** Check: a test answers two reads in the
  wrong order, and one after a save. *(architect hook on BUG-027, 13ea20f6: `refresh` had one guard, for a page that is gone)*
- **A function kept in a ref is cleared with the effect that put it there.** Check: a test signs in, signs out and calls it.
  *(same review)*
- **A read that fails in any way ends the loading state.** Check: each promise an effect starts has a path for a throw, and
  a test sends an answer of the wrong shape and finds the retry. *(architect hook on ST-098, 91ecb855: a category without
  its `ancestors` would have left the standee's page loading)*
- **Rows with a fixed date go with a fixed clock.** Check: a test that runs on today's date seeds dates relative to today, or
  removes the seed's fixed ones first. *(CI on 2026-12-25: `SearchCardPrivacyTests` failed on every branch, as the profile
  seed closes its shop that Christmas)*
- **Before a call is counted by who makes it, look at whether it says who.** Check: for each path of a rule about signed-in
  callers, open the client that calls it and find the token. *(design review of BUG-030, F1: the lists go without one)*
- **A limit is tried with everything a page needs, the session included.** Check: use up the shared limit, then load the page from
  nothing. *(same review, F2: the refresh was refused, and the owner looked signed out)*
- **Before a control is loosened, list what leans on it.** Check: search the reviews and the decision log for its name.
  *(same review, F4, F5: DEC-067 and the account's changes had only the address limit)*
- **A test that needs a day fixes the day.** Check: a test of hours, holidays or freshness sets the clock; none removes a seeded day
  to pass. *(the search card test failed on 25 December 2026, and its first fix held for that day only)*
- **A commit waits for its checks to pass, not only to end.** Check: the commit is joined to the checks by `&&` under
  `set -eo pipefail`, never by `;`, and no `| tail` hides an exit code, also for a change of comments only. *(ST-098,
  54d0d3d1: pushed after 16 failed browser tests; ST-110, a2136494: pushed with a comment that broke the build, 2026-12-25;
  ST-060, 05fccb4b: `self-check | tail; git commit` hid a line that was too long, 2026-12-31; BUG-091, 048088cb: a failed test case
  printed by the line above, 2027-01-02)* Enforced by: `Skill/developer/scripts/checked-commit.sh <message> -- <test command>`, which commits
  only after the tests and the self-check pass.
- **A limit on rows that can tie says which of them stay.** Check: for each `LIMIT` over a key that several rows share, a test puts
  the cut inside a tie and expects the lowest ids; "the index's order" is no answer, as another index gives another. *(BUG-089's
  design review, 2027-01-02: reading only the room left would have dropped 253 of 1,000 rows that belong in the list)*
- **A changed statement is timed with each filter it takes, alone and in pairs, before and after.** Check: the list of timed cases
  names every filter of the request, with one that few documents pass; a mix's p95 isn't enough, as one slow query in 25 hides
  in it. *(BUG-089, 2027-01-02: "rated 5, verified only" went from 13 to 189 ms; 24 cases and a load run had not shown it)*
- **Test data differs in the way the code tells apart.** Check: for two tests in a row, such as a box and then the shape in it, one
  case passes the first and fails the second. *(BUG-089, 2027-01-02: every service area in the tests was a square, its own box)*
- **The last backend run before a commit is the coverage gate.** Check: `backend/scripts/coverage.ps1` ended with 100 % of
  lines and branches; `dotnet test` alone measures none. *(CI on ST-111, 79df1d5f: 4,411 tests passed and four branches had
  no test, 2026-12-25)*
- **What bash unsets when a coprocess ends is copied before the coprocess can end.** Check: put `sleep 0.2` after the line that
  lets it finish, and run the test. *(#214's perf job, 2026-12-25: `quick_PID` was read after the line that ended it; with the
  sleep it failed 40 times of 40)*
- **A fix for one state of a thing is tried in all its states.** Check: list the states the API can send, and a test for each on the
  page that was fixed. *(BUG-033: BUG-026's fix covered open claims, and a rejected one still read "Not submitted")*
- **What a page offers follows the state the API checks, field for field.** Check: find the API's rule (`isOnAppeal != (status ==
  Appealed)`) and read the same field; then walk each state that leads on. *(BUG-031: the page read the queue, which stays
  "Appeal" after the appeal is over)*
- **Before a page asks who may do something, look for the hook that already asks.** Check: grep the API function's callers; the hook
  forgets the last person's answer and has its test. *(architect hook on BUG-034, f2e46441: a second one didn't)*
- **A renamed function's own comment is part of the rename.** Check: after a rename, read the comment above the declaration;
  it must say what every caller now uses it for. *(architect hook on 157c2518: "may suspend and lock" above a hook that
  also decides who takes a case)*
- **After a merge, a test file split off on the branch gets what main gave the original.** Check: `git diff <old base> origin/main --`
  the file it was split from, and copy each new fake; and read a run's exit code, not only "N passed". *(BUG-031 branch and
  ST-111, 2026-12-25: 4,535 tests passed, but 13 unhandled errors from `Overview.verification.test.tsx` failed the run)*
- **Stored JSON that a shared page reads is checked, never assumed.** Check: a test gives the reader each key missing, of
  another type and out of range, and the page still answers. *(architect hook on ST-112, 137d0650: one rental with half a
  shortest rental would have failed a whole search page)*
- **Before a design, search the notes and decisions for the state it creates.** Check: grep `Docs/guides/developer-notes.md` and
  the decision log for the status, column and event names; list in the design each "open for the story that ..." it answers.
  *(BUG-032: DEC-052 item 7 and two notes on UNMANAGED were found by the reviews or after the code, not by the design)*
- **Taking someone off a thing lists every column and table about them.** Check: read the CREATE and ALTER of each table that
  names the business or branch, and mark each column kept or cleared, what waits for staff included. *(BUG-032, S-1 to S-3,
  A-3, A-4: a waiting rename, the legal name and archived drafts' addresses were missed)*
- **A write to an append-only table is tried against its trigger and checks before it is designed.** Check: read the table's
  constraints and triggers in the migrations. *(BUG-032, S-4, A-5: `cardinality >= 1` refused the empty list)*
- **A worker consumer's test builds it as the worker does.** Check: the modules' `RegisterJobs` on the worker's own services,
  then resolve it; one built by hand hides a missing registration. *(BUG-032: `IProviderRoles` was registered for the API only)*
- **"Never public" is a status, not an empty date.** Check: a rule about the past reads the state machine; test it on a seeded row,
  which may have no date. *(BUG-032: a seeded shop has no `published_at` and would have been archived)*
- **"When it changes" names the states it changes from.** Check: for each write on a transition, walk every state it can come from.
  *(BUG-032, A-2: a first approval would have made a new shop's prices unconfirmed)*
- **A status that two modules compare is a constant in the owner's contracts.** Check: grep the literal in the other modules.
  *(architect hook on 14cdbe4a: "UNMANAGED" was written out in Identity)*
- **"Once" is checked against the job, not the request.** Check: for each "a repeat changes nothing", kill the first one's job for good and
  repeat; the work must still get done. *(BUG-036: a data file or a deletion whose job was dead could never be asked for again)*
- **A test of a limit waits for the limit, not for a longer time.** Check: a test with `Task.Delay` beside a timeout is given the
  limit's own token to wait on; try it with the limit set later than the old delay. *(CI on #220, 2026-12-25: a 300 ms delay and a
  100 ms limit came due together on a busy runner, and `CandidateFinderTests` failed once)*
- **A break counts only against a test seen passing first.** Check: the break script runs its tests unbroken and stops if
  one fails. *(ST-113, 2026-12-25: a new test with a badly chosen example "caught" a break it was failing without)*
- **What customers see is on the web and on Android.** Check: before a story moves to IN_TEST, name for each of its screens
  where Android shows it, or write in the backlog row what is left. *(ST-112, 2026-12-25: #218 changed the web's cards only
  and said IN_TEST; Android showed a scooter's rent as "₹400")*
- **A fact taken out of one place must be shown in another.** Check: for each stored fact a customer page filters out of its plain
  details, name where the page says it, whatever the owner typed elsewhere. *(ST-114, 2026-12-26: how many share a room was
  only in its suggested name, so "Corner room" said nothing; found on reading the page's test, not by a failure)*
- **Hiding a field hides what it was the way out of.** Check: when a form stops drawing a field, read each refusal that names it,
  and what a saved value of it does on the next save. *(ST-114: with no brand or model, "change the brand, model or details" was
  no help to a second "Double sharing room", and an edit would have rewritten the item)*
- **A `beforeEach` that returns something hands it to Vitest as the clean-up.** Check: braces round a mock's reset or set-up, never
  `beforeEach(() => mock.mockReset())`. *(ST-114: the mock was then called after the test, and one that never answers hung it)*
- **A test's example must be able to show the fault.** Check: a test that something is not drawn uses data the page would draw
  otherwise. *(ST-114's break-checks: a fact of the wrong kind was dropped in any case; `as never` on a mocked refusal hid that its
  field was called `fields`, not `problems`)*
- **A client's test uses an answer the API can send, and both clients are tested with the same one.** Check: take the fixture's
  fields from the API's own test, and for each edge case of a shared answer compare what the web and Android say. *(architect
  hook, ST-114, 2026-12-26: a PG with no locality said "Call for the address" on Android and nothing on the web, and the
  Android test gave it a radius that the API leaves out; without one it said nothing there too; BUG-047 and BUG-066,
  2026-12-28: both clients' test shops said `OPERATIONAL`, the API `ACTIVE`, and no shop's page opened on Android)*
  Enforced by: `RecordedBranchAnswerTests`, `recorded_branch_test.dart`, `recorded-branch.test.ts` (a shop's answer; record the
  answer of the next screen you build the same way).
- **A word let in is followed to every place that asks about it.** Check: when a reader takes a new value of a status, list each use
  of what is read from it (`isUnmanaged`), say what that use does with the new value, and compare it with the other client.
  *(architect hook on BUG-047, 2026-12-28: Android read `NEVER_MANAGED` as "not unmanaged", so such a shop could "answer" a
  report; the web asks for `MANAGED`)*
- **A lookup up the tree says what is missing.** Check: an `of(context)` that finds nothing fails an `assert` that names the widget
  to put there, with a test. *(same review: the card's runner was a bare `!`)*
- **What goes on after a sign-in is held by what the sign-in leaves on screen.** Check: for each action that waits for an answer
  with a widget's `context` or `ref`, name what can take that widget away meanwhile (a list read again, a new key), and a test
  holds that answer back until it has: a fake that answers at once finishes before the screen is drawn again. *(BUG-047,
  2026-12-28: "Sign in to call" on a result card signed in and opened nothing on the emulator, with its test green)*
- **What the package brings is read from the package.** Check: for each font, sound or data file the app needs, a test reads the
  bundle's own list, as the test engine doesn't miss what isn't there. *(BUG-048, 2026-12-27: every icon was a box on a phone)*
- **Every `??`, `?.` and `is null` you add names the test that takes it.** So do a comparison with a nullable value and an
  `is { … }` on something that is never null: each hides a null branch. Check: before the long coverage run, run the change's
  tests with coverage, then `python Skill/developer/scripts/uncovered-branches.py`, which lists every branch of the changed
  files that they don't take. *(ST-114, 2026-12-26: the full gate, 1 h 10 min, failed on one `?? []` in
  `RentalRules.PeriodsOf`; again in ST-071 the same day, on four branches that my own measurement held, below where I had
  cut its list with `head`; again in ST-115 the same day, on `error.TargetSite?.` and a new setting whose check had no test;
  again in #281, 2026-12-29, so the self-check now says when the change's files weren't measured, and the gate names the line.
  A suite run in pieces shows branches as half taken that two pieces take between them: measure those in one run; again in
  #300, 2026-12-30: the self-check had said that 21 files weren't measured, and I left it to GitHub's run, which failed after
  33 minutes on `SearchedFor?.Shown` and on the closing brace of a `try` that opens an `await using` and returns, a trap the
  developer notes name. Run the measurement when the self-check asks for it; it now names such a `try` too; architect hook on
  ST-083 slice 1, 2027-01-01: a listed null branch was closed by writing `Nullable.Equals`, and that null would have emptied a
  published listing's area. Say what the null does before you make its branch go away)*
- **A step that starts to run more than once takes its counters along.** Check: when a method gets a second caller or a loop round it,
  list every metric, log line and audit row it writes, and say for each whether it counts the step or the whole request; a test runs
  the step twice and reads the count. *(DEC-110, 2026-12-30: a search that looked again was counted twice in
  `search_exact_model_total`; found by the review of a later merge)*
- **A drawing the owner approved is the specification of the screen.** Check: before writing a page's tests, put its photo beside
  the approved picture and go through it box by box: the words, what is a button, what sits inside what. *(ST-071, 2026-12-26: the
  first build had the words under the card, links for buttons, one column for two and other sentences; found by comparing the
  photos, after the tests were written)*
- **For each thing a person can do in a flow, ask what doing it again and again gives them.** Check: the design names, for each
  action, who can repeat it, what it puts off or silences, and what limits it. *(ST-071's design review, 2026-12-26: a shop
  could keep a case from staff by answering every three days, and repeats counted towards no limit)*
- **A key made from a person's device is a link between the tables that hold it.** Check: list the tables a new hash or id shares
  with others, and what they hold beside it; if one holds a contact, use another label or id. *(ST-071's design review: a report's
  device key equalled the one that grievances keep beside a phone number)*
- **A break script can be stopped half way, with a break in the code.** Check: copy the sources first, run it a test class at a
  time inside the time limit, and compare the sources with the copy at the end. *(ST-071, 2026-12-26: a run was about to pass the
  two-hour limit)*
- **A test of a refusal checks that nothing was done, not only the answer.** Check: after each expected 403, 404, 409, 412 or 422 of
  a write, read the row it would have changed. *(ST-071's break-checks, 2026-12-26: without its conflict-of-interest check a
  staff decision was saved and still answered 403, as reading the case back was refused; the test passed)*
- **A name looked up in another module's answer may not be there.** Check: grep the diff for `[key]` on a dictionary built from
  such an answer, and say in each what is shown instead. *(architect hook, ST-071, 2026-12-26: one case about a business that is
  gone would have answered 500 for the staff's whole list)*
- **A new state of a thing is walked through every page that shows it.** Check: open each page and card for it as a guest and signed
  in, on the real stack, before the pull request. *(BUG-035: a shop without a phone, new with BUG-032, still asked guests to sign
  in to call)*
- **What one caller isn't given is null, not absent.** Check: before a rule reads a field, find who fills it and for whom.
  *(BUG-035: `PrimaryPhone` isn't read for a guest, so "has a phone" from it would have been no for every shop)*
- **Every cap says when it cut something, not only the one you wrote for it.** Check: grep your diff for `LIMIT`, `Max` and
  `Take`, and name for each the test that meets it and what the person is told. *(architect hook, ST-115 slice 1b, 2026-12-26: the
  file named each list cut at 5,000 rows, while the 501st business vanished in silence)*
- **A read of many things for one person is one query a kind, on the transaction it belongs to.** Check: look for an `await` inside
  a `foreach` in your diff; join it into `= ANY(@ids)`, or write down why there are only a few. *(architect hook, ST-115 slice 1b:
  one query for each branch's private address, without the job's transaction, while the job held the person's row)*
- **"It is there" proves nothing if it could have been there before.** Check: when a lost answer is looked up in a list, name what
  the list may hold from an earlier request, and give the lookup the one to ignore. *(architect hook, ST-115 slice 2, 2026-12-26: an
  old file still listed would have passed for the new request)*
- **An answer that comes after its timer stopped is dropped.** Check: for each poll, a test answers the last call after the limit.
  *(architect hook, ST-115 slice 2: a late "still preparing" would have started the minute again)*
- **A list that must agree with another list is one list, or fails closed.** Check: for each pair (a matcher and an exclusion, a
  policy here and one there), ask what a new entry gets when only one is changed. When they can't be one, a test reads the second
  from the code and compares, as `writing-pages.test.ts` finds the pages that use `ForOnePerson`. *(design review of ST-092,
  2026-12-26: files and other letter cases would have had no policy at all; again in the architect hook on BUG-052, 2026-12-29: the
  addresses of the pages where people write, beside the pages themselves, with the languages typed in once more)*
- **What a router setting refused by itself is refused somewhere else when the setting goes.** Check: before removing
  `dynamicParams`, a matcher or a guard, open the addresses it refused, and read the status, not only the words. *(ST-092: once
  no page was stored, `/fr/search` said "can't find this page" with a 200, as its frame had already gone)*
- **A test that something doesn't happen has a control where it does.** Check: the same steps with the one thing changed that
  should let it happen. *(design review of ST-092: "the injected script doesn't run" also passes when nothing was injected)*
- **A page that can be left open says what was sure when it was read, not now.** Check: for each fact with a freshness, ask what
  the page says after the app was away for two days, and test the return. *(UX review of ST-066 s3, 2026-12-27: an offer's page
  would have gone on saying "In stock")*
- **A page that shows part of another page's facts shows all that go together.** Check: list what the first page says of the thing
  (open now, the live status, a banner), and find each on the second. *(UX review of ST-066 s3: an offer's page said "Open now" of a
  plumber who had set "Not available right now")*
- **Look at a new style on the screen before its tests are written.** Check: photograph each kind of page with the app's own
  font, in light, dark and at twice the letters, and look at every control. *(ST-097 A1, 2026-12-26: the buttons and chips
  were not in the look's font, and the home's logo shrank to nothing at twice the letters; the tests passed)*
- **A test that no longer sees the whole list gets a taller window, not a weaker check.** Check: in the diff of each changed test,
  every `expect` that went has one in its place that would catch as much. *(architect hook, ST-097 A1, 2026-12-26: a new header
  left four cards in view, and "these five, in order" had become "the fifth is there")*
- **What fits is measured, not counted in letters.** Check: a rule on width uses the text as it is drawn (`TextPainter`), and a
  test has a name of wide letters. *(architect hook, ST-097 A1: 16 characters were taken to fit beside the logo)*
- **A test you change may have a twin in another part, which the pull request doesn't run.** Check: when you change what a test
  of a list, a page or a file expects, grep the whole repository for what it reads (`src/app`, the list's name), and run what
  you find. *(#231, 2026-12-26: the web's test left the new catch-all page out, the backend's test of the same folder didn't;
  a web-only pull request skips the backend's job, so main failed after the merge)*
- **"Once a second" doesn't say how many are open at once.** Check: for each cache or limit that goes by time, a test in which the
  first call takes longer than the time. *(BUG-037, 2026-12-26: the shared readiness answer was asked again each second while the
  first question still hung, five at once on the real stack)*
- **A rule that becomes shared is given to every field of its kind.** Check: when a check moves to a shared helper, grep the
  narrower checks it replaces (`IsControl`, a regex of its own), list the fields that still have one, and move each or write down
  why not. *(the review of ST-011 and ST-012 asked for people's names' rule on business names too; offers got `VisibleText` on
  2026-12-21, while the names of businesses and branches kept a check for line breaks only until 2026-12-27)*
- **A rule that counts is tested at the count itself.** Check: "7 or more" has a test with 7 and one with 6; break the number both
  ways. *(break-check of the small security fixes, 2026-12-27: with only longer numbers tested, "8 or more" passed)*
- **A limit against load is put where the time goes.** Check: before choosing it, time each step of the request (reading the words,
  the database, the cards) with a small and a large input, and look at the answers' status first. *(DEC-097, 2026-12-27: a review
  proposed to limit the words sent to the database, which hardly noticed them; reading them took the processor 2 ms each)*
- **A note that tabs share is taken back only by the page that wrote it.** Check: for each `removeItem` of a shared key, let another
  tab write between this page's write and its removal, and look for the other's value afterwards. *(BUG-070, architect hook,
  2026-12-30: without the browser's lock, one tab's answered renewal removed the note of another's that was still running)*
- **What is kept in two places is tested with each of them failing alone.** Check: for a value in storage with a copy in memory,
  one test refuses only the write and one refuses everything. *(security review of DEC-097, 2026-12-27: with the storage full,
  the read still worked and found nothing, so "Sign out" did nothing)*
- **"Done" is said only of what was confirmed.** Check: for each message of success, name the answer that proves it, and test the
  neighbour that proves less (a dead session says nothing of the other devices). *(same review)*
- **What tabs share is tested from the tab that did nothing.** Check: for each shared note, lock or message, a test plays the tab
  that heard late, heard nothing, or was left when the acting one was closed. *(same review: the other tab stayed signed in,
  and an old message's "OK" erased the next sign-out's note)*
- **What waits is tried again by an event, not by every call that finds it waiting.** Check: in the waiting state, make the call
  several times and count the requests, and the messages to other tabs. *(architect hook, DEC-097, 2026-12-27: each call of a
  signed-out page asked the API again and made every open tab ask too)*
- **An alert over several measures is fired with each measure alone.** Check: for a rule with more than one metric, `alert_rule_cases.py`
  has a case where one is late and the others are 0. *(BUG-044, 2026-12-27: `max(a or b)` read `a` alone, as `or` drops a series with the
  same labels; the second measure had been added to close a security finding)*
- **When something happened is recorded when it happens, not worked out later by a job.** Check: for each date a job stamps, ask what shows a
  row it never stamped, and whether the job's own write moves what it reads (`updated_at`). *(ST-116 design, architect A-1, security S-2 and S-9)*
- **Two jobs that need the same lock at the same time are one job.** Check: list the recurring jobs with the same period and the locks they try;
  the loser waits a whole period. *(ST-116 design, architect A-2: the words would have gone a day after the papers)*
- **A batch is filled by account, not by row, and repeats until nothing is due.** Check: a test gives one account more than a batch, all due
  first, and another account still gets its turn. *(ST-116 design, architect A-4, security S-5: create and withdraw in a loop would have
  filled each day's batch)*
- **A guard in the database rests on something the app can't set.** Check: for each exception in an append-only guard, write the two
  statements with which the app's own credential would misuse it. *(ST-116 design, security S-3: a marker column on another table opened it)*
- **A change of how long something is kept starts with every text that promises it.** Check: grep web, mobile, the legal pages and Docs for the
  thing and for its number ("1 year", "30 days"), and list them in the design. *(ST-116 design, security S-6: the upload form, the
  public privacy page and "Your data" were missing)*
- **Before undoing a behaviour, find who asked for it.** Check: grep the reviews, designs and decisions for it, and name what the change replaces
  there. *(ST-116 design, architect A-9, security S-4 and S-7: an audit copy came from ST-052 S-14, a year's retention from DEC-035)*
- **A day a page names is the person's to its end.** Check: for each deadline shown as a date, a test on both sides of midnight in India, and the
  rule in the same words as the page. *(security review of ST-116's code, C-1, 2026-12-27: "Submit it by 18 Mar" closed at the hour it was
  started on)*
- **A condition with three parts has a test for each part alone.** Check: take each part out in turn; a test must fail. *(same review, C-8: the
  break-checks had tried two of the three)*
- **A job in one transaction stops before its lease does.** Check: for each job that loops, name what ends it in time, as a run past the lease is
  rolled back and starts again with the same load. *(same review, C-6)*
- **A job that serves many people in one transaction gives each a savepoint.** Check: a test with one row that the database refuses, first in the
  order, and another person's work that is still done. *(architect hook, ST-116, 2026-12-27: one refused note would have undone every day's
  deletions, for everybody)*
- **The text of a state fits every way into it.** Check: when a state gets a new way in, read its text for each of them. *(architect hook, ST-116:
  "not sent in time" fitted the new way and no longer the old one)*
- **A refusal that any call can get is handled where every call passes.** Check: for a rule that covers all endpoints (consents, a
  second factor, a limit), grep its error code in each client; a client that handles it page by page, or not at all, isn't
  finished. *(BUG-038, 2026-12-27: the web's owner pages read `consent_required` as "we can't find this page")*
- **A page that says "wait" has a way out.** Check: for each state that waits for work of ours, a test in which the work never
  comes shows what the person can do next. *(BUG-036 reopened, 2026-12-27: the API took the request again, and the page had
  no button for it)*
- **What a module remembers about a person is kept with whose it is.** Check: for each module-level variable that a call of a
  signed-in person sets, a test lets a second person sign in and expects nothing of the first. *(architect hook on BUG-038,
  2026-12-27: a read refused to one person made the next one's page start again, and lose what was typed)*
- **What an owner can enter, a customer can read.** Check: for each kind of value a form saves (a schedule kind, a unit, a state), a
  test draws the customer's page with it, on each client; what is left out on purpose has its reason in the code.
  *(BUG-039, 2026-12-27: emergency hours were saved and sent, and neither page drew them)*
- **A rule that refuses at the end is asked at the start too, by the same function.** Check: for each refusal of a last step
  (deciding, publishing, paying), the read and each earlier step call the same rule, and a test walks them as the refused person.
  *(BUG-040, 2026-12-27: who refused a claim could take its appeal and fill in the decision)*
- **A longer list is looked at on the smallest phone.** Check: when a list of choices grows, a test holds the screen's main buttons
  within 360 x 640. *(BUG-041, 2026-12-27: six lengths of a live status, one a row, would have pushed "Busy" off the screen)*
- **A changed limit or stored value says what becomes of what is there already.** Check: the notes name who is over a lowered limit, when
  a running API sees a migrated value (name the setting, `Taxonomy:CacheSeconds`), and which scripts write past the check.
  *(architect hook on BUG-041, 2026-12-28: a test's comment said "read once" of what is read every 5 minutes)*
- **A browser test waits for a call that the page doesn't wait for.** Check: where a page shows its result before the API answers (a
  sign-out, a counted tap), the test reads the call with `expect.poll`, and passes when the call is held back by a third of a second.
  *(main's CI after #259, 2026-12-28: the sign-out's call was looked for once, right after the other tab had changed)*
- **What a test checks after a step isn't true before it.** Check: after a step that loads the page again, wait first for what only the
  new page does (its own call), never for an address or a button the old page has too, nor for "load", which a dialer's link stops.
  To judge a test that failed once, run it many times under the load it failed under, before and after the fix, with a trace.
  *(BUG-047's full run, 2026-12-28: "a guest's Call signs in" passed its checks on the page under the sheet; 15 of 60 failed under
  load, and 13 with my first fix, which waited for "load")*
- **A message with a `{value}` in it is never shown by its key alone.** Check: for each place that maps an error to a
  copy key made for another screen, a test reads the whole sentence as a person sees it, with the value filled in.
  *(BUG-067, 2026-12-28)*
- **What a review asks for "before launch" becomes a bug or a story the same day.** Check: each finding left open names
  its BUG or ST number; a line in the developer notes is no owner. *(BUG-065, 2026-12-28: S-19 stood in the notes for ten
  days, in no story)*
- **"Every page" includes the ones that failed, load, or come back.** Check: for something every page must have, list the error
  screens, the loading state and a page the browser's Back restores (`pageshow` with `persisted`), and test each. *(security
  review of BUG-063, S-1 and S-2, 2026-12-28: a failed page had no way to sign out, and a kept one would have shown the last person's case)*
- **What closes when the focus leaves it must not move the page.** Check: a browser test opens it and presses a link below it, once, and
  arrives. *(UX review of BUG-063, U-1, 2026-12-28: the staff's menu lay in the page and closed on the way to "Reports", so the link
  moved from under the press and nothing opened)*
- **What comes after a page load keeps its place from the start.** Check: for each thing that waits for the session or a read above other
  controls, look at what is under it before and after. *(same review, U-2: the staff's links jumped a row when "Account" came)*
- **Words that matter are on the way of the keyboard.** Check: tab through a menu or a sheet and list what a screen reader says; a plain
  line between two buttons isn't in it, so it names their group. *(same review, U-3: "Signed in as" was the point of the change)*
- **A question says what its button does.** Check: read the question with only its button's words: is the consequence there? *(same
  review, U-4: "You're still signed in", then "Leave", didn't say that Leave signs out)*
- **A menu that opens over links is checked open, at each layout's width.** Check: axe's target-size runs with the menu open, on a
  phone and on a wide window. *(BUG-063's browser test, 2026-12-28: the staff's account menu half covered "Grievances", and at 320 px
  opened past the window's edge)*
- **A scripted server forgets what the real one forgets.** Check: in a browser test that signs out, the script refuses the next renewal
  too, or a page loaded later is signed in again. *(BUG-063, 2026-12-28: three tests failed on the double, not on the page)*
- **What a caller relies on is written where it is promised.** Check: for each "it does X before it returns" or "it always loads a
  page" that a caller needs, the function says so and one of its own tests holds it; a note at the caller alone is not seen by who
  changes the function. *(architect review of 27335fed, 2026-12-28: the menu needs `signOut` to make a guest at once, and `onPageShow`
  needs `loadPage` to be a full load; neither said so)*
- **"The first one on the page" says which one that is.** Check: at a `querySelector` for a kind of thing, the comment names what the
  first match is on each page it runs on. *(same review: the first "Sign in" is the header's on one site and the page's in the other)*
- **A text left in English says until when.** Check: a new key that falls back to English stands under a comment with its decision, or
  a reader takes it for forgotten. *(same review: `nav.customerSite`)*
- **A style rule is seen to be needed.** Check: take each new rule out of the built style sheet and run the test that measures the
  page; a rule nothing misses is a double, applies nowhere, or guards what no test looks at. *(BUG-049, 2026-12-28: of eight new rules
  five were not missed. `width: 100%` hid that the grid's column mattered, and a margin for the hours page never applied, as a stronger
  rule beat it: its two buttons still touched on a phone)*
- **A rule for every element of a kind spares those with a look of their own.** Check: list the elements a new wide selector matches
  (`fieldset`, `label`, `button`) and compare a picture of each page that has one with the picture before. *(UX review of BUG-049, F-1,
  2026-12-28: the groups' rounded box bent the line over each weekday)*
- **A form is measured with everything it can show.** Check: the layout test types what brings more (a search's answers, a second
  phone), counts ticks as well as boxes and every kind of card (`section`, `form`) as a neighbour, and measures at 320 px too.
  *(same review, F-2, F-4 and F-7: the areas found and a second phone's "Remove" touched, and the test had looked at the form as it
  opens; "Acknowledge" touched the card under it, a `form`)*
- **"Every form" is a list, not a feeling.** Check: before a change says it reached every one of a kind, `git grep` the
  kind (`<form`, `className="error"`) and go through the hits; each one is done, or named as the exception in the same
  sentence. *(UX review of BUG-050, 2026-12-29, F-3 and F-6: the filters, a saved place, the authenticator's set-up and
  the closure's date still had the old messages)*
- **A box that changes while the person types isn't an alert.** Check: for each `role="alert"` whose words follow the
  fields, type in a field and see whether the words change; a list of problems is a named group that takes the focus.
  *(same review, F-4: two summaries got shorter with each field put right)*
- **An answer that comes after the button was disabled finds the focus gone.** Check: where a button is `disabled` while it
  sends, the test of a refused answer asserts `toHaveFocus()` on the field it is about, or finds the words in an alert.
  *(same review, F-2: the date the API refused was drawn and not heard)*
- **One field's problem looks the same whoever found it.** Check: for each field the page checks, list what the API can
  refuse about it too; both are said at the field. *(same review, F-5: a wrong authenticator code was plain text under the
  form, a missing one red at its box)*
- **A message calls the field what its label calls it, in both languages.** Check: read each message under its label;
  the words for the thing are the label's. `git grep` the label's key: a field with two labels (a shop's address, a
  person's own) needs the message under each. *(same review, F-7 and F-8: "ಸಂಖ್ಯೆ" alone reads as a phone number, and
  "Choose the locality" stood under "Search for an area"; the fix then asked a home for its shop number, found by looking
  at picture w04-12)*
- **A flag is named for what the code does with it, not for who sets it first.** Check: read each caller's value against the
  flag's name; a caller for whom the name is untrue means the name is wrong. *(architect hook on BUG-050 fbd47c9f,
  2026-12-29: a half-typed date, found by the page, was sent as `isFromApi: true`; it is `canRecheck: false` now)*
- **A test that measures a page names what is wrong, also when a part it measures from is missing.** Check: take one label and one
  hint out of the page and read what the test says; a `TypeError` from inside `page.evaluate` names no field. *(architect hook on
  BUG-049, 2026-12-29: `labels![0]!` and `getElementById(id)!` in the layout test)*
- **"Is it filled in" is asked of the text without its spaces, also when it is joined from parts.** Check: a test joins two
  empty values, which leaves one space, and expects "not filled in". *(architect hook on ST-119 s1, 2026-12-28: attributes
  without a value counted as an item's detail)*
- **A column added to a public view is added to that view's allowlist test in the same commit.** Check: for each
  `CREATE OR REPLACE VIEW` in a migration, `git grep` the view's name in `backend/tests/ItsNearby.IntegrationTests` and run the
  classes that read `information_schema.columns`, not only the tests of what the column is for. The list says why the column is
  safe to show. *(PR #267's CI, 2026-12-28: `has_hours` was in the view and in neither list)*
- **A `*.Contracts` type grows only by what another module calls.** Check: each member the diff makes `public` in a
  `*.Contracts` project has a caller in another module; what only its own module needs is `internal` there, with
  `InternalsVisibleTo` for that module. *(architect hook on ST-119 s3, 2026-12-28: `BranchNames.WordsOf`)*
- **A measure marked "provisional" is a setting, or the design says why it isn't.** Check: grep the diff for "provisional";
  each hit is bound from configuration, or names the design section that keeps it in code. *(architect hook on ST-119 s3,
  2026-12-28: how alike two addresses are)*
- **An answer scripted for a browser test has the fields the API sends, and the test is run before it is called written.** Check:
  the script's object is copied from an answer of the API (or typed as the page's own test data), and the new spec has passed
  once on this branch. *(ST-119 s4a, 2026-12-28: scripted shops had a `title` and no `categories`, so the page rightly showed
  none, and eight browser tests failed)*
- **When a component is given what it used to read itself, the reading's tests move to its new owner.** Check: for each hook
  or call a diff moves up, a test renders the component that now makes it, on the server too. *(ST-119 s4a, 2026-12-28: the
  chip's server render no longer read the place kept on the device, and the home that now does had no test)*
- **What a method promises, it sets itself.** Check: for each "never" in a method's or an option's comment, that method assigns the
  value and a test reads it from the method's own result, not only from an answer further on. *(architect hook on ST-119 s4a,
  2026-12-29: "Nearby" never widens its radius, but left `AutoExpand` at the search's default)*
- **State set for one call and reset on the next line says why the call has read it by then.** Check: at each set, call, reset, a
  comment names what makes the call synchronous. *(same review: "Use my location instead" and `requestSubmit`)*
- **A test of "asks again" holds the second answer and looks at the screen meanwhile.** Check: the script's second answer is a
  `Completer` (or a held promise), and the test says what shows before it is completed. *(architect hook on ST-119 s4b, 2026-12-29:
  nothing said whether the shops stay while the home is pulled down; they do)*
- **A limit set on one call differs from the client's own, or isn't set.** Check: at a timeout or a retry of one request, read the
  client's defaults first. *(same review: "Nearby" set the 10 seconds that `dioProvider` already has)*
- **A script that can do more changes the comments of the files it sources, too.** Check: after a change of a script's settings,
  grep every file it sources for what the setting was, and the usage text of each script that shares them. *(architect hook on
  5322716d, 2026-12-29: `stack.sh` still said that the project's name is fixed)*
- **Free text that is rewritten for show is rewritten only when it is surely what you take it for.** Check: the pattern's tests
  hold a value that nearly fits ("1,0,0,0" for an amount) and see it left as typed. *(architect review of BUG-059, 2026-12-28: a
  deposit with misplaced commas would have been shown as another amount)*
- **A pattern whose match is read as a number says how many digits it takes.** Check: beside each `int.parse` or `Number` of a
  match, the pattern has no `*` or `+` on its digits, and a test sends a number of 22 digits. *(architect hook on the merge of
  #273, 2026-12-29: BUG-074, a deposit of 20 digits stopped the item's page in the app)*
- **A setting added to a check of several settings has a test that sets each of them wrong, not only the new one.** Check: every name
  in the condition is in a test that expects the refusal. *(CI of #281, 2026-12-29: no test set `EvidenceViewsPerHour` to 0; it stood
  last, where the gap didn't show, until a new setting was added after it)*
- **The line behind a failed coverage gate is read, never guessed.** Check: the gate's log lists each line that isn't fully covered;
  the fix is measured on that line, in Release as CI builds. *(CI of #281, 2026-12-29: the gate named no line then; a likely one was
  changed, and the next run of half an hour failed at the same place)*
- **After one PR of a stack merges, main is merged into the next branch, even when git finds no conflict.** Check: `git merge-base --all
  origin/main <branch>` prints one commit. *(ST-119's stack, 2026-12-29: with two of them GitHub reported a conflict that the local
  merge didn't have)*
- **A slowdown is told apart from a busy computer by a figure that the load can't move.** Check: beside p95, compare the CPU time per
  request, and time the new step in one process, the old and the new code taking turns; a control session whose two runs differ by
  half is run again. *(ST-119, 2026-12-29: two sessions beside other test suites had controls of 10.1 and 4.9 ms; the hook found the
  CPU per request up in both, which my note had put down to the load)*
- **A constant gets no file of its own in `mobile/lib`: it goes where it is used, or in the theme.** Check: run
  `dart run tool/coverage_gate.dart` after `flutter test --coverage --branch-coverage`; it fails a file with nothing to run as
  "not loaded by any test". *(CI of #273, 2026-12-29: the hint's line count, with every line and branch covered)*
- **What is put at the end of a page is tried under everything that stays at the window's foot.** Check: at a phone's width
  scroll to the end and ask `document.elementFromPoint` at the middle of each new link or button; a test of its height, or of its
  place below `main`, passes while a bar covers it. *(found by looking at a picture of BUG-052, 2026-12-29: a shop's Call bar
  covered two of the footer's four links, after a reading of the styles had said it wasn't fixed)*
- **A way out added to a page with a form is tried with the form half filled in.** Check: for each link, button or header that
  the diff puts on a page, list the pages with a field; type there, use it, and look whether the words are still there. A link of
  the same name on one page behaves in one way. *(UX review of BUG-052, 2026-12-29, MINOR 1 and 2: the site's header gave the
  complaint page a "Sign in" that loaded it again and lost up to 2,000 characters, and "Terms of Use" opened a new tab in the
  sign-in's tick and replaced the page in its footer)*
- **A link to a page in one language says so to whoever reads another.** Check: each `/en/…` address in copy that exists in
  Kannada has `hrefLang` and words near it that say the page is in English. *(same review, MINOR 3)*
- **A page that gains "Sign out", or loses the reload after a sign-in, is tried with two people.** Check: with
  `test/session-store`, write and read something as one person, `become(GUEST)`, and expect nothing of it on the page, an answer
  still on its way included; a form of a customer is in `ForOnePerson`. *(security review of BUG-052, 2026-12-29, S-1: a complaint, its
  contact and its ticket stayed on the screen for whoever came next; the consoles had learnt this in BUG-063)*
- **A browser test looks for a list, a link or a button in the part of the page it means.** Check: `getByRole("main")` or the
  region's name stands before `.first()`, `.last()` and `.nth()`; after a change of the page's frame, the whole browser suite runs
  before the push. *(BUG-052, 2026-12-29: the last list of the home page was the new footer's, in `categories.spec.ts`)*
- **A shared component doesn't look for another component's markup.** Check: each `document.querySelector` in the diff stands in the
  file that draws what it finds, exported from there or passed in by the caller; its test draws the real component, not a copy of its
  classes. *(architect hook on BUG-052, 2026-12-29: the sheet that a data export and the consents use too looked for the header's
  account button by its class)*
- **An effect that opens, starts or connects something doesn't depend on a function from its caller.** Check: for each function
  among an effect's dependencies, a test draws the component again with a new one and looks that nothing closed or began anew; a
  comment that asks callers for "the same function" is the sign to keep it in a ref, which an effect of its own writes, never the
  drawing itself. *(architect hook on BUG-052, 2026-12-29: a sheet would have closed and opened again under whoever typed in it;
  then the ref was written while drawing)*
- **An address is judged by the host a browser opens, not by the one that was typed.** Check: each list or pattern of hosts compares the
  ASCII form (`WebsiteLink.HostOf`), and its test has the same host in full-width letters, with an ideographic dot and with a look-alike
  letter, a user name before the host, and an IP address in more than one notation. *(ST-121, 2026-12-29, found while the link rules
  were built: the rule against chat links had compared the text as typed since DEC-032)*
- **The tests of a changed answer are found by its address, not by the names of the changed classes.** Check: for each
  route whose answer changes, `git grep -l "<its address>" -- backend/tests` and run every class listed; the recording of a
  shop's answer is one of them. *(CI on ST-121 slice a, 2026-12-29: 431 integration tests chosen by class names passed, and
  the three of `RecordedBranchAnswerTests` failed in CI, half an hour later, for the new `hasWebsite`)* Enforced by:
  `self-check.sh`, for a shop's answer.
- **A test that needs several states of one thing walks one thing through them.** Check: count the sign-ins of a new integration test,
  staff included: the API takes ten a minute from one address (`VerifyRequestsPerIpPerMinute`). *(ST-121, 2026-12-29: two tests failed
  with 429 on their first run)*
- **A check made when something is sent has an "after".** Check: for each rule a submission checks, list what can still change its answer until
  somebody decides, and after that (another endpoint, a link by staff, the approval itself); a test makes the change after the submission. "Staff
  see it" names the screen and the words on it. *(security review of ST-120, 2026-12-29, S-1, and UX-4: a shop could be added after a claim was
  sent with a photo of tools, and the design's "the staff see the shop" was on no screen)*
- **An answer worked out at each read is read by whoever still holds an old record.** Check: for a new field on a record's read, go through each status
  the record can have and who can read it then, and say what the field tells them of somebody else. *(security review of ST-120, 2026-12-29, S-2: a
  rival's rejected claim would have told of a verified owner's draft shop)*
- **A refusal because the record changed says so by its code, and the choice it refused is dropped.** Check: for each new refusal, follow what the web
  and the app do with its code when the page was opened before the change; a test makes the change while the form is open. *(UX review of ST-120,
  2026-12-29, UX-7 and UX-8, security review S-8: a 400 told people to try again, and the kind no longer offered stayed chosen)*
- **An `UPDATE` of "all the live rows" misses the row that another transaction is adding.** Check: for each statement that ends, counts or
  limits all the rows of an owner, name the request that adds one, and see both lock the owner's row first; a race test holds a row
  until both wait. Then go through every endpoint that asks the same thing first. *(BUG-080, 2026-12-29: a sign-out missed the
  session a renewal was adding; the architect hook found the third endpoint, which still looked for the token's own session)*
- **When one design replaces another, each finding of the old one's reviews is taken, answered or filed.** Check: before the old one is
  dropped, list its findings beside the new design, each with where it went. *(ST-081, 2026-12-29: the first design's fix for BUG-080
  and three staff safeguards stayed on one laptop for six days)*
- **A rule for a query is tried on the ways people really ask, not only on the reported one.** Check: before the code, write what each step of
  the rule makes of the thing alone, "best … near me", "… shop near me", a shop's name, a brand, a place and a rental; each becomes a test.
  *(BUG-009 and BUG-012, 2026-12-30: the reviewed design changed the words once, and "best electrical shop near me" would have stayed
  empty; a rental's "scoter on rent" would have lost its "on rent")*
- **A test of a fallback proves that the first way failed.** Check: the same test, with the fallback off, finds nothing; for a search, look at
  what else is in the document: its category's name and aliases, and a title that resembles the word. *(BUG-007 and BUG-012, 2026-12-30: two
  tests' shops were found by the first look, through "Carpenter works" and "Kirana & general store"; and five of the eight queries of the
  second look's speed scenario had never looked again, seen when they were tried on the real catalog)* Enforced by: the `setup()` of
  `perf/k6/search-second-look.js`, which stops the run when a query is answered at the first look.
- **A rule that reads the catalog's words is tried on the real catalog.** Check: list what the rule says of the words of the migrated
  taxonomy, commonest first, and read the first fifty. *(BUG-009, 2026-12-30: "shop" is a word of 44 aliases and "and" of 7, so
  "best wood shop" was answered with "shop"; the unit tests' small vocabulary had neither)*
- **A test that isn't about a time limit runs with one it can't reach.** Check: for each new test through code with a `…TimeoutMs`, its options
  set the limit to a minute (`SearchTestKit.PatientOptions`); one that is about the limit leaves what must end in time a second or more.
  *(BUG-011, 2026-12-30: on a busy laptop the probe's real 200 ms ran out, and a test of the shops' order read a 10 km ring for 50)*
- **A new path through the search has a speed scenario that takes it.** Check: name the query of `perf/k6/lib/search-queries.js` that reaches the
  new code; when there is none, add a mix of its own, with its worst case, beside the stable one. *(architect hook on BUG-007, 2026-12-30: the
  design said that the `search` scenario measures the second look, and not one of its queries has one)*
- **A migration that adds rows of a new kind says what the running release makes of them.** Check: read the reader of that table on
  `origin/main` (what it leaves out, what it does with the rest) and write the answer in the migration. *(architect hook on BUG-012,
  2026-12-30: 0088 said it of the Kannada shop words and not of the English ones)*
- **A rule written in several places words its condition the same way in each.** Check: grep every place that decides it (the SQL, the count
  in C#, the ranking), put them side by side, and name a row that one takes and another leaves, a new kind of row included. *(architect hook
  on BUG-012, twice on 2026-12-30: a shop was "a branch" in C# and "not an offer" in SQL; the first fix made those two alike and left the
  ranking apart)*
- **A shared piece is looked at in its new place, not only tested there.** Check: when a component of the customers' pages goes into the
  console or a list, take its picture before the pull request: it brings its own margins along. *(BUG-055, 2026-12-30: the price stood a
  line below its name; every test was green. BUG-107, 2027-01-02: two new buttons touched, as the console hasn't the spacing of the owners'
  pages)*
- **The height that takes a tap is measured on the page, with its neighbours there, not worked out from the CSS.** Check: for each link or
  button on a card, use `tapHeightOf` and `expectWholeTapHeight` (`web/e2e/tap-area.ts`) at 360 px. *(BUG-109, 2027-01-02: the mark got 6 px
  more on each side and was taken for tall enough, at 36 of 44; the name above it had lost 8 px to the line below, unseen)*
- **A fault of size or place found on one client is looked for on the other before it is closed.** Check: when a tap area, a gap or a label is
  mended on the web, measure the same part in the app, and the other way round; on Android use `expectWholeTapHeight`
  (`mobile/test/support/tap_reach.dart`). *(BUG-111, 2027-01-02: BUG-109 was mended on the web while the same mark took 26 dp of 48 in the app)*
- **A page with a field is tried with the keyboard open.** Check: a widget test sets `tester.view.viewInsets`, and the page's button is above it;
  a `Scaffold` lifts its body, not its `bottomNavigationBar`. *(BUG-112, 2027-01-02: "Send to our team" was behind the keyboard)*
- **Lines that should start together are compared on a wide screen too.** Check: measure where each starts at 1280 px, not only on a phone,
  where a maximum width does nothing. *(BUG-110, 2027-01-02: "Run by …" had its padding outside that width, 16 px left of the links)*
- **A commit "to be tidied later" goes through the hook like any other.** Check: no `--no-verify`, also not for a commit that stays on
  the laptop; leave the work uncommitted until it can be reviewed. *(BUG-055, 2026-12-30: tried once to save work half way, stopped by
  the session's own safety check before anything was committed)*
- **A test that something is refused has a twin, one step inside the rule, that is let through.** Check: for each test that expects null, empty
  or an error, change only the thing under test and see the other answer; without it another rule may be what refuses. *(BUG-084,
  2026-12-30: nine made-up words were turned away by an earlier rule, so the limit of eight was never tried, and only CI's
  coverage gate saw it)*
- **A "done once" mark is cleared when the thing it covers changes.** Check: for each column that says work was done (`…_swept_at`,
  `…_sent_at`), grep every statement that changes the row to a state in which the work is due again, and have a test go through both states.
  *(security review of BUG-078, 2026-12-30, S-1: a file swept while it was kept was passed over once it was deleted)*
- **A clean-up asks for the mark of the work, never for a state that happens to mean "done".** Check: for each row a clean-up's `WHERE` leaves
  out by its status, make the step that did the work set the mark instead. The same change takes what was left behind before it, in its
  migration, with a test. *(architect hook on BUG-078, 2026-12-30: the sweep passed over every FAILED file, and nothing went back to the
  files deleted earlier)*
- **Count again after a merge.** A total that two branches both changed can merge without a conflict and be wrong: each wrote the same new
  number, for a different row. Machine check: `self-check.sh` compares the summary of `bugs.md` with its rows; run it after merging main
  too. *(BUG-054, 2026-12-30: both sides said "3 open, 3 fixed", and the rows said 2 and 4)*
- **Our words with a name inside them are one element.** Check: `splitSentences` (`web/e2e/catalog-kit.ts`) on a page that shows the new
  sentence. *(BUG-056 and BUG-061, 2026-12-27: in a flex box the words and the name are two boxes, so "Choose Fans" read "ChooseFans" and a
  claim's line stood in two columns; the page's text was right, so every unit test passed)* Enforced by: `web/e2e/accessibility.spec.ts`
  for the pages in its `STATES`.
- **A style given by position is tried on everything that can stand there.** Check: for each `:last-child` or `+` in a new rule, list what else
  the element holds: a closed dialog, a button that a phone puts on the next row. *(BUG-057, 2026-12-30: a rule for a section's last child
  took a dialog's margin, so it stood at the window's foot; the gap between two buttons indented the one on the second row)*
- **A sentence about how something stands is shown only while it stands so.** Check: for each, name what makes it untrue (the next action, another
  page, another device), and have a test do that. *(BUG-058 and BUG-083, 2026-12-30: "Hidden" stayed after publishing again; the first fix
  for the app read a list that Today had kept from before)*
- **A rule given one home on one client gets one on the other too.** Check: when a constant moves to `web/src/lib`, grep `mobile/lib` for its
  values, and put them on the model there. *(architect hook on BUG-083, 2026-12-30: "what an owner can publish" was one set on the web and
  a private copy inside a widget in the app)*
- **A copy made on purpose says what breaks when it is merged with the first.** Check: two providers or functions with the same body: the
  second one's comment names the first and the bug. *(architect hook on BUG-083, 2026-12-30: a second provider with the first one's body)*
- **A browser test states the rule, not the number it measured.** Check: no `toBe(<pixels>)` for a size; "at least 48", "beside", "under"
  instead. *(architect hook on BUG-062, 2026-12-30: a label's height was compared with exactly 48)*
- **A test that expects a request to be let through names the answers that count.** Check: no assertion takes "anything below 500" for a
  pass; a 400 for a badly written body then looks like a door that opened, or like one that said nothing. *(architect hook on ST-085,
  2026-12-30: the access matrix took any 4xx for an answer to the caller's own requests)*
- **Read a guard to its last condition before writing that it forbids something.** Check: a design or a note that says "can't be
  deleted" or "never" cites the trigger or the check, with the case it lets through. *(architect's design review of ST-060 slice 7,
  2026-12-30, V-1: the plan gave up catalog rows for the perf shops because offers "can't be deleted"; 0056 lets one go that was
  REMOVED over 30 days ago)*
- **A number that a data file and a script both hold has a test that reads both, and one that asks for the most.** Check: for each count a
  seed fixes (owners, shops, phones), a test compares it with the script's, and with the largest profile or caller. *(architect hook on
  ST-060 slice 7, 2026-12-30: 100 owners in the SQL, and nothing that stopped a profile of 101 users but an unclear 404)*
- **A callback handed to `map` by name takes the element only.** Check: a function with a second parameter is called in an arrow that names
  what it passes. *(architect hook on ST-060 slice 7, 2026-12-30: `tokens.map(offerOf)` made the array's index an owner's number unsaid)*
- **A part whose behaviour is in a style sheet brings that sheet to every page that draws it.** Check: when a style hides or folds something,
  list who renders the component (`grep "<Name"`), and see each of them load the sheet and stand in the scope its rules name.
  *(BUG-088, 2026-12-30: the shop page's week was folded by `profile.css`; the owner's preview drew it without, and its button did nothing)*
- **A box whose text we say somebody reads has a test in which that person reads it.** Check: for each text field of a form, name who its
  hint says will see it and on which page; a test sends the form once for every choice it offers, and reads the page as that person.
  *(BUG-045, 2026-12-27: the staff's form said "The claimant sees this note." for every decision, and the page showed it for three
  of the five)*
- **A written reason for leaving something out is a claim like any other.** Check: for each "left out because…" in a list that a test holds,
  open the place it points to and see the thing there, or name the test that does. *(BUG-045, 2026-12-27: the coverage of the person's file
  said of an appeal's message that "the same is said in the claim", and it wasn't)*
- **A test's helper never falls back from one field of an answer to another.** Check: no `??` between two fields in what a test reads; it
  returns both, and each case says which one is empty. *(architect hook on BUG-045, 2026-12-30: the file gave an answered question as a
  decision's message, and the test read "the one or the other")*
- **A seed that writes what a module writes is checked against the module's rule for each column, not against its own source.** Check: for
  every column a seed fills by hand, name the line of the writer that fills it, and test the rows where the writer leaves it empty.
  *(ST-060 slice 7, 2026-12-31: the stocked seed gave 241,968 offers a model key that the indexer leaves empty, and its test asked that
  the two tables agree; a count of 485,000 in a measurement showed it)*
- **A time limit of my own is longer than the whole of what it may cut off.** Check: a break-check runs its tests once for every break and
  twice more; add that up before giving it a `timeout`, or run it in the background. *(ST-060 slice 7, 2026-12-30: 590 s ended the last
  run, which then read as a failure of right code)*
- **A test that says nothing happened reads until it is quiet, not once after a fixed time.** Check: where a test asserts that a sum, a
  count or a list stayed the same, it reads again until two readings with a pause between them are equal, and after a limit it fails with
  words that say what didn't settle; it is seen failing both ways. *(architect hook on BUG-075, 2026-12-31: the page's jumps were read
  once, 100 ms after the font; the loop that replaced it had no limit)*
- **A fix that rests on what a device has says in the developer notes where it was seen, and what happens elsewhere.** Check: for a font, a
  sensor or a browser's feature, the note names each platform tried and each one not tried, with the source for those; the bug's "FIXED"
  claims no more. *(architect hook on BUG-075, 2026-12-31: the iPhone was named in the bug's details only, and older Androids nowhere)*
- **A row that fits by a pixel or two is decided by a rule, not by its letters.** Check: where a layout breaks by the width of its text, work
  out the room left at each usual width (320, 360, 375, 384, 390, 393, 402, 412, 430); under 3 % of the text, a rule on the window's width
  decides; a test draws the letters narrower and wider and sees the same rows; and before a push the pages are tried with a font 3 %
  narrower and wider. *(BUG-075, 2026-12-31: GitHub's Linux broke the header at 375 px, then the quick buttons at 402 px, whose 2.4 px
  to spare had been measured and let pass)*
- **A test that is widened to a second case still does all it did for the first.** Check: when a test's body changes to serve another case,
  compare what it touches and asserts for the first case before and after, and see it fail there again. *(architect hook on BUG-075,
  2026-12-31: the letters of the whole header were changed; with the quick buttons added, those of its links and buttons only)*
- **A loop over cases collects what fails and asserts once, at the end.** Check: no `expect` that can stop a loop over widths, languages or
  roles; the failure lists every case, so one run on GitHub says them all. *(BUG-075, 2026-12-31: the letters test stopped at 412 px on
  GitHub, with two more widths not looked at)*
- **What opens from a button is looked at in every header, page or sheet that draws the button.** Check: `grep "<Name"` for who draws it;
  a browser test opens it in each of them at 320, 390 and 412 px and with text at 125, 150 and 200 %, and says where it lies: inside both sides
  of the window, and right under its button. Before a button gets another width or place, open what hangs on it. *(BUG-093, 2026-12-31: the
  account menu's place was tested in the two consoles, not in the customer's header, where it was cut off from the day it was built)*
- **A rule taken out to see a test fail is seen to be out.** Check: print what is left of the rule in the built page before the tests run;
  when none fails, ask first whether the fault was really there, then whether the test looks at the right thing. *(BUG-092, 2026-12-31: the
  build had written the margin twice, and one was left; without another rule the menu opened at the foot of the window, and the test
  looked at its sides only)*
- **A figure in a comment is measured, also the one that says why a check is there.** Check: next to each number stands what gave it; an
  estimate is run once before it is written. *(BUG-092, 2026-12-31: the reason for the header's height check was worked out as 0.06;
  measured it is 0.054 in the test and 0.189 on the Android emulator)*
- **What brings a fault that comes now and then is named only after enough tries without it.** Check: where one try in N fails, make at least
  3 N on the other side, on the same pages and at the same speed; until then the report says "seen with", not "for". *(BUG-071, 2026-12-31:
  "1 of 90 with an area, 0 of 196 without" put it down to the area; it was 15 of 600 either way, and a fault of React's)*
- **A copy of a package that a framework brings along is the one to read and to test.** Check: before a fault in a library is looked up or a
  test is written, print the file and the version that the built page loads. *(BUG-071, 2026-12-31: `package.json` says React 19.3.1, which has
  the repair; the pages run on the 19.2 of August 2025 inside Next.js)*
- **What a search statement mentions more than once is worked out once.** Check: after a change to `SearchSql`, count the InitPlans in the
  `EXPLAIN` of the statement before and after; a number that grew is a sub-query copied to a new mention. *(ST-060, 2026-12-31: the order of
  results mentioned the words five more times; model searches got 11 % slower on 5 lakh documents, found by the speed comparison before the merge)*
- **A speed run's profile and size are written in its command, and read in its first output line.** Check: `--profile`, the documents and the
  shape stand in the script; the line "== control-before: … dataset" says them before the run is left alone. *(ST-060, 2026-12-31: a script
  without them measured 40,000 documents where 5 lakh were meant)*
- **A list handed to a framework has the framework's type, not the narrower one of what is in it.** Check: a test starts the app with the
  switch on, not only the parts by themselves. *(ST-088, 2026-12-31: a `List<FaultPageObserver>` given as `navigatorObservers` broke the
  first screen, only in a build with reports on; the parts' own tests passed)*
- **After stopping a background run, look for its processes before you start another.** Check: on Windows, list the processes whose command
  line has your worktree, end those by their number, and give the new run a log file of its own. *(ST-088, 2026-12-31: a stopped
  `flutter test` went on under its shell, and two runs shared one build cache, one coverage file and one log)*
- **A value that is logged to be searched for comes through the redaction whole.** Check: 20,000 random values of its shape go through
  `LogRedactor.Redact` in a test and come out unchanged. *(BUG-077 for ids; ST-088 M-14, 2026-12-31: 1 commit in 23 was taken for a phone)*
- **What ties a call to an account is put on it with the token, not when Dio gets to it.** Check: a test signs out between the two, with
  an interceptor of its own in front. *(ST-088 M-15, 2026-12-31: the test waited for the queue first, which hid the gap)*
- **What Kotlin answers on a channel is a number, a text, a list, a map or null, never `Unit`.** Check: `fault_contract_test.dart` reads
  every `result.success` in the Android code; and a check by hand has two of a thing, not one, and reads the phone's log.
  *(ST-088, architect, 2027-01-01: the first crash was told, then the app heard of a failure and stopped, with no test or check to see it)*
- **A suspected order of arrival is forced, not waited for.** Check: hold back the part that should come late, inside the test's own page; when
  the fault then comes every time, the cause is found and the test stays. *(BUG-073, 2027-01-01: none of 27 tries showed it, 6 of them in a
  slowed browser; with Next's title held back it was 10 of 10)*
- **A mark that a test's stand-in sets to say "this happened" is only ever raised.** Check: for each mark set inside a replaced `fetch` or
  handler, a later call that doesn't match leaves it as it was. *(architect review, BUG-073's browser test, 2027-01-01: each answer set it
  anew, so a later one without the title would have failed the test for no fault)*
- **What stood above a method that is taken out goes with it.** Check: in the diff, read the line after each removed method; a comment there must
  speak of what now follows it. *(ST-083, own look before the review, 2027-01-01: a slug's comment was left standing on a record)*
- **A list written by hand that leans on the catalog is held against the catalog by a test.** Check: the test reads the migrated database and
  asks for each entry what the code assumes of it (it exists, it is open, where its work is done), and names every one that fails.
  *(ST-083, 2027-01-01: modular kitchens were down as shops; the catalog says that they may work at the customer's home)*
- **What is missing from somebody else's file isn't gone until the file says that it is whole.** Check: before "not in the file" ends or deletes
  anything, a test gives a file that stopped halfway, in the way its source marks that, and sees it refused. *(ST-083, 2027-01-01: the
  map's server answers 200 with the first part and a `remark` when it runs out of time)*
- **A rule on data from outside names what may pass, not what is bad.** Check: for each list of bad values, count on the real file the values
  on no list of yours and read them; if what may pass can be named (letters, road numbers, kinds of care), name that instead, and run every
  old case again. *(ST-083 security review, both looks, 2027-01-01: three such lists let through what nobody had thought of)*
- **A rule that keeps something out is measured by what it misses.** Check: take the records that another sign says are of that kind, count how
  many the rule knows, and write the figure beside the rule. *(ST-083 security review F-3, 2027-01-01: its words knew 63 in 100 stays)*
- **A row left out because a value is missing is decided on, not dropped by the `WHERE`.** Check: for each `IS NOT NULL` or inner join that you
  add, a test has the row without the value and says what becomes of it. *(ST-083 security review F-1, 2027-01-01: a shop that hides where it
  is has no point, so it wasn't compared with the map, which would have shown its door)*
- **The record of a thing is deleted only once the thing is gone.** Check: for each `DELETE` of a row that points to another, a test has the
  other still standing and says what becomes of it. *(architect hook on ST-083 slice 1, 2027-01-01: the place of a removed shop would have
  been forgotten while its listing stood, and no later read would have met that listing again)*
- **A test that takes "the first" row of the migrated catalog asks for everything the code will ask of it.** Check: before a migration that
  hides or changes such a row is pushed, grep the tests for `LIMIT 1` on its table; the query names the slug, or every condition that is
  checked first (`is_active`). *(BUG-103, 2027-01-01: hiding two categories broke two offer tests; the filtered runs passed, and the full
  suite found it)*
- **A test that a choice isn't offered opens the place where it would be.** Check: when choices move behind a list, a sheet or a menu, each
  `findsNothing` on one of them opens it first, and finds another choice there. *(ST-097 A3, 2027-01-01: "takes no work photo" still passed
  once the kinds of file were in a closed list, where no kind is found)*
- **When a page's main action moves, what stood beside it is followed to each state of the page.** Check: for each button that can be off, in
  each status that shows it, a test finds the reason. *(ST-097 A3, 2027-01-01: "Needs a connection" went to the page's foot with the reply,
  and a claim in review, which has no such foot, had "Withdraw claim" off without a word; the old test caught it)*
- **A message taken away because another one takes its place leaves the other one announced.** Check: for each line
  that sets a result to empty after a failure, a test finds the message that stays in a live region
  *(ST-097, architect review of A3, 2027-01-01: the reply's failure line went for a read failure that TalkBack missed)*
