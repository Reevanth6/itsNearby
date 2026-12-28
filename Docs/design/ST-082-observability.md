# ST-082 Observability and alerts: design

Status: APPROVED design (DEC-049, 2026-12-17). Architect review §10 and security review
`Docs/security/reviews/ST-082.md` applied in §11, which overrides §2–§8 where they differ. §12 and §13 record slices 2
and 3 as built and override §11 where they differ (the canary's log side is in process, not a Loki rule).

Requirements: ARC-09.1 (traces, metrics and logs; JSON logs with ids; PII redaction), ARC-09.2 (dashboards),
ARC-09.3 (health, built), NFR-06 (critical alerts page within 5 minutes), NFR-09, `ReqSec/05 §5.3` (the alert table),
ADR-03 (OpenTelemetry → Grafana Cloud, free tier at launch). Also what earlier stories left here: the
best-effort skip counter (ST-033), the taxonomy snapshot age (ST-034), the audit partitions gauge (ST-090), grievance
SLA breaches and contact-reveal refusals (ST-080).

## 1. What exists today

- Logs go through `Microsoft.Extensions.Logging` to the console, as text. `CorrelationMiddleware` puts
  `correlationId` in a log scope. There is no trace, no metric and no exporter.
- Health: `/health/live` and `/health/ready` (ARC-09.3), not rate-limited (BUG-003).
- Phones are masked where code writes them (`ContactText`, the grievance masks), not by a log-wide rule.
- No staging or production yet (ST-084), so nothing can page anyone today.

## 2. Shape

```
API, Worker ──OTLP──▶ Grafana Cloud (Tempo traces, Prometheus metrics, Loki logs)
                               └─ alert rules ─▶ IRM / paging (Q3)
local: docker compose --profile observability ─▶ grafana/otel-lgtm (one container: Grafana, Tempo, Loki, Prometheus)
```

- **SDK:** the OpenTelemetry .NET SDK in Host.Api and Host.Worker, with the ASP.NET Core, HttpClient, Npgsql and
  runtime instrumentations, exporting OTLP over HTTP. Resource attributes: `service.name` (`itsnearby-api`,
  `itsnearby-worker`), `service.version` (git sha), `deployment.environment`.
- **No collector in R0.** Both processes send straight to Grafana Cloud's OTLP gateway; a collector is a container to
  run and pay for, and adds nothing until sampling or fan-out is needed (revisit: tail sampling, or a second
  backend).
- **Off unless configured.** With no `Telemetry:OtlpEndpoint` nothing is exported, so tests and a bare `dotnet run`
  are unchanged. The API refuses to start in Production without it (as fake adapters do, ARC-06.3).
- **Local:** a `observability` compose profile runs `grafana/otel-lgtm` on its own ports, so the shared stack is
  untouched unless asked for.

## 3. Logs (ARC-09.1)

- **JSON console** in every environment but Development, plus the OTLP log exporter, each record carrying
  `correlationId`, `traceId`, `spanId`, `userId` (UUID only), `module` (from the logger category).
- **Redaction is a log processor, not a habit:** before export, every attribute and the formatted message pass a
  redactor that masks an Indian phone number to its last 4 digits, removes anything that looks like a 6-digit OTP in
  a field named like `code`/`otp`, rounds coordinates to 3 decimals and drops known secret fields (`token`,
  `password`, `authorization`). Code still masks at the source; the processor is the safety net.
- A test feeds the processor each pattern and asserts what leaves it; a second test runs a request that logs a
  phone and checks the exported record.
- **Library (Q1):** ARC-09.1 names Serilog. I propose staying on `Microsoft.Extensions.Logging`, which every module
  already uses, with the OpenTelemetry log exporter: one stack, not two.

## 4. Traces

- Every request is a trace; the trace id is returned as `traceparent` and logged beside `correlationId`.
- Outbox and jobs: the event or job carries the `traceparent` of the request that wrote it, so a worker span links
  back to the request.
- Sampling: all traces in staging; production parent-based at 20 % at launch (free-tier volume), always keeping
  errors (config, `Telemetry:TraceSampleRatio`).
- Spans never carry query text, phone numbers, addresses or coordinates beyond 3 decimals: the Npgsql
  instrumentation records the statement name, not parameters.

## 5. Metrics

Standard: `http.server.request.duration` (by route template, method, status), runtime (GC, thread pool), Npgsql
pool. Custom, as `System.Diagnostics.Metrics` meters per module:

| Metric | Kind | From | For |
|---|---|---|---|
| `outbox.oldest_pending_seconds` | gauge | platform | Outbox backlog alert |
| `jobs.dead_letters_total` | counter | platform | Dead letters alert |
| `jobs.scheduled_missed` | gauge per type | platform | Stuck job alert (missed 2 runs) |
| `otp.sends_total`, `otp.verifies_total` | counter by result, channel | identity | OTP success, spend spike |
| `search.best_effort_skipped_total` | counter by work | search | ST-033 follow-up |
| `taxonomy.snapshot_age_seconds` | gauge | taxonomy | ST-034 follow-up |
| `audit.partition_months_ahead` | gauge | admin | ST-090 follow-up, alert below 2 |
| `grievance.sla_breached` | gauge by kind (ack, resolve) | support | ST-080 LEG-01 |
| `grievance.contact_reveals_refused_total` | counter | support | ST-080 C-6, grouped by staff id in the log, not the metric (cardinality) |
| `privacy.canary_hits_total` | counter by surface | platform | Privacy canary |

Labels never hold ids of users, businesses or staff (cardinality and privacy); those stay in logs.

## 6. Alerts and dashboards (as code)

Alert rules, contact points and dashboards live in `infra/observability/` as Grafana provisioning files, applied by
Terraform with ST-084 (the Grafana provider). R0 rules, from 05 §5.3 without the V2 rows:

| Alert | Rule | Severity |
|---|---|---|
| API down | synthetic probe fails 2 minutes (Q4) | P1 |
| Error rate | 5xx > 2 % for 5 min | P1 |
| Search p95 | > 800 ms for 10 min | P2 |
| DB saturation | CPU > 85 % or connections > 90 % for 5 min (DigitalOcean metrics) | P1 |
| Outbox backlog | > 5 min P2, > 30 min P1 | P2/P1 |
| Dead letters | any new in 15 min | P2 |
| OTP gateway | success < 80 % for 10 min | P1 |
| OTP spend spike | > 3× the hourly baseline | P1 |
| Error budget burn | 2 %/h | P1 |
| Privacy canary | any hit | P1 |
| Stuck job | a scheduled job missed 2 runs | P2 |
| Audit partitions | fewer than 2 months ahead | P2 |
| Taxonomy stale | snapshot older than 3 reload periods | P2 |
| Grievance SLA | any ticket past its acknowledge or resolve date | P2 |
| Reveal limit | any refused reveal | P3 (S-8: noticed while it happens) |
| Cost budget | 80 % of a vendor's month | P3 |

P1 pages (Q3); P2 notifies the team channel in working hours; P3 is a daily digest. Each rule links to a runbook
section in `Docs/ops/runbooks/alerts.md` (what it means, first three checks). Dashboards: golden signals, search,
outbox and jobs, OTP and cost, security (canary, reveals, staff factor locks).

**Paging is tested monthly** with a synthetic alert (NFR-06), recorded in `Docs/ops/`.

## 7. Privacy canary (LEG-03 detection input)

- Each environment seeds one SERVICE_AREA_ONLY branch whose private address holds a unique random marker
  (config, not in the repo).
- A worker job every 10 minutes reads that branch through the public routes a user would (profile, search near it,
  suggestions) and counts a hit if the marker or the branch's point appears; it calls through the public base URL,
  as a guest.
- A Loki rule counts the marker in any log line.
- Either is P1 and starts the breach runbook at step 1.

## 8. Slices

1. **Telemetry core:** SDK in API and worker, OTLP export off unless configured, JSON logs with ids, the redaction
   processor and its tests, trace context through the outbox and jobs, the local `observability` profile.
2. **Metrics:** the custom meters of §5, each with a test that reads the instrument.
3. **Alerts as code:** `infra/observability/` rules, dashboards and the alert runbook; the privacy canary job.
4. **Wiring** (with or after ST-084): Grafana Cloud stack, secrets, contact points, the probe, the first monthly
   paging test.

## 9. Questions for the owner

- **Q1 Logging library.** ARC-09.1 names Serilog. Stay on the built-in logging with the OpenTelemetry exporter
  (recommended: one stack, already used everywhere), or add Serilog?
- **Q2 Grafana Cloud now or with staging?** Build slices 1–3 against the local container now and connect Grafana
  Cloud in slice 4 with ST-084 (recommended), or create the Grafana Cloud stack now (you sign up; the keys go in the
  secret store)?
- **Q3 Who is paged, and how?** Grafana's free IRM sends app push, SMS and voice. Recommended: P1 to your phone
  (app push and SMS) until there is an on-call rota; P2 to email or a team channel. Which phone and channel?
- **Q4 Synthetic probe.** Grafana Cloud Synthetic Monitoring (free tier, probes from several cities) against the
  public `/health/live` and one search, every minute (recommended), or Cloudflare health checks?
- **Q5 Trace sampling.** 20 % of production traces at launch, all errors kept (recommended, to stay in the free
  tier), or all traces until the volume shows?

## 9a. Owner's answers (2026-12-17, DEC-049)

Q1 built-in logging + OTel exporter. Q2 Grafana Cloud with ST-084; before slice 4 the owner settles the region
(India, or processing abroad accepted and named in the Privacy Notice), accepts Grafana's data processing agreement,
and chooses how logs are kept 30 days hot + 90 archived (paid plan or export to our own storage). Q3 P1 to the
owner's phone (number and team channel given at slice 4); the grievance SLA alert stays P2. Q4 Grafana Synthetic
Monitoring. Q5 no collector: flat 20 % head sampling in production, errors still logged and counted. Q6 logs carry a
keyed hash of the user id, not the UUID.

## 10. Architect review (design, 2026-12-17)

**Verdict: APPROVE WITH CHANGES**

**Summary.** The shape is right for R0 and within ADR-03/ADR-10: the built-in logging plus the OpenTelemetry SDK,
direct OTLP to Grafana Cloud, nothing exported unless configured, a local `otel-lgtm` profile on its own ports. No
blocker. The changes are about what the design promises but cannot yet deliver as written: the redaction processor
does not see the console JSON path, scope values or exception text; the outbox and job tables carry no trace context
today (only `correlation_id`); "20 % sampled, all errors kept" needs a collector the design rules out; the gauges that
query the database have no owner process, pace or duplicate rule; the canary can raise false alarms and cannot tell
"no leak" from "did not run"; and several names and rows from `ReqSec/03` ARC-04.10/ARC-06.1, 05 §5.1–5.3 and the
backlog row are missing or renamed. Resources traced: TracerProvider, MeterProvider and LoggerProvider (host-owned
singletons, disposed and flushed by the host), observable gauge callbacks (findings 4), the canary's HttpClient
(must come from `IHttpClientFactory`, CS-40); no locks or transactions added by the design itself.

**Findings (most severe first)**

1. **[MAJOR] §3 Redaction: the processor does not cover what it claims.**
   (a) An OpenTelemetry log processor sees only records going to the OTLP exporter. The JSON console formatter is a
   separate `ILoggerProvider` and is not redacted at all; in staging and production the console is what the platform
   keeps. Either drop the console provider where OTLP is on, or put redaction in front of both (one `ILoggerProvider`
   wrapper, or a custom console formatter that calls the same redactor).
   (b) Scope values (`correlationId` and any scope a module adds) are exported only with `IncludeScopes` and are read
   through `ForEachScope`, not mutable: the redactor must run on them at export, or modules must be forbidden to put
   anything but ids in scopes (an architecture test).
   (c) Exceptions: `PostgresException.Detail` carries the conflicting value (for example
   `Key (phone_e164)=(+91…) already exists`), and stack traces carry exception messages. The redactor must run on
   exception message and detail, or `Detail` must be dropped (Npgsql `Include Error Detail=false` outside Development,
   say which).
   (d) The OTP rule ("6 digits in a field named code/otp") will not catch an OTP in message text; that is acceptable
   only because ARC-06.4 forbids it at source. Say so, and keep the T-01 test "log scan for OTP digits".
   (e) Coordinates: name how they are recognised (attribute names `lat`/`lng`/`latitude`/`longitude`, and a
   `\d{1,2}\.\d{4,},\s?\d{2,3}\.\d{4,}` pair in text); otherwise "rounds coordinates" is untestable.
   (f) 05 §5.1 lists forbidden fields `otp`, `token`, `address_private`, `evidence`, "blocked by test"; the design's
   drop list lacks `address_private` and `evidence`.
   (g) Performance: this runs on every record on every request. Require source-generated regexes, string values only,
   one pass per value with a cheap pre-check (for example "contains a digit run ≥ 10" before the phone regex), and a
   BenchmarkDotNet or perf-run number for the search hot path before slice 1 merges (no regression beyond the gate).
   (ARC-09.1, 05 §5.1, T-11, ARC-06.4, CS-42)

2. **[MAJOR] §4 Trace context through outbox and jobs has nowhere to live.** `platform.outbox_events` and
   `platform.jobs` hold `correlation_id` only (Events.cs, Jobs.cs). Slice 1 needs an additive migration
   (`traceparent text NULL` on both; expand-only, ARC-08.4), writers that fill it from `Activity.Current`, and
   `NewJobFor` copying the event's value to the consumer job. The worker span should **link** to the stored context
   (not be its child) when a dispatcher batch carries several events, and recurring jobs start a new root. Also: the
   dispatcher and job runner poll every few seconds; an empty poll must not create a span (or Npgsql spans) or the
   trace quota goes on idle loops (ADR-10).

3. **[MAJOR] §4 Sampling contradicts §2.** Parent-based 20 % is head sampling: the decision is taken before the
   request knows it will fail, so "always keeping errors" needs tail sampling, i.e. a collector, which §2 rules out.
   Choose: (a) head 20 % and say errors are kept only in logs and metrics (recommended for R0; the error-rate alert
   and logs with `traceId` still work), or (b) 100 % until the free-tier volume is measured (Q5). Separately, an
   inbound `traceparent` from the public internet must not decide sampling: use a root ratio sampler for server
   spans whose parent is remote and untrusted (clients could force 100 % or pollute trace ids). Returning
   `traceparent` on responses is fine.

4. **[MAJOR] §5 Gauges that query the database have no owner, pace or replica rule.** `outbox.oldest_pending_seconds`,
   `jobs.scheduled_missed`, `audit.partition_months_ahead`, `grievance.sla_breached` read Postgres.
   - Owner: the worker only, never the API (N API replicas would each report the same value and each run the
     query).
   - Duplicates: with more than one worker replica (the scaling table's first move), each reports the same series;
     alert rules must aggregate with `max()` without the instance label, and the design should say so rather than
     add a leader election.
   - Pace: an observable-gauge callback runs synchronously at each collection; it must not run a query there
     (sync-over-async, CS-45). Use a background sampler (every 60 s, the export interval, with a short statement
     timeout) that stores the last value, and the callback reads it. The sampler must also behave through a database
     outage: keep its pace, log once per outage, and report staleness (lesson: polling loops, BUG-016). Name the
     test.
   - Queries must use the existing indexes (outbox pending, jobs by status/run_at, grievance due dates); list them.
   - `taxonomy.snapshot_age_seconds` is the opposite case: per-process and must come from every API replica, labelled
     by `service.instance.id`, alerting on `max`.

5. **[MAJOR] §7 Privacy canary: false positives, false negatives and silence.**
   - The job itself must never log the marker (the Loki rule would page on its own job), and nor may the seeding
     step; the canary branch's private address must never reach a log in the encryption path either. A test.
   - "The branch's point appears" must be "a coordinate within 200 m of the private point" (T-11), not equality;
     rounding to 3 dp (≈110 m) would otherwise hide a leak.
   - Calling through the public base URL as a guest meets the guest limit (60/min/IP, T-06) and Cloudflare's bot
     rules: a run is a handful of requests every 10 minutes, fine for the limit, but Cloudflare may challenge the
     worker's egress; allow it by a secret header or bypass rule, and treat a 403/429/5xx as **canary error**, not
     "no hit".
   - Add `privacy.canary_runs_total{outcome}` and an alert when no successful run in 30 min (P2): otherwise a broken
     canary looks like no leak.
   - Its searches will land in `search_events` and analytics; tag and exclude them (a device id or header the API
     recognises), or demand insights and relevance data are skewed.
   - Coverage: list the surfaces checked (profile, search, suggestions, and the signed-in detail and contact
     responses where the risk is higher, via a seeded canary account), per T-11 "crawl all public endpoints".
   - The marker lives in config per environment; say where (secret store) and that rotating it needs re-seeding.

6. **[MAJOR] Names and rows missing from ReqSec and the backlog row.**
   - ARC-04.10 names the metrics exactly: `outbox_pending_count`, `outbox_oldest_pending_seconds`,
     `job_queue_depth{queue}`, `job_oldest_age_seconds{queue}`, `dead_letter_count`. Use these (OTel names map to
     Prometheus with underscores; make the mapping explicit) and add the three missing ones.
   - ARC-06.1 `external_calls_total{adapter,outcome}` is not in §5 (OTP, geocoder, notifications); it also feeds the
     OTP gateway alert's "or vendor 5xx" clause, which §6 dropped.
   - 05 §5.1 log fields: `service`, `env`, `business_id`, `route`, `status`, `duration_ms`, `error_code`; and 05
     says `user_id hash` while ARC-09.1 says UUID: raise the conflict to the product owner, do not choose silently.
   - 05 §5.2/ARC-09.2: search zero-result and partial-result rate, index lag, slow queries (from
     `pg_stat_statements`, per the ST-034 S-2 note in ST-084), DB pool saturation; dashboards "Search quality",
     "Provider ops", "Notifications & cost" from 05.
   - NFR-09: OpenTelemetry for the **Next.js server** too; out of scope here needs a story.
   - Backlog row: "role revocations on account deletion in the ACCOUNT_ANONYMISED audit event (ARC-05)" is not in
     the design; either a slice or move it to ST-090 with the owner's note.
   - Items ST-084 hands to ST-082: search probe fallbacks and refused-search counters with alerts, the `jit <> off`
     warning, and `/health/ready` stuck at `starting`. List which this story takes.
   - ST-080: the LEG-01 gap "no paging on an SLA breach" is answered by the P2 grievance alert; record that it is P2
     (not paged) and ask the owner if a 24 h takedown needs P1.

7. **[MINOR] §2 Direct OTLP is sound for R0**, with conditions: bounded exporter queues (defaults drop on overflow,
   which is correct: telemetry must never block a request), `ForceFlush` on host shutdown so the worker's last
   records survive a deploy, the OTLP auth header from the secret store (never in config files), and a timeout on
   the exporter. Revisit triggers to add: tail sampling, the free tier's series or log limit reached, or a second
   backend.

8. **[MINOR] §5 Cardinality budget.** State one: Grafana Cloud's free tier caps active series (about 10k). The HTTP
   histogram is route × method × status code × buckets × instances; use status class or drop unmatched routes (404
   scans would otherwise add a series per path if the template is missing), and drop runtime metrics that are not
   on a dashboard. Show the estimated series count per process.

9. **[MINOR] §6 Alerts as code before ST-084.** Fine to write now, but pick one format: Terraform `grafana_*`
   resources or provisioning files loaded by Terraform, not both. Until ST-084, validate them in CI (load the rules
   into the local `otel-lgtm` container or `promtool`/`mimirtool rules check`) so slice 3 is tested, not just
   written. "P2 in working hours" needs a mute timing; say it is in code too.

10. **[MINOR] §6 Rule definitions.** "Dead letters any new in 15 min" on a counter must use `increase()` and survive
    process restarts (counter resets); `jobs.scheduled_missed` needs a definition of "missed" (the scheduler's last
    run vs period, from `platform.jobs`), and must say how it behaves after the purge jobs remove old job rows
    (lesson: rules computed from rows a purge deletes). "Error budget burn 2 %/h" needs the SLO it burns.

11. **[NIT] §4** The Npgsql instrumentation records the SQL text (without parameters), not a "statement name";
    correct the sentence.

**Follow-ups (non-blocking):** a security-privacy review of §3 and §7 (redaction, canary) before slice 1 merges;
devops owns the Grafana Cloud stack, the probe (Q4) and the paging test.

## 11. Changes after the reviews

**Logs and redaction (A-1, S-2, S-3, S-11)**
- One redaction step serves both outputs: a processor for OTLP and a formatter wrapper for the JSON console. Scope
  values are redacted at export.
- Drop by field name: `address*`, `*private*`, `evidence*`, `description`, `contact*`, `q`, `token`, `password`,
  `authorization`, `otp*`, `code`. Masking: Indian phones in every spelling (spaces, leading 0, no prefix, other-script
  digits, full-width plus) to the last 4 digits; emails to `***@domain`; coordinate pairs and `lat`/`lon` fields to 3
  decimals. Regexes are source-generated; slice 1 records a search-path perf run before merging.
- Exceptions: message and `PostgresException.Detail` go through the redactor; stack traces keep frames only. The
  SMS and geocoder adapters log vendor errors by status code, never the vendor's text or URL.
- `userId` is HMAC-SHA256 of the UUID with a key from the secret store (`Telemetry:UserIdHashKey`).
- Guards: an architecture test refuses log templates with forbidden names; the PII log scan runs in CI over the test
  logs.

**Traces (A-2, A-3, S-4, S-5, S-6)**
- Migration adds a nullable `traceparent` to `platform.outbox_events` and `platform.jobs`; batch spans link to each
  item's context; empty polls make no span.
- Sampling is decided here (parent ignored for requests from the internet): ratio from `Telemetry:TraceSampleRatio`,
  1.0 outside production, 0.2 in production.
- `url.full` and `url.query` removed; the path is the route template. Client IP and user agent dropped. Npgsql SQL
  text off. Headers and bodies never recorded. Instrumentation versions pinned. Investigations key on the trace id,
  as `X-Correlation-Id` comes from the client.
- The Next.js server gets the OTel SDK too (NFR-09), with the same URL rules.

**Metrics (A-4, A-6, A-8)**
- Names follow ARC-04.10 and ARC-06.1 exactly, including `external_calls_total{adapter,outcome}` (ARC-06.1's labels; this line said `{vendor,result}` until slice 2, §12); the dashboards and
  metrics of 05 §5.2 and ARC-09.2 are listed in slice 2's plan.
- Database gauges come only from the worker, from a sampler every 60 s that stores the value (the callback reads
  memory) and logs once per outage; rules take `max()` across replicas. The taxonomy age comes from each API process.
- Slice 2 states an estimated active-series count per process, under the free tier's limit.
- Also here: ST-084's search probe fallbacks, refused searches, a JIT-on warning, and readiness stuck at `starting`;
  the role revocations in the ACCOUNT_ANONYMISED audit event (backlog).

**Alerts (A-9, A-10, S-9)**
- Provisioning files only (Terraform in slice 4 applies them); rules checked in CI against the local container; a mute
  timing for P2 outside working hours.
- Dead letters use `increase()`; a missed job is "no successful run of a scheduled type in 2 periods", read from the
  job runner's own metric, not from rows the purge removes; the burn alert names the 99.9 % availability SLO.
- The OTP gateway alert also fires on vendor 5xx. Alert texts carry rule, severity, count and a link only. Log panels
  are behind a Grafana role.

**Privacy canary (A-5, S-8)**
- The marker never appears in a log, the repo or a rule: the job logs only hit/no-hit and the surface; the Loki rule
  reads the marker's hash from the secret store through a recording job, not a literal. The marker is rotated after
  any hit.
- A hit is the marker, or any coordinate within 200 m of the branch. A refusal (Cloudflare, 429) counts as a canary
  error; "no successful run in 30 min" is P2.
- Its requests carry a header the API recognises (secret) to keep them out of `search_events` and analytics.
- Surfaces: profile, search near the branch, suggestions, and the signed-in profile through a seeded account.

**Secrets and vendor (S-1, S-7, S-10, S-12)**
- A write-only OTLP token per environment in the secret store, separate from Terraform's admin token; both on the
  rotation list. Slice 4 waits for the owner's region, DPA and retention choices (§9a) and updates the breach runbook.
- The local `otel-lgtm` ports bind to 127.0.0.1.

## 12. Slice 2: metrics as built (2026-12-17)

§5's dotted names were replaced by §11's rule: the names are ReqSec's where it gives one (ARC-04.10, ARC-06.1),
otherwise snake_case with the unit. OTLP into Mimir adds `_total` to a counter that lacks it, so `dead_letter_count`
is queried as `dead_letter_count_total`. Labels never hold an id.

| Metric | Kind, labels | Process | Notes |
|---|---|---|---|
| `outbox_pending_count`, `outbox_oldest_pending_seconds` | gauge | worker | ARC-04.10, sampled every 60 s |
| `job_queue_depth{queue}`, `job_oldest_age_seconds{queue}` | gauge | worker | ARC-04.10; due jobs, configured queues report 0 |
| `dead_letter_count` | counter | worker | ARC-04.10; alert on `increase()` |
| `job_runs_total{type,outcome}` | counter | worker | outcome succeeded, failed, dead, lease_lost; missed job reads `succeeded` |
| `database_gauges_sample_age_seconds` | gauge | worker | staleness of every database gauge |
| `postgres_jit_on` | gauge | worker | 1 when `jit` is on; logs a warning once per change to on |
| `audit_partition_months_ahead` | gauge | worker | reads 1 at a month's start until the daily job runs: its rule waits an hour |
| `grievance_sla_breached{kind}` | gauge | worker | kind acknowledge, resolve |
| `reports_overdue` | gauge | worker | ST-071: open report cases past the staff's time |
| `reports_refused_total{limit}` | counter | API | ST-071; limit device, network, branch, everyone |
| `external_calls_total{adapter,outcome}` | counter | both | ARC-06.1; outcome success, timeout, failure; adapters otp, storage.s3, scanner.clamav, ipdb.dbip |
| `otp_sends_total{result,channel}`, `otp_verifies_total{result,channel}` | counter | API | verify result is `verified` or the error code |
| `search_best_effort_skipped_total{work}` | counter | API | ST-033 |
| `search_probe_fallbacks_total`, `search_refused_total` | counter | API | ST-084 |
| `search_interpretation_failures_total` | counter | API | ST-119 |
| `taxonomy_snapshot_age_seconds` | gauge | API | per process |
| `grievance_contact_reveals_refused_total` | counter | API | staff id stays in the log |
| `readiness_checks_pending` | gauge | API | above 0 for long means readiness is stuck at `starting` |

Database gauges are read only by the worker's sampler (one connection, a read-only transaction per source with a
5 s statement timeout); callbacks read memory; one error per outage and one line when it recovers. Rules take `max()`
across worker replicas.

**Active series per process (estimate).** API: the request-duration histogram dominates, about 83 route templates
× about 3 methods/status pairs each × 16 series (14 buckets, sum, count) ≈ 4,000; runtime and Npgsql about 100; the
custom counters above about 60. About 4,200 per API replica. Worker: job runs about 30 types × 4 outcomes = 120,
gauges about 15, external calls about 12, runtime and Npgsql about 100: about 250. Two API replicas and one worker stay
near 9,000, under the free tier's 10k; the histogram is the first thing to trim (fewer buckets) if it grows. This is
counted from the code, not measured: slice 3 reads the real count from Mimir.

**Measured (slice 3, 2026-12-17).** One API process against the local `otel-lgtm` 0.43.0 Prometheus, after a short
load (30 rounds of 13 routes, about 400 requests): **590 active series**. Of these, 24 route and status pairs took
17 series each (15 buckets, sum, count: 408); the rest, about 180, are runtime, Kestrel, rate limiting, HttpClient
and our gauges. So an API process is about 180 + 17 × (route and status pairs seen): about 4,400 at 250 pairs, close
to the estimate. The worker was not run against the shared database (it would take its jobs); its estimate stands.
This load also showed that slice 2's counters at 0 never reached the exporter (§13).

**For slice 3's dashboards (05 §5.2, ARC-09.2).** Available now: request rate, latency and errors per route; Npgsql
pool; runtime; outbox age (index lag); dead letters; job runs; OTP send and verify success, vendor errors; external
calls per adapter; search refusals, probe fallbacks, best-effort skips; taxonomy age; grievance SLA. Not yet
emitted: zero-result and partial-result rates (`search_events` today), slow queries and WAL (database exporter),
import queue age, media/AI cost, notification delivery and spend (push sender is a fake), OTP spend (needs the
vendor price: `otp_sends_total{result="accepted"}` × price), client crash-free sessions, V2 metrics.

## 13. Slice 3: alerts, dashboards and the canary as built (2026-12-17)

**Alerts** (`infra/observability/alerting/rules.yaml`, 23 rules; runbook `Docs/ops/runbooks/alerts.md`). P1: API down
(probe, slice 4), error rate, error budget burn (99.9 % SLO, 2 % of the budget an hour = 1.44 % 5xx over 1 h and
5 min), outbox backlog over 30 min, OTP gateway (accepted under 80 %) and OTP vendor errors (failure or timeout over
20 %, `external_calls_total{adapter="otp"}`), OTP spend spike (3 × the 7-day hourly average, floor 10), privacy canary
hit. P2: search p95, outbox backlog over 5 min, dead letters (`increase(dead_letter_count_total[15m])`), stuck job,
privacy canary not running (no clean or hit run in 30 min), audit partitions, taxonomy stale (900 s, 3 × the 300 s
reload), grievance SLA, database gauges stale, readiness stuck, refused searches. P3: refused reveals, probe
fallbacks, best-effort skips, JIT on. Not yet: DB saturation (DigitalOcean metrics) and cost budget (vendor prices).
Rules aggregate across replicas and match services by `job=~"(.+/)?itsnearby-…"`, which fits both the local
Prometheus (`job` = service name) and Grafana Cloud (`namespace/name`). `datasourceUid: prometheus` is the local one;
slice 4 points it at Grafana Cloud's.

- **Stuck job:** `job_runs_total` gains a `period` label (`10m`, `1h`, `1d`) on scheduled types; the rule is "no
  `succeeded` increase in two periods" per period. A schedule with another period stops the worker at start
  (`JobMetrics.PeriodOf`), so it can't go unwatched.
- **Notifications** (`notifications.yaml`): placeholder webhook contact points (`example.invalid`) for P1, P2 and P3;
  the policy routes by `severity`; P2 has the mute timing `itsnearby-outside-working-hours` (outside 09:00-19:00 IST
  Monday to Saturday, all Sunday); P3 groups for 24 h (digest). One template carries rule, severity, summary, count
  (query A) and the runbook link.
- **Dashboards** (`dashboards/`): golden signals (with the SLO), search, outbox and jobs, OTP and cost, and security
  in its own folder `itsNearby-security`, whose Loki panel slice 4 limits to a role (S-9).
- **CI:** `infra/scripts/observability-check.sh` loads all of it into a throwaway `grafana/otel-lgtm` of compose's
  version, checks counts, and fails on a refused file or a rule whose query errors on evaluation; job
  `observability` in `ci.yml`, run for `infra/observability/`, the script and compose changes.

**Counters at 0 (a slice 2 fix).** Zeros written while the hosted services were built came before the
OpenTelemetry provider listened and were lost (seen against the local Prometheus: `search_refused_total` and the OTP
counters were missing). `IStartsAtZero.RecordZeros()` now runs in `AddInstrumentsAtStart`'s start, after the
provider's; the job metrics use it too. `MetricsTests` reads a real exporter.

**Privacy canary** (as §11, with these choices):
- **Log side in process, not a Loki rule.** Both hosts hold the marker (secret store) and `CanaryLogWatch` searches
  every record as it leaves for the console and OTLP, counting `privacy_canary_hits_total{surface="log"}` (since
  §14 each text just before the patterns, and spans too). No rule, dashboard or query holds the marker or its hash
  (S-8), and a leak is counted before it reaches Loki. A record written to both outputs counts twice.
- **Signed-in surface:** the seeded account's refresh tokens rotate, so the newest is kept AES-GCM encrypted in
  `platform.privacy_canary_session` (migration 0054, one row) and each run refreshes it through the public endpoint.
  A refused refresh breaks the chain until a new seed is configured (runbook). Once the API has answered, reading
  the answer and saving the new token ignore a shutdown, and no database connection is held across the call
  (architect review of slice 3); a stop during the call itself can still lose the token (S-24, runbook).
- **Search:** starts `SearchOffsetMeters` (default 1 km) north of the private point, so the echoed origin is outside
  the 200 m radius. In list answers coordinates are read only inside objects naming the canary branch; the marker
  anywhere.
- **Keeping it out of data:** `X-Canary-Key` (SHA-256, fixed-time compare) marks the request; search skips history,
  zero-result counts, searched names and interpretation samples. The guest limit still applies (a run is 3-5
  requests every 10 minutes).
- Metrics: `privacy_canary_hits_total{surface}`, `privacy_canary_runs_total{outcome}` (clean, hit, error),
  `privacy_canary_errors_total{surface}`. A 4xx or 5xx, an answer that isn't JSON or over 1 MB, a timeout or a failed
  call is an error. The 1 MB is counted as the bytes arrive, so an answer that declares no length is bounded too; the
  refresh answer, which the client reads whole, by the client's buffer limit. The job logs only surface and outcome; its HttpClient logs nothing.

**Security leftovers:** S-13, S-14 (every text tag and span name through the redaction, client `url.path` dropped,
database spans named `postgres`; tests with a real Npgsql query and an outgoing `?q=` call), S-18 (the host field
exception now also matches the exact template), S-19 (`MetricTags.Of` turns a value that isn't a short lower-case word,
or holds a uuid or more than 4 digits in a row, into `refused`).

**Span hygiene cost (measured, architect review of slice 3).** `SpanHygieneProcessor.OnEnd` runs on the request
path as each span ends. The whole step (tags dropped, every text tag redacted, the name set) took 10.7 µs per server
span and 6.3 µs per database or outgoing-call span. That is 100,000 spans of each kind with the instrumentations'
usual tags, a Release build, an i5-8350U laptop and a throwaway timing program. A request spends 10.7 µs plus 6.3 µs
per query or call: 74 µs at ten, under 0.03 % of NFR-02's 300 ms. A k6 run would not show it: compose's API, which
the perf runs use, sets no `Telemetry__OtlpEndpoint`, so tracing and this step are off there.

**Worker liveness.** `database-gauges-stale` alerts on no data (`noDataState: Alerting`), so it fires when the
worker stops exporting at all. Every other worker rule reads no data as OK.

## 14. Canary hardening (security review of slice 3, 2026-12-18)

- **Watch before the patterns (S-20).** `CanaryLogWatch` reads each text of a log record (values, scopes, the
  message or its template, exception messages) in `LogRedaction.RedactText`, before the phone, email and coordinate
  patterns run, so a marker they would mask is still counted. A value dropped, rounded or hashed by name never
  leaves and is not read. The start also refuses a marker the patterns change (a run of 10 digits), so a step that
  redacts without the watch still leaves it whole.
- **Spans watched (S-21).** `SpanHygieneProcessor` passes text tags, the span name and the status description
  through the same `RedactText`, on the `trace` surface; `ExceptionEventRedaction` does so for the exception on a
  recorded span. Only text tags are redacted and read. The Next.js server's logs are not watched until its OTel SDK
  is built (NFR-09).
- **The subject must be there (S-22).** A profile answer must name the branch and a search answer must hold an
  object naming it; otherwise the surface errs ("branch not in answer"), never clean. Suggestions (API-20.2) list
  categories, brands, localities and recent searches and never name a branch, so that check reads only the marker,
  and errs when the answer holds no `suggestions` list. Its limit (S-29): it asks only for `SearchText`, so a clean
  answer proves that this one answer doesn't repeat the marker, not that the marker never reached the search
  vocabulary.
- **Distance (S-23, S-28, LOC-05.1).** Any property whose name holds `distance`, with any value, in the branch's
  object (or in what it holds) is a hit: the search starts a known distance away, so a distance places the private
  point. A point in text is read with a comma or a space between its numbers (WKT's `POINT(lon lat)` too).
- **Search text (S-26).** The start refuses a `SearchText` that holds the marker; the breach runbook's containment
  step rotates the marker and the request key.
- **Cost.** The watch adds one case-insensitive search per text that leaves: below the noise of a 1,000,000-call
  timing (4.9 µs bare, 4.6 µs watched, a 152-character text with digits, Release), and nothing when the canary is
  not configured.
