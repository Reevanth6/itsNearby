# ST-054 architect review of the design (2026-12-20)

Verdict: APPROVE WITH CHANGES

Summary: The scope, the slices and most of §4.2/§4.3 fit ADR-03, ARC-07.7, ID-03 and the binding ST-053 §14/§16. The live-status offline queue in §4.1 is the right size: one entry per branch, foreground only, no WorkManager (D029). But it rests on two claims about API-40.12 that the code does not support.
- (a) API-40.12 PUT is not an Idempotency-Key endpoint. A retry is a second set.
- (b) The "server `setAt` later than device `queuedAt`" rule compares two clocks. It also cannot see a clear (DELETE removes the row) or this phone's own lost-response success.

Together these can let a stale queued change overwrite a newer decision made on another phone, on the web or by a branch manager. That would put a wrong status in front of customers (PROV-06, INV-06). These are design defects, not blockers, because nothing is built yet. Everything else below is MINOR.

What I traced:
- Backend: `LiveStatusService` (1 short read connection, then 1 connection with 1 transaction: business row FOR SHARE, branch row FOR NO KEY UPDATE, counter upsert, outbox write; all `await using`). `BranchScheduleEndpoints.MapLiveStatus`, `Idempotency.cs`, `ProviderDashboardOptions`/`LiveStatusLimits`, `BranchSchedules` (API-40.7's live status), `BranchList` (API-40.6b), `UserAccounts.ToMe`, `OwnerRoleGrant`.
- Mobile: `SessionNotifier` (`_withToken`, `_adoptLocked`, `_forgetLocked`, `sendSignedIn`), `SecureSessionStore`, `LocationNotifier`'s write chain, `AppModeNotifier`, `reportError`, `pubspec.yaml`.
- The design adds no backend locks. The client adds 1 store, 1 serial write chain, 1 expiry timer, 1 lifecycle listener and 1 send trigger; each is covered by a finding below.

## Findings (most severe first)

**[MAJOR] Docs/design/ST-054-android-provider-mode.md:81: "the same Idempotency-Key until an answer" claims something the API does not do.**
- API-40.12 is marked "—" in the Idem column of ReqSec/03 (line 1543).
- The PUT in `backend/src/Modules/Provider/ItsNearby.Modules.Provider/BranchScheduleEndpoints.cs:59-66` has no `.RequireIdempotencyKey()`, unlike special hours (line 37). The header is ignored.
- So a send whose answer is lost is sent again as a fresh set. That covers a Dio `receiveTimeout` of 10 s (`mobile/lib/core/api_client.dart:18`), the app killed mid-send, and two triggers firing at once. Each repeat:
  - moves `expires_at` to the new `now()` plus the duration;
  - writes a REPLACED history row and another EVT-11;
  - takes one of the 30 writes an hour (S-6).
- Worse, under §4.1's own `setAt > queuedAt` rule, the retry after a lost success finds the phone's own write and tells the user "Your change wasn't sent: the status was updated on {time}". That is false.
- Required:
  - Mark API-40.12 PUT (and DELETE, if clears are queued) Idem with `RequireIdempotencyKey()`. The web's slice d is not built yet, so it can send a key at no cost.
  - Record the change for ST-086 and in 03.
  - The queue stores the exact JSON bytes it first sent, not a map rebuilt later. `Idempotency.cs` hashes the raw body, and a rebuilt body gets 409 `idempotency_key_reused`.
  - Retry semantics (CS-47, ARC-03/API-03).

**[MAJOR] §4.1 lines 75-79: the read-then-write check is wrong in more ways than "a gap of one request". Q5's answer is a precondition, not `If-Unmodified-Since`.**
1. **Clock skew.** `queuedAt` is the device clock; `setAt` is the database's `now()` (`LiveStatusService.UpsertAsync`).
   - A phone 10 minutes fast drops nothing that another device set in the 10 minutes after the tap: a newer decision gets overwritten.
   - A phone that is slow drops valid changes.
2. **Clears are invisible.** `ClearAsync` deletes the current row (`DELETE FROM provider.branch_live_status ... RETURNING *`), so API-40.7 then returns `liveStatus: null` and there is no `setAt` to compare. A queued "Available" then overrides the branch manager who just took the status down.
   - Lesson check ("find what deletes those rows"): today only the provider clear deletes rows. ST-053 §14 dropped the EXPIRED sweep that ARC-04.8 lists. If that sweep comes back, the rule loses its input for every expired status as well.
3. **Its own lost success**: see the finding above.
4. **The Today quick control has no `setAt`.** API-40.6b's `BranchListLiveStatusDto` is `{status, expiresAt, isCurrent}` (`BranchList.cs:14`), so a change queued from Today has no baseline at all.
5. **`If-Unmodified-Since` is the wrong tool.** It is an HTTP-date with whole-second precision against microsecond `set_at`, and it compares against the resource's Last-Modified, which the endpoint does not have.

Required (Q5):
- Add an optional precondition to API-40.12 PUT and DELETE: `If-Match: "<liveStatusTag>"`.
  - The tag is an opaque value the server derives from the current row's `set_at` (or a fixed `"none"` when there is no row).
  - It is returned in API-40.7's and API-40.6b's `liveStatus` and in API-40.12's answer.
  - The check runs under the branch `FOR NO KEY UPDATE` lock that `LockAsync` already takes, so it is atomic at no extra lock cost (CS-46/CS-47).
  - A mismatch is 412, which the queue turns into the "updated on {time}" message, reading the time from a fresh API-40.7.
- Keep the header optional, so an online tap stays last-writer-wins as architect F3 decided. Only the queue sends it, with the tag the screen showed when the user tapped.
- Idem replay runs before the handler (`IdempotencyFilter`), so a retry of a success replays its 200 instead of hitting 412. The two together are correct.
- Then drop the pre-read and `queuedAt` comparison altogether. `queuedAt` stays only for the discard rule.
- ABA (set and then cleared back to "none") passes the precondition. That is acceptable: the state is what the user saw.

**[MAJOR] §4.1: concurrency inside the phone is not specified.** Required (CS-45, CS-47, CS-48), modelled on `LocationNotifier._writes` and `LastResults._inTurn`:
- **Single flight.** At most one send in flight per branch. Every trigger (start, resume, a request succeeding, a user "Send now") joins the running send instead of starting another.
- **Compare-and-delete.** When an answer arrives, delete the entry only if its `idempotencyKey` still matches the stored one. Otherwise an older send's 200 deletes the newer tap that replaced it during the request (line 80).
- **Online taps.** A successful online set or clear of a branch deletes that branch's queued entry. Otherwise it is sent later over the newer value (a 412 with the precondition, a silent overwrite without it).
- **Store writes.** Every write goes through one serial chain, with the store read from `ref` before the first `await` (the LocationNotifier comment).
- **Race tests.** Gated tests for each case: a tap during a send, a sign-out during a send, two triggers at once.

**[MAJOR] Q4 / §1 and §3 m3: the claim-status slice is unreachable for the people it serves.**
- `hasProviderAccess` is true only for an active business role (`backend/src/Modules/Identity/ItsNearby.Modules.Identity/UserAccounts.cs:45`).
- OWNER is granted only when a claim is approved (`OwnerRoleGrant.cs:46`).
- So a claimant with a DRAFT, PENDING, NEEDS_INFO or REJECTED claim cannot open provider mode. SCR-MP-03 (m3), "upload more evidence" and "appeal within 30 days" are therefore reachable only by people who already own another business. SCR-MP-01's "pending claim → read-only draft" state is unreachable too.
- 02 UX-NAV-01 says the switch shows for "a provider role or a pending claim". 03 ARC-07.7 says "any provider role". That is a requirement conflict for the product owner.
- My answer to Q4:
  - (a) Follow 02. Add `hasOpenClaim` to MeDto, computed by Identity through a `Provider.Contracts` query (ARC-02.1; no read of the provider schema). `AppModeNotifier` then opens provider mode for `hasProviderAccess || hasOpenClaim`, and the API still decides every call (ID-03).
  - (b) Do not open provider mode for a user with neither. Put "List your business" in customer mode's Account menu. It opens the web onboarding (or SCR-MP-02, if Q1 brings it in). This keeps ARC-07.7's gate meaningful.
  - Note: MeDto is "as of the last sign-in or token refresh" (`app_mode.dart:7`). After a claim is submitted or approved, the app re-reads `/me` on resume or after the claim call, so the switch appears without signing in again.

**[MINOR] §4.1 lines 69-72: the discard rules for a change sent late.**
- The server starts the duration at send time, not at the tap (F4: no client time, correctly). A "Busy 1 h" tapped at 10:00 and sent at 10:55 lasts until 11:55, and the user is never told.
  - Required: after a queued send, show the server's `expiresAt` with "Sent now: Busy until 11:55".
  - Ask the product owner whether to discard when less than half the duration remains.
- "Until closing … once the day it was queued has ended" is unclear on two counts. It does not say which day (it should be IST, `Asia/Kolkata`, as `LiveStatusClosing` uses). And it is wrong for overnight hours (open 18:00–02:00: a 23:00 tap is discarded at midnight, still inside its period). It is also wrong across a split day: tapped in the 10–13 period, sent at 17:30 in the 17–21 period, it is accepted for a period the user did not choose.
  - Simplest correct rule: offline, offer only the fixed durations and disable "Until closing" with "Needs a connection".
  - Otherwise the queue stores the period end computed from the hours the screen read and discards at that time. That copies server logic into the client, so I'd avoid it.
- A config change of durations while an entry is queued answers 400. It is dropped with a message (fine), but say so.

**[MINOR] §4.1 line 81: the answer table is incomplete.** "Any 4xx other than 429 drops it" is wrong for:
- 409 `idempotency_in_progress` (once Idem): keep and retry;
- 403 `consent_required`: keep; the session goes to ConsentsMissing (`session.dart` `_withToken`), and the entry is sent after consents;
- 401: the session's refresh-then-forget path handles it, and the queue goes with the sign-out.

The queue also needs two bounds:
- `Retry-After` is always the window, 3600 s (`BranchScheduleEndpoints.LiveStatusWindow`, ST-053 §16). Clamp it to a named maximum (developer lesson "A wait or a size the server names is bounded on the client") and store it as `notBefore` so later triggers skip the entry.
- State the pace through an outage: there is no loop and no timer, at most one attempt per trigger, and one report, not one per attempt (lesson "For a loop that polls or retries"). Name the test.

**[MINOR] §4.1 line 67: "when a request succeeds again" has no mechanism.**
- There is no connectivity package (`mobile/pubspec.yaml`), and Dio has no app-wide success hook today.
- Specify the triggers: start, after `SessionNotifier.restore()` has finished and only for a `SignedInSession` whose `user.id` equals the entry's; `AppLifecycleListener.onResume` (the `branch_profile_screen.dart:43` pattern); a successful signed-in call reported by the session's `_send`; and a visible "Send now" next to "Pending".
- Do not add `connectivity_plus` for this.
- Never send while ConsentsMissing.

**[MINOR] §4.1 line 73 and §5: account binding is ambiguous, and partly impossible as worded.**
- "The key holds the user id; another account's queue is deleted unread" either needs a key per user (finding other users' keys means `readAll`, which decrypts every secure value, the refresh token included) or contradicts itself.
- Required:
  - One fixed key, e.g. `itsnearby.provider.liveStatusQueue`, holding `{v: 1, userId, entries: {branchId: {...}}}`.
  - Delete it inside `SessionNotifier._adoptLocked` when the account changes, before the new state is set. Delete it in `_forgetLocked` on sign-out. This is exactly where `lastResultsProvider.forgetAccountResults()` is called (session.dart), so an app killed in between cannot send under the next account.
  - At start, delete when the restored session is a guest or another user.
  - Before every send, capture the user id; after the answer, write to the queue or screen only if that account is still the app's (developer lesson "Data kept for a user is written only while that user's session is still the app's").

**[MINOR] §4.1 lines 83-84: "reported without its content" needs code to make it true.**
- `jsonDecode`'s `FormatException.toString()` includes the source text, so `reportError(error, …)` would leak the stored entries (branch and user ids).
- Report a fresh error naming only the type and schema version.
- `reportError` already exists (`mobile/lib/core/error_reporting.dart`; ST-088 hooks into it later), so "when it exists" is inaccurate.
- A `PlatformException` from a reset Keystore is an empty queue, not a crash (the `SecureSessionStore.readRefreshToken` pattern).

**[MINOR] §4.2 line 91: the expiry timer.**
- Its life: one `Timer` per screen state, cancelled in `dispose` and re-armed on every read and answer.
- Its duration is clamped to `MaxHours` (12 h). Never arm it from an unbounded server value (CS-40, CS-42).
- The `AppLifecycleListener` is disposed with the screen.
- Device and server clocks differ here too. Compute "now" with the server offset from the `Date` header, which `SessionNotifier._lifetimeOf` already reads, or accept a skew and say so.
- The queue's notifier is app-wide (keepAlive, not autoDispose), so a send is never cut off by a screen closing. Screens only watch it.

**[MINOR] §1 line 21: the existing client lacks the write call.**
- `SessionNotifier.sendSignedIn(method, path)` takes no body and no headers, and the session exposes no ETag.
- Slice m2 adds a signed-in write with data, headers (Idempotency-Key, If-Match), a `CancelToken` (sign-out discards in flight, §4.2), and the answer's headers, for the hours 412/ETag flow.
- The 401-replacement retry in `_withToken` is safe for writes: a 401 is refused before the handler runs.

**[MINOR] §4.1: clear offline is not specified.**
- m2 has "clear", but the entry shape is set-only. Either queue a clear (DELETE, with the same precondition) or disable it offline.
- A clear tapped while a set is queued, with a baseline of "none", just deletes the queued set.

**[NIT] §4.1 line 64: storage choice.** `flutter_secure_storage` is acceptable and consistent with the session and `LocationStore`. The data is not secret, but no other store is a dependency and the size is bounded (one entry per branch, PROV-04.2). Keep it, and state the bound.

## Answers to the questions

- **Q4:** see the MAJOR above. Follow 02 UX-NAV-01: a pending or open claim opens provider mode through a MeDto flag from `Provider.Contracts`. A user with neither role nor claim gets "List your business" in customer mode, opening the web (or SCR-MP-02 per Q1). The ARC-07.7 vs UX-NAV-01 conflict goes to the product owner and ST-086.
- **Q5:** a precondition. Use an optional `If-Match` with an opaque live-status tag, checked under the existing branch lock, sent only by the queue, together with making API-40.12 Idem. The read-then-write is not acceptable: it is wrong under clock skew, blind to clears and to its own lost success, and has no baseline from Today. Recorded for ST-086.
- **Q6:** live status only. SCR-MP-04 specifies only that. A special-hours add is checked against overlaps and the 60-row limit under the branch lock, and its delete depends on "today" (a started row ends yesterday; a past row is 409). A delayed send would surprise the user, and a failure would surface after they have left. Hours and special days say "Needs a connection".
- **Q7:** serve the choices from the API; don't hard-code them in two clients. Add a small `GET /v1/provider/live-status-options` returning `{durationsHours, defaultHours, maxHours, isUntilClosingOffered}` from `LiveStatusLimits`. It can be cached privately (not under the `no-store` group filter), read once per session, and used by both web slice d and Android. Note that `LiveStatusLimits` has no `DefaultHours` today, though ST-053 §13 Q7 put the 2 h default in config. Add it with a validation that it is in the list (developer lesson "A value marked PROVISIONAL lives in configuration"). Offline, the buttons come from the options read with the screen; an entry made invalid by a config change answers 400 and is dropped with a message.

## Follow-ups (non-blocking)

- §7 tests:
  - clock skew both ways (moot once Q5 is in, but test the discard rule's device clock);
  - a clear by another actor while queued;
  - a lost answer followed by a retry (Idem replay);
  - a newer tap during a send (compare-and-delete);
  - sign-out during a send;
  - two triggers at once;
  - a 409 in-progress answer;
  - a 403 `consent_required` answer;
  - a clamped `Retry-After`;
  - a corrupt store whose report has no content.
- ST-086 list: API-40.12 Idem, the live-status tag/If-Match, the tag in API-40.6b and 40.7, the options read, MeDto `hasOpenClaim`.
- Escalate: security-privacy for the MeDto claim flag and the queue's user binding; ux-localization for "Pending – will send when online", "Sent now: … until …", "Needs a connection" and the 412 message in EN + KN.
- No architect lesson applies against this design beyond the one named above (the clear and the dropped sweep delete the rows the setAt rule reads).

Files cited:
- D:\Reevanth\Workspace\itsNearby-6-st060s6\Docs\design\ST-054-android-provider-mode.md
- D:\Reevanth\Workspace\itsNearby-6-st060s6\backend\src\Modules\Provider\ItsNearby.Modules.Provider\BranchScheduleEndpoints.cs
- D:\Reevanth\Workspace\itsNearby-6-st060s6\backend\src\Modules\Provider\ItsNearby.Modules.Provider\LiveStatusService.cs
- D:\Reevanth\Workspace\itsNearby-6-st060s6\backend\src\Modules\Provider\ItsNearby.Modules.Provider\ProviderDashboardOptions.cs
- D:\Reevanth\Workspace\itsNearby-6-st060s6\backend\src\Modules\Provider\ItsNearby.Modules.Provider\BranchList.cs
- D:\Reevanth\Workspace\itsNearby-6-st060s6\backend\src\Modules\Provider\ItsNearby.Modules.Provider\BranchSchedules.cs
- D:\Reevanth\Workspace\itsNearby-6-st060s6\backend\src\BuildingBlocks\ItsNearby.Infrastructure\Idempotency.cs
- D:\Reevanth\Workspace\itsNearby-6-st060s6\backend\src\Modules\Identity\ItsNearby.Modules.Identity\UserAccounts.cs
- D:\Reevanth\Workspace\itsNearby-6-st060s6\backend\src\Modules\Identity\ItsNearby.Modules.Identity\OwnerRoleGrant.cs
- D:\Reevanth\Workspace\itsNearby-6-st060s6\mobile\lib\core\session.dart
- D:\Reevanth\Workspace\itsNearby-6-st060s6\mobile\lib\core\api_client.dart
- D:\Reevanth\Workspace\itsNearby-6-st060s6\mobile\lib\core\app_mode.dart
- D:\Reevanth\Workspace\itsNearby-6-st060s6\mobile\lib\core\location\location_store.dart
- D:\Reevanth\Workspace\itsNearby-6-st060s6\mobile\lib\core\error_reporting.dart

## m3b design review: evidence and the reply (§9.8, 2026-12-21)

**Verdict: APPROVE WITH CHANGES.**

The chain follows the web's (S-31, S-34 to S-36, S-51), with the right separations: a PUT client without the
session's interceptors, an origin check with a release guard, one key per picked file, and polls capped at 2
minutes. The new plugins are the Flutter team's and need no storage or media permission. What I traced:
- **Resources:** 1 Dio per chain, 1 `CancelToken`, 1 cancellable wait, 1 cache copy per pick, up to two 10 MB byte
  buffers (read, then stripped). No lock, no transaction, nothing shared across processes; the server decides the
  five-file limit and the state.
- **Plugins, read in their sources:** `file_selector_android` and `image_picker_android` copy a pick to
  `{cacheDir}/{uuid}/{name}`. `image_picker`'s camera writes `{cacheDir}/{uuid}{n}.jpg`, and records its path in its
  own SharedPreferences for lost-data recovery. Android's photo picker redacts a gallery image's location.

**Findings**
- **[MAJOR] §9.8 "local copies": the sign-out clean-up isn't specified.** Both plugins write into the app's whole
  cache directory, so "empty the plugins' cache folders" would delete other users of the cache or miss files.
  → On each ending, delete the returned file and, for a `{uuid}/` copy, its directory. At sign-out, an account
  switch and app start (a killed process leaves a copy while still signed in), delete only the cache entries the
  plugins name: a directory named by a UUID, and a file whose name starts with a UUID and ends `.jpg`, `.jpeg` or
  `.png`. A test uses a cache with one of each and an unrelated file, which survives. (S-9, CS-41)
- **[MAJOR] §9.8 step 2: zeroing the GPS IFD's entries leaves the coordinates.** Latitude and longitude are three
  RATIONALs each (24 bytes), stored outside the IFD at the offset the entry holds. Zeroing only the entries and the
  count leaves those bytes for any reader that scans for them. → For each GPS entry whose value is longer than 4
  bytes, zero the `count × size` bytes at its offset (bounds-checked; out of range = unwalkable = refused); then
  zero the entries and set the count to 0. The test's fixture has a known latitude, and asserts its rational bytes
  appear nowhere in the output. (DEC-060 item 5)
- **[MINOR] §9.8 step 2: "XMP segments are dropped" needs its rule.** → Drop every APP1 that isn't `Exif\0\0`
  (standard and extended XMP). Refuse a file with two Exif APP1 segments rather than pick one. (DEC-060 item 5)
- **[MINOR] §9.8 step 2: the storefront photo's geotag holds only for the camera.** A gallery pick through
  Android's photo picker arrives without location, so "keeps its geotag" is true only for a camera capture, and only
  when the camera app writes GPS. → Say so. Offer the camera first for a storefront photo, and never pass
  `imageQuality`, `maxWidth` or `maxHeight` (they re-encode). The geotag band is optional on the server (S-8), so
  nothing breaks. (PROV-02.2)
- **[MINOR] §9.8 step 1: what is sent must come from the bytes sent.** The strip changes the size. → The
  `mimeType` (from the signature), `sizeBytes` and SHA-256 are all taken from the stripped bytes; a retry with the
  same key then sends the same body, since the strip is deterministic. (S-51)
- **[MINOR] §9.8 "the chain's state": a screen left mid-chain loses the file's key.** Picking it again asks for a
  new ticket, spending one more of the day's uploads. → Accept and state it (the web does the same when its page
  closes).
- **[NIT] §9.8: PUT details.** → `followRedirects: false`, `validateStatus` that accepts every status (the chain
  reads it), `maxRedirects: 0`, and `close(force: true)` on a cancel.

**Follow-ups (non-blocking)**
- A PDF from a scanner app can hold JPEGs with GPS. DEC-060 item 5 covers a DOCUMENT *photo*; whether a PDF's
  embedded images are cleaned is for security-privacy and the product owner.
- A gallery pick in HEIC is refused with "Only PDF, JPG or PNG files." Converting it would mean a re-encode; leave
  it for UX to word if it comes up on devices.
- Polling while the API is unreachable keeps going to the 2-minute cap, then shows "Still checking" and Refresh: a
  bounded loop (architect lesson on polls).
