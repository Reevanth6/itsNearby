# ST-043 Android branch profile, Call and Directions, Share

Status: REVIEWED 2026-12-15: architect §9 and ux-localization §10 APPROVE WITH CHANGES; security `Docs/security/reviews/ST-043.md` APPROVE WITH CHANGES. Branch `st-043-android-profile`.

Sources: SCR-MC-07, SCR-MC-05 (result cards), SCR-MC-18 (sign-in), ADR-12 (contacts behind sign-in), ADR-13 and
ADR-13.3 (no map; the Directions deep link is the only Google touchpoint), ID-01.1, ID-02.0, ENG-04.1, API-21.0,
API-21.1, API-21.6, LOC-05, DEC-006, DEC-033, DEC-034, DEC-044 (owner: `share_plus`), ST-042 design §4 (the web's
Call and Directions), developer notes ST-014 (consent gap, clock skew).

## 1. Scope

1. **Fix the two Android sign-in gaps first** (DEC-033 moved them here; developer notes ST-014):
   - a. **Consent gap:** a stored session whose account lacks the ID-02.0 consents comes back at start, and
     `ensureSignedIn` treats it as signed in. The contact calls would then fail with 403 `consent_required`.
   - b. **Clock skew:** `_isFresh` compares the API's `accessExpiresAt` with the phone's clock.
2. **Branch profile screen** (SCR-MC-07) from `GET /v1/branches/{id}` (API-21.1):
   - header: name, business name, categories, the verified badge, and the operational status;
   - live status, with an expired one shown as not recently confirmed (PROV-06.1);
   - hours: today, the week, holidays and emergency hours;
   - location block: a storefront's address and locality; a service area's "Serves: {localities}" only; a hybrid's
     two blocks (PROV-04);
   - the unmanaged banner (V2-LIF-03.1);
   - the "This listing is no longer available" state, and the closed states (DEC-034).
3. **Call, WhatsApp and Directions** on the profile and on first-party result cards (DEC-033, ID-01.1):
   - a guest sees "Sign in to call" (no number);
   - a tap opens SCR-MC-18, and after sign-in the dialer or maps app opens (return to action);
   - each signed-in tap sends `POST /v1/events/contact-click` (API-21.6).
4. **Result cards open the profile.**
5. **Share** (SCR-MC-07, DEC-044): Android's share sheet with the profile's web URL and "name · category ·
   locality". A service area's share text carries no address.

Out of scope:
- offers and the catalog section (ST-060); reviews and ratings (ST-070); photos (ST-051);
- Save and Report (their stories);
- opening the app from a web link (App Links need the site's domain, ST-084);
- **offline profiles** (OD-13's last 20): the owner chose a later story (2026-12-15), proposed in the backlog for
  approval;
- iOS (R1).

## 2. The sign-in fixes

### 2.1 Consent gap (ID-02.0, DEC-006)
- `restore()`, after a successful refresh, reads `GET /v1/me/consents`. When `missing` holds any required consent,
  the session becomes `ConsentsMissingSession(user)` instead of `SignedInSession`. It is a new sealed state, so
  every `switch` over `Session` has to handle it, and the compiler finds them.
- `ensureSignedIn` opens the sign-in screen at its consent step for that state (the code step is skipped: the
  session exists). After the consents are recorded, the state becomes `SignedInSession` and the action goes on.
- The same check runs after `verifyCode` (it already leads to the consent step) and at each start.
- When the consents read fails (offline, 5xx), the state stays `SignedInSession` and the next start checks again.
  A 403 `consent_required` from a contact call then sets `ConsentsMissingSession`, so the next tap asks.
- Leaving the consent step signs out, as today's half-finished sign-in does (ST-014). The product owner's open item
  on web and Android alignment stays open.

### 2.2 Clock skew
- `_Access` keeps a **local deadline**: the time the answer arrived (`clockProvider`) plus the token's lifetime,
  which is `accessExpiresAt` minus the answer's `Date` header (API-10.3 and API-10.4 send no lifetime field;
  ASP.NET Core writes `Date` on every answer). Without a readable `Date`, or with a lifetime that isn't positive,
  it falls back to today's comparison with the phone's clock. No API change.
- `_isFresh` compares that local deadline with the phone's clock, so a phone clock that is fast or slow no longer
  matters; only the time since the answer does.
- **On a 401 from a signed-in call**: refresh once (under the lock, sharing an in-flight refresh) and retry the
  call once. A second 401 forgets the session, as a refused refresh does. This also covers a session revoked
  elsewhere.

## 3. Profile screen

- **Route:** `BranchProfileScreen(branchId)`, pushed from a result card (and later from deep links). It reads with
  the session's token when signed in, and without one as a guest. The API decides `contactAccess` (API-21.0), and
  the app shows what it gets. No second read for contacts: unlike the web (S-4), the app has no shared server
  cache.
- **Provider:** `branchProfileProvider(branchId)`, an autoDispose `FutureProvider.family`. The read restarts when
  the session changes (sign-in or sign-out), so after sign-in the contacts arrive.
- **Answer model:** `PublicBranch` in `lib/core/profile/public_branch.dart`. It reads only the fields the screen
  uses, with an allowlist that mirrors the web's `PublicBranch`. An odd field is an `ApiProblem`, as in
  `search_page.dart` (CS-17).
- **States:**
  - loading: a skeleton;
  - 404 → "This listing is no longer available" with Back;
  - an unavailable API → the error with Retry (the results screen's pattern);
  - PERMANENTLY_CLOSED → banner; Call, WhatsApp and Directions hidden;
  - TEMPORARILY_CLOSED → banner; Call stays (DEC-034).
- **Open now:** taken from the API's `hours` (`isOpenNow` and `nextChange`), never computed on the phone. A screen
  left open past `nextChange` reads again when it comes back to the foreground (the web's
  `profile-state` rule, without a timer).
- **Location block (LOC-05):**
  - storefront: `addressText` and the locality;
  - service area: `serviceArea.summary` and locality names, no point, no distance;
  - hybrid: both blocks.

  No distance on the profile: the API sends none.

## 4. Contact actions (profile and cards)

| Who | Call | WhatsApp | Directions |
|---|---|---|---|
| Guest (`SIGN_IN_REQUIRED`) | "Sign in to call" → SCR-MC-18 → dialer | hidden | "Sign in for directions" → SCR-MC-18 → maps (not for a service area) |
| Signed in (`AVAILABLE`) | primary PHONE (E.164 only) → `tel:` | a WHATSAPP contact → `https://wa.me/{digits}` | storefront or hybrid with `directionsAvailable` and a point |
| Permanently closed | hidden | hidden | hidden |

- **Links are built only from well-formed values**, as on the web (security review ST-042 S-3). A phone must match
  E.164 `+91` and 10 digits, or it is not offered.
- **Directions:** `geo:{lat},{lon}?q={lat},{lon}` lets the user's own maps app open (ADR-13.3). When no app takes
  `geo:`, the fallback is `https://www.google.com/maps/dir/?api=1&destination={lat},{lon}` in the browser, the
  web's link. No key, no SDK, no embed.
  - Question for the architect: is `geo:` with an https fallback right? A plain https link always opens Google Maps
    or the browser, while `geo:` offers the user's chosen app.
- **Return to action:** a guest's tap calls `ensureSignedIn`. When it returns true, the screen reads the branch
  again (now with contacts) and then opens the dialer or maps for the action tapped. If the branch now has no
  phone or no point, nothing opens, and a snackbar says why.
- **Cards:** a first-party card shows Call and Directions from its own fields (`contactAccess`, `primaryPhone`,
  `directionsAvailable`). The card's Directions opens the profile, where the point is read (the web's rule; the
  card carries no point). A potential seller and a closed business show none (03 §4.7, DEC-034).
  - As built (slice 3): UX review §10 says a card's buttons don't open the profile, so a card's Directions reads
    the profile's point in the background (the same runner as a guest's return to action) and opens maps.
- **Click events (API-21.6):** `{branchId, kind: CALL|WHATSAPP|DIRECTIONS, anonSessionId, resultKind?,
  rankPosition?}`. They are sent only when signed in, with the token held now (no refresh first), fire and forget.
  The launch never waits for them. `anonSessionId` is a random v4 uuid kept in memory for the app's process (the
  web's per-tab id).
- **Analytics** (`call_clicked` and the like, SCR-MC-07): these are the contact-click events; `branch_viewed`,
  `share_clicked` and `claim_link_clicked` wait for the analytics pipeline (API-21.7), as on the web.
- **ENG-04.1:** nothing asks about the call afterwards.
- **Manifest:** `<queries>` gets `tel`, `geo` and `https` view intents (Android 11 package visibility), so the
  launcher can tell whether an app handles them.

## 5. Share (DEC-044)

- `share_plus` (owner approved 2026-12-15).
- URL: `{SITE_URL}/{locale}/b/{slug}-{id}`, the web's canonical profile URL (ST-042). `SITE_URL` is a
  `--dart-define` like `API_BASE_URL`. **When it isn't set, Share is hidden.** No domain is invented: production
  sets it at ST-084, and the developer notes and launch readiness say so.
- Text: `{name} · {primary category} · {locality}` plus the URL. A service area uses its first locality name and
  never an address. The text holds no phone (ADR-12: the receiver may not be signed in).
- The locale in the URL is the app's language.
- As built (slice 4): the app's existing `WEB_BASE_URL` serves as `SITE_URL` (it is already the web site, where the
  legal pages open, and a release build already requires it to be https). Share shows only when it is an https
  origin; a development build's `http://10.0.2.2:3000` hides it. The API sends no storefront locality, so a
  storefront's text is `{name} · {category}`; a service area or hybrid adds its first served locality.

## 6. Copy (EN + draft KN; DEC-031 keeps Kannada as is, new keys still get a draft)

The keys follow the web's ST-042 copy where one exists: `profile.*`, `hours.*`, `contact.*`, `share.*`. The
ux-localization review lists them.

## 7. Tests

- **Unit:**
  - the `PublicBranch` reader (allowlist, odd fields);
  - contact links (E.164, wa.me, geo and its fallback, service area without Directions);
  - share text (service area without address, no phone);
  - the local token deadline with a fast and a slow clock;
  - the 401 retry once.
- **Widget:**
  - each profile state;
  - guest → sign in → dialer opens;
  - closed banners;
  - a card's buttons by `contactAccess`;
  - Share hidden without `SITE_URL`;
  - consent step reopened for a session missing consents.
- **Integration (emulator job, no API):** the profile from a faked answer, Call launching `tel:`.
- **Coverage:** 100 % on new and changed mobile code (the project gate).
- **Guard breaks:** each guard is broken once and seen to fail, and the commit messages name the breaks.

## 8. Questions for the reviewers

1. Architect: the local deadline from the `Date` header (§2.2), the 401 retry under the lock, `geo:` with an https fallback (§4), and the
   new session state (§2.1).
2. Security-privacy: the share text (§5), the click id kept in memory, the links built from values (§4), and a 401
   retry that can't replay a refresh token.
3. ux-localization: the copy keys, the guest's "Sign in to call" on cards, the snackbar when the return to action
   finds nothing to open, and the 48 dp action bar.

## 9. Architect review (2026-12-15)

Verdict: **APPROVE WITH CHANGES**

Summary: the design stays inside ADR-12 and ADR-13. Directions is a deep link to the user's own maps app; there
is no SDK, no key and no embed. Contacts come only from the API's answer for the caller. Share carries no phone
and no service-area address. The sealed `ConsentsMissingSession` state is the right shape: the compiler finds
every `switch` over `Session`, and a user missing consents is a guest to the API anyway. Basing token freshness on
the time since the answer, using the `Date` header, fixes the skew without an API change.

Traced: `SessionNotifier`'s one lock (`_exclusively`, a future chain released on every path by the
`then(onError)` tail), its shared in-flight refresh, the secure-store writes under it, and the new places that
change `state` from outside the lock. There are no disposables beyond the profile's Dio request, and there is no
server change, so the API replicas and the worker are unaffected. The findings are about what changes the state
after the session moved on, and a refresh storm on 401s.

Findings (most severe first):
- **[MAJOR] §2.2 401 retry: one rotation per stale token, not per failed call (CS-44, CS-48, DB-01.2).** Several
  calls can get a 401 on the same token. If each one calls `refresh()` after the first refresh has finished, the
  refresh token rotates once per call. That isn't a replay, since each reads the newly stored token, but it is a
  burst of rotations and a race with sign-out.
  - Required: the retry passes the token that got the 401. Under the lock, if `_access?.token` already differs
    from it, use the current token without refreshing; otherwise refresh.
  - Retry only `readSignedIn` and `sendSignedIn`, never the auth calls. A 401 means the API refused the call before
    its handler, so retrying a POST (the contact click) can't count it twice.
  - Test with two calls that both get a 401 on one token, and expect exactly one refresh.
- **[MAJOR] §2.1 State set from outside the lock after the session moved on (CS-43)** *(repeat of lesson: Data
  kept for a user is written only while that user's session is still the app's)*. The consents read in
  `restore()`, and a 403 `consent_required` from a contact call, can both finish after a sign-out or another user's
  sign-in. Setting `ConsentsMissingSession` then would bring back a session that is gone.
  - Required: set it only inside `_exclusively`, and only when `state` is still a signed-in state for the same user
    id.
  - `_adoptLocked`'s check for a different user (which forgets the last user's results) must also match
    `ConsentsMissingSession`. Give both states one `signedInUser` getter.
  - Test both late answers.
- **[MAJOR] §2.1 Every way out of the consent step (lesson: A mode that changes later requests ends on every way
  out).** The design says leaving the consent step signs out. For a restored `ConsentsMissingSession`, Back, the
  system back gesture and a failed consents write must each end in a defined state (signed out, as today's
  half-finished sign-in).
  - Required: a widget test for each.
  - The action that waited must not run: `ensureSignedIn` returns false.
- **[MINOR] §2.2 Bound the lifetime the client derives (lesson: A wait or a size the server names is bounded on the
  client).** `accessExpiresAt` minus `Date` comes from the server. A wrong `Date` (a proxy, a cached answer) could
  give a lifetime of days, and the app would hold a token the API refuses (the 401 retry then saves it).
  - Required: a lifetime that isn't positive, or that is over 1 hour (the API issues 15-minute tokens, 05 §2),
    falls back to the phone-clock comparison.
  - Take the arrival time when the answer arrives, before the Keystore write.
- **[MINOR] §3 The profile read is cancelled when its screen goes (CS-41).** The family provider's
  `ref.onDispose` cancels the Dio request (`CancelToken`), so a quick Back doesn't leave a signed-in read running.
- **[MINOR] §4 Return to action reads the new value, and only while mounted.** After `ensureSignedIn`, await the
  provider's next value (`ref.read(branchProfileProvider(id).future)` after it restarted), not the guest copy
  already shown. Check `mounted` before launching. Test a Back during the read: nothing launches.
- **[MINOR] §4 Fire and forget still catches.** The click post is `unawaited`, with its failure caught and dropped
  (not reported: a lost click is accepted, design §4). Otherwise an offline tap ends up in the zone's error handler
  and `reportError`.
- **[MINOR] §5 `SITE_URL` is checked once.** Read it at start as an https origin (no path, no query). Anything else
  hides Share, as an absent value does. A test covers each.
- **[MINOR] CS-10 `session.dart` (369 lines) passes 400 with this.** The developer notes already plan it: move the
  sign-in and consent calls (`startChallenge`, `resendChallenge`, `verifyCode`, `recordRequiredConsents` and the
  new consents read) to their own file, leaving the session and its tokens.

Answers to §8 q1:
- **Local deadline:** yes, from `Date`, with the bound above.
- **401 retry under the lock:** yes, keyed on the failed token as above. The lock's release is already safe on
  every path.
- **`geo:` with an https fallback:** yes. `geo:{lat},{lon}?q={lat},{lon}` lets the user choose their maps app,
  which is the deep link ADR-13.3 allows. Launch it with `LaunchMode.externalApplication`; on `false` or a
  `PlatformException`, open the https link. A label after the point (`(name)`, URI-encoded) is optional; leave it
  out unless ux-localization wants it.
- **New session state:** a sealed state, approved, with the shared user getter above.

Follow-ups (non-blocking):
- Run the CI check that the Android release asks only for the allowed permissions (D029) after adding
  `share_plus`, and note its licence (BSD-3) and the packages it brings in the PR.
- When `branch_viewed` and `share_clicked` arrive (API-21.7), send them from the same place as the click events.

## 10. ux-localization review (2026-12-15)

Verdict: **APPROVE WITH CHANGES** (copy and screen). No trust or privacy mislabel: guests never see a number,
service areas show only what they serve, and closed states are said in words.

**Copy.** The ARB keys are flat camelCase with an area prefix. The English and the draft Kannada are the web's
ST-042 text wherever it exists (`web/src/lib/copy-profile.ts`, `web/src/lib/i18n.ts`), so the two clients say the
same thing. DEC-031 keeps Kannada as it is; the new keys still get a draft for the native-speaker pass (ST-106).

| ARB key | English | Source |
|---|---|---|
| `contactCall`, `contactWhatsApp`, `contactDirections` | Call · WhatsApp · Directions | web `common.action.*` |
| `contactSignInToCall`, `contactSignInForDirections` | Sign in to call · Sign in for directions | web `profile.signIn*` |
| `profileNoPhone` | This business hasn't shared a phone number | web |
| `profileNoDirections` | Directions aren't available for this business | **new** |
| `profileServes`, `profileAlsoServes`, `profileApproxRadius` | Serves: {localities} · Also serves: {localities} · Up to about {km} km away | web |
| `profilePermanentlyClosed`, `profilePermanentlyClosedBody`, `profileTemporarilyClosed` | as the web | web |
| `profileUnmanagedNotice`, `profileClaim` | as the web | web |
| `profileNotAvailableTitle`, `profileBack` | This listing is no longer available · Back | web; "Back" **new** (the app goes back, not to search) |
| `profileUnavailable` | We couldn't load this business. Try again shortly. | web; with the existing `tryAgain` |
| `hoursTitle`, `hoursSpecial`, `hoursOpenNow`, `hoursClosedNow`, `hoursClosesAt`, `hoursOpensAt`, `hoursOpensToday`, `hoursClosedDay`, `hoursNotProvided`, `hoursAllDay`, `hoursEmergencyOnly` | as the web | web |
| `liveAvailable`, `liveBusy`, `liveUnavailable`, `liveUpdated` | as the web | web |
| `trustNotRecentlyConfirmed` | Not recently confirmed | web `trust.*` (PROV-06.1) |
| `profileShare` | Share | **new** (Kannada draft: ಹಂಚಿಕೊಳ್ಳಿ) |
| `consentAgainTitle`, `consentAgainIntro` | Finish signing in · Accept the terms to use calls and directions. | **new** |

Findings:
- **[MAJOR] Action bar at 200 % text and in Kannada (NFR-11).** Three buttons with "Sign in to call" don't fit one
  row at 200 %.
  - The sticky bar wraps rather than clipping: a `Wrap`, or a column at large scale.
  - Each button is at least 48 dp high.
  - The bar stays inside the safe area above the system navigation.
  - Widget test at `textScaler` 2.0 with the Kannada copy: no overflow.
- **[MAJOR] Phone read digit-grouped (SCR-MC-07 a11y).** The shown number is grouped `+91 98450 12345`, and its
  semantics label reads the groups. The `tel:` link uses the bare E.164.
- **[MINOR] Cards.** "Sign in to call" is the card's text button; Directions is an icon button with the label
  "Sign in for directions" (guest) or "Directions" (signed in), both 48 dp. A card's buttons don't open the profile
  (their own tap targets, not the card's).
- **[MINOR] Return to action finds nothing (§4).** The snackbar says `profileNoPhone` or `profileNoDirections` and
  stays 4 s. Nothing opens.
- **[MINOR] Share** sits in the app bar as an icon button labelled "Share", hidden as the design says.
  - The share text is two lines: `{name} · {category} · {locality}`, then the URL.
  - The category and locality are in the app's language. The name is the business's name in that language when it
    has one.
  - With no locality (a storefront the gazetteer couldn't place), the part is left out with its separator.
- **[MINOR] Live status** shows "Not recently confirmed" (no colour alone) once `isCurrent` is false or `expiresAt`
  has passed (PROV-06.1). Unmanaged: no live status at all (V2-LIF-03.1).
- **[MINOR] Reopened consent step.**
  - It shows `consentAgainTitle`, `consentAgainIntro` and the same three boxes as sign-in, unticked (S-3).
  - Back means "not now": the action doesn't run, and the user is signed out as the design says.
  - The snackbar on the screen they came back to says nothing new; they see the guest buttons again.
- **[MINOR] Hours** use `Asia/Kolkata` and the app's locale for day names (intl `EEEE` in `kn`), with Western
  numerals (OD-13).

Answers to §8 q3:
- **Copy keys:** the table above.
- **"Sign in to call" on cards:** yes, as the text button.
- **The snackbar:** yes, as above.
- **The 48 dp action bar:** the MAJOR above.

Analytics: nothing new beyond the click events; `branch_viewed` and `share_clicked` wait for API-21.7 (design §4).
