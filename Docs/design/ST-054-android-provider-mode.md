# ST-054 design: Android provider mode, the essentials (DRAFT, 2026-12-20)

Story: ST-054 "Android provider mode: same essentials" (SCR-MP-*), R0. The Android twin of ST-053 (web provider
dashboard, `Docs/design/ST-053-provider-dashboard.md`, DEC-054). This draft is for the architect, security-privacy,
ux-localization and the product owner before any code (developer skill, "Design first": the change keeps state on the
phone, an offline queue).

## 1. What exists today

- **Backend:** everything the essentials need is built and merged by ST-053 slices a1 and a2 and ST-050:
  - API-40.1 the caller's businesses, API-40.6b `GET /v1/provider/businesses/{id}/branches`, API-40.7 the provider
    branch read (hours, special hours from today, live status);
  - API-40.10 weekly hours (If-Match, full replace), API-40.11 special hours (add, delete), API-40.12 live status
    (1, 2, 4 h from `Provider:LiveStatus:DurationsHours`, or `until: "CLOSING"`; set and expiry computed in SQL);
  - API-40.15 operational status (owner only);
  - ST-050's claim API (API-40.18–40.23) and evidence upload (API-60.1);
  - `GET /v1/provider/branches/{id}/public-preview` (the public profile's builder).
- **Android:** `ProviderHomeScreen` is a placeholder list (my branches, offers and stock, live status, reviews) with
  no data. `AppModeNotifier` opens provider mode only for a signed-in user whose `/me` says `hasProviderAccess`
  (ARC-07.7). The app has a Dio `ApiClient` with problem+json answers, a session in `flutter_secure_storage`,
  Riverpod, EN + KN `l10n`, and the customer profile screen (`features/customer/profile`), whose hours and live-status
  views the preview can reuse.
- **Web:** ST-053 slice b (shell, overview, business profile) is in progress on `st-053-slice-b`; slices f, c, d, e
  are not built yet. The web's copy keys are `wp.<screen>.<element>` in `web/src/lib/copy-provider.ts`.

## 2. Scope proposed for R0 (for the product owner)

02 §6: provider mode is for "frequent, quick upkeep tasks"; heavy tasks open the web dashboard ("Open on web").
Proposed by the same R0 cut DEC-054 applied to the web:

| Screen | Proposed | Why |
|---|---|---|
| SCR-MP-01 Today | **In**, without the 7-day snapshot | ADR-01 puts provider analytics in R2; DEC-054 item (Q3) left KPI tiles off the web for the same reason |
| SCR-MP-04 Live status and hours | **In** | the story's core; PROV-05, PROV-06 |
| SCR-MP-03 Claim status | **In**, read and actions (more evidence, appeal, withdraw) | J03 is R0; the API is built |
| SCR-MP-02 Claim or create wizard | **Q1** | 8 steps, evidence upload and a local offline draft; the web builds it as ST-053 slice f |
| SCR-MP-05/06 Catalog list and offer editor | **Q2** | ST-060's API is built; the web builds it as ST-053 slice e |
| SCR-MP-07 Photos and AI | Out (ST-203, R2) | |
| SCR-MP-08 Insights | Out (ST-205, R2) | |
| SCR-MP-09 Notifications | Out (ST-070 owns the inbox, DEC-053) | |
| SCR-MP-10 Reviews | Out (ST-070) | |
| SCR-MP-11 Freshness reminders | Out (ST-062) | |

Branch profile edits (address, contacts, service areas) and operational status: "Open on web" in R0 (Q3).

## 3. Slices

- **m1, the shell and Today:** the mode switch, the business and branch switcher (only branches the caller may see,
  from API-40.6b), the verification card (Draft, Pending, Approved, Rejected, Needs info) with its next step, the
  "Needs your attention" list of DEC-054's web overview (unpublishable branches and their blockers, a location
  waiting for staff, an expired live status, missing hours, a claim needing information), the live-status quick
  control, "Your listing is free forever" (ENT-01). The no-business state (Q4).
- **m2, live status and hours (SCR-MP-04):** the three buttons with the durations, "Expires at {time}" from the
  server's `expiresAt`, clear; the weekly grid (several intervals a day, overnight), special days (add, delete), with
  the API's rules repeated as form checks; the offline queue for live status (§4).
- **m3, claim status (SCR-MP-03):** the timeline from the claim state machine, upload more evidence (NeedsInfo),
  appeal (Rejected, within 30 days), withdraw.
- Later slices only if the product owner puts SCR-MP-02 or SCR-MP-05/06 in (Q1, Q2).

## 4. What is shared, and at the same moment

### 4.1 The live-status offline queue (SCR-MP-04 "Offline")

- **What:** at most one queued change a branch: `{branchId, status, durationHours | until, queuedAt (device clock),
  idempotencyKey}`, in `flutter_secure_storage` under one key, schema-versioned, as `LocationStore` keeps the
  location. The screen shows "Pending – will send when online".
- **When it is sent:** when the app is in the foreground and a request succeeds again, or on the next start; never
  from the background (D029's spirit: nothing runs while the app is closed; no WorkManager in R0).
- **Discarded:**
  - when `queuedAt + durationHours` has passed (the device clock; the server's `expiresAt` stays authoritative once
    sent); an "Until closing" change is discarded once the day it was queued has ended, and the server refuses it
    with 422 when the branch is closed by then;
  - on sign-out, on an account change, and when the user loses the branch (404 on send): the queue belongs to one
    account (the key holds the user id; another account's queue is deleted unread);
  - when another change was made after it: before sending, the app reads the branch's live status (API-40.7); a
    server `setAt` later than `queuedAt` means someone else (another phone, the web, a branch manager) decided since,
    so the queued change is dropped and the user told "Your change wasn't sent: the status was updated on
    {time}". **Q5:** a precondition on API-40.12 instead (`If-Unmodified-Since` on `setAt`) closes the window between
    that read and the write; the read-then-write leaves a gap of one request.
- **A newer tap replaces the queued one** (same branch, new key). Two branches can each have one.
- **Retries:** the same Idempotency-Key until an answer other than a network failure; 429 keeps it queued with the
  server's `Retry-After`; any 4xx other than 429 drops it with the problem's message.
- **At start-up:** a queue that fails to parse is deleted and reported to `error_reporting` without its content
  (ST-088's reporter when it exists).
- **Not queued:** hours, special hours and claim actions need a connection; their buttons say so offline (Q6).

### 4.2 Data on screen

- A read is a snapshot. Every write sends If-Match where the API takes one (hours); 412 keeps the user's edits on
  screen, re-reads, and says "This branch was changed elsewhere. Review and save again." (ST-053's web rule).
- The live status loses its current look on expiry without a reload (a timer to `expiresAt`) and is re-read when the
  app comes back to the foreground.
- Sign-out discards answers in flight (a request started before sign-out never fills a screen after it).
- Nothing provider-side is cached on the phone beyond the queue: no branch list, hours or claim kept offline.

### 4.3 Who may do what (the API decides)

The app hides what the caller may not do, but the API refuses it anyway (ID-03): a branch manager sees only their
branches and no operational status; a catalog editor gets nothing in R0. 403 and 404 show one message ("This branch
isn't available to you any more") and go back to the switcher (DEC-054 item 7).

## 5. Privacy and security

- The storefront GPS helper of ST-053 (full precision only on a tap, never stored, logged or put in a URL) is not
  needed in m1–m3: no location is set from the phone (branch edits open the web). If Q1 brings the wizard in, it
  follows that rule.
- The queue holds no personal data beyond the branch id and the user id; it is in the Keystore-backed store and
  deleted on sign-out.
- No provider screen is reachable without a session; a deep link into provider mode while signed out opens sign-in.
- The private base address (LOC-05) is never shown on the phone in R0.

## 6. Copy and accessibility

EN + KN for every string (NFR-11.4), as ARB keys `mp<Screen><Element>`, the web's wording where the web has the same
screen (ST-053 §12's copy), Kannada drafts marked until a fluent reader confirms (DEC-031). Touch targets 48 dp;
the three live-status buttons carry text and an icon, never colour alone; TalkBack reads "Available, expires at
6:30 pm".

## 7. Tests

- Widget tests for each screen and state (no business, pending claim read-only, each verification state, each
  attention item, a branch manager's view, offline, 412, 404, expiry while on screen), with a fake `ApiClient`.
- Unit tests for the queue: each discard rule, a newer tap replacing an older one, the same key on retry, 429, a
  corrupt store, sign-out and account change, `setAt` later than `queuedAt`.
- `integration_test` journey J05 (set live status, edit hours) against the fake API, in CI's mobile-device job.
- 100 % line coverage of the new code (owner rule), with the mobile coverage gate.

## 8. Questions for the reviews

- **Q1 (product owner):** SCR-MP-02 claim-or-create wizard on Android in ST-054, or "Open on web" in R0? Its offline
  local draft is the largest new client state.
- **Q2 (product owner):** SCR-MP-05/06 catalog list and offer editor on Android in R0? 02 §6 lists "simple offers"
  as a quick task.
- **Q3 (product owner):** branch profile edits and operational status: "Open on web" in R0?
- **Q4 (product owner, architect):** a signed-in user with no provider role can't open provider mode
  (`hasProviderAccess`), so SCR-MP-01's "List your business or claim it" is unreachable. Offer "List your business"
  in customer mode (account menu) that opens the web, or open provider mode without a role and show only that state?
- **Q5 (architect):** a precondition on API-40.12 for a queued change, or the read-then-write of §4.1?
- **Q6 (architect, UX):** queue only live status (SCR-MP-04 says so), or special days too?
- **Q7 (architect):** the duration choices: the backend keeps them in config, but no API gives them to a client.
  A small read (`GET /v1/provider/config` or a field on API-40.7) so the web and Android offer the same list, as
  DEC-054 (Q7) recommended, or build both with 1, 2, 4 h and "Until closing" fixed?
- **Q8 (ux-localization):** the ARB key scheme and reusing the web's EN + KN copy.
