# ST-054 UX and localization review of the design (2026-12-20)

I reviewed `Docs/design/ST-054-android-provider-mode.md` on branch `st-054-android-provider-mode` in `D:\Reevanth\Workspace\itsNearby-6-st060s6`. I only read files while reviewing; this saved copy is the one file written.

**Sources checked:**
- `ReqSec/02`: §1.4, §2/§2.1, §3, §6 SCR-MP-01..04, §9.1, §11
- ST-053 §12, §14 and the §20 copy as built (`origin/main:web/src/lib/copy-provider.ts`)
- `mobile/lib/l10n/app_{en,kn}.arb` and `l10n.yaml`
- `mobile/lib/features/customer/profile/{hours_text,profile_view,profile_hours_section}.dart`
- Backend: `Claims.cs` (SM-02 moves, `ClaimDto`), `VerificationDecisions.cs` (reason codes), `BranchSchedules.cs` (`BranchLiveStatusDto`), `UserAccounts.cs` and `BusinessRoles.cs` (`hasProviderAccess`)
- `Skill/developer/references/web-and-mobile.md`

The role's lessons file has no entries yet.

**A note before the Kannada copy:** the owner's memory note of 2026-12-13 says to skip Kannada work for now (Kannada may be removed later), but existing Kannada stays until then. I've written Kannada drafts because you asked for them; they are all drafts under DEC-031. My advice is that Kannada should not hold up merging (see N7).

## Verdict: APPROVE WITH CHANGES

The R0 scope, the slicing, the single-entry live-status queue, "the API decides", one message for 403 and 404, and reusing the web's wording are all right. Two BLOCKERs must be settled before slice m1 or m3 is coded:
- **B1:** the claim screen can't be reached by the people who need it.
- **B2:** a queued status change could say something untrue about what customers see.

The MAJORs below should be folded into the design before m1 and m2.

## Findings

### BLOCKER

**B1. SCR-MP-03 and the "pending claim" state of SCR-MP-01 can't be reached (Q4 is wider than the design says).**
- `/me` sets `hasProviderAccess` only for OWNER, BRANCH_MANAGER and CATALOG_EDITOR (`UserAccounts.cs:45`, `BusinessRoles.All`).
- The people SCR-MP-03 exists for have none of those roles: anyone claiming an existing listing, and the creator of a draft business (`DRAFT_CREATOR` is a provider-side pseudo-role, not an Identity role).
- So "Upload more evidence (NeedsInfo)", "Appeal (Rejected)" and the 02 banner "Changes stay private until verification is approved" would be built for users the mode switch never lets in.
- **Fix (UX view of Q4, for the product owner and architect):** provider mode opens for anyone with a business role, a draft business they created, or an open or recently decided claim. That means a server field, either a wider `hasProviderAccess` or a new `hasProviderWork`; the phone must not work it out from several reads. Every other signed-in user gets an account-menu row (SCR-MC-15) "List or claim your business". In R0 that row opens the web onboarding, unless Q1 brings the wizard in.
- Don't show the mode switch on the customer home for every user; it is clutter for customers.
- Decide this before m1. The no-business and pending-claim states, and the whole of m3, depend on it.

**B2. A queued live-status change must never look current, and must say honestly when it will end (INV-06, UX-INV-08, PROV-06.1).** §4.1 gives the pending label but not how the screen looks. Two problems:
1. A pressed "Busy" button while nothing has been sent would show the provider a status customers don't see.
2. API-40.12 starts the duration when the server receives it. A "2 hours" tap at 3:00 PM that is sent at 4:30 PM lasts until 6:30 PM. A label computed at the tap ("until 5:00 PM") is then false.

Fix:
- **The "current" line keeps showing the server's state.** Either "Available until 4:00 PM" or the not-recently-confirmed treatment, plus "Customers see:".
- **The pending change is a separate row under it:**
  - icon: cloud-upload
  - text: `mpStatusPendingLine`, "Busy – 2 hours from when it's sent. Pending – will send when online"
  - for "Until closing": "Busy – until closing. Pending – will send when online"
  - it carries no end time, because none can be known yet
- **The tapped button is not selected.** It carries a small "Waiting to send" badge (`Semantics(selected: false)`, label "Busy, waiting to send").
- **On a late send, the result line gives the server's end time:** "Sent when you came back online: Busy until 6:30 PM" (`mpStatusSentLate`).
- **In the Today offline banner:** "1 change waiting to send".

### MAJOR

**M1. The verification card's states mix two state machines.** §3 lists "Draft, Pending, Approved, Rejected, Needs info" (02's list). The web as built (`wp.overview.verification.*`) reads the business's verification dimension (SM-03: UNVERIFIED, PENDING, VERIFIED, REJECTED, REVOKED). "Needs info" is a claim state (SM-02 INFO_REQUESTED).
- **Fix:** use the web's keys for the business dimension, and override with the caller's open claim. INFO_REQUESTED shows "We need more information" with the reviewer's `infoRequested` note and "Reply" (→ SCR-MP-03). REJECTED with `appealable` shows "Appeal". DRAFT with no submitted claim shows "Not submitted for verification yet" and "Finish on web" (or the wizard, if Q1).
- Say "Verified", never "Approved", on the card. Per the glossary, the badge means ownership is verified.
- SUSPENDED shows `wp.profile.state.suspended` and makes the screen read-only.

**M2. Every live-status control and every result must name the branch.** A branch manager or owner with several branches taps the quick control on Today. The wrong branch is easy to hit and hard to notice.
- The panel heading is `mpStatusForBranch` "Status for {branch}".
- The result and pending lines include the branch name.
- TalkBack: "Busy. Set for 2 hours at {branch}, until 6:30 PM."
- With exactly one branch, the name still shows, as the heading.

**M3. The time in "Until closing ({time})" has no server source on the phone.** `BranchLiveStatusDto` has `status`, `setAt`, `expiresAt` and `isCurrent`, but API-40.7's read carries no open-now or next close. ST-043's rule is that open-now is never worked out on the phone. DEC-054 caps "until closing" at 12 h and answers 422 when the branch is closed.
- **Fix, for the architect (with Q7):** add `openNow` and `closesAt` (capped) to the provider read, or read them from the existing `public-preview` (`ProfileBuilder` already gives `openNow` and `nextChange`).
- Show "Until closing" only when `openNow` is true. When it is false, hide the option and show the line `mpStatusClosedNow`.
- Overnight closes are labelled "until 2:00 AM (tomorrow)" (`wp.status.tomorrow`).
- If the 422 still comes back (the branch closed between the read and the tap), show the same line and keep the other durations.

**M4. SCR-MP-03 needs dates the claim read doesn't give.**
- `ClaimDto` has `appealable` but no appeal deadline, no reply-by date for INFO_REQUESTED (the 14-day expiry), and no "final" marker for a rejection after an appeal.
- Don't compute these on the phone from hard-coded 30 or 14 days. Both are config (`AppealWindowDays`, `InfoRequestDays`) and both are PROVISIONAL.
- **Fix, for the architect:** add `respondBy`, `appealUntil` and `decisionFinal` to API-40.21. Until then, show no date ("You can appeal this decision"), never a guessed one.

**M5. Discarded queued changes must be told, not dropped silently.** §4.1 tells the user only about the `setAt`-later case. The other discards need copy too:
- **Expired in the queue** (found at start or on reconnect): "Your Busy status for {branch} wasn't sent – it would already have ended." (`mpStatusDiscardExpired`)
- **4xx on send:** the mapped problem message plus "wasn't sent" (`mpStatusDiscardRefused`).
- **404/403:** `mpCommonNoAccess`, and the queued change is gone.
- **Sign-out with a pending change:** sign-out asks "1 status change hasn't been sent. Sign out anyway? It will be discarded." (`mpStatusSignOutPending`), with "Stay signed in" (safe, initial focus) and "Sign out".

Show each notice once, as a dismissible banner on Today and SCR-MP-04, not only a SnackBar. Account-change discards need no notice: the change belonged to another account, and nothing about it is shown.

**M6. The phone's hours editor needs its own spec.** The web's SCR-WP-07 spec doesn't carry over to Material widgets as written. The full spec is under SCR-MP-04 below. The key points:
- One "Closed / Set times / Open 24 hours" choice per day.
- `showTimePicker`, which cannot pick 24:00. Offer "Midnight" as a close choice and save it as `24:00`.
- An overnight range is inferred when the close is before the open, and echoed with "next day".
- At most 3 ranges a day.
- A summary of errors that takes focus and scrolls to them.

The customer `_intervalText` in `hours_text.dart` has no "next day" marker, so the provider editor must not reuse it as is. Add an `overnight` variant. Whether the customer profile should show "next day" too is a separate small question for ST-043.

### MINOR

- **N1. TalkBack wording.** Say "Available until 6:30 PM" (the `wp.status.until` pattern) rather than §6's "Available, expires at 6:30 pm". "Until" is the word the provider chose.
- **N2. Kannada AM/PM.** `DateFormat.jm('kn')` gives ಪೂರ್ವಾಹ್ನ/ಅಪರಾಹ್ನ, while UX-I18N-07 says ಬೆಳಿಗ್ಗೆ/ಸಂಜೆ. Keep whatever the web's `Intl` gives so the two match, and leave it for the fluent reader (ST-106). No Kannada work now.
- **N3. Expiry timer and the phone's clock.** The timer to `expiresAt` should use the offset from the server's `Date` header on the last response. A phone with the wrong time would otherwise flip early or late. The flip changes the widget's semantics label but is not announced; announcing it would interrupt.
- **N4. Reason code `SUSPECTED_FRAUD` shown to the claimant.** Don't word it as an accusation: "We couldn't confirm that you run this business." The reviewer's note carries the detail. Check with security-privacy.
- **N5. Special days on the phone in R0:** no "Also add to other branches". The web has it. Say so in the design so nobody builds a partial version.
- **N6. Results must not live only in a SnackBar.** Live-status, hours and special-day results go in a status line inside the panel, announced politely (`SemanticsService.announce`, or a live region). A SnackBar is used only for Undo: 10 s long, respecting Android's "time to take action" setting.
- **N7. KN key parity (only if Kannada is back in scope).** On main, `app_kn.arb` already lacks 7 keys with no failure: `legal`, `legalUnavailable`, `policyVersion`, `policyVersionSince`, `grievanceOfficer`, `raiseGrievance` and `checkGrievanceTicket`. gen-l10n falls back to English silently. Under the owner's deferral that is acceptable. Write in §6 that a missing KN key falls back to English and doesn't block merge. If Kannada comes back, add `untranslated-messages-file` to `l10n.yaml` and a test that fails when it isn't empty (UX-I18N-05).
- **N8. Analytics:** only the events in 02 §3. That is `live_status_set` (scoped ids, no device clock, no note), sent when the server accepts the change, not when it is queued. No new claim-screen events (`claim_submitted` belongs to the wizard).

## Answer to Q8: ARB key scheme and reusing the web's copy

1. **Use `mp<Screen><Element>` in lowerCamelCase. Agree.** ARB keys must be Dart identifiers, so 02 §2.1's dotted keys can't be used as they are. The repo's ARB already uses area-prefixed camelCase (`resultsSlow`, `hoursTitle`, `trustNotRecentlyConfirmed`). Use 02's SCR-MP screen names as the `<Screen>` segment:
   - `mpCommon*`, `mpShell*`, `mpToday*` (SCR-MP-01)
   - `mpStatus*`, `mpHours*`, `mpSpecial*` (SCR-MP-04)
   - `mpClaim*` (SCR-MP-03)
   - `mpA11y*` for spoken-only labels (02's `a11y.*`)
2. **Link each key to its web twin in the description, and test the pair.** A key whose text is the web's ends its `@key.description` with `Web: wp.overview.attention.title`. A unit test parses `app_en.arb` and `web/src/lib/copy-provider.ts` and fails when the English of a linked pair differs, so the two clients can't drift. Placeholders are compared by name, and ICU plurals by their forms. Kannada gets the same check only when Kannada is in scope (N7).
3. **Don't mirror the web's enum-suffixed keys** (`wp.status.AVAILABLE`, `wp.overview.verification.PENDING`) as a `select`. Use one key per value and an exhaustive Dart `switch` over a parsed enum, as `profile_view.dart` does for `liveAvailable`. An unknown server value then falls to a safe generic text (`genericError` or "Status unavailable"), and adding an enum value fails the build.
4. **Reuse the existing ARB keys** rather than adding `mp` copies:
   - `trustNotRecentlyConfirmed`, `trustVerifiedProvider`
   - `hoursClosedDay`, `hoursAllDay`, `hoursEmergencyOnly`, `hoursSpecial`, `hoursTitle`
   - `tryAgain`, `networkError`, `genericError`, `resultsSlow`, `resultsReference`, `signIn`

   The provider's short status names stay separate: the buttons say "Available" (`mpStatusAvailable`), while the customer chip says "Available now" (`liveAvailable`).
5. **ICU in ARB:** English plurals use `{count, plural, =1{…} other{…}}` with `"placeholders": {"count": {"type": "int"}}`. Kannada may be flat text with `{count}`, as on the web. Times and dates are passed in as strings already formatted by `intl` in the app's language, Asia/Kolkata, 12-hour, Western numerals.
6. **Marking Kannada drafts:** ARB has no comments. Put `"@@x-kannadaStatus": "draft – DEC-031, ST-106"` at the top of `app_kn.arb` (gen-l10n ignores unknown `@@` attributes), and keep the list of drafts with ST-106.
7. **Copy reuse:** take the English from `copy-provider.ts` where it is built (shell, overview, status names), and from ST-053 §12's tables for hours, special days and live status (web slice d isn't built yet). Mobile shouldn't wait for slice d. Whichever lands second changes its English to match, and the pair test enforces that.
   - **Exception:** the web's `wp.common.signedOut` says typed input isn't kept. On the phone the sign-in sheet opens over the route, so typed input is kept. That needs its own key, `mpCommonSignedOut`.

## Answer to Q6: what offline looks like

**Queue only live status. Agree with SCR-MP-04.**
- Special days are planned ahead. A queued holiday sent hours later can 409 against an entry made on the web, and the user is no longer on the screen to fix it.
- Hours are a full replace guarded by If-Match. Queuing them would almost always end in a 412 and a silent overwrite risk.
- Claim actions upload files and take a moderator's time.

The cost of "do it when you're online" for these is low.

**Going offline with a screen already loaded:**
- **A persistent banner at the top:** "You're offline. Status changes will be sent when you're back online; other changes need a connection." (`mpCommonOffline`), plus "Last loaded {time}" (`mpCommonLastLoaded`).
- **Live status still works:** the three buttons and the duration choices stay enabled and queue the change (B2 look).
- **Hours, special days and claim actions:** the fields stay editable, and what the user typed is kept in memory. Each Save, Add, Delete, Send, Appeal or Withdraw button is disabled and has the visible reason "Needs a connection" under it (`mpCommonNeedsConnection`), never just grey. On reconnect the buttons enable again, with no auto-save.
- **Undo:** an Undo started before going offline stays available until it times out. If it then fails, show the network error with Try again.
- **The live status keeps its expiry timer** (an expired status turns "Not recently confirmed" even offline).
- **Attention rows** that open the web are disabled, with the same reason.

**Opening the app offline** (nothing is cached, per §4.2):
- Today shows an offline state with no data: "You're offline. Connect to the internet to see your business." (`mpTodayOfflineEmpty`) and Try again.
- If the queue holds changes, it adds "1 status change is waiting to send." The live-status control can't be offered, because no branch list is kept.
- Do not invent a cached branch list for this.

**Network back:** the queue sends first, then the screen re-reads. Results follow B2 and M5.

## Per-screen spec

### Common to all three screens (02 §1.4)

| State | Behaviour | Keys |
|---|---|---|
| Loading | Skeleton of the final layout; after 8 s "Still loading… slow connection" with Try again | `resultsSlow`, `tryAgain` |
| Error (5xx, unknown) | Mapped message, Try again for reads, "Details" with the reference | `mpCommonLoadFailed`, `resultsReference` |
| Offline | See Q6 | `mpCommonOffline`, `mpCommonNeedsConnection`, `mpCommonLastLoaded` |
| 403 / 404 | One message, the branch's queued change removed, back to the switcher, role cache refreshed via `/me` | `mpCommonNoAccess`, `mpCommonBackToToday` |
| 401 | Silent refresh once, then the sign-in sheet over the route, form kept in memory | `mpCommonSignedOut` |
| 412 (hours) | Banner; the user's edits stay; "Reload the latest" warns before discarding | `mpCommonChangedElsewhere`, `mpCommonReloadLatest` |
| 429 | Countdown from `Retry-After` (mm:ss); button disabled until it ends; a queued status stays queued | `mpCommonTryAgainIn`, `mpCommonTryLater` |
| Unsaved changes | Guard on Back, on the switcher and on the mode switch | `mpCommonUnsaved`, `mpCommonLeave`, `mpCommonStay` |

Touch targets are at least 48×48 dp. At 200% text every row wraps and nothing is truncated or put in a horizontal scroll; check with golden tests at 1.0, 1.5 and 2.0 in both languages. Status is never shown by colour alone. Back closes dialogs.

### SCR-MP-01 Today

**App bar:**
- **Business switcher:** a dropdown when there are several businesses, plain text when there is one.
- **Branch switcher:** only the branches API-40.6b returns. TalkBack: "Branch: {name}, {locality}. Change branch."
- **Role chip:** text and an icon, read as "Your role: Branch manager".
- **Overflow menu:** "Customer mode", "Open on web".

**Body, in this order:**
1. **Verification card (M1).** It has a state line, a next step and one action button (at least 48 dp):
   - UNVERIFIED, no submitted claim → "Not submitted for verification yet." with "Finish on web".
   - PENDING → "Being checked. This usually takes up to 3 working days." with "Updated {date}" from the claim history. No action.
   - Claim INFO_REQUESTED → "We need more information" with the reviewer's note (quoted, max 3 lines with "Read more") and "Reply" → SCR-MP-03.
   - REJECTED → "Not approved." with the reason, and "Appeal" (if `appealable`) or "See details" → SCR-MP-03.
   - VERIFIED → "Verified – we've confirmed you run this business." The card collapses to one line.
   - REVOKED or SUSPENDED → web text with "Contact support"; the editing controls on every screen become read-only.
2. **Pending-claim banner** (a draft business or a claim not yet approved): "Changes stay private until verification is approved." (`mpTodayPrivateUntilVerified`, 02 PROV-02). It is info-styled, not an error.
3. **Live status quick control** (header "Status for {branch}", M2):
   - The current line: `wp.status.until`, the expired treatment, or "No status set. Customers see only your hours."
   - The three buttons in a row, which stack at 200% text. Each has an icon and text: check-circle "Available", hourglass "Busy", do-not-disturb "Unavailable".
   - A tap sets the status for the default 2 h ("For 2 hours – until 6:30 PM · Change", where Change opens SCR-MP-04).
   - The current button is `selected` only while `isCurrent` and before `expiresAt`. A pending change looks as in B2.
   - Disabled, with the reason as text, when the business is temporarily closed or the branch is a draft (`wp.status.closedBusiness`, `wp.status.draftBranch`). Hidden for a role without `branch.status.set`.
4. **"Needs your attention ({count})".** A list of rows, at least 48 dp each, each with an icon, text and a chevron or external-link icon. Spoken as "Fix: {item}", or "{item}. Opens in your browser" for a web row.
   - not publishable → Open on web (Q3)
   - location waiting for staff → information only, no action
   - no hours → SCR-MP-04 Hours
   - a claim needing information → SCR-MP-03
   - a status expired in the last 24 h → under "Recently ended", not counted (web N6), with action "Set status"
   - Empty: "Nothing needs your attention."
5. **"Your listing is free forever"** card (ENT-01, UX-INV-09). Always shown.

**States:**
- **No business** (reachable only after B1): illustration, "You don't run a business on itsNearby yet.", the primary button "Create or claim your business" (→ web or wizard, per Q1), and the secondary "Back to customer mode".
- **Several businesses:** the last one used is remembered in memory only.
- **Branch manager with no branches:** "You don't manage any branch of this business yet." (web key).
- **Catalog editor:** "Nothing to manage here yet. Ask the owner for access." No dead controls.

### SCR-MP-04 Live status

**Order on the screen:**
1. Header "Status for {branch}".
2. The current line.
3. "For how long?", a radio group of chips, at least 48 dp each:
   - "1 hour – until 4:30 PM"
   - "2 hours – until 5:30 PM" (preselected)
   - "4 hours – until 7:30 PM"
   - "Until closing (9:00 PM)", shown only when open now (M3); overnight → "(2:00 AM, tomorrow)"
4. The three status buttons, full width.
5. "Clear status", a secondary button with no dialog.

Before the tap, the end times on the chips are estimates from the phone's clock adjusted by the server offset (N3). After the tap, every line uses the server's `expiresAt`.

**While sending:** the tapped button shows busy, the others are disabled, and TalkBack hears "Setting status".

**Result** (status line plus a polite announcement): "Status set: Busy until 6:30 PM. After this time customers see “Not recently confirmed”." Clearing gives "Status cleared".

**Expiry on screen:** at `expiresAt` the button loses `selected` and the line becomes "Not recently confirmed (last: Busy, 6:30 PM)". It uses the amber outline with a clock icon and text; colour alone is never the cue. The screen re-reads on resume.

**Offline and pending:** see B2 and M5. A newer tap replaces the pending one, with the line "Replaced your earlier change". Each discard has its notice (M5).

**Errors:**
- 429 → the countdown line.
- 422 when "until closing" is chosen but the branch is closed → `mpStatusClosedNow`.
- Unmanaged or not ACTIVE → the mapped message, with the buttons disabled.

**TalkBack:**
- Each button: "{status}. Set for {duration}, until {time}". The current one adds "Current status".
- The current line is one merged node: "Status for Indiranagar: Busy until 6:30 PM".

### SCR-MP-04 Hours

There is one section per schedule kind that exists, each with a header (Opening hours; Service hours; Emergency service hours with its hint), not tabs. Emergency phone: none in R0 (web N2). Say so in the design.

**Each day is a card:**
- **Header:** the day's name from `intl`, with a header semantic.
- **Three-way choice:** a `SegmentedButton` or radio group "Closed / Set times / Open 24 hours", each segment at least 48 dp. At 200% text it becomes a vertical radio list.
- **Set times shows the ranges.** Each range is two fields, "Opens" and "Closes" (each a 48 dp button with a visible label showing the time; a tap opens `showTimePicker`, with a text-input mode allowed).
  - **Midnight:** "Closes" offers "Midnight" (`wp.hours.midnight`, saved as `24:00`, shown as "Midnight" or ಮಧ್ಯರಾತ್ರಿ), because the picker can't pick 24:00.
  - **Overnight:** when the close is before the open, the echo under the range reads "9:00 PM – 2:00 AM (next day)". There is no separate overnight switch; the echo makes it plain.
  - **Remove:** an icon button with the label "Remove {day} {from}–{to}".
  - **Add:** "Add hours for {day}"; after 3 ranges it is disabled with the visible hint "Up to 3 time ranges a day".
- **Copying:** above the grid, "Copy Monday's hours to Tuesday–Friday" and "…to every day", each giving "Copied to {days}" and Undo.

**Checks before saving** (the API's rules, repeated; the server still decides):
- the same open and close time
- overlaps, naming the other range
- an incomplete range
- Sunday's overnight range is checked against Monday morning

Each error sits under its range, and the range's semantics include the error. On Save with errors, a summary card at the top takes focus ("Your changes weren't saved. Fix 2 fields:"), with links that scroll to each field.

**Save** is one sticky button per kind, sent with If-Match. Success gives "Hours saved". A 412 follows the Common table (edits kept).

**TalkBack for a range:** "Monday, time range 1: 9:00 AM to 1:00 PM", or "…9:00 PM to 2:00 AM next day".

### SCR-MP-04 Special days

**The upcoming list** (from today) shows the dates, the kind (text and icon), the hours and the note. Delete is an icon button labelled "Delete {dates}", with Undo for 10 s.
- **A row that has already started:** the SnackBar says "Deleted. Today is back to your usual hours." (it ends early, per DEC-054).
- **Rows wholly in the past** are not listed, so they get no Delete (web N10).

**The add form:**
- First day and last day, from `showDateRangePicker`, at most 365 days ahead.
- Kind: Closed all day / Different hours / Emergencies only.
- Times when the kind isn't "Closed all day".
- "Note for customers (optional)", with the hint that customers see it and phone numbers don't belong in it.

**Errors as field errors:**
- `422 contact_details_not_allowed` → "Remove phone numbers, emails and chat links – add them as contacts instead." (`wp.error.contactDetails`)
- a past date → `wp.special.errPast`
- too far ahead → `wp.special.errTooFar`
- 409 overlap → `wp.special.errOverlap` with the other entry's dates

There is no "Also add to other branches" on the phone in R0 (N5). Offline: see Q6.

### SCR-MP-03 Claim status

**Header:** the business name, the claim type ("Claim of an existing listing" or "New business verification") and "Your relationship: Owner / Authorised representative".

**Timeline** from `history[]`. It is a vertical list, newest at the top; each item has an icon, a label and a date in IST, and the current one is marked "Current". The labels follow 02 §9.1:

| Status | Label | Detail and action |
|---|---|---|
| DRAFT | Not submitted | "Finish on web" (or the wizard, Q1); Withdraw |
| SUBMITTED, IN_REVIEW | Being checked | "This usually takes up to 3 working days. Updated {date}"; Withdraw |
| INFO_REQUESTED | We need more information | The reviewer's `infoRequested` note; "Reply by {date}" only once `respondBy` exists (M4); actions "Add more evidence" and "Send to our team"; Withdraw |
| APPEALED | Your appeal is being checked | No action |
| APPROVED | Approved – you now manage {business} | "Go to Today" |
| REJECTED | Not approved | The reason label and `decisionNote`; Appeal if `appealable` (with "You can appeal until {date}" once `appealUntil` exists); after an appeal is denied (`decisionFinal`): "Appeal not accepted. This decision is final." |
| EXPIRED | Closed – no reply in time | "We didn't hear back in time. You can start a new claim." with "Claim again" (web/wizard) |
| WITHDRAWN | You withdrew this claim | "Claim again" |
| REVOKED | Verification withdrawn | "Contact support" |

**The reviewer is never named.** For a conflict, show only "Another claim is under review for this business. Our team will contact you." and no claimant details. This needs a server flag; if none exists, show nothing.

**Evidence list:** each item shows its type label and status ("Accepted", "Not enough", "Not accepted"), never the file or the reference. `hasReference` shows "GSTIN added".

**Add more evidence** (INFO_REQUESTED only):
1. Pick the evidence type (the `requiredEvidence` groups).
2. Pick a file or take a photo (the storefront photo must be an image).
3. Upload: "Uploading 40%", then "Checking the file…" (the scan), then "Ready", or "This file couldn't be used. Choose another file." when BLOCKED.

Upload errors: 413 → "The file is bigger than 10 MB."; 415 → "Only PDF, JPG or PNG files."; 429 → the countdown. At most 5 items (the add button is disabled with "Up to 5 files"). "Send to our team" (API-40.22) takes an optional note and the ready files, and is disabled while any file is still being checked.

**Appeal** (REJECTED and `appealable`): a sheet with "Tell us why the decision should change" (a required note, 10–1000 characters, with a counter), optional new evidence, and "You can appeal once." The button is "Send appeal", sent with an Idempotency-Key.

**Withdraw** (DRAFT, SUBMITTED, IN_REVIEW, INFO_REQUESTED, per `ClaimStateMachine`; 02 omits IN_REVIEW but the code allows it):
- a dialog: "Withdraw your claim for {business}?" / "Our team will stop checking it. You can claim again later."
- the safe button is "Keep my claim" (initial focus); the destructive one is "Withdraw claim".
- a `409/422 invalid_state_transition` (the state moved) → re-read and "This claim has changed. Here's the latest."

## Copy (EN + KN drafts, DEC-031: drafts until a fluent reader confirms)

Reused without new keys: `trustNotRecentlyConfirmed`, `hoursClosedDay`, `hoursAllDay`, `hoursEmergencyOnly`, `hoursSpecial`, `tryAgain`, `networkError`, `genericError`, `resultsSlow`, `resultsReference`, `signIn`.

The keys marked "= web key" copy that key's English and Kannada exactly from `copy-provider.ts` or ST-053 §12, and name it in the description. I don't repeat their text here except where it helps.

| ARB key | = web key | EN | KN (draft) |
|---|---|---|---|
| mpCommonLoadFailed | wp.common.loadFailed | We couldn't load this. Try again. | ಇದನ್ನು ತರಲಾಗಲಿಲ್ಲ. ಮತ್ತೆ ಪ್ರಯತ್ನಿಸಿ. |
| mpCommonNoAccess | (new; web N5 wording) | We can't find this branch, or you don't have access to it any more. | ಈ ಶಾಖೆ ಸಿಗುತ್ತಿಲ್ಲ, ಅಥವಾ ಇದನ್ನು ನೋಡಲು ಈಗ ನಿಮಗೆ ಅನುಮತಿ ಇಲ್ಲ. |
| mpCommonBackToToday | — | Back to Today | ‘ಇಂದು’ ಪುಟಕ್ಕೆ ಹಿಂತಿರುಗಿ |
| mpCommonOffline | — | You're offline. Status changes will be sent when you're back online; other changes need a connection. | ನೀವು ಆಫ್‌ಲೈನ್‌ನಲ್ಲಿದ್ದೀರಿ. ಸ್ಥಿತಿಯ ಬದಲಾವಣೆಯನ್ನು ಆನ್‌ಲೈನ್ ಆದಾಗ ಕಳುಹಿಸುತ್ತೇವೆ; ಉಳಿದ ಬದಲಾವಣೆಗಳಿಗೆ ಇಂಟರ್ನೆಟ್ ಸಂಪರ್ಕ ಬೇಕು. |
| mpCommonNeedsConnection | — | Needs a connection | ಇಂಟರ್ನೆಟ್ ಸಂಪರ್ಕ ಬೇಕು |
| mpCommonLastLoaded | — | Last loaded {time} | ಕೊನೆಯ ಬಾರಿ ತಂದದ್ದು: {time} |
| mpCommonSignedOut | (phone variant) | You were signed out. Sign in again – what you typed is kept. | ನೀವು ಸೈನ್ ಔಟ್ ಆಗಿದ್ದೀರಿ. ಮತ್ತೆ ಸೈನ್ ಇನ್ ಮಾಡಿ – ನೀವು ಟೈಪ್ ಮಾಡಿದ್ದು ಉಳಿದಿರುತ್ತದೆ. |
| mpCommonChangedElsewhere | wp.common.changedElsewhere | This was changed by someone else – reload to see the latest. | (web) |
| mpCommonReloadLatest | wp.common.reloadLatest | Reload the latest (your unsaved changes will be lost) | (web) |
| mpCommonUnsaved | wp.common.unsaved (§12) | You have unsaved changes. Leave anyway? | ಉಳಿಸದ ಬದಲಾವಣೆಗಳಿವೆ. ಆದರೂ ಹೊರಡಬೇಕೇ? |
| mpCommonLeave / mpCommonStay | — | Leave / Stay | ಹೊರಡಿ / ಇಲ್ಲೇ ಇರಿ |
| mpCommonTryAgainIn | wp.common.tryAgainIn | Too many changes. Try again in {time}. | (web) |
| mpCommonTryLater | wp.common.tryLater | Too many changes. Try again later. | (web) |
| mpCommonSave / mpCommonSaved / mpCommonUndo / mpCommonCancel | wp.common.* | Save / Saved / Undo / Cancel | ಉಳಿಸಿ / ಉಳಿಸಲಾಗಿದೆ / ಹಿಂದಕ್ಕೆ / ರದ್ದುಮಾಡಿ |
| mpCommonOpenOnWeb | — | Open on web | ವೆಬ್‌ನಲ್ಲಿ ತೆರೆಯಿರಿ |
| mpCommonContactSupport | wp.common.contactSupport | Contact support | (web) |
| mpShellRole | wp.shell.role | Your role: {role} | (web) |
| mpShellRoleOwner / …BranchManager / …CatalogEditor | wp.shell.role.* | Owner / Branch manager / Catalog editor | (web) |
| mpShellBranch | — | Branch: {name}, {locality}. Change branch. | ಶಾಖೆ: {name}, {locality}. ಶಾಖೆ ಬದಲಿಸಿ. |
| mpShellChooseBusiness | wp.shell.chooseBusiness | Choose a business | (web) |
| mpTodayTitle | — | Today | ಇಂದು |
| mpTodayNoBusiness | wp.overview.noBusiness | Create or claim your business | (web) |
| mpTodayNoBusinessBody | wp.overview.noBusinessBody | You don't run a business on itsNearby yet. | (web) |
| mpTodayBackToCustomer | — | Back to customer mode | ಗ್ರಾಹಕ ಮೋಡ್‌ಗೆ ಹಿಂತಿರುಗಿ |
| mpTodayPrivateUntilVerified | — (02 PROV-02) | Changes stay private until verification is approved. | ಪರಿಶೀಲನೆ ಅನುಮೋದನೆಯಾಗುವವರೆಗೆ ನಿಮ್ಮ ಬದಲಾವಣೆಗಳು ಖಾಸಗಿಯಾಗಿರುತ್ತವೆ. |
| mpTodayVerificationTitle | wp.overview.verification.title | Verification | (web) |
| mpTodayVerificationUnverified / …Pending / …RejectedShort / …Verified / …Revoked | wp.overview.verification.* | (web) | (web) |
| mpTodayVerificationNeedsInfo | — | We need more information | ನಮಗೆ ಇನ್ನಷ್ಟು ಮಾಹಿತಿ ಬೇಕು |
| mpTodayReply / mpTodayAppeal / mpTodaySeeDetails / mpTodayFinishOnWeb | — | Reply / Appeal / See details / Finish on web | ಉತ್ತರಿಸಿ / ಮೇಲ್ಮನವಿ ಸಲ್ಲಿಸಿ / ವಿವರ ನೋಡಿ / ವೆಬ್‌ನಲ್ಲಿ ಪೂರ್ಣಗೊಳಿಸಿ |
| mpTodaySuspended | wp.profile.state.suspended | Your business is suspended. Contact support. | (web) |
| mpTodayAttentionTitle | wp.overview.attention.title | Needs your attention ({count}) | (web) |
| mpTodayAttentionNone | wp.overview.attention.none | Nothing needs your attention. | (web) |
| mpTodayAttentionNotPublishable | wp.overview.attention.notPublishable | {branch}: not ready to publish – {count} items missing (plural) | (web) |
| mpTodayAttentionLocationWaiting | wp.overview.attention.locationWaiting | (web) | (web) |
| mpTodayAttentionNoHours | wp.overview.attention.noHours | {branch}: add opening hours | (web) |
| mpTodayAttentionClaimInfo | — | {business}: our team needs more information for your claim | {business}: ನಿಮ್ಮ ಹಕ್ಕಿಗೆ ನಮ್ಮ ತಂಡಕ್ಕೆ ಇನ್ನಷ್ಟು ಮಾಹಿತಿ ಬೇಕು |
| mpTodayAttentionRecent | wp.overview.attention.recent | Recently ended | (web) |
| mpTodayAttentionStatusExpired | wp.overview.attention.statusExpired | {branch}: Not recently confirmed (last: {status}, {time}) | (web) |
| mpTodayManagerNoBranches | wp.branches.emptyManager (§12) | You don't manage any branch of this business yet. | ಈ ವ್ಯಾಪಾರದ ಯಾವುದೇ ಶಾಖೆಯನ್ನು ನೀವು ಇನ್ನೂ ನಿರ್ವಹಿಸುತ್ತಿಲ್ಲ. |
| mpTodayCatalogEditor | — | Nothing to manage here yet. Ask the owner for access. | ಇಲ್ಲಿ ನಿರ್ವಹಿಸಲು ಇನ್ನೂ ಏನೂ ಇಲ್ಲ. ಅನುಮತಿಗಾಗಿ ಮಾಲೀಕರನ್ನು ಕೇಳಿ. |
| mpTodayOfflineEmpty | — | You're offline. Connect to the internet to see your business. | ನೀವು ಆಫ್‌ಲೈನ್‌ನಲ್ಲಿದ್ದೀರಿ. ನಿಮ್ಮ ವ್ಯಾಪಾರವನ್ನು ನೋಡಲು ಇಂಟರ್ನೆಟ್‌ಗೆ ಸಂಪರ್ಕಿಸಿ. |
| mpTodayPendingCount | — | {count, plural, =1{1 status change is waiting to send.} other{{count} status changes are waiting to send.}} | {count} ಸ್ಥಿತಿ ಬದಲಾವಣೆ ಕಳುಹಿಸಲು ಬಾಕಿ ಇದೆ. |
| mpTodayFreeTitle / mpTodayFreeBody | wp.overview.free.* | (web) | (web) |
| mpStatusForBranch | — | Status for {branch} | {branch} ನ ಸ್ಥಿತಿ |
| mpStatusAvailable / mpStatusBusy / mpStatusUnavailable | wp.status.* | Available / Busy / Unavailable | ಲಭ್ಯ / ಕಾರ್ಯನಿರತ / ಲಭ್ಯವಿಲ್ಲ |
| mpStatusUntil | wp.status.until | {status} until {time} | {time} ವರೆಗೆ {status} |
| mpStatusCustomersSee | — | Customers see: {current} | ಗ್ರಾಹಕರಿಗೆ ಕಾಣುವುದು: {current} |
| mpStatusNone | wp.status.none | No status set. Customers see only your hours. | (§12) |
| mpStatusExpired | wp.status.expired | Not recently confirmed (last: {status}, {time}) | (§12) |
| mpStatusHowLong | wp.status.howLong | For how long? | ಎಷ್ಟು ಹೊತ್ತು? |
| mpStatusHours | wp.status.hours | {count, plural, =1{1 hour} other{{count} hours}} – until {time} | {count} ಗಂಟೆ – {time} ವರೆಗೆ |
| mpStatusUntilClosing | wp.status.untilClosing | Until closing ({time}) | ಮುಚ್ಚುವವರೆಗೆ ({time}) |
| mpStatusTomorrow | wp.status.tomorrow | {time} (tomorrow) | {time} (ನಾಳೆ) |
| mpStatusQuickDuration | — | For 2 hours – until {time} · Change | 2 ಗಂಟೆ – {time} ವರೆಗೆ · ಬದಲಿಸಿ |
| mpStatusSetting | — | Setting status… | ಸ್ಥಿತಿ ಹೊಂದಿಸಲಾಗುತ್ತಿದೆ… |
| mpStatusSet | wp.status.set | Status set: {status} until {time}. After this time customers see “Not recently confirmed”. | (§12) |
| mpStatusClear / mpStatusCleared | wp.status.clear / cleared | Clear status / Status cleared | (§12) |
| mpStatusClosedBusiness | wp.status.closedBusiness | (§12) | (§12) |
| mpStatusDraftBranch | wp.status.draftBranch | (§12) | (§12) |
| mpStatusClosedNow | — | Your branch is closed now, so “Until closing” isn't available. Choose a duration. | ನಿಮ್ಮ ಶಾಖೆ ಈಗ ಮುಚ್ಚಿದೆ, ಆದ್ದರಿಂದ “ಮುಚ್ಚುವವರೆಗೆ” ಆಯ್ಕೆ ಇಲ್ಲ. ಅವಧಿಯನ್ನು ಆರಿಸಿ. |
| mpStatusPendingLabel | — (02 SCR-MP-04) | Pending – will send when online | ಬಾಕಿ ಇದೆ – ಆನ್‌ಲೈನ್ ಆದಾಗ ಕಳುಹಿಸಲಾಗುತ್ತದೆ |
| mpStatusPendingFor | — | {status} – {duration} from when it's sent | {status} – ಕಳುಹಿಸಿದ ಸಮಯದಿಂದ {duration} |
| mpStatusPendingUntilClosing | — | {status} – until closing | {status} – ಮುಚ್ಚುವವರೆಗೆ |
| mpStatusWaitingBadge | — | Waiting to send | ಕಳುಹಿಸಲು ಕಾಯುತ್ತಿದೆ |
| mpStatusReplaced | — | Replaced your earlier change | ನಿಮ್ಮ ಹಿಂದಿನ ಬದಲಾವಣೆಯನ್ನು ಬದಲಾಯಿಸಲಾಗಿದೆ |
| mpStatusSentLate | — | Sent when you came back online: {status} until {time}. | ಆನ್‌ಲೈನ್ ಆದಾಗ ಕಳುಹಿಸಲಾಯಿತು: {time} ವರೆಗೆ {status}. |
| mpStatusDiscardNewer | — (§4.1) | Your change for {branch} wasn't sent: the status was updated at {time}. | {branch} ಗಾಗಿ ನಿಮ್ಮ ಬದಲಾವಣೆ ಕಳುಹಿಸಲಾಗಿಲ್ಲ: ಸ್ಥಿತಿಯನ್ನು {time} ಕ್ಕೆ ಬದಲಾಯಿಸಲಾಗಿದೆ. |
| mpStatusDiscardExpired | — | Your {status} status for {branch} wasn't sent – it would already have ended. | {branch} ಗಾಗಿ ನಿಮ್ಮ “{status}” ಸ್ಥಿತಿ ಕಳುಹಿಸಲಾಗಿಲ್ಲ – ಅದರ ಅವಧಿ ಈಗಾಗಲೇ ಮುಗಿದಿರುತ್ತಿತ್ತು. |
| mpStatusDiscardRefused | — | Your change for {branch} wasn't sent: {reason} | {branch} ಗಾಗಿ ನಿಮ್ಮ ಬದಲಾವಣೆ ಕಳುಹಿಸಲಾಗಿಲ್ಲ: {reason} |
| mpStatusSignOutPending | — | 1 status change hasn't been sent. Sign out anyway? It will be discarded. | 1 ಸ್ಥಿತಿ ಬದಲಾವಣೆ ಇನ್ನೂ ಕಳುಹಿಸಿಲ್ಲ. ಆದರೂ ಸೈನ್ ಔಟ್ ಮಾಡಬೇಕೇ? ಅದು ರದ್ದಾಗುತ್ತದೆ. |
| mpStatusStaySignedIn | — | Stay signed in | ಸೈನ್ ಇನ್ ಆಗಿಯೇ ಇರಿ |
| mpHoursOpening / mpHoursService / mpHoursEmergency / mpHoursEmergencyHint | wp.hours.* | (§12) | (§12) |
| mpHoursDayClosed / mpHoursDaySetTimes | wp.hours.dayClosed / daySetTimes | Closed / Set times | ಮುಚ್ಚಿರುತ್ತದೆ / ನಿಗದಿತ ಸಮಯ |
| mpHoursOpens / mpHoursCloses | wp.hours.opens / closes | Opens / Closes | ತೆರೆಯುವುದು / ಮುಚ್ಚುವುದು |
| mpHoursMidnight | wp.hours.midnight | Midnight | ಮಧ್ಯರಾತ್ರಿ |
| mpHoursOvernight | — | {from} – {to} (next day) | {from} – {to} (ಮರುದಿನ) |
| mpHoursRange | wp.hours.range | {day}, time range {n} | {day}, ಸಮಯ ಅವಧಿ {n} |
| mpHoursAdd / mpHoursRemove / mpHoursMax | wp.hours.add / remove / max | (§12) | (§12) |
| mpHoursCopyWeekdays / mpHoursCopyAll / mpHoursCopied | wp.hours.copy* | (§12) | (§12) |
| mpHoursErrSame / mpHoursErrOverlap / mpHoursErrIncomplete | wp.hours.err* | (§12) | (§12) |
| mpHoursErrSummary | wp.error.summary | Your changes weren't saved. Fix {count} fields: (plural) | (web) |
| mpHoursSaved | wp.hours.saved | Hours saved | ಸಮಯ ಉಳಿಸಲಾಗಿದೆ |
| mpSpecialAdd / From / To / KindClosed / KindSpecial / KindEmergency / Note / NoteHint | wp.special.* | (§12) | (§12) |
| mpSpecialErrPast / ErrTooFar / ErrOverlap | wp.special.err* | (§12) | (§12) |
| mpSpecialErrContact | wp.error.contactDetails | (web) | (web) |
| mpSpecialDeleted | wp.special.deleted | Deleted {dates} | {dates} ಅಳಿಸಲಾಗಿದೆ |
| mpSpecialDeletedStarted | — | Deleted. Today is back to your usual hours. | ಅಳಿಸಲಾಗಿದೆ. ಇಂದು ನಿಮ್ಮ ಸಾಮಾನ್ಯ ಸಮಯ ಅನ್ವಯಿಸುತ್ತದೆ. |
| mpSpecialDelete | — | Delete {dates} | {dates} ಅಳಿಸಿ |
| mpClaimTitle | — | Your claim | ನಿಮ್ಮ ಹಕ್ಕು |
| mpClaimTypeExisting / mpClaimTypeNew | — | Claim of an existing listing / New business verification | ಈಗಿರುವ ಪಟ್ಟಿಯ ಹಕ್ಕು / ಹೊಸ ವ್ಯಾಪಾರದ ಪರಿಶೀಲನೆ |
| mpClaimRelationship | — | Your relationship: {relationship} | ನಿಮ್ಮ ಸಂಬಂಧ: {relationship} |
| mpClaimRelOwner / mpClaimRelRepresentative | — | Owner / Authorised representative | ಮಾಲೀಕರು / ಅಧಿಕೃತ ಪ್ರತಿನಿಧಿ |
| mpClaimStateDraft | — | Not submitted | ಇನ್ನೂ ಸಲ್ಲಿಸಿಲ್ಲ |
| mpClaimStateChecking | — | Being checked | ಪರಿಶೀಲನೆ ನಡೆಯುತ್ತಿದೆ |
| mpClaimCheckingBody | wp.overview.verification.PENDING | (web) | (web) |
| mpClaimUpdated | — | Updated {date} | {date} ರಂದು ನವೀಕರಿಸಲಾಗಿದೆ |
| mpClaimStateNeedsInfo | — | We need more information | ನಮಗೆ ಇನ್ನಷ್ಟು ಮಾಹಿತಿ ಬೇಕು |
| mpClaimReplyBy | — (M4) | Reply by {date} | {date} ರೊಳಗೆ ಉತ್ತರಿಸಿ |
| mpClaimStateAppealed | — | Your appeal is being checked | ನಿಮ್ಮ ಮೇಲ್ಮನವಿಯನ್ನು ಪರಿಶೀಲಿಸಲಾಗುತ್ತಿದೆ |
| mpClaimStateApproved | — | Approved – you now manage {business} | ಅನುಮೋದಿಸಲಾಗಿದೆ – ಈಗ {business} ಅನ್ನು ನೀವು ನಿರ್ವಹಿಸುತ್ತೀರಿ |
| mpClaimGoToToday | — | Go to Today | ‘ಇಂದು’ ಪುಟಕ್ಕೆ ಹೋಗಿ |
| mpClaimStateRejected | — | Not approved | ಅನುಮೋದನೆ ಆಗಿಲ್ಲ |
| mpClaimAppealUntil | — (M4) | You can appeal until {date}. | {date} ರವರೆಗೆ ಮೇಲ್ಮನವಿ ಸಲ್ಲಿಸಬಹುದು. |
| mpClaimAppealNoDate | — | You can appeal this decision. | ಈ ನಿರ್ಧಾರದ ವಿರುದ್ಧ ಮೇಲ್ಮನವಿ ಸಲ್ಲಿಸಬಹುದು. |
| mpClaimFinal | — | Appeal not accepted. This decision is final. | ಮೇಲ್ಮನವಿ ಅಂಗೀಕರಿಸಲಾಗಿಲ್ಲ. ಇದು ಅಂತಿಮ ನಿರ್ಧಾರ. |
| mpClaimStateExpired | — | Closed – no reply in time | ಮುಕ್ತಾಯವಾಗಿದೆ – ಸಮಯಕ್ಕೆ ಉತ್ತರ ಬರಲಿಲ್ಲ |
| mpClaimExpiredBody | — | We didn't hear back in time. You can start a new claim. | ಸಮಯದೊಳಗೆ ನಿಮ್ಮಿಂದ ಉತ್ತರ ಬರಲಿಲ್ಲ. ನೀವು ಹೊಸದಾಗಿ ಹಕ್ಕು ಸಲ್ಲಿಸಬಹುದು. |
| mpClaimStateWithdrawn | — | You withdrew this claim | ನೀವು ಈ ಹಕ್ಕನ್ನು ಹಿಂಪಡೆದಿದ್ದೀರಿ |
| mpClaimStateRevoked | wp.overview.verification.REVOKED | Verification was withdrawn. Contact support. | (web) |
| mpClaimAgain | — | Claim again | ಮತ್ತೆ ಹಕ್ಕು ಸಲ್ಲಿಸಿ |
| mpClaimConflict | — (02 SCR-MP-02) | Another claim is under review for this business. Our team will contact you. | ಈ ವ್ಯಾಪಾರಕ್ಕೆ ಇನ್ನೊಂದು ಹಕ್ಕು ಪರಿಶೀಲನೆಯಲ್ಲಿದೆ. ನಮ್ಮ ತಂಡ ನಿಮ್ಮನ್ನು ಸಂಪರ್ಕಿಸುತ್ತದೆ. |
| mpClaimReasonInsufficientEvidence | — | The documents didn't show that you run this business. | ಈ ವ್ಯಾಪಾರ ನಿಮ್ಮದೆಂದು ದಾಖಲೆಗಳಿಂದ ತಿಳಿಯಲಿಲ್ಲ. |
| mpClaimReasonMismatch | — | The details on your documents don't match this business. | ನಿಮ್ಮ ದಾಖಲೆಗಳ ವಿವರಗಳು ಈ ವ್ಯಾಪಾರಕ್ಕೆ ಹೊಂದಿಕೆಯಾಗುತ್ತಿಲ್ಲ. |
| mpClaimReasonSuspectedFraud | — (N4) | We couldn't confirm that you run this business. | ಈ ವ್ಯಾಪಾರ ನಿಮ್ಮದೆಂದು ನಮಗೆ ದೃಢಪಡಿಸಲು ಆಗಲಿಲ್ಲ. |
| mpClaimReasonDuplicate | — | This business is already listed or claimed. | ಈ ವ್ಯಾಪಾರ ಈಗಾಗಲೇ ಪಟ್ಟಿಯಲ್ಲಿದೆ ಅಥವಾ ಹಕ್ಕು ಸಲ್ಲಿಸಲಾಗಿದೆ. |
| mpClaimReasonConflictResolved | — | Another claim for this business was approved. | ಈ ವ್ಯಾಪಾರದ ಇನ್ನೊಂದು ಹಕ್ಕು ಅನುಮೋದನೆಯಾಗಿದೆ. |
| mpClaimReasonOther | — | See the note from our team. | ನಮ್ಮ ತಂಡದ ಸೂಚನೆಯನ್ನು ನೋಡಿ. |
| mpClaimInfoMoreEvidence / …Unreadable / …NameMismatch | — | We need another document. / A document couldn't be read. / The name on a document is different. | ನಮಗೆ ಇನ್ನೊಂದು ದಾಖಲೆ ಬೇಕು. / ಒಂದು ದಾಖಲೆಯನ್ನು ಓದಲು ಆಗಲಿಲ್ಲ. / ದಾಖಲೆಯಲ್ಲಿನ ಹೆಸರು ಬೇರೆಯಾಗಿದೆ. |
| mpClaimEvidenceTitle | — | Your documents | ನಿಮ್ಮ ದಾಖಲೆಗಳು |
| mpClaimEvidenceAccepted / …Insufficient / …Rejected / …Received | — | Accepted / Not enough / Not accepted / Received | ಅಂಗೀಕರಿಸಲಾಗಿದೆ / ಸಾಕಾಗುವುದಿಲ್ಲ / ಅಂಗೀಕರಿಸಿಲ್ಲ / ತಲುಪಿದೆ |
| mpClaimGstinAdded | — | GSTIN added | GSTIN ಸೇರಿಸಲಾಗಿದೆ |
| mpClaimAddEvidence | — | Add more evidence | ಇನ್ನಷ್ಟು ದಾಖಲೆ ಸೇರಿಸಿ |
| mpClaimUploading | — | Uploading {percent}% | ಅಪ್‌ಲೋಡ್ ಆಗುತ್ತಿದೆ {percent}% |
| mpClaimChecking | — | Checking the file… | ಫೈಲ್ ಪರಿಶೀಲಿಸಲಾಗುತ್ತಿದೆ… |
| mpClaimFileReady | — | Ready | ಸಿದ್ಧವಾಗಿದೆ |
| mpClaimFileBlocked | — | This file couldn't be used. Choose another file. | ಈ ಫೈಲ್ ಬಳಸಲು ಆಗಲಿಲ್ಲ. ಬೇರೆ ಫೈಲ್ ಆರಿಸಿ. |
| mpClaimFileTooBig | — | The file is bigger than 10 MB. | ಫೈಲ್ 10 MB ಗಿಂತ ದೊಡ್ಡದಿದೆ. |
| mpClaimFileType | — | Only PDF, JPG or PNG files. | PDF, JPG ಅಥವಾ PNG ಫೈಲ್‌ಗಳು ಮಾತ್ರ. |
| mpClaimFileMax | — | Up to 5 files | ಗರಿಷ್ಠ 5 ಫೈಲ್‌ಗಳು |
| mpClaimSend | — | Send to our team | ನಮ್ಮ ತಂಡಕ್ಕೆ ಕಳುಹಿಸಿ |
| mpClaimSent | — | Sent. We'll check it and let you know. | ಕಳುಹಿಸಲಾಗಿದೆ. ನಾವು ಪರಿಶೀಲಿಸಿ ತಿಳಿಸುತ್ತೇವೆ. |
| mpClaimAppealTitle | — | Appeal the decision | ನಿರ್ಧಾರದ ವಿರುದ್ಧ ಮೇಲ್ಮನವಿ |
| mpClaimAppealNote | — | Tell us why the decision should change (required) | ನಿರ್ಧಾರ ಏಕೆ ಬದಲಾಗಬೇಕು ಎಂದು ತಿಳಿಸಿ (ಕಡ್ಡಾಯ) |
| mpClaimAppealOnce | — | You can appeal once. | ನೀವು ಒಮ್ಮೆ ಮಾತ್ರ ಮೇಲ್ಮನವಿ ಸಲ್ಲಿಸಬಹುದು. |
| mpClaimAppealSend | — | Send appeal | ಮೇಲ್ಮನವಿ ಕಳುಹಿಸಿ |
| mpClaimWithdraw | — | Withdraw claim | ಹಕ್ಕನ್ನು ಹಿಂಪಡೆಯಿರಿ |
| mpClaimWithdrawTitle | — | Withdraw your claim for {business}? | {business} ಮೇಲಿನ ನಿಮ್ಮ ಹಕ್ಕನ್ನು ಹಿಂಪಡೆಯಬೇಕೇ? |
| mpClaimWithdrawBody | — | Our team will stop checking it. You can claim again later. | ನಮ್ಮ ತಂಡ ಇದರ ಪರಿಶೀಲನೆಯನ್ನು ನಿಲ್ಲಿಸುತ್ತದೆ. ನಂತರ ಮತ್ತೆ ಹಕ್ಕು ಸಲ್ಲಿಸಬಹುದು. |
| mpClaimWithdrawKeep | — | Keep my claim | ನನ್ನ ಹಕ್ಕನ್ನು ಉಳಿಸಿಕೊಳ್ಳಿ |
| mpClaimChanged | — | This claim has changed. Here's the latest. | ಈ ಹಕ್ಕಿನಲ್ಲಿ ಬದಲಾವಣೆಯಾಗಿದೆ. ಇತ್ತೀಚಿನದು ಇಲ್ಲಿದೆ. |
| mpA11yStatusButton | a11y.wp.statusButton | {status}. Set for {duration} at {branch}, until {time} | {branch} ನಲ್ಲಿ {time} ವರೆಗೆ, {duration} ಗೆ {status} ಎಂದು ಹೊಂದಿಸಿ |
| mpA11yCurrent | — | Current status | ಈಗಿನ ಸ್ಥಿತಿ |
| mpA11yWaiting | — | {status}, waiting to send | {status}, ಕಳುಹಿಸಲು ಕಾಯುತ್ತಿದೆ |
| mpA11yAttentionLink | a11y.wp.attentionLink | Fix: {item} | ಸರಿಪಡಿಸಿ: {item} |
| mpA11yOpensBrowser | — | {item}. Opens in your browser | {item}. ನಿಮ್ಮ ಬ್ರೌಸರ್‌ನಲ್ಲಿ ತೆರೆಯುತ್ತದೆ |
| mpA11yTimelineCurrent | — | {state}, {date}, current step | {state}, {date}, ಈಗಿನ ಹಂತ |
| mpA11yRole | — | Your role: {role} | ನಿಮ್ಮ ಪಾತ್ರ: {role} |

**Notes for the fluent reader:**
- "ಮೇಲ್ಮನವಿ" is used for appeal and "ಹಕ್ಕು" for claim (as `profile.claim` on the web).
- Kannada plurals are flattened, as on the web.
- Check that `{status}` (ಕಾರ್ಯನಿರತ) reads naturally inside `mpStatusPendingFor` and `mpStatusDiscardExpired`.
- Check the quoted ‘ಇಂದು’ used as a screen name.

## Accessibility summary (TalkBack, 02 §11)

- **Targets:** every control is at least 48×48 dp, including the time fields, the segmented day choice, the duration chips, the timeline actions and the attention rows.
- **Live-status buttons:** `Semantics(button: true, selected: isCurrent)`, with an icon and text. A pending change is never `selected` (B2). The current line is merged into one node. Results are announced politely, and the expiry flip is not announced.
- **Hours:** one header per day; the range's label includes the day and the range number; the error text is part of the field's semantics; the error summary takes focus; no dragging; the time picker's input mode is offered. At 200% text the segmented control becomes a vertical radio list.
- **Dialogs** (Withdraw, Leave with unsaved changes, Sign out with a pending change): focus starts on the safe button, the destructive button names its action, and Back closes the dialog.
- **Golden tests** at 1.0, 1.5 and 2.0 in EN and KN for Today, Status, Hours and Claim. One manual pass with TalkBack and the Google TTS Kannada voice on SCR-MP-04 (UX-A11Y-07) can wait while Kannada is deferred.
- **Colour:** status, freshness, verification and evidence states all use text and an icon; colour is never the only cue.

## For the design's other questions (UX view only)

- **Q4:** see B1.
- **Q5:** no UX difference, as long as the "status was updated at {time}" copy is kept.
- **Q7:** either a shared config read or a fixed 1/2/4 h plus "Until closing" is fine, if the web and Android offer the same list with end times. Never offer 24 h.
- **Q1–Q3:** each "Open on web" row needs the external-link icon and "Opens in your browser" for TalkBack.

## Files referenced

- `D:\Reevanth\Workspace\itsNearby-6-st060s6\Docs\design\ST-054-android-provider-mode.md`
- `D:\Reevanth\Workspace\itsNearby-6-st060s6\Docs\design\ST-053-provider-dashboard.md` (§12, §14)
- `origin/main:web/src/lib/copy-provider.ts`
- `D:\Reevanth\Workspace\itsNearby-6-st060s6\mobile\lib\l10n\app_en.arb`, `app_kn.arb`, `mobile\l10n.yaml`
- `D:\Reevanth\Workspace\itsNearby-6-st060s6\mobile\lib\features\customer\profile\hours_text.dart` (no overnight marker), `profile_view.dart`
- `D:\Reevanth\Workspace\itsNearby-6-st060s6\backend\src\Modules\Identity\ItsNearby.Modules.Identity\UserAccounts.cs:45`, `BusinessRoles.cs` (B1)
- `D:\Reevanth\Workspace\itsNearby-6-st060s6\backend\src\Modules\Provider\ItsNearby.Modules.Provider\Claims.cs` (SM-02 moves, `ClaimDto` without the dates, M4), `VerificationDecisions.cs` (reason codes), `BranchSchedules.cs` (`BranchLiveStatusDto` without open-now or close, M3)
