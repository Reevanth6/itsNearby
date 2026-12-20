# ST-054 product owner review of the design (2026-12-20)

I only read files while reviewing; this saved copy is the one file written. The `Docs/decision-log.md` entries this review needs are listed at the end. They should be written once the human owner answers.

Sources read: the design; 02 §5 SCR-MC-15 and §6 SCR-MP-01..11; 06 ADR-01; 01 §4 (PROV-01..07, §4.6, §4.7, §4.11) and §5 (CAT-01..07); 00 §6 traceability, D012 and D016; journeys J03–J06; 03 ARC-07.7, API-10.7, API-40.1 and API-40.18–40.23; backlog rows ST-050..054, ST-060, ST-062, ST-063, ST-070 and ST-087, and the "Later releases" table; DEC-031, DEC-045, DEC-052, DEC-053, DEC-054 and DEC-055; ST-053 design §12 (N2), §13, §14 and §26 (U7); ST-050 design (access table); `Docs/marketing/strategy.md` §3 and §10; `mobile/lib/core/app_mode.dart`; `UserAccounts.cs`. The role's lessons list is empty.

Release: R0 (2027-01-01) for m1–m3. ADR-01 names "create or claim a business", "hours, holidays, live status with expiry", "owner and branch manager" and "Flutter Android app" as a client. It does not say each screen must exist on both clients.

## Summary

| Q | Class | Recommended answer |
|---|---|---|
| Q1 wizard (SCR-MP-02) | **Gap** (02 lists it as a mobile screen; ADR-01 doesn't say which client) | **"Open on web" in R0**, linking to ST-053 slice f's `/provider/onboarding`. The Android wizard becomes a new R1 story. **PROPOSED — needs human PO approval** (it moves a listed mobile screen out of R0). |
| Q2 catalog (SCR-MP-05/06) | **Gap** (same reason) | **"Open on web" in R0** (ST-053 slice e). SCR-MP-05/06 become an R1 Android story, manual entry only. **PROPOSED — needs human PO approval.** Optional slices m4/m5 are written below in case the owner wants them in R0. |
| Q3 branch edits and operational status | **Specified** | **"Open on web"**. No SCR-MP screen covers branch details, contacts, service areas or operational status, and 02 §6 sends everything not listed to the web. |
| Q4 no provider role | **Specified** for the menu item (02 SCR-MC-15). **Gap** for claimants and draft creators, a bigger problem than the design states | Customer-mode account menu: "List your business", which opens web onboarding. Also open provider mode for a user who has a draft business or a claim (API-40.21), not only a role holder. Otherwise m3 and most of m1's verification card can't be reached. **PROPOSED — needs human PO approval and the architect (ARC-07.7.1).** |

---

## Q1. SCR-MP-02 claim-or-create wizard: on Android in R0, or "Open on web"?

**Class: Gap.** 02 §6 lists SCR-MP-02 as a mobile screen ("Heavy tasks … deep-link to the web dashboard … unless a mobile screen is listed below"). The ST-054 row cites `SCR-MP-*`. ADR-01 puts "create or claim" in R0 but doesn't say on which client. Dropping it from Android R0 is a scope change, so it needs the human PO.

Evidence for "Open on web":
- **The Android app may not be installable on launch day.**
  - `Docs/marketing/strategy.md` §3: a personal Play account created after 2023-11-13 needs a 14-day closed test with 12 testers. The plan is "Plan the launch on the web"; "The Android app is not the way in: every code and link opens a web page".
  - ST-087 (store release) is TODO and waits on the domain decision (OD-01).
  - R0 is 12 days away.
- **The web already owns the path.** DEC-054 item 1 made the web wizard ST-053's slice f, P0. My §13 Q1 answer for ST-053 said it must work at 360 px, so a provider can finish on a phone's browser. Marketing's "Provider listing that can be finished in a phone's browser" asks for the same.
- **The wizard would be the biggest client change in ST-054.** It is 8 steps, with an offline local draft, evidence upload, one-shot storefront GPS (LOC-05 and the ST-053 GPS helper rules) and the duplicate check. Building it twice before R0 puts J03/J04 at risk on both clients.

Recommended answer. **PROPOSED — needs human PO approval:**
- In R0, every "List your business", "Claim this business" and "Continue your draft" on Android opens the web onboarding (`/provider/onboarding`, or `/provider/claims/{id}` for an existing claim) in the system browser.
- Add an R1 story, "Android onboarding wizard (SCR-MP-02)", next to ST-101 (iOS), so both apps get it together. It keeps 02's rules, without "map" search (ADR-13).
- The user signs in again on the web with OTP. R0 has no app-to-web session handoff. Any one-time login link is for the architect and security-privacy to decide, not built on product say-so.
- Dependency: ST-053 slice f must be live, or the Android buttons have nowhere to go (AC-W2).

## Q2. SCR-MP-05/06 catalog list and offer editor on Android in R0?

**Class: Gap** (same reason as Q1). 02 §6 names "simple offers" as a quick task, ADR-01 R0 has "manual entry", and the ST-060 API is built.

Evidence:
- DEC-052 item 8 and my §13 Q2 answer give the web catalog to ST-053 slice e. Slice e is last in ST-053's order (a1 → a2 → b → f → c → d → e) and isn't started.
- Most of SCR-MP-05/06 is later work anyway:
  - templates: ST-202, R2;
  - photos: ST-203, R2;
  - promotion: ST-061;
  - "Copy to branches": DEC-052 item 8, after R0;
  - bulk "Reconfirm prices" and the one-tap confirm: ST-062.

  Only manual add/edit, price types, stock and the freshness badge are left.
- If the Android app isn't installable on day one (Q1), building the catalog on Android for R0 helps nobody at launch.

Recommended answer. **PROPOSED — needs human PO approval:**
- In R0, Android shows no catalog screen. The Today screen has "Offers and stock: Open on web", linking to the branch's catalog page from slice e. The link is hidden until that page exists.
- Add an R1 story, "Android catalog list and offer editor (SCR-MP-05/06)", manual entry only, with the same cuts as web slice e.
- **Watch ST-062:** its R0 "in-app" one-tap confirmation (SCR-MP-11, CAT-07) has no Android surface if the catalog is out. The ST-062 row should say R0 delivers it on the web. If the owner wants it on Android, it is a small separate slice.
- If the owner decides the other way: slices m4/m5 below. Their order is after m1–m3 and after ST-053 slice e, so both clients use the same copy and error handling.

## Q3. Branch profile edits and operational status: "Open on web" in R0?

**Class: Specified.**
- No SCR-MP screen covers branch details, contacts, service areas, location or operational status. 02 §6 sends anything not listed to the web.
- SCR-MP-04 covers live status and hours only. Temporary closure (01 §4.6) is an operational state, and DEC-054 item 3 sets its confirm step on the web.
- Keeping storefront GPS and the private address (LOC-05) off the phone also keeps design §5 simple.

Recommended answer:
- Yes, "Open on web" for each of these. Each link goes to that branch's or business's own web page, not the dashboard home.
- Show the links only to callers who can act: operational status for the owner only (§14), branch edits per `branch.profile.edit`. The API still decides (ID-03).

## Q4. A user without a provider role can't open provider mode

**Class: Specified** for the entry point. 02 SCR-MC-15, signed-in Account view: "'Switch to business mode' / 'List your business'". The first is for a role holder, the second for a user with no role.

**Gap: the problem is bigger than the design says.**
- `/me` sets `hasProviderAccess` only from business roles (`UserAccounts.cs:45`; ARC-07.7: "only if user holds any provider role").
- A draft's creator and a claimant hold **no role until approval**. ST-050 design: "its creator (`created_by`) while it has no OWNER"; claim routes are "the claimant only". The OWNER role is granted on APPROVED (01 §4.3, J03 step 8).
- So in the design as written:
  - **m3 (SCR-MP-03) can't be reached** by the only people who need it: NeedsInfo, Rejected/Appeal and Withdraw all happen before any role exists;
  - SCR-MP-01's "pending claim → read-only draft" state (PROV-02) can't be reached;
  - the verification card's Draft, Pending, Rejected and Needs info states can't be reached. A role holder's business is almost always Approved.

Recommended answer. **PROPOSED — needs human PO approval; the architect settles the shape:**
1. Customer mode, Account (SCR-MC-15), signed in:
   - a user with provider mode available sees "Switch to business mode";
   - any other user sees "List your business", which opens web onboarding (Q1).
   - A guest sees neither. They sign in first (return-to-action, ST-014).
2. **Provider mode opens for a user who holds a business role, or has a draft business they created, or has a claim that isn't WITHDRAWN or EXPIRED.**
   - Record this as sub-ID **ARC-07.7.1**, refining ARC-07.7's "any provider role".
   - The architect chooses the signal: a widened or separate `/me` flag (e.g. `hasProviderWork`) computed server-side, or the app calling API-40.1 and API-40.21.
   - `/me` must not expose more than a boolean.
3. Inside provider mode, SCR-MP-01's "no business" state is kept for a user whose last claim was withdrawn, expired or rejected past its appeal window, or whose role was removed. It shows "List your business or claim it", which opens the web (Q1).
4. Do not open provider mode for a user with nothing. An empty mode with one button adds nothing to the menu item.

---

## Check of the §2 scope table and §3 slices against the requirements

| Item | Verdict |
|---|---|
| SCR-MP-01 without the 7-day snapshot | **Correct** (ADR-01: provider analytics R2; DEC-054 item Q3). Never show zero or "coming soon" tiles. The attention list follows the web's R0 list (DEC-054), not 02's full list: reviews (ST-070), reports (ST-071), invitations (ST-102, R1) and stale stock/price counts (ST-062) come with their stories. ST-063's impact card joins later, on both clients. |
| SCR-MP-03 In | **Correct in scope, but can't be reached without Q4 item 2.** Appeal is shown under DEC-054 item 1, although ADR-01 lists appeals in R3. "Upload more evidence" needs a file picker and API-60.1 upload, new client work that the security review must see (it is not in design §5). |
| SCR-MP-04 In | **Correct, with three gaps:** (a) 02 SCR-MP-04 lists the **emergency availability toggle with hours**; the design's grid names only opening hours. (b) **API-40.10 replaces every schedule kind at once** (§14), so an Android grid that sends only OPENING would delete a branch's SERVICE and EMERGENCY hours. Either edit all kinds, or send the ones not shown back unchanged (AC-m2.4). (c) The emergency *phone* in 02 SCR-MP-04 is still open from ST-053 review N2; R0 has hours only. Record it, don't build it. |
| Durations | **Specified by DEC-054 item 2:** 1 h, **2 h preselected**, 4 h, "Until closing", at most 12 h, never 24 h (this overrides 02 SCR-MP-04's "24 h"). The design leaves out the default. For Q7 (architect) my view stays as DEC-054: both clients read the list from the server. |
| Offline queue | **Specified** for live status only (SCR-MP-04 "Offline"), with discard on expiry. The `setAt`-later-than-`queuedAt` drop and the per-account key are design additions I agree with (no invariant at stake; INV-06 is served). For Q6 my view is that special days are **not** queued (02 queues "status change" only). |
| SCR-MP-07, 08 out | **Correct** (ST-203 R2, ST-205 R2). |
| SCR-MP-09 out | **Out of ST-054, not out of R0.** DEC-053 gives the in-app inbox to ST-070 (R0, TODO), with claim and phone-change messages for owners. ST-070's row should say whether it builds the Android inbox. |
| SCR-MP-10 out | **Correct for ST-054.** Reading reviews comes with ST-070; replies are R1 (ST-104). |
| SCR-MP-11 out | **Correct for ST-054**, but see the ST-062 note under Q2. |
| Apply holidays to all branches | Correctly left out on Android (my §13 Q12: SCR-MP-04 doesn't list it). |
| m1–m3 order | Agreed. m1 must include Q4's entry rule and the web links, or m3 can't be reached. |

---

## Acceptance criteria per slice

These apply to every slice:
- Every string has EN and KN ARB keys. KN is a draft under DEC-031, marked for ST-106; no fluent review is required for R0.
- A business's or branch's `nameKn` is shown where set, with the English name as fallback.
- Times are in IST, in the app's locale.
- Touch targets are at least 48 dp. TalkBack labels exist, and text scales to 200 % without clipping (02 §5).
- The API enforces every rule. The UI only hides what the caller can't do.

### Cross-cutting: "Open on web" (Q1–Q3)

- **AC-W1** Given an owner on Today, when they tap "Edit branch details", "Offers and stock", or (owner only) "Close temporarily or permanently", then the system browser opens that branch's or business's own web page on the configured web origin. No token or phone number is put in the URL.
- **AC-W2 (edge)** Given a web page that isn't released yet (its config flag is off), then the app doesn't show that link. It never shows a link to a page that doesn't exist.
- **AC-W3 (role)** Given a branch manager, then "Close temporarily or permanently" isn't shown, and branch edits are offered only for their own branches.

### m1: entry, shell and Today (SCR-MC-15 item, SCR-MP-01)

- **AC-m1.1 (Q4)** Given a signed-in user with no role, no draft and no claim, when they open Account, then they see "List your business", which opens web onboarding. They don't see "Switch to business mode".
- **AC-m1.2 (Q4, ARC-07.7.1)** Given a signed-in user whose only link to a business is an open claim (SUBMITTED, IN_REVIEW, INFO_REQUESTED or REJECTED within 30 days) or a draft they created, then "Switch to business mode" is shown and provider mode opens.
- **AC-m1.3** Given a user with two businesses, when they use the switcher, then only branches from API-40.6b are listed. A branch manager sees only their own branches.
- **AC-m1.4** Given an owner of a VERIFIED business, then Today shows the verification card (Approved), the attention list, the live-status quick control and "Your listing is free forever" (ENT-01). No KPI or 7-day tiles are rendered (ADR-01).
- **AC-m1.5 (PROV-02)** Given a claimant whose claim is SUBMITTED, then Today shows the draft read-only with the banner "Changes stay private until verification is approved", plus a link to the claim status (m3).
- **AC-m1.6 (INV-06)** Given a branch whose live status expired, then the attention list shows "Not recently confirmed (last: Available, 3 h ago)", never "Available".
- **AC-m1.7** The attention list shows each of the DEC-054 web items when it applies: an unpublishable branch with its blockers, a location waiting for staff, missing hours, a claim needing information. Each item opens the screen or web page that fixes it.
- **AC-m1.8 (error)** Given the caller loses access to the chosen branch (403 or 404), then "This branch isn't available to you any more" is shown and the switcher reopens (DEC-054 item 7).
- **AC-m1.9 (edge)** Given a user whose role is removed while provider mode is open, then on the next `/me` the app returns to customer mode and shows no provider data. A signed-out deep link into provider mode opens sign-in.
- **AC-m1.10 (kn)** Given the `kn` locale, then the verification states, the attention items, the banner and the free-tier line render from KN keys.

### m2: live status and hours (SCR-MP-04; PROV-05, PROV-06, DEC-054 item 2)

- **AC-m2.1** Given an open branch, then three large buttons with text and icon (Available / Busy / Unavailable) and the durations from the server's list are shown: 1 h, **2 h preselected**, 4 h, "Until closing". 24 h is never offered. After a set, the screen shows "Expires at {time}" from the server's `expiresAt`, and TalkBack reads "Available, expires at 6:30 pm".
- **AC-m2.2 (edge)** Given the branch is closed now or has no hours, then "Until closing" is disabled with its reason. A refused set (422) shows the API's message.
- **AC-m2.3 (INV-06)** Given the status expires while the screen is open, then without a reload no button shows as active and "Not recently confirmed" appears. On return to the foreground the status is read again.
- **AC-m2.4 (data safety)** Given a branch with OPENING and EMERGENCY weekly hours, when the user edits Monday's opening hours and saves, then the EMERGENCY intervals are unchanged after the save (API-40.10 replaces every kind). The grid shows the emergency section ("Emergency service hours") when the branch has one, and can add one (02 SCR-MP-04 toggle).
- **AC-m2.5** The weekly grid allows up to 3 intervals a day (01 §4.6), overnight closes marked "next day", and "Closed" or "Open 24 hours". Overlapping intervals are refused on the form and by the API (400 `validation_failed`, each interval named), and the input is kept.
- **AC-m2.6 (error)** Given someone else saved the hours first, then the 412 keeps the user's edits on screen, re-reads, and says "This branch was changed elsewhere. Review and save again."
- **AC-m2.7** Given a holiday (CLOSED or special hours) for a future date or today, then it is listed from today on. A past date is refused. A future row has Delete, a past one doesn't. A note with a phone number is refused (422 `contact_details_not_allowed`, DEC-054 item 5).
- **AC-m2.8 (offline)** Given no connection, when the user taps Busy for 1 h, then "Pending – will send when online" is shown. When a request succeeds again in the foreground, it is sent with the same Idempotency-Key.
- **AC-m2.9 (offline, discard)** Each of these drops the queued change and tells the user, and nothing is sent:
  - the queued duration has passed;
  - the user signs out or switches account;
  - the server's `setAt` is later than `queuedAt` ("Your change wasn't sent: the status was updated on {time}");
  - any 4xx other than 429 (e.g. 409 for an UNMANAGED business), showing the problem's message.
- **AC-m2.10 (offline)** Hours and special-hours buttons say a connection is needed when offline, and nothing is queued for them.
- **AC-m2.11 (role, error)** Given an UNMANAGED business, then the status controls aren't offered (D037). Given 30 changes in an hour, then the 429 message is shown and the change stays queued until `Retry-After`.
- **AC-m2.12 (kn)** Given `kn`, then day names, "next day", "Closed", "Open 24 hours", the status buttons, durations, "Expires at {time}", the pending label and the discard messages render from KN keys.

### m3: claim status (SCR-MP-03; PROV-03, J03), reachable by AC-m1.2

- **AC-m3.1** Given a claim, then the timeline shows its `history[]` states and times from API-40.21. The reviewer's identity is never shown.
- **AC-m3.2** Given INFO_REQUESTED, then the request is shown. The claimant can add files (PDF/JPG/PNG, at most 10 MB each, at most 5) and a note, and send them (API-60.1 + API-40.22). A file over 10 MB or of another type is refused before upload. A file that fails the scan shows its reason and isn't attached.
- **AC-m3.3** Given REJECTED within 30 days and not yet appealed, then the reason code's text, the reviewer's note to the claimant, and Appeal are shown. The appeal reason is 20–2000 characters. Past the window or after one appeal, Appeal is gone, and a server refusal shows `appeal_not_allowed`'s message (PROV-03.2, DEC-054 item 1).
- **AC-m3.4** Given an open claim, when the claimant confirms Withdraw, then the claim shows WITHDRAWN. If nothing else is open, the next start shows the no-business state (AC-m1.1 / Q4 item 3).
- **AC-m3.5 (edge)** Given the claim is in CONFLICT_REVIEW, then only "Another claim is under review for this business. Our team will contact you." is shown, with no claimant details.
- **AC-m3.6 (error)** Given no connection, then the actions say a connection is needed and nothing is queued. Given a 404 (not the caller's claim), then the shared "isn't available to you" message is shown.
- **AC-m3.7 (kn)** Given `kn`, then the timeline states, reason codes, action labels and file errors render from KN keys.

### m4/m5 (only if the owner puts SCR-MP-05/06 into R0, against my Q2 recommendation)

- **AC-m4.1** The catalog list shows the selected branch's offers only (CAT-01.1), each with name, price, stock badge and the freshness state (all five for providers, DEC-052 item 1). The filters are in stock, stale and unpublished. Template, import, photos, promotion and "Copy to branches" aren't shown (R0 cut rule).
- **AC-m4.2 (error)** A price type the category refuses shows `price_type_not_allowed`. QUOTE hides the amount and saves none (AC-CAT-02).
- **AC-m5.1 (CAT-06)** Given a stock-only change, then only `stock_confirmed_at` changes, and the price's freshness is unchanged.
- **AC-m5.2 (PROV-02)** Given an unverified business, then Publish is disabled with its reason.
- **AC-m5.3 (kn)** Every ST-060 §19 error code has EN and KN copy.

---

## Hand-offs and decision entries to write once the owner answers

- **Human PO:** approve or reject Q1 (wizard on web in R0, Android wizard in R1), Q2 (catalog on web in R0, Android catalog in R1) and Q4 (ARC-07.7.1: claimants and draft creators can open provider mode).
- **Decision log** (one DEC, e.g. "ST-054: Android provider mode's R0 scope", items Q1–Q4): write it on a normal branch after the owner decides. Nothing is logged yet, because this review was read-only.
- **Architect:**
  - Q4's signal (`/me` boolean vs API-40.1/40.21 calls);
  - Q5;
  - Q7 (my view: read the durations from the server, as DEC-054);
  - AC-m2.4's handling of every schedule kind under API-40.10's full replace.
- **Security-privacy:** m3's evidence upload from Android (file picker, API-60.1), which is missing from design §5. Q4's `/me` field must reveal no more than a boolean.
- **UX-localization:** the "Open on web" link copy, the menu item, the discard messages, and the emergency section on the phone grid.
- **Backlog, after the owner answers:**
  - ST-054 row: m1–m3 scope and ARC-07.7.1;
  - new R1 rows for the Android wizard and the Android catalog;
  - ST-062 row: R0 one-tap confirmation is web-only unless the owner says otherwise;
  - ST-070 row: whether it builds SCR-MP-09 on Android;
  - ST-086: ARC-07.7.1.
- **Tester:** these ACs go to the coverage map. AC-m1.2 and AC-m2.4 are the two that need a test which would fail on the design as written.
