# ST-054 design: Android provider mode, the essentials (REVIEWED, 2026-12-20; §9 binds)

Story: ST-054 "Android provider mode: same essentials" (SCR-MP-*), R0. The Android twin of ST-053 (web provider
dashboard, `Docs/design/ST-053-provider-dashboard.md`, DEC-054). This draft is for the architect, security-privacy,
ux-localization and the product owner before any code (developer skill, "Design first": the change keeps state on the
phone, an offline queue).

## 1. What exists today

- **Backend:** everything the essentials need is built and merged by ST-053 slices a1 and a2 and ST-050:
  - API-40.1 the caller's businesses, API-40.6b `GET /v1/provider/businesses/{id}/branches`, API-40.7 the provider
    branch read (hours, special hours from today, live status);
  - API-40.10 weekly hours (If-Match, full replace), API-40.11 special hours (add, delete), API-40.12 live status
    (1, 2, 4, 8, 12, 24 h since DEC-072, or `Provider:LiveStatus:DurationsHours`, or `until: "CLOSING"`; set and expiry computed in SQL);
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

## 9. Changes after the reviews (binding; owner DEC-060)

Four reviews, each APPROVE WITH CHANGES: architect (`ST-054-review-architect.md`), security-privacy
(`Docs/security/reviews/ST-054.md`, S-1 to S-10), ux-localization (`ST-054-review-ux.md`, B1, B2, M1–M6, N1–N8,
the per-screen spec and the copy table) and the product owner (`ST-054-review-product-owner.md`, the ACs). Where §1–§8
and this section differ, this section holds; where this section is silent, the review files hold.

### 9.1 Scope (DEC-060)

- R0 on Android: m1 (shell, Today, the entry rule, "Sign out of all devices"), m2 (live status, hours, special
  days), m3 (claim status, more evidence, appeal, withdraw). The wizard, the catalog, branch profile edits and the
  operational status are "Open on web" (ST-108 and ST-109 are the Android wizard and catalog, R1). A link to the web
  is shown only to a caller who can act there.
- **Entry rule (ARC-07.7.1):** provider mode opens for `hasProviderAccess || hasProviderOnboarding`. The new MeDto
  boolean is true for the creator of a DRAFT business and the holder of an open claim (SUBMITTED, IN_REVIEW,
  INFO_REQUESTED, or REJECTED and still appealable); Identity reads it through a `Provider.Contracts` query (ARC-02.1)
  and reveals nothing beyond the boolean. Any other signed-in user sees "List your business" in the account menu,
  which opens the web's onboarding.
- **"Sign out of all devices"** in the account menu of the app (both modes) and of the web (`AccountNav`): a confirm
  step, then API-10.5 with `allDevices: true`, then the local sign-out. A change waiting in the queue is named in the
  confirm (M5).

### 9.2 Backend additions (each with its tests and the 404 matrix)

1. **API-40.12 honours `Idempotency-Key`** (03 marks it Idem; the built endpoint reads none: the architect's MAJOR,
   and the developer lesson of 2026-12-20), as API-03 says: a missing key is 400, the same key with another body 409
   `idempotency_key_reused`, one in flight 409 `idempotency_in_progress`. The web's live-status control sends a new
   key a tap in the same change, or it breaks.
2. **An optional precondition on API-40.12's PUT and DELETE:** the branch read (API-40.7) and the branch list
   (API-40.6b) return `liveStatusTag`, a strong tag over the live status row (or its absence); `If-Match:
   "<liveStatusTag>"` is checked under the branch lock and a mismatch is 412 `version_conflict`. Only the queue sends
   it; the web's taps and the phone's online taps send none (last tap wins, as today). This replaces §4.1's
   read-then-write and its use of the phone clock (security S-2).
3. **`GET /v1/provider/live-status-options`**: `{durationsHours, defaultHours, maxHours, isUntilClosingOffered}` from
   `LiveStatusLimits`, which gains `DefaultHours` (2; DEC-054 item 2: never 24 h). The web reads it too, so both
   offer one list (Q7).
4. **The branch read for provider mode** returns `openNow` and `closesAt` (for "Until closing", UX M3) and a schedule
   without `privateAddress` (security S-4): a provider-mode read, or a field set, that never decrypts the address. A
   scanner test asserts no `privateAddress` or `addressLine*` in any response the app reads.
5. **The claim read (API-40.21)** returns `respondBy`, `appealUntil` and `decisionFinal` (UX M4), and the reviewer's
   note to the claimant as plain text (S-8). *As built:* ST-053 f0 added the same dates first, as `respondBy`,
   `appealBy` and `appealClosedReason` (`APPEALED`, `BUSINESS_VERIFIED`, `WINDOW_PASSED`; null while the claim isn't
   REJECTED or may still be appealed); m3 reads those, and a final decision is a non-null `appealClosedReason`.
6. **MeDto `hasProviderOnboarding`** (9.1).

### 9.3 The live-status queue (replaces §4.1)

- **Store:** one key, `itsnearby.provider.liveStatusQueue`, holding `{v: 1, userId, entries[]}`, at most one entry a
  branch: `{branchId, body (the exact first JSON body), idempotencyKey, liveStatusTag, queuedAt, notBefore}`. One
  serial chain does every read and write of the key. `_adoptLocked` and `_forgetLocked` in `session.dart` delete it,
  so every way a session ends or changes account (sign-out, sign-out of all devices, 401, another account) removes
  it (S-3). Another user's or an unknown version's store is deleted unread; a corrupt one is deleted and reported
  without its content (S-5).
- **Sending:** one flight per branch. Triggers: after the session is restored, on resume, after any successful API
  call, and the "Send now" button; never in the background, no connectivity package. An online tap for a branch
  deletes its queued entry (compare-and-delete by key) before it is sent. Answers: 2xx deletes it and shows the
  server's `expiresAt` ("Sent when you came back online: Busy until 6:30 PM", B2); 412 drops it with "The status was
  changed elsewhere"; 429 and 503 keep it with `Retry-After` clamped to 1–300 s, stored as `notBefore`; 409
  `idempotency_in_progress` keeps it, 409 `idempotency_key_reused` drops it; 401 ends the session (which deletes the queue); 403 `consent_required` keeps it
  and opens the consent screen (S-6); 404 and other 4xx drop it with their copy (M5).
- **Age (DEC-060 item 4, S-1):** an entry older than `Provider:LiveStatusQueue:AskAfterMinutes` (15) by the device
  clock, or by the last server `Date` seen, asks "This change is from {time}. Send it now?" instead of sending.
  A duration that has run out by either clock drops it.
- **"Until closing"** can't be queued: it is disabled offline (it needs the server's `closesAt`).
- **On screen (B2):** a queued change is never shown as the current status: a separate "Waiting to send" row with no
  end time, "Send now" and "Cancel". The expiry timer runs from the server's `expiresAt` plus the measured offset
  between the server's `Date` and the phone clock, is cancelled in `dispose()` and restarted on resume.
- **The API client** gains a write method that takes a body, headers and a `CancelToken`, so a sign-out cancels a
  send in flight.
- Race tests: a tap while a send is in flight, two triggers at once, sign-out during a send, an account change
  during a send, the store written by two chains.

### 9.4 Screens (UX)

- **Verification card (M1):** the business's dimension (SM-03, the web's `wp.overview.verification.*` states:
  Verified, not Approved), overridden by the caller's open claim (INFO_REQUESTED "We need more information" with
  "Reply"; an appealable REJECTED "Appeal"; DRAFT with no claim "Not submitted for verification yet", "Finish on
  web").
- **Every screen names the branch** (M2). **Hours editor (M6):** up to 3 ranges a day, Midnight = 24:00, an overnight
  range echoed on the next day, emergency hours kept; API-40.10 replaces every kind, so the save sends back the kinds
  the phone doesn't show unchanged (PO AC-m2.4). 2 h is preselected.
- **Discards and sign-out (M5):** copy for each way a queued change is dropped; sign-out with a change waiting asks
  first.
- Copy: the UX review's table, keys `mpCommon*`, `mpToday*`, `mpStatus*`, `mpHours*`, `mpSpecial*`, `mpClaim*`,
  `mpA11y*`. Kannada entries are drafts (DEC-031) and don't block a merge; a test pairs each ARB key with the web's
  wording where the screen is the same.

### 9.5 Security (the rest)

- Dart models of provider answers are allowlists (S-4). No deep links into provider mode in ST-054 (S-7). Withdraw
  has a confirm step (S-8).
- **Evidence upload (S-9, DEC-060 item 5):** the presigned PUT carries no bearer token, https only; the picked file's
  cached copy is deleted after the upload; a DOCUMENT photo's EXIF GPS is removed before upload, with a test on a
  file that has it.
- **Backup (S-10):** the manifest's `dataExtractionRules` and `fullBackupContent` exclude the secure-storage
  preferences.

### 9.6 Acceptance criteria and order

The product owner's AC-W1..W3, AC-m1.1..10, AC-m2.1..12 and AC-m3.1..7 are the story's criteria, each cited by a test.
AC-m1.2 and AC-m2.4 need tests that fail on §1–§8 as first written. Order: the backend additions (9.2) first, then m1,
m2, m3; each slice is a PR.

### 9.7 As built: the backend additions (branch `st-054-backend`, 2026-12-20)

- Items 1 and 2: `LiveStatusTags` (the tag, the first 12 bytes of SHA-256 over the branch id and the raw row's
  `set_at` as base64url after `s`, so it shows no time (security S-11), or `none`; `If-Match` parsed as one quoted
  tag, else 400), checked in `LiveStatusService.LockAsync` under the branch lock and before the business's state, so a
  stale queued change is told 412 even when the business has since closed. The tag is in API-40.12's answer
  (`tag`), API-40.7 and API-40.6b (`liveStatusTag`) and the schedule read.
- Item 3: `GET /v1/provider/live-status-options` from `ProviderDashboardOptions`: `DefaultHours` unset follows the
  durations (2 h when offered, else the first), and `Provider:LiveStatusQueue:AskAfterMinutes` (15, at most the cap)
  is `queuedChangeAskAfterMinutes`.
- Item 4: `GET /v1/provider/branches/{id}/schedule` (`BranchScheduleReadService`), for whoever may set the live
  status; one repeatable-read snapshot on the database's clock; `isOpenNow` from yesterday's and today's hours,
  `untilClosingEndsAt` as a set would store it; the version as ETag; no address or point.
- Items 5 and 6: ClaimDto's dates are ST-053 f0's (`respondBy`, `appealBy`, `appealClosedReason`, see item 5), with
  ST-054's exact-time tests; MeDto `hasProviderOnboarding` through
  `IProviderOnboarding` (Provider.Contracts), in `/me` and in every sign-in and refresh answer. An APPEALED claim
  counts as open too: §9.1's list left it out, and an appeal is under review again (found by security S-13's tests).
- The permission is checked before the tag, so an outsider's If-Match, stale or current, gets the same 404 (S-12).
- Tests: `LiveStatusTagsTests`, `LiveStatusRulesTests`, `LiveStatusPreconditionTests`, `BranchScheduleApiTests`,
  `ProviderOnboardingTests`.


### 9.8 m3b: evidence and the reply (SCR-MP-03; PO AC-m3.2; security S-9; DEC-060 item 5; 2026-12-21)

Builds "Add more evidence" and "Send to our team" for an INFO_REQUESTED claim, in place of m3a's "Reply" on the
web. The chain is the web's (`upload-chain.ts`, ST-053 design §27.3, §28.1 A3 to A8; security ST-053 S-31, S-34 to
S-36, S-51), in Dart.

**What is shared, and who reaches it**
- **Two new plugins, both the Flutter team's:** `file_selector` (a PDF, JPG or PNG from the phone's files, through
  Android's document picker: no storage permission) and `image_picker` (a photo from the camera or the gallery,
  through the system photo picker: no media permission). `crypto` (also the Dart team's, already in the lock file
  through Dio's tree) for the SHA-256. `file_picker`, a third party's, was ruled out: same job, wider supply chain.
  `flutter pub outdated` and the advisories are checked when they are added (S-9's release check).
- **The picked file's copy** lives in the app's cache, where both plugins put it: `{cacheDir}/{uuid}/{name}` for a
  file or a gallery photo, `{cacheDir}/{uuid}{n}.jpg` for a camera photo (read in their sources). The chain reads it
  once, then deletes it, and a `{uuid}/` copy's directory, on every ending (sent, refused, failed, cancelled, the
  screen left). At sign-out, an account switch and app start (a killed process leaves a copy while signed in), a
  sweep deletes only what the plugins name: a cache directory named by a UUID, and a cache file whose name starts
  with a UUID and ends `.jpg`, `.jpeg` or `.png`; anything else in the cache stays (S-9 "local copies"; architect
  m3b review). Nothing goes to the gallery or shared storage.
- **The upload's own HTTP client:** a plain `Dio` made for the PUT, with no interceptors, so it can't carry the
  session's bearer token (S-9). It sends only the ticket's headers, never follows a redirect, and is closed when the
  chain ends. The ticket's URL must be on the build's upload origin (`--dart-define=EVIDENCE_UPLOAD_ORIGIN`,
  default `http://localhost:9000`, the compose store, reached from the emulator through `adb reverse tcp:9000
  tcp:9000`, since the URL is signed for its host). It must be https unless loopback, and a release build refuses
  to start without an https origin (`ensureReleaseConfiguration`). The URL is never logged or reported. The PUT
  has `followRedirects: false`, `maxRedirects: 0` and a `validateStatus` that takes every status (the chain reads
  it); a cancel closes the client with `force: true`.
- **The chain's state is the screen's alone:** one upload at a time, in memory, held by the claim screen's state
  and cancelled when it goes (a `CancelToken` for the requests, a cancellable wait for the polls, CS-42). Each step
  checks that the account that started it is still signed in (`providerAccountProvider`); otherwise it stops and
  sends nothing more. A screen left mid-chain loses the file's key, so picking it again spends one more of the
  day's uploads, as on the web when its page closes (accepted).

**The chain, per picked file**
1. **On the phone:** the type (PDF, JPG or PNG; a storefront photo only JPG or PNG) and the size (1 byte to 10 MB),
   from the bytes' signature, not the file name (S-9, S-35). The limit of 5 files on a claim counts the claim's
   files (the add button says "Up to 5 files"). The `mimeType`, `sizeBytes` and SHA-256 sent are all taken from the
   bytes sent, after step 2; the strip is deterministic, so a retry under the same key sends the same body (S-51).
2. **A DOCUMENT photo's location is removed** (DEC-060 item 5), in place, so no offset moves and the orientation
   stays. In a JPEG's EXIF, for each GPS entry whose value is longer than 4 bytes (latitude and longitude are three
   RATIONALs each), the `count × size` bytes at its offset are zeroed, bounds-checked; then the entries are zeroed
   and the count set to 0. Every APP1 that isn't `Exif\0\0` (standard and extended XMP, which can hold GPS too) is
   dropped, as is APP13 (Photoshop's IPTC block, which can name a place), and a file with two Exif APP1 segments is
   refused. A PNG's `eXIf` chunk and every text chunk (`iTXt`, which carries XMP, `tEXt` and `zTXt`) are dropped. A
   JPEG or PNG that can't be walked to its end, or whose offsets fall outside it, is refused on the phone, as the
   server's scan would block it. The test's fixture has a known latitude, and its rational bytes appear nowhere in
   the output.
   A storefront photo is not stripped: its geotag is evidence (PROV-02.2, S-8). It arrives from the camera when the
   camera app writes GPS; a gallery pick may come without it (Android's system photo picker, which image_picker
   uses from Android 16 on, removes a gallery image's location). Losing it costs evidence, not privacy: every other
   type is stripped on the phone. So a
   storefront photo offers the camera first, and no pick passes `imageQuality`, `maxWidth` or `maxHeight` (they
   re-encode). The geotag band is optional on the server.
3. **API-60.1** with `purpose` CLAIM_EVIDENCE, the business, the type and size, and `rightsAttestation` true only
   from the box the person ticked (S-32). One Idempotency-Key per picked file, so a retry after a lost answer gets
   the same ticket and doesn't spend another of the day's uploads (S-51).
4. **The PUT** of the very bytes that were hashed, with progress ("Uploading 40%"). Its timeout is 30 s plus 25 kB
   a second, as on the web. A 403, or a ticket past `expiresAt`, asks for one new ticket with a new key (A3); any
   other failure ends with "connection lost".
5. **API-60.2** with the SHA-256, then **API-60.3** at 1 s, 2 s, 4 s, then every 5 s, for 2 minutes at most (A8):
   READY goes on; BLOCKED says "This file couldn't be used. Choose another file." (never "virus"); after 2 minutes
   "Still checking" with Refresh.
6. **API-40.19** attaches it, with a GSTIN only for a GST certificate. A 409 or 422 means the claim changed: it is
   read again (as m3a).

**The reply (API-40.22)**
- "Send to our team" sends the note and the files added since the request: the evidence whose `createdAt` is after
  the latest INFO_REQUESTED step in `history`, as the web's `isRemovable` (so `ClaimEvidence` reads `createdAt`). The API requires a note of 1 to 1000 characters after trimming, so the phone does too,
  although the UX table calls it optional (the server decides; noted for ux-localization). It is off while a file
  is on its way, and offline.
- It takes no key: the state change refuses a second reply (S-8). After a lost answer the claim is read again, and
  an IN_REVIEW claim means it went.

**Not on the phone:** removing a file once attached (API-40.19b; the web has it), and evidence in an appeal (the
appeal stays the reason only, as m3a built). A PDF's embedded images are sent as they are (DEC-060 item 5 names a
DOCUMENT photo); whether to clean them is a follow-up for security-privacy and the product owner. A HEIC pick is
refused with "Only PDF, JPG or PNG files."

**Architect review (2026-12-21): APPROVE WITH CHANGES** (`ST-054-review-architect.md`, m3b): the sign-out sweep, the
GPS values outside the IFD, the APP1 rule, the storefront geotag's source, the bytes sent and the PUT options are
folded in above.

**Measured by** the tests: each chain ending, the account switch mid-chain, the PUT without `Authorization` and
with only the ticket's headers, a redirect refused, an untrusted origin refused, the cache file gone after each
ending, the sweep's cache with one of each kind and an unrelated file that survives, the GPS strip on fixtures with
GPS in EXIF (its rational bytes gone), XMP and PNG `eXIf`, and the 100 % gate.

### 9.9 m3c: removing a file (SCR-MP-03; API-40.19b; DEC-064; 2026-12-22)

The web's removal (ST-053 slice f, `EvidenceSection.tsx`), on the phone. Files in an appeal are ST-093 (DEC-064).

- **Which files:** while the claim is INFO_REQUESTED, each file added after the latest request (the files the reply
  sends, `ProviderClaim.filesSinceRequest`, the web's `isRemovable`). A DRAFT's files are removed on the web, where
  the draft is finished. The API decides again.
- **The row:** "Remove" beside the file, labelled "Remove {type}" for TalkBack, 48 dp; no confirmation, as on the
  web (UX reviewed there). One removal at a time; Remove is off offline, while a file is on its way, while one is
  removed, and while a withdrawal is sent. While a removal is on its way, Send and Withdraw are off, so a reply
  never names a file being removed. A removal tapped while a reply is on its way meets a claim already IN_REVIEW:
  the API's 422 reads it again.
- **The call:** `DELETE /v1/provider/claims/{id}/evidence/{evidenceId}` through the session (token, account check,
  no key). 204 and 404 both mean removed: a repeat after a lost answer finds it gone (the web, §28.1); a 403 is a
  refusal (security S-49).
- **Endings:** removed: "File removed" in the list's own line, under its title (the screen's line is out of sight
  there, as m3b found for the forms), and the claim and Today are read again. 409: "This file can't be removed now –
  our team has already seen it." under the row. 422 (the claim moved on): "This claim has changed" under the row,
  and it is read again. Anything else: the claim failure line under the row; a lost answer reads the claim again,
  so a file that went disappears. A screen gone before the answer changes nothing.
- **Copy:** the web's EN and KN (`wp.claim.evidence.remove`, `removeLabel`, `removed`, `removeSeen`).
- **Shared state:** none new. The removal's id, its line and its refusal live in the list's state
  (`evidence_list.dart`); the screen learns only that a removal is on its way. Disposal: nothing to dispose; the answer is dropped once unmounted.

**Measured by** the tests: Remove shown only for files since the request; each ending; Send and Withdraw off while
it runs; offline off; a lost answer re-reading; a gone screen; the 100 % gate. Security review before merge (it
touches claim evidence).
