# Alert runbook (ST-082)

Every alert in `infra/observability/alerting/rules.yaml` links to its section here by its id. Each section says what
the alert means and the first three checks. Severity (design §6, DEC-049 Q3): **P1** pages at once (NFR-06: within 5
minutes); **P2** tells the team channel in working hours (09:00-19:00 IST, Monday to Saturday; muted otherwise);
**P3** goes to a daily digest. A notification carries the rule, its severity, a count and this link, never a log line
or an id (security review S-9): open Grafana for the detail.

Until slice 4 (ST-084) no environment sends telemetry anywhere, so nothing pages yet; the contact points are
placeholders. Locally: `docker compose -f infra/docker-compose.yml --profile observability up -d otel-lgtm`, Grafana on
http://localhost:3301. `bash infra/scripts/observability-check.sh` loads these rules and dashboards into a throwaway
Grafana, as CI does.

Dashboards (folder `itsNearby`): golden signals, search, outbox and jobs, OTP and cost; folder `itsNearby-security`:
the canary, refused reveals, grievance SLA, staff factor locks (its log panel needs the security role).

## api-down

**API down (P1).** The public health probe (Grafana Synthetic Monitoring against `/health/live` and one search, slice
4) failed for 2 minutes. No probe data at all also fires: a probe that stopped is not a healthy API.
1. Open the golden signals dashboard: are requests still arriving (then the probe or Cloudflare is the problem)?
2. Check the load balancer's targets and `/health/ready` on each API server; a server stuck at `starting` fires
   readiness-stuck too.
3. Check the last deploy; roll back if it is the cause (NFR-10, within 15 minutes).

## error-rate

**Error rate (P1).** More than 2 % of API answers were 5xx for 5 minutes.
1. Golden signals, "Errors by status" and "Requests per second by route": which route, since when.
2. Logs for that route by trace id (Grafana Explore, Loki) for the exception; is it the database (DB saturation,
   connection timeouts) or one module?
3. Correlate with the last deploy, a migration, or a vendor (external calls panel). Roll back or switch the flag off.

## error-budget-burn

**Error budget burn (P1).** The availability SLO is 99.9 % of requests without a 5xx over 30 days, a budget of 0.1 %.
This fires when the last hour burns 2 % of the month's budget (a 5xx ratio above 1.44 % over 1 h and over 5 min).
1. Same checks as error-rate; this one catches a slower, longer fault.
2. Golden signals, "SLO 99.9 %: 30-day availability": how much budget is left.
3. If the cause is a release, roll back; if a dependency, record it for the monthly review.

## search-p95

**Search p95 (P2).** `/v1/search` p95 above 800 ms for 10 minutes (NFR-01 target 500 ms).
1. Search dashboard: is it all searches or a burst (requests per second)? Refused searches and probe fallbacks rising
   point at the database.
2. Database CPU and connections (DigitalOcean metrics; slow queries from `pg_stat_statements`, ST-084).
3. Compare with the last perf run in `perf/history/`; a regression since a release is a bug for the search role.

## outbox-backlog

**Outbox backlog (P2).** The oldest unpublished outbox event is older than 5 minutes: the worker is not publishing.
1. Outbox and jobs dashboard: is the worker running (database gauges age, job runs)?
2. Worker logs for the dispatcher's errors; a database outage shows as "database gauges stale" too.
3. Restart the worker if it is stuck; the dispatcher is safe to restart (events are published at least once).

## outbox-backlog-critical

**Outbox backlog critical (P1).** As outbox-backlog, older than 30 minutes: search results, deletions and other
consumers are now visibly late. Same checks, at once; escalate to the owner if the worker can't be brought back.

## dead-letters

**Dead letters (P2).** A job used its last attempt and was moved to `platform.dead_letters` in the last 15 minutes.
1. Outbox and jobs dashboard, "Failed or dead runs by type": which job type.
2. The job's last error in `platform.dead_letters` (`error` column) and the worker log by trace id.
3. Fix the cause, then re-queue the job; a deletion or export request left REQUESTED is a DPDP deadline (ST-015).

## stuck-job

**Stuck job (P2).** A scheduled job type had no successful run in two of its periods (every 5 or 10 minutes, hourly or
daily), read from `job_runs_total` (not from job rows, which the purge removes). The alert names the job type.
1. Outbox and jobs dashboard: are its runs failing (then see dead-letters) or not running at all?
2. Is the worker up and the scheduler logging "Recurring job check failed"?
3. Run the job's work by hand if its deadline matters (retention purges, partitions), then fix the cause.

## otp-gateway

**OTP gateway (P1).** Fewer than 80 % of OTP sends were accepted by the vendor in 10 minutes (at least 5 sends).
1. OTP and cost dashboard: sends by result.
2. The vendor's status page; in WhatsApp Manager, the sign-in template's status and the account's quality and limits.
3. If the vendor is down, tell users through the app status. There is no second channel at launch (DEC-061).

## otp-vendor-errors

**OTP gateway vendor errors (P1).** More than 20 % of calls to the OTP vendor failed (5xx or no answer), timed out or
met our open circuit in 10 minutes (at least 5 calls), from `external_calls_total{adapter="otp"}`.
1. OTP and cost dashboard, vendor calls by outcome.
2. Our side: the circuit breaker opening, DNS, egress from the API servers.
3. As otp-gateway, step 2 and 3.

## otp-daily-cap

**OTP daily cap (P1).** More than 80 % of the day's sign-in codes are sent (`otp_daily_sends_used_ratio`), or codes are
already refused (`otp_sends_refused_total`; also after the cap was lowered below the day's count). At 100 % nobody gets
a code until midnight in India: no sign-in, and no step-up (account deletion, data export, staff authenticator).
1. Real use or an attack? Look at otp-spend-spike, and at how many codes are never entered (`otp_verifies_total`
   against `otp_sends_total`).
2. An attack: limit or block its networks at the edge first, on `POST /v1/auth/otp/challenges` and its resend.
3. Then, or for real use, raise `Identity:Otp:SendsPerDay` on the API and restart it. Each send costs money: agree the
   new number with the owner.

## otp-spend-spike

**OTP spend spike (P1).** Accepted OTP sends in the last hour are more than 3 times the hourly average of the last 7
days (at least 10 an hour): SMS pumping or a client retry loop costs money.
1. OTP and cost dashboard: is it one channel; do verifies rise with sends (real users) or not (pumping)?
2. Rate-limit refusals (security dashboard, 429s) and the per-phone and per-IP limits (T-01).
3. Tighten limits or block at Cloudflare; tell the owner the cost so far (sends × the vendor price).

## web-faults

**Web faults (P2).** Browsers reported 3 or more faults on one part of the site (customer, provider, admin) in 30 minutes
(`client_errors_total`). Anyone can send three, so check before you act: does the release exist (`git show`), and do the lines
come from more than one browser?
1. Logs: search for `Web fault`. Each line has the page, the kind of failure, the name in our code, the place in the
   script, the release, the browser, and the last steps. At most 5 lines an hour for each different fault, and at most
   2 of those from one address, so a real fault that one person meets again and again shows 2.
2. A failed call (`FailedCallId`)? Search the API's logs for that correlation id: that is the call that failed, with its own error.
3. Open the page as the steps say, in that browser and screen size. One release only: roll it back. Every browser at
   once, with `load-failed` or `chunk-failed`: look at the API and the CDN first, not at the web's code.
4. Many different places, or pages that work: likely forged. Our logs hold no address: find the sender in Cloudflare, on
   `POST /v1/events/client-error`, and block it there.
5. Too noisy or too quiet for the pilot? Change the 2.5 in the rule, and say why here.

## app-faults

**App faults (P2).** The Android app reported 3 or more faults, crashes or freezes in 30 minutes (`client_errors_total`,
`surface="android"`). As with the web's, anyone can send three: does the release exist (`git show`)?
1. Logs: search for `App fault`. `framework`, `uncaught` and `handled` are errors in our Dart code, and the app stayed open: the line
   has the screen, the type, the places in `mobile/lib`, the release, the Android version and the last steps.
2. `crash`, `native-crash` and `freeze` say only that Android closed the app, in which release and on which Android version. The
   place in the code is on Google Play Console, Quality, Android vitals, when enough people share their data with Google.
3. A failed call (`FailedCallId`)? Search the API's logs for that correlation id.
4. One release only: stop its rollout on Play Console and send out a fixed one. An installed app can't be rolled back. Every
   release at once: look at what the API answers now, since an answer may have changed its shape.
5. Forged, or too noisy: as for the web's.

## app-reports-refused

**App reports refused (P3).** The API refused 3 or more of the Android app's fault reports in a day (`client_errors_total`,
`kind="refused"`), so faults may go unheard. Three requests in a day are enough to raise it, and anyone can send them.
1. Logs: search for `Fault report from the app refused`; the line has the field, never what it held.
2. A new version of the app came out? It uses a word that this API doesn't have: deploy the API with that word
   (`AndroidErrorRules`). A crash that was refused isn't told again.
3. No new version: somebody is trying things out. Nothing to do.

## privacy-canary-hit

**Privacy canary hit (P1).** The privacy canary saw its seeded branch's private address marker, or a point within
200 m of its private location, or a distance to it, in a public answer (profile, search, suggestions, signed-in
profile), or in a log record or span leaving a process. Treat it as a personal-data breach: **start `data-breach.md`
at step 1 now.**
1. Security dashboard, "Privacy canary hits by surface": which surface. A `log` or `trace` hit means a log line or a
   span held the marker on its way out (counted before the redaction's patterns, which may have masked part of it;
   the rest of the line still left).
2. Contain first (breach runbook step 2): the flag or release that changed that surface.
3. Rotate the marker and re-seed the canary branch once contained (design §11): the old marker is now known to
   whoever saw the leak.

## privacy-canary-silent

**Privacy canary not running (P2).** No canary run finished clean or with a hit in 30 minutes: a broken canary looks
like no leak. Silent when the canary is not configured in that environment.
1. Security dashboard, "Privacy canary runs and errors": which surface errs.
2. Errors on every surface: Cloudflare challenging the worker (the bypass for the canary's header), the public base URL,
   or the seeded branch unpublished. "branch not in answer" on `search` (or `profile`): the search no longer finds the
   branch (ranking, `SearchText`, the branch renamed or unpublished) or the answer renamed its id field; the check
   reads nothing until it does, so fix `SearchText` or the seed. "answer holds no suggestions list": the
   suggestions answer changed shape. Errors on `profile_signed_in` only: the canary account's refresh chain broke
   (the worker logs "no session"); seed it again (below). "refresh failed (HttpRequestException)" can also mean the
   refresh answer was over 1 MB.
3. A stuck-job alert for `platform.privacy-canary` means the job is not running at all.
4. While the API is down every surface errs, so this rule follows `api-down`; handle that first.

## audit-partitions

**Audit partitions (P2).** Fewer than 2 months of `admin.audit_events` partitions exist ahead (ST-090). It reads 1 at a
month's start until the daily job runs, so the rule waits an hour.
1. Is the job `admin.audit-partition-maintenance` succeeding (stuck-job, dead-letters)?
2. Its error in the worker log.
3. Create the next months by hand with the job's SQL before the month ends: an insert with no partition fails.

## taxonomy-stale

**Taxonomy stale (P2).** An API process serves a taxonomy snapshot older than 3 reload periods (15 minutes): its
reloads fail and it keeps the last good one (ST-034).
1. Search dashboard, taxonomy age per process: one process or all?
2. That process's log for the reload error (database reachable, the 2 s reload timeout).
3. Restart the process if the database is fine.

## grievance-sla

**Grievance SLA (P2).** An open grievance is past its acknowledge (24 h) or resolve (15 days) date (LEG-01). Not
paged (DEC-049 Q3); the owner may ask for P1 on unlawful-content takedowns (ST-080 gap).
1. The admin console's grievance queue, sorted by due date.
2. Assign and acknowledge; record the decision.
3. If the queue is understaffed, tell the owner: the Grievance Officer's deadlines are legal duties.

## reports-overdue

**Reports overdue (P2).** A report of wrong information or fraud is past the staff's own time: 24 hours for a possible fraud,
72 for the rest (RPT-02.4, ST-071). Not paged.
1. The admin console's Reports page, "Needs you", oldest deadline first.
2. A possible fraud first: open the business and suspend it if it is one.
3. If it happens often, the 3 days shops get, or the staff's hours, don't fit: tell the owner (`Trust:Reports`).

## reports-refused-for-everyone

**Reports refused for everyone (P2).** So many reports came in an hour that the limit on everyone together was reached: 300,
or 100 for possible frauds (ST-071 design §4). Honest reports are refused meanwhile.
1. The admin console's Reports page: are they about one shop, or many? `trust.report_attempts` has the hour's rows; its keys
   tell how many devices and addresses, never who.
2. A flood: block its network at Cloudflare. It ends by itself within the hour.
3. Real use: raise `Trust:Reports:EveryonePerHour`.

## reveal-limit

**Reveal limit (P3).** A staff member was refused a grievance contact reveal at the hourly limit (ST-080 C-6). The
digest carries the count only; who it was is in the log (security dashboard, behind the role).
1. Security dashboard log panel: which staff member and how often.
2. Is it a busy legitimate shift or harvesting?
3. If unexplained, suspend the staff member's role and follow the breach runbook's assessment.

## claim-evidence-retention-late

**Claim evidence retention late (P3).** A claim's papers or words are kept more than 2 days too long (OD-11, DEC-099: a
year after a rejection, 3 after an approval, 90 days for a claim never sent in; BUG-022, BUG-044), one of:
`provider_claim_evidence_oldest_due_seconds`, a file past its retention date not purged (the daily job
`provider.claim-evidence-retention` leaves a claimant whose claim is being changed at that moment for the next run);
`provider_claim_evidence_oldest_undated_seconds`, a closed claim's file with no retention date, counted from
the later of the claim's closing and the file's upload (the stamp leaves a row another transaction holds for the next
run); `provider_claim_words_oldest_due_seconds`, a closed claim's notes, replies or appeal reasons past their time (the same
job); `provider_claim_draft_oldest_late_seconds`, a claim never sent in and not closed after its 90 days (the hourly job
`provider.claim-expiry`); `provider_claim_listing_draft_oldest_due_seconds`, what a claimant prepared for a listing and not
deleted when its time was over (`provider.claim_listing_drafts`; at most 1,000 a run, ST-119). The log counts what was left, with
no ids.
1. The worker's log for the job: failed runs, and "left N busy claimants" or "left N held rows" day after day.
   "could not delete what one claimant has due" (an error, each day) means that the database refused to blank a note under 360 days
   old: the claim found with step 2's query for words has a reply or a staff note with a later `created_at` than its closing.
2. Which claim, as the database owner (no ids leave the database):
   `SELECT claim.id, claim.claimant_user_id, evidence.retention_until FROM provider.claim_evidence evidence JOIN
   provider.claims claim ON claim.id = evidence.claim_id WHERE evidence.purged_at IS NULL AND
   (evidence.retention_until < now() OR (evidence.retention_until IS NULL AND claim.closed_at IS NOT NULL))
   ORDER BY evidence.retention_until NULLS FIRST LIMIT 10`; for words (with the periods set, if they aren't these), `SELECT id,
   claimant_user_id, status, closed_at FROM provider.claims WHERE closed_at < now() - CASE WHEN status IN ('APPROVED', 'REVOKED')
   THEN interval '1095 days' ELSE interval '365 days' END AND (words_deleted_at IS NULL OR words_deleted_at < closed_at) ORDER BY
   closed_at LIMIT 10`; for claims never sent in, `SELECT id, claimant_user_id, created_at FROM provider.claims WHERE status =
   'DRAFT' AND created_at < now() - interval '91 days' ORDER BY created_at LIMIT 10`. A run starts no new round of 100 claimants
   after 2 minutes: more than that due every day means the job must run more often.
3. The same claimant or row every day points to a transaction holding their claim lock or the row: look for it in
   `pg_stat_activity` (`state = 'idle in transaction'`, `pg_blocking_pids`).

**Keeping one claim back** (a court order, a police request, a dispute; security ST-116 S-12): there is no hold for a single claim yet.
Before its time is over, raise the period of its status for all claims (`Provider:Claims:RejectedRetentionDays`,
`ApprovedRetentionDays`, `ClosedRetentionDays` or `DraftDays` on the worker, and on the API, which tells people the date), with the
owner's approval and a note of when it goes back. What is deleted can't be brought back.

## database-gauges-stale

**Database gauges stale (P2).** The worker has not read its database gauges for 5 minutes, or exports nothing at all,
so outbox, job, partition and SLA alerts are blind. It is the rule that fires when the worker is down or its telemetry
stops: it alerts on no data, and no other worker rule does.
1. Is the worker running, and exporting (its logs, the OTLP endpoint)? Is the database reachable from it? Where the
   worker is off on purpose (an environment scaled down), silence this rule there for that time.
2. The sampler logs one error per outage and one line when it recovers.
3. Restart the worker if the database is fine.

## readiness-stuck

**Readiness stuck (P2).** An API process has had readiness checks pending (at `starting`) for 10 minutes, so it is out
of the load balancer's rotation (ST-084).
1. That process's log: which check (usually the search vocabulary warm-up) and its error.
2. Database reachable from it?
3. Replace the process if it does not recover.

## search-refused

**Search refused (P2).** Searches were refused as too busy (DEC-025) in the last 15 minutes: users saw an error.
1. Search dashboard: refusals against searches per second.
2. Database load (search-p95, DB metrics).
3. Scale the API or the database per the capacity plan.

## search-probe-fallbacks

**Search probe fallbacks (P3).** Radius probes ran out of time and fell back to a fixed radius (07 SR-7): results were
still served, less well. A daily count; rising counts are a database load trend.

## search-unread-queries

**Search words not read (P3).** The code that reads a search's words threw, so the words were searched as plain keywords
(07 SR-7): results were served, without the place, category or brand the person named. It is a bug: the API log has an
error "Reading a search's words failed" with the exception's type and stack, never the words. Repeat it with a unit test of
`QueryInterpreter`.

## search-best-effort-skipped

**Search best-effort work skipped (P3).** History, zero-result counts, searched names or interpretation samples were
skipped because the database was slow (ST-033). A daily count; data for insights is incomplete for that period.

## postgres-jit-on

**Postgres JIT on (P3).** JIT is on for the app's database sessions, which ADR-16 turns off (migration 0020): search
plans may be slower. Check `SELECT source FROM pg_settings WHERE name = 'jit'` as the app role and set it off in the
managed database's configuration (ST-084).

## Not alerted yet

- **DB saturation (P1 in 05 §5.3):** needs the DigitalOcean database metrics in Grafana (slice 4).
- **Cost budget (P3):** needs each vendor's price and month budget; OTP spend in INR is sends × price.

## The privacy canary

What it is (design §7, §11): a worker job every 10 minutes reads one seeded `SERVICE_AREA_ONLY` branch through the
public base URL as a user would, and a hit is its private address marker or a point within 200 m of its private
location. Its requests carry the `X-Canary-Key` header, so its searches stay out of search history, zero-result counts,
searched names and interpretation samples. Both hosts look for the marker in every log record and span as it leaves
(not the Next.js server's logs). Suggestions never name a branch, so on that surface only the marker is looked for,
and only in the suggestions for `SearchText`: a clean result there doesn't prove the marker never reached the search
vocabulary (security review S-29).

Settings (`PrivacyCanary:*`, from the secret store, one set per environment, never in the repo):

| Setting | Host | What |
|---|---|---|
| `Marker` | API, worker | 24-128 letters, digits or hyphens, random, with no run of 10 digits (the log redaction would mask it; refused at start); written into the branch's private address line |
| `RequestKey` | API, worker | at least 32 bytes; the header value the API recognises |
| `BaseUrl` | worker | the public API URL users reach (through Cloudflare) |
| `BranchId`, `PrivateLatitude`, `PrivateLongitude` | worker | the seeded branch and its private point |
| `SearchText` | worker | text that finds the branch in search and suggestions; must not hold the marker (refused at start) |
| `SearchOffsetMeters` | worker | where the search starts, north of the point (default 1000, 400-5000) |
| `AccountRefreshToken` | worker | first refresh token of the seeded canary account (signed-in profile); optional |

Seeding (per environment, by the owner or devops): create a customer account for the canary (a phone the team
controls), give it the required consents, and sign it in on a mobile client to get a refresh token. It stays a plain
customer: no provider, staff or ownership role. From another account the team controls, create a provider business and
a `SERVICE_AREA_ONLY` branch named so `SearchText` finds it, with the marker in its private address line
and its private point where no other branch is within 200 m; publish it. Put the values above in the secret store and
deploy. Cloudflare: allow requests with the `X-Canary-Key` header past bot rules (ST-084).

Re-seed the account when `profile_signed_in` errors with "no session": a refresh was refused (the chain was reused or
expired), so a new first token is needed; a new `AccountRefreshToken` starts a new chain. A worker stopped during the
refresh call itself can cause this: the API rotated the token, but its answer never arrived. A stop after the answer
arrived keeps the new token. Rotate the marker after any
hit or tabletop: change it in the branch's private address and in both hosts' settings together.

## Monthly paging test (NFR-06)

Once a month, and after any change to contact points or the notification policy, the on-call engineer:
1. In Grafana, Alerting, Contact points, chooses `itsnearby-p1-pager` and **Test** (a synthetic notification with
   the itsnearby template).
2. Times it: the phone must ring or receive the push within 5 minutes (NFR-06). Acknowledge it.
3. Repeats for `itsnearby-p2-team` inside working hours, and checks that a P2 test outside them is muted.
4. Records the date, who ran it, each contact point, the delay and the result in `Docs/ops/paging-tests.md` (one
   line per test). A failed or late page is fixed the same day and the test repeated.
