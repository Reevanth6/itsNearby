# itsNearby — V1 Functional Requirements (Detailed)

| Field | Value |
|---|---|
| Document | 01_Functional_Requirements_V1 |
| Product (working name) | itsNearby — Bengaluru-first local product, shop and service discovery |
| Sources | `Bengaluru_Local_Discovery_V1_PRD.docx` (D001–D030), `Bengaluru_Local_Discovery_V1_System_Architecture.docx` (A-01..A-14), `Bengaluru_Local_Discovery_V2_Decisions_031-038_Requirements.docx` (D031–D038, D038 revised) |
| Target stack | ASP.NET Core (.NET 8 LTS) modular monolith + background worker; PostgreSQL/PostGIS; Next.js (customer SSR + provider/admin dashboard); Flutter (Android/iOS) |
| Status | Implementation baseline. Source decisions are binding. Values labelled **Build default (provisional)** are NOT confirmed product decisions; they exist so development can proceed and must be replaced when the referenced open item (OD-xx / A-xx / V2-open) is closed. All provisional values MUST be configuration, not code constants. |

## 0. Conventions

- **Priority**: P0 = launch blocking; P1 = V1 target, may be staged; P2 = post-V1. Unmarked = P0.
- **IDs**: Source IDs (ID-01, LOC-03, SRCH-04, ...) are retained verbatim. Sub-requirements append `.n` (e.g. `SRCH-03.2`). New requirements with no direct source ID use module prefix + `X` (e.g. `ID-X1`) and cite their source decision.
- **MUST / MUST NOT / SHOULD** per RFC 2119.
- **AC** = acceptance criterion in Given/When/Then form. ACs are minimum tests, not the full suite.
- **PROVISIONAL(ref)** = Build default (provisional), with the open item it depends on.
- All timestamps are server-generated UTC (`timestamptz`); display in `Asia/Kolkata`.
- All IDs are server-generated UUIDs. Clients never choose IDs of authoritative records.
- Errors use `application/problem+json` with stable `code`, `correlationId`, and `errors[]` (field-level).

### 0.1 Non-negotiable invariants (apply to every module)

| Inv | Rule | Source |
|---|---|---|
| INV-01 | No booking, appointment, checkout, payment gateway, transaction processing, delivery or in-app customer–provider chat in V1. | D001, PRD 1.2 |
| INV-02 | Subscription / entitlement / payment state MUST NOT be an input to organic ranking. Future sponsored content is separately labelled and cannot alter organic score. | D010, D023, D031 |
| INV-03 | Private service-area address/coordinates MUST NOT appear in any public API payload, search result, map pin, push/SMS/WhatsApp body, analytics export, or log. | D008, LOC-05 |
| INV-04 | Pending/unverified claimants cannot publish changes to a public listing. | D004, D016 |
| INV-05 | Third-party data (ratings, places) is stored separately with provenance and never merged into first-party reviews or presented as confirmed stock/price. | D002, REV-03 |
| INV-06 | Stale data (status, stock, price) is never presented as current. | D012, D017 |
| INV-07 | OTP review ≠ verified purchase; contact click ≠ call/sale/lead. | D007, D022 |
| INV-08 | Ownership transfer (normal path) requires recorded approval by the existing verified owner after re-authentication; silence/expiry/rejection never grants ownership. | D038 (revised) |
| INV-09 | Authorization is enforced server-side per request against tenant (business), branch and operation; UI state is never trusted. | ID-03 |
| INV-10 | The permanent free tier and core discovery/contact features are never removed for non-payment. | D023, D031 |

---

## 1. Identity & Access (ID)

### 1.1 Requirements

| ID | Requirement |
|---|---|
| ID-01 | Guests can search and view public listings without authentication. **Call (phone numbers) and Directions require sign-in** (ADR-12, supersedes D011). |
| ID-01.1 | Endpoints `GET /v1/search`, `GET /v1/search/suggestions`, `GET /v1/branches/{id}`, `GET /v1/businesses/{id}`, `GET /v1/categories`, `POST /v1/reports`, `POST /v1/analytics/events` MUST be callable without a session. For guests, responses omit phone numbers and return `contactAccess: "SIGN_IN_REQUIRED"`. `POST /v1/events/contact-click` requires a session (ADR-12). |
| ID-01.2 | Guest public endpoints are protected by anonymous rate limits (per IP + per anonymous device ID). PROVISIONAL(OD-06, A-05): search 60 req/min/IP, branch detail 120 req/min/IP; exceeding returns `429` with `Retry-After`. |
| ID-01.3 | Guest device receives an opaque anonymous `installationId` (mobile) / first-party cookie `anon_id` (web) used only for rate-limiting, local sync and aggregated analytics. |
| ID-02 | Mobile-OTP authentication is required only for gated features: reviews, synced saves/locations, alerts, claims, provider dashboard, staff acceptance, admin. |
| ID-02.0 | Account creation requires confirming "I am 18 or older" and accepting the current Terms and Privacy Notice (versioned consents `AGE_18_PLUS`, `TERMS`, `PRIVACY`). Under-18s may use guest features only (05 LEG-02, LEG-04). |
| ID-02.1 | Phone numbers are normalized to E.164. V1 accepts Indian mobile numbers only (`+91` followed by 10 digits starting 6–9). |
| ID-02.2 | OTP challenge rules (see 1.2). |
| ID-02.3 | First successful verification of a new phone creates `User(status=ACTIVE)` and emits `UserRegistered`. Existing user: new session. |
| ID-02.4 | The API MUST NOT reveal whether a phone is registered (identical response for challenge request regardless). |
| ID-02.5 | OTP values are never logged, never returned by API, stored only as salted hash (HMAC-SHA256 with server secret). |
| ID-X1 | Sessions (see 1.3). |
| ID-03 | One User can concurrently hold Customer, Owner (per business) and Staff (per branch) roles. Branch-level RBAC enforced on API and application services. |
| ID-03.1 | Permission evaluation input: `(userId, operation, businessId, branchId?)`. Output: allow/deny + reason code. Deny returns `403 FORBIDDEN_SCOPE` (or `404` for resources whose existence must not be disclosed, e.g. other business's drafts). |
| ID-03.2 | Every mutating provider endpoint derives `businessId/branchId` from the target resource in DB, never from client-supplied scope alone (BOLA/IDOR protection). |
| ID-04 | Owner can invite staff, remove staff, change scoped roles; controlled ownership transfer. |
| ID-04.1 | Invitations: owner (or branch manager with `staff.manage` on that branch) invites by phone; invitation token valid PROVISIONAL 7 days; acceptance requires OTP login with the invited phone; single-use. |
| ID-04.2 | A user cannot grant permissions they do not hold, nor grant Owner via invitation (privilege escalation guard). |
| ID-04.3 | Ownership transfer follows D038 revised (Section 4.9): existing verified owner must approve after step-up re-authentication; otherwise ownership unchanged and event audited. Support exception path is P1 behind feature flag `ownership.supportException`. |
| ID-04.4 | Owner cannot remove the last Owner of a verified business except via transfer or account closure (closure → Unmanaged per D036; V1 stores `management_state` field). |
| ID-05 | Account/privacy controls: profile (display name, preferred language), saved locations, notification preferences, consents, deletion request. |
| ID-05.1 | Deletion request: user confirms with fresh OTP; state `Requested → Processing → Completed`. Within PROVISIONAL 30 days (OD-11): personal data deleted or anonymized; reviews retained as "Former user" anonymized only if retention policy permits, otherwise removed; audit events retain pseudonymous actor ID. |
| ID-05.2 | If the user is sole Owner of a verified business, deletion is allowed (D036): roles revoked, business becomes `management_state=UNMANAGED`, business operational state unchanged. |
| ID-05.3 | Data export of own data (P1). |

### 1.2 OTP rules

| Rule | Value |
|---|---|
| Code | 6 numeric digits, CSPRNG |
| Validity | PROVISIONAL(OD-05) 5 minutes |
| Max verify attempts per challenge | PROVISIONAL 5; then challenge `LOCKED` |
| Resend cooldown | PROVISIONAL 30 s; max 3 resends per challenge |
| Challenges per phone | PROVISIONAL 5 / hour, 10 / 24 h, counted in each of three lanes (DEC-096): codes asked from a session; sign-in codes from a device that has signed in for the phone before; every other sign-in code |
| Challenges per IP | PROVISIONAL 20 / hour |
| Challenges per device | PROVISIONAL 10 / hour |
| Phone lockout | after 3 locked challenges in 24 h → 1 h block, in the lane the challenges were asked in (DEC-096) |
| Replay | A challenge is single-use: on success state → `CONSUMED`; any subsequent verify fails `OTP_INVALID` |
| Channel | WhatsApp Business API authentication template (DEC-061). SMS is not used at launch; it is a deferred extension (DEC-061) that would become the fallback when WhatsApp delivery fails. Gateway outage → `503 OTP_UNAVAILABLE` with user-friendly message, guest features unaffected |
| Bot protection | Device attestation / CAPTCHA challenge after rate threshold (vendor PROVISIONAL OD-05) |

**OTP challenge state machine**

```
CREATED -> SENT -> (CONSUMED | EXPIRED | LOCKED)
CREATED -> SEND_FAILED -> (retry by resend) SENT
```

| Error code | HTTP | When |
|---|---|---|
| `OTP_INVALID` | 400 | Wrong, consumed or unknown challenge (same code for all, no oracle) |
| `OTP_EXPIRED` | 400 | Past validity |
| `OTP_LOCKED` | 429 | Attempts exhausted |
| `OTP_RATE_LIMITED` | 429 | Phone/IP/device limit; includes `Retry-After` |
| `PHONE_INVALID` | 400 | Fails E.164/India mobile validation |
| `OTP_UNAVAILABLE` | 503 | Gateway down |

AC-ID-02.a: Given a challenge, when the correct code is submitted after 5 min, then `OTP_EXPIRED` and no session.
AC-ID-02.b: Given a consumed challenge, when the same code is resubmitted, then `OTP_INVALID`.
AC-ID-02.c: Given 5 wrong codes, when a 6th (even correct) is submitted, then `OTP_LOCKED`.
AC-ID-02.d: Given 6 challenge requests in 1 hour for one phone, then the 6th returns `429` with `Retry-After`.
AC-ID-02.e: Given an unregistered and a registered phone, when challenges are requested, then responses are byte-for-byte equivalent in shape and status.

### 1.3 Sessions (ID-X1)

| Item | Rule |
|---|---|
| Tokens | Short-lived access token (JWT, PROVISIONAL 15 min) + rotating opaque refresh token (PROVISIONAL 30 days sliding, 90 days absolute). Web: refresh token in `HttpOnly; Secure; SameSite=Lax` cookie. Mobile: secure storage (Keychain/Keystore). |
| Rotation | Each refresh issues a new refresh token; reuse of a rotated token revokes the whole token family (theft detection). |
| Revocation | Logout revokes current session; "log out all devices" revokes all. Role removal takes effect within access token lifetime; sensitive provider operations re-check role from DB each request. |
| Step-up | Ownership transfer approval, owner removal, staff Owner grant, account deletion, admin decisions require OTP within last PROVISIONAL 5 min (`step_up_at`). Otherwise `401 STEP_UP_REQUIRED`. |
| Admin/moderator | Additional factor required (PROVISIONAL: TOTP authenticator) + session max 12 h; IP allow-list optional. |
| Session list | User can see active sessions (device, approx. last-seen time; no precise location) and revoke. |

### 1.4 Roles

| Role | Scope | Notes |
|---|---|---|
| Guest | none | anonymous |
| Customer | self | any authenticated user |
| Owner | business | requires approved claim/verification; all branches of business |
| Branch Manager | branch(es) | delegated; staff mgmt only if granted `staff.manage` |
| Catalog Editor | branch(es) | offers, imports, media; no ownership/verification/contacts change |
| Moderator | platform | reviews, reports, verification cases, appeals |
| Platform Admin | platform | taxonomy, verification policy, entitlements, flags; reason-coded audit |
| Support Agent | platform | reads support cases; reviewer on V2 ownership-transfer exceptions (03 §4.5) |
| Billing Admin (V2) | platform | price catalog, plans, coupon campaigns/batches, postpaid and refund decisions (04 §18–§19, D039/D040) |

**Platform staff vs business roles (clarified 2026-11-28).** Owner, Branch Manager and Catalog Editor are **business roles**: anyone who signs in can register a business, and becomes its Owner only after the claim is approved. They are **not** admins and cannot see other businesses. Moderator, Platform Admin, Support Agent and Billing Admin are **platform staff roles** for the itsNearby team. Nobody can sign up into them:
- Only a Platform Admin can grant or revoke them (step-up, audited `ROLE_GRANTED`/`ROLE_REVOKED`).
- The **first** Platform Admin is created once at deployment by a one-time, audited bootstrap command, never by an API.
- Staff sign-in needs OTP plus TOTP (§1.3).
- **Build default (provisional):** at least **2** Platform Admins at all times, because two-person rules need a second approver. There is no maximum.
- One person may hold several staff roles, except that a coupon campaign's creator and its approver must be different people (V2-CPN-02).
- A staff member who also owns a business must not moderate or decide anything about that business (conflict of interest; blocked in code).

Staff roles are "Branch Manager" and "Catalog Editor"; an owner may additionally toggle fine-grained permissions (below) per assignment.

### 1.5 RBAC permission matrix

Legend: Y = allowed; S = own scope only (assigned branch / own data); D = if delegated by owner; N = denied; A = with audit reason code.

| Operation (permission key) | Guest | Customer | Owner | Branch Mgr | Catalog Editor | Moderator | Admin |
|---|---|---|---|---|---|---|---|
| search / view public listing | Y | Y | Y | Y | Y | Y | Y |
| view public phone, directions (ADR-12) | N (sign-in prompt) | Y | Y | Y | Y | Y | Y |
| submit report (`report.create`) | Y (rate-limited) | Y | Y | Y | Y | Y | Y |
| save business / history (local) | Y | Y | Y | Y | Y | Y | Y |
| synced saves, saved locations, alerts | N | S | S | S | S | S | S |
| create/edit own review (`review.write`) | N | Y | Y (not on own business) | Y (not own branch) | Y (not own branch) | Y | Y |
| create business draft (`business.create`) | N | Y | Y | Y | Y | N | Y |
| submit claim (`claim.create`) | N | Y | Y | Y | Y | N | N |
| edit business profile (`business.edit`) | N | N | S | N | N | N | A |
| create/archive branch (`branch.create`) | N | N | S | N | N | N | A |
| edit branch contact/hours/location (`branch.edit`) | N | N | S | S | N | N | A |
| set live status (`branch.status`) | N | N | S | S | D | N | N |
| offers CRUD, stock/price confirm (`catalog.write`) | N | N | S | S | S | N | A |
| imports (`catalog.import`) | N | N | S | S | S | N | N |
| media upload/approve (`media.write`) | N | N | S | S | S | N | A |
| reply to review (`review.reply`) | N | N | S | D | N | N | N |
| view provider analytics (`analytics.view`) | N | N | S | S | D | N | Y |
| notification preferences (provider) | N | N | S | S (own) | S (own) | N | N |
| invite/remove staff (`staff.manage`) | N | N | S | D (cannot grant Mgr above self) | N | N | A |
| initiate ownership transfer / approve | N | N | S (approve, step-up) | N | N | N | N |
| support-exception transfer decision | N | N | N | N | N | N | A (2 reviewers, P1) |
| moderation queue, decide report/review | N | N | N | N | N | Y | Y |
| verification decision | N | N | N | N | N | Y (A) | Y (A) |
| view verification evidence | N | N | S (own claim) | N | N | Y (A, access logged) | Y (A) |
| taxonomy approve/edit | N | N | propose | propose | propose | N | Y (A) |
| entitlements, feature flags | N | N | view own | N | N | N | Y (A) |
| view audit log | N | N | own business summary (P1) | N | N | restricted | Y |
| suspend business/user | N | N | N | N | N | propose | Y (A) |

AC-ID-03.a: Given staff assigned to branch A, when `PUT /v1/provider/branches/{B}/hours`, then `403` regardless of UI state, and an audit `AUTHZ_DENIED` event is recorded.
AC-ID-03.b: Given a Catalog Editor, when calling `PATCH /v1/branches/{id}` to change public phone, then `403`.
AC-ID-04.a: Given a Branch Manager with `staff.manage`, when inviting someone as Owner, then `403 PRIVILEGE_ESCALATION`.
AC-ID-05.a: Given a deletion request, when processed, then the user's phone, name, saved locations, history, alerts are deleted/anonymized and only documented retention records remain.

---

## 2. Location (LOC)

| ID | Requirement |
|---|---|
| LOC-01 | Location sources: device GPS (explicit permission, foreground only), manual area/locality search, saved Home/Work/Other, location in the query text. **No map pin selection** (ADR-13). |
| LOC-01.1 | App MUST request location permission only on user action ("Use my location"), never at cold start without context. |
| LOC-01.2 | No background location (`ACCESS_BACKGROUND_LOCATION`/"Always" MUST NOT be requested). |
| LOC-01.3 | Denied/unavailable GPS: show manual selector; discovery never blocked. Default origin if nothing chosen: PROVISIONAL Bengaluru city centre (12.9716, 77.5946) with banner "Showing results around Bengaluru — set your area". |
| LOC-01.4 | Device coordinates are client-provided per request; server MUST NOT persist raw device coordinates linked to a user. Search events store origin coarsened to PROVISIONAL ~1 km grid (H3 res 8 or geohash-6). |
| LOC-01.5 | Locality gazetteer: curated Bengaluru localities with EN/KN names, aliases and centroid/polygon (admin-managed). |
| LOC-01.6 | Origin outside Bengaluru service boundary (PROVISIONAL BBMP + metro buffer polygon, OD-02): allow search, show notice "itsNearby currently covers Bengaluru", with the nearest area served and one tap to search near it (DEC-104). |
| LOC-01.7 | **Web approximate-area hint** (approved 2026-11-27). When a web visitor has no chosen, saved or last-used location, or has declined browser location, the server resolves the request IP to an approximate city/area using an **offline IP-geolocation database** (adapter `IIpGeolocator`, no external call per request). If the result is inside the Bengaluru boundary, the origin becomes the centroid of the nearest locality, with the chip "Approximate area: {locality} · Change". Otherwise it falls back to LOC-01.3. The IP and the derived point are used for that request only: never stored, never logged beyond the existing IP hash, never linked to a user. Mobile does not use IP location. |
| LOC-01.8 | **Remember last-used location** (approved 2026-11-27). The last origin the user explicitly chose (locality, map pin, saved place or one-shot GPS fix) is stored **on the device only** (mobile secure storage / web `localStorage`, schema-versioned) as `{source, localityId?, point rounded to 3 dp, label, chosenAt}`. On next open the app reuses it with the chip "{label} · last used", and **does not** re-read GPS automatically. Tap "Use current location" for a fresh fix. A remembered GPS fix older than PROVISIONAL 24 h shows "Location may have changed – update?". It is cleared by "Clear location data" in settings, by sign-out on shared web devices, and on account deletion. Never synced to the server unless the user saves it as a saved location (LOC-02). |
| LOC-01.9 | **Origin precedence** for a search: location in query text (SRCH-03.1) > location chosen in this session > last-used location (LOC-01.8) > default saved location (`isDefault`) > web approximate area (LOC-01.7) > Bengaluru centre (LOC-01.3). The chip always shows which source is in use. |
| LOC-02 | Saved locations: guest local-only; signed-in synced with create/rename/delete. |
| LOC-02.1 | Fields: `label` enum HOME/WORK/OTHER, `name` (1–40 chars, required for OTHER), `point` (lat −90..90, lon −180..180, must be inside service boundary + 50 km), optional `localityId`. Max PROVISIONAL 10 per user; only one HOME and one WORK. |
| LOC-02.2 | Saved locations stored encrypted at rest (column-level) or under restrictive access; never exposed to providers or analytics. |
| LOC-03 | Adaptive radius 5 → 10 → 20 → 50 km with user override (see 3.4). |
| LOC-04 | Citywide Bengaluru discovery independent of verified-provider coverage; third-party potential sellers allowed where verified coverage is absent, distinctly labelled unverified. |
| LOC-05 | Service-area providers match on coverage; private address/coordinates never exposed (INV-03). |
| LOC-05.1 | Public projection for SERVICE_AREA_ONLY branch: no `point`, no address lines; exposes `coverage` as locality names list and/or generalized polygon (simplified, PROVISIONAL tolerance ≥ 500 m, never centered on private point); distance shown as "Serves your area" not km. |
| LOC-05.2 | Distance computations for service-area branches MUST NOT allow trilateration: API never returns numeric distance to a private point. |
| LOC-05.3 | Automated privacy regression tests assert absence of private fields in all public DTOs, map pins, notifications, exports and logs. |

AC-LOC-01: Given denied GPS, when the user picks "Indiranagar" manually, then results use Indiranagar centroid.
AC-LOC-01.7: Given a first-time web visitor whose IP resolves to Bengaluru and who declines browser location, then results use the nearest locality centroid, the chip reads "Approximate area: … · Change", and no IP or point is persisted (log and DB scan).
AC-LOC-01.8: Given a user who chose "HSR Layout" yesterday, when the app reopens, then search uses HSR Layout with the chip "HSR Layout · last used" and no location permission prompt or GPS read occurs.
AC-LOC-02: Given saved Work selected, then results use Work and Home is unchanged.
AC-LOC-05: Given a service-area-only listing, when fetched via any public endpoint, then no precise address or coordinates are present (JSON schema + grep test).

---

## 3. Search & Ranking (SRCH)

### 3.1 Requirements

| ID | Requirement |
|---|---|
| SRCH-01 | Universal search box covering products, brands/models, categories, providers (by name), and service intent. |
| SRCH-01.1 | Exact catalog matches rank ahead of potential sellers for precise model queries. |
| SRCH-01.2 | Typeahead suggestions `GET /v1/search/suggestions?q=&lang=` return up to 8 items typed `CATEGORY | ITEM | BRAND | PROVIDER | LOCALITY | RECENT`; p95 ≤ 150 ms PROVISIONAL; min 2 chars (1 Kannada grapheme cluster). |
| SRCH-02 | English, Kannada, mixed (code-switching), transliteration (Kannada in Latin script and vice versa), synonyms, spelling suggestions. Query language independent of UI language. |
| SRCH-03 | Extract explicit location and service intent; preserve meaning under uncertainty. |
| SRCH-03.1 | Text location ("near Whitefield", "Whitefield alli", "ವೈಟ್‌ಫೀಲ್ಡ್") overrides device/saved location for that query; response field `interpretedLocation` with `source=QUERY_TEXT` and chip "Showing near Whitefield ×" (removable). |
| SRCH-03.2 | If interpretation confidence < PROVISIONAL 0.7 (A-09), do not apply silently: show "Did you mean …?" and run with literal keywords. |
| SRCH-03.3 | Stores `interpretationConfidence` per component (category, item, brand, location). |
| SRCH-04 | Organic ranking by relevance, coverage/proximity, freshness, trust, quality; never subscription (INV-02). |
| SRCH-04.1 | Ranking function signature MUST NOT accept entitlement/plan inputs; a unit test asserts the ranking feature vector contains no entitlement field and that results are identical across plan changes. |
| SRCH-05 | Result labelling: EXACT_OFFER vs POTENTIAL_SELLER vs PROVIDER vs CATEGORY_PROVIDER (3.3). |
| SRCH-06 | **List only** (ADR-13, no map view). Preserve query, filters, scroll, radius and sort across profile visits (back), app backgrounding and reload. |
| SRCH-07 | ~~Map pan/zoom and "Search this area"~~ **Removed (ADR-13).** |
| SRCH-08 | Filters (3.5). |
| SRCH-X1 | Public search MUST NOT return unpublished, draft, suspended, archived, or expired offers/branches. Index updated via outbox; lag target PROVISIONAL p95 ≤ 60 s; index repair job available. |
| SRCH-X2 | Degradation: parser failure → keyword search; third-party adapter failure/rate limit → first-party only with notice "Some nearby businesses may be missing". |
| SRCH-X3 | Pagination: cursor-based, page size default 20, max 50. Clients use **infinite scroll**: the next page is prefetched when the user is ~5 cards from the end. Order is stable across pages (keyset cursor, 07 SR-5). At the end of the current radius the list shows "Widen search to {next} km" (until 50 km), then the empty-state guidance. |
| SRCH-X4 | Anti-scraping depth caps (approved 2026-11-27): **guests 10 pages (200 results)**, after which the list shows "Sign in to see more results" (API `401 sign_in_required` for the next cursor). **Signed-in users up to 1,000 results** (the ranking candidate limit, 07 §4.2) under per-user rate limits. Plus rate limits and bot detection. |

### 3.2 Query pipeline

| Step | Behaviour |
|---|---|
| 1 Input validate | `q` 1–120 chars after trim; strip control chars; reject > 120 with `QUERY_TOO_LONG`. Empty `q` + `categoryId` allowed (browse). |
| 2 Normalize | Unicode NFKC; lowercase Latin; collapse whitespace; normalize Kannada ZWJ/ZWNJ; strip punctuation except `- . /` inside alphanumeric tokens (model numbers); unit normalization (`1200 mm` = `1200mm`, `1.5 ton` = `1.5ton`). |
| 3 Script detect + tokenize | Per token: Latin / Kannada / digit. Mixed allowed. |
| 4 Transliterate | Kannada ↔ Latin candidate generation (dictionary + rule-based); keep both forms. |
| 5 Location extraction | Match gazetteer locality names/aliases (EN, KN, transliterated) and patterns (`near X`, `in X`, `X alli`, `X hatra`). Remove from keyword set when confidence ≥ threshold. |
| 5a Filler phrases (approved 2026-11-27) | Phrases meaning "close to me" with **no place name** (`near by`, `nearby`, `near me`, `close by`, `around me`, `ಹತ್ತಿರ`, `ಹತ್ರ`, `hatra`, `hattira`, `pakka`, admin-extendable as `search_synonyms.kind = FILLER`) are **removed** from the keywords. The search uses the current origin (LOC-01.9). They never become keywords or a location. Example: "silk saree near by" → keywords "silk saree", origin = current. |
| 5b Joined / split words (approved 2026-11-27) | `search_synonyms.kind = COMPOUND` maps joined and split forms both ways (`tooth brush ⇄ toothbrush`, `silk saree ⇄ silksaree`, `bharatanatyam ⇄ bharata natyam`), admin-managed. Applied before matching, so either form finds the same results. |
| 5c Rental words (ST-113, approved 2026-12-25) | "on rent", "for rent", "rental", "on hire" and the like (`search_synonyms.kind = RENTAL`) beside something a category rents out (`category_rented_items`) mean that thing **rented**: only the categories that rent it out are searched, and the rental words leave the keywords. A house, flat or room finds PGs, hostels and service apartments, never single homes (RENT-09, 08 §5 Q5). With a rental word, no category is offered for a misspelling unless it rents the thing out. |
| 5d Shop words (DEC-110) | "shop", "store", "showroom", "dealer" and "ಅಂಗಡಿ" (`search_synonyms.kind = SHOP`) ask for shops (§3.3). They leave the keywords when other words remain and each is one the catalog knows or a common one ("for", "near"); else they may be part of a name ("Lakshmi store") and stay. |
| 6 Alias/synonym expansion | `category_aliases` (locale, normalized_alias) → canonical category IDs (e.g. "nalli repair", "ನಲ್ಲಿ", "tap repair" → Plumbing/Tap repair). Brand/model alias table. |
| 7 Spelling | pg_trgm similarity ≥ PROVISIONAL 0.4 against vocabulary when zero/low results; returns `didYouMean`. When nothing is found at all, other words are searched, at most two tries (DEC-110): misspelt words corrected and the shop word left out of a name; then also without the words the catalog doesn't know. When the catalog knows none of them, the words that no offer is named with are left out instead ("toor dal urgent" finds "toor dal"). The page says so (`searchedFor`). |
| 8 Intent classify | `PRODUCT | SERVICE | PROVIDER_NAME | CATEGORY_BROWSE | MIXED` with confidence (rule-based in V1; optional lightweight model P1). |
| 9 Retrieval | (a) First-party exact offers: FTS (`tsvector` GIN) + trigram on item canonical name/brand/model/attributes + geo predicate. (b) First-party providers by category/name. (c) Third-party potential sellers via licensed adapter (only if (a)+(b) insufficient or category supports it). |
| 10 Geo filter | Storefront: `ST_DWithin(public_point, origin, r)`. Service-area: `ST_Covers(coverage, origin)` (radius irrelevant; coverage must contain origin). Hybrid: either. |
| 11 Rank | Section 3.6. |
| 12 Assemble | Group/ordering by result kind priority, attach labels, disclaimers, source attribution, freshness; privacy projection. |
| 13 Log | Privacy-minimized `SearchEvent`: normalized query, intent, coarse origin, radius used, result counts by kind, anon session ID; no user ID for analytics stream. |

### 3.3 Result kinds

| `resultKind` | Meaning | Mandatory display | Must not |
|---|---|---|---|
| `EXACT_OFFER` | Provider-published branch offer matching requested item attributes | price (by type), stock status + "confirmed X ago", verified badge if provider verified, branch name, distance/coverage | show stale stock as "In stock" |
| `PROVIDER` | First-party branch matching service/category intent (services or category without item match) | categories, live status (if fresh), hours/open-now, starting price if any | — |
| `POTENTIAL_SELLER` | First-party or third-party business that may carry item; availability not confirmed | label "May sell — availability not confirmed", source label (e.g. "From Google" per OD-04 attribution), no price | imply stock, price, or exact model |
| `CATEGORY_SUGGESTION` | Category / did-you-mean chip | — | — |

Ordering rule (DEC-114): each result has one place, and scores are compared only inside a place. (1) An `EXACT_OFFER` that names what was asked for: every word is in its title, brand or model (a word that names a category the offer is in counts, beside another word), it is of the brand and model asked for, or nothing was typed. (2) A `PROVIDER` in a category the words name, or searched for by its name; every `PROVIDER` when they name none. (3) An `EXACT_OFFER` in a category the words name; when they name none, one with the words anywhere in its text. (4) The other offers and providers. (5) `POTENTIAL_SELLER`, always last. Clients head (1) "Confirmed by providers", (2) "Businesses and services", (3) and (4) "Related results", (5) "Businesses that may sell this". With the price sort every offer has place 1. Third-party results never precede first-party results of equal or higher relevance. **A query that asks for shops** (§3.2 5d) and names no brand lists its shops first (those with premises within the radius), then the businesses that only come to you, each once and as `PROVIDER`, then the offers of others (DEC-110); not with the price sort. PROVISIONAL(OD-08): third-party results capped at 40% of a page and at most 20 per query.

Response shape (normative fields): `query{raw, normalized, intent, interpretedLocation{name, source, confidence}, didYouMean?, searchedFor?}`, `radius{requestedKm, usedKm, expanded:bool, mode:AUTO|MANUAL}`, `results[]`, `nextCursor`, `notices[]` (e.g. `THIRD_PARTY_UNAVAILABLE`, `RADIUS_EXPANDED`, `OUTSIDE_COVERAGE`).

### 3.4 Radius expansion algorithm (LOC-03)

```
steps = [5, 10, 20, 50] km
if user set manual radius R: search exactly R (allowed values 1, 2, 5, 10, 20, 50); no auto expansion; mode=MANUAL
else:
  for r in steps:
     results = retrieve(r)   # first-party exact + provider; service-area via coverage
     if sufficient(results): break
  mode=AUTO, usedKm=r, expanded = (r > 5)
sufficient(results) := count(first-party results with relevance >= MIN_REL) >= MIN_COUNT
                       OR count(EXACT_OFFER with relevance >= MIN_REL) >= MIN_EXACT
PROVISIONAL(OD-08, A-09): MIN_COUNT = 10, MIN_EXACT = 3, MIN_REL = 0.5
A query that lists shops first (§3.3, DEC-110): offers don't count, and
sufficient(results) := count(branches with relevance >= MIN_REL) >= MIN_COUNT
                       OR count(shops within r with relevance >= MIN_REL) >= MIN_EXACT
Third-party potential sellers are fetched once at the final radius only (cost control).
If max radius reached and still insufficient: return what exists + notice and empty-state guidance.
```

- SRCH-LOC-03.1: UI MUST disclose expansion: "No close matches — showing results within 20 km". Radius chip always visible and editable.
- SRCH-LOC-03.2: Manual override persists for the search session (until cleared or new location chosen).
- AC: Given 2 results within 5 km and 12 within 10 km, when searching in AUTO, then `usedKm=10`, `expanded=true`, banner shown.
- AC: Given manual radius 5, then no expansion even when results are 0.

### 3.5 Filters & sort (SRCH-08)

| Filter | Values | Rule |
|---|---|---|
| Category | taxonomy IDs (multi) | contextual list from result facets |
| Result type | Products / Services / Businesses | — |
| Price type | FIXED, STARTING_AT, HOURLY, QUOTE | STARTING_AT filter label "Starting from"; never treated as total quote; price range filter applies to FIXED only and to STARTING_AT as "starting ≤ X" with explicit label |
| Price range | min/max INR | integers 0–10,000,000; min ≤ max |
| Stock | "Confirmed in stock (fresh)" | only offers with stock IN_STOCK and within freshness window |
| Rating | ≥ 3, ≥ 4 (platform rating only) | third-party ratings not used for this filter |
| Open now | bool | uses hours + holiday override + emergency hours (4.6) |
| Live status | "Available now (recently confirmed)" | only non-expired AVAILABLE |
| Emergency service | bool | branches with active emergency availability |
| Verified only | bool | hides third-party / unverified |
| Distance/coverage | radius chip | as 3.4 |
| Sort | Relevance (default), Distance, Rating, Price low→high (FIXED/STARTING_AT only; QUOTE last) | sorts never use entitlement |

Empty state: "No results for 'X' near Y" + suggestions: widen radius, remove filter (list active filters with one-tap remove), did-you-mean, browse category, "Report a missing business" (P1).

### 3.6 Ranking (SRCH-04)

Score = Σ wᵢ·fᵢ, weights configured (PROVISIONAL, calibrated offline against bilingual relevance fixtures per A-09/NFR-05):

| Feature | Description | Provisional weight |
|---|---|---|
| f_match | exact identifier/brand/model > name/attribute > category match | 0.40 |
| f_geo | storefront: 1 − d/usedRadius; service-area covering origin: 0.8 + coverage-specificity bonus (+0.10 if ≤ 50 km², +0.05 if ≤ 200 km², else 0; 07 SQ-9) | 0.20 |
| f_fresh | freshness of stock/price/status relative to category window | 0.15 |
| f_trust | verified provider, no open high-severity reports, account standing | 0.15 |
| f_quality | Bayesian platform rating, profile completeness, photo presence | 0.10 |

Forbidden inputs: plan/tier, entitlement, payment, sponsorship, credits. Deterministic tiebreak: score desc, distance asc, branchId asc.

AC-SRCH-04: Given two branches with identical signals but Free vs Premium entitlements, then order is identical across 100 randomized runs and after toggling entitlements.

### 3.7 Results list (SRCH-06; map removed by ADR-13)

- Results are a **list only**. There is no map view, pin, cluster or "Search this area" (ADR-13).
- Search state object `{q, location, radius, filters, sort, cursor, scrollAnchor}` lives in the URL query (web) / navigation state (mobile). Opening a profile and coming back restores it.
- Storefront/hybrid cards show distance ("1.2 km", "850 m") and the locality name. Service-area cards show "Serves your area". **Directions** opens the external maps app (signed-in, ADR-12).

AC-SRCH-06: Given a filtered list scrolled to item 15, when a branch profile is opened and Back is pressed, then the same filters, results and scroll position are shown.

### 3.8 Home discovery (D009, ENG-01)

Home contains: search box, location chip, category shortcuts (admin-curated, priority clusters: home services, electrical/hardware, appliance repair, everyday retail — D025), recent searches (local/synced), "Nearby" section (verified first-party branches near origin ranked by relevance/freshness, not plan), saved businesses shortcut.

---

## 4. Provider lifecycle (PROV)

### 4.1 Entities & states

**Business** fields: `id, name (2–120), legal_name? (private), categories[] (1–5, at least one primary), description (≤ 1000, EN/KN), logo media, source (FIRST_PARTY | THIRD_PARTY_LINKED), verification_status, operational_state, management_state, created_at, updated_at, version`.

| State dimension | Values |
|---|---|
| `verification_status` | `UNCLAIMED` (seeded/third-party-linked), `DRAFT` (private, created by user), `PENDING_VERIFICATION`, `VERIFIED`, `REJECTED`, `SUSPENDED` |
| `operational_state` (D036) | `ACTIVE`, `TEMPORARILY_CLOSED`, `PERMANENTLY_CLOSED`, `SUSPENDED` |
| `management_state` (D036/D037, V1 field) | `MANAGED`, `UNMANAGED` |
| Branch `publish_state` | `DRAFT`, `PUBLISHED`, `ARCHIVED` |

### 4.2 Create or claim (PROV-01)

| ID | Requirement |
|---|---|
| PROV-01.1 | Create flow first runs duplicate detection: normalized phone (E.164) exact; name trigram ≥ 0.6 within 200 m; address token similarity. Matches → "This business may already exist" with Claim path; user may continue with "Not my business" (recorded; moderator sees it). |
| PROV-01.2 | Claim is available on UNCLAIMED listings and on third-party-linked listings; VERIFIED listings route to ownership transfer (4.9). |
| PROV-01.3 | One active claim per user per business; max PROVISIONAL 3 concurrent open claims per user. |
| PROV-01.4 | Branch association: claimant selects which existing branches the claim covers, or adds new branches as drafts. |

### 4.3 Claim / verification state machine (PROV-02, PROV-03, D004, D016)

```
             submit                      moderator
 DRAFT ──────────────▶ SUBMITTED ──────▶ IN_REVIEW ──┬──▶ APPROVED ──▶ (owner role granted, ProviderVerified)
   ▲                       │                  │      ├──▶ REJECTED ──▶ APPEALED ──▶ IN_REVIEW (appeal reviewer ≠ original)
   │                       │                  │      └──▶ INFO_REQUESTED ──(claimant responds)──▶ IN_REVIEW
   │                  withdraw             conflict                      └─(no response 14d PROVISIONAL)──▶ EXPIRED
   └──────────────── WITHDRAWN          ──▶ CONFLICT_REVIEW (multiple claims) ──▶ IN_REVIEW
 APPROVED ──(re-verification trigger / fraud)──▶ REVOKED (roles removed, audit)
```

| Rule | Detail |
|---|---|
| PROV-02.1 | While claim not APPROVED, claimant edits are stored in a private draft revision; public listing unchanged (INV-04). For an existing listing: its name, description and website; the approval publishes nothing, the owner checks them and saves (DEC-105). |
| PROV-02.2 | Evidence types (PROVISIONAL OD-09/A-02): phone OTP to the listing's public phone number (strong signal but not sufficient alone if number is a personal mobile of ex-employee — V2 edge case), GST certificate, shop & establishment licence, utility bill, trade licence, storefront photo with signage + geotag, professional ID for service providers. Minimum: one document + one of (phone match, storefront photo). For a business without a shop on record, a photo of the claimant's tools, or of them at work, counts in place of the storefront photo (DEC-106, DEC-108, ST-120). |
| PROV-02.3 | Evidence files: PDF/JPG/PNG, ≤ 10 MB each PROVISIONAL (A-13), max 5 files per submission; stored private, encrypted, access logged; retention PROVISIONAL 1 year after a rejection, a withdrawal or an expiry, 3 years after an approval (OD-11, DEC-035), and the claim's words with them; a claim never submitted is closed after 90 days and loses both (DEC-099), as does one withdrawn before it was submitted (DEC-100). |
| PROV-03.1 | Rejection requires reason code (`INSUFFICIENT_EVIDENCE`, `MISMATCH`, `SUSPECTED_FRAUD`, `DUPLICATE`, `OTHER`) + note visible to claimant (no internal fraud signals disclosed). |
| PROV-03.2 | Appeal allowed once per rejection within PROVISIONAL 30 days; reviewed by a different moderator; original listing remains protected during appeal. |
| PROV-03.3 | Conflicting claims (≥ 2 open on same business) → CONFLICT_REVIEW; no claim auto-approved; already VERIFIED owner not displaced except via D038 transfer. |
| PROV-03.4 | Re-verification: admin can trigger (e.g. suspicious activity); business keeps public listing, provider editing frozen until resolved. |
| PROV-03.5 | SLA target PROVISIONAL(OD-09): first decision within 3 business days; displayed to claimant as expected timeline. |

AC-PROV-01: Given an existing listing with same phone, when creating a business, then duplicate warning and claim path appear.
AC-PROV-02: Given a pending claim, when claimant edits the profile, then public GET shows the original data.
AC-PROV-03: Given a rejected claim, when appealed, then listing unchanged and case history shows submit→reject→appeal entries.

### 4.4 Branches & location types (PROV-04, D008)

| Field | Validation |
|---|---|
| `name` | 2–120 chars |
| `location_type` | `STOREFRONT`, `SERVICE_AREA_ONLY`, `HYBRID` |
| `public_address` | STOREFRONT/HYBRID: required, line1 (≤ 120), locality ID, pincode (6 digits, Bengaluru ranges 560xxx/562xxx PROVISIONAL), landmark optional |
| `public_point` | STOREFRONT/HYBRID: required; must be within service boundary. Captured in registration **without any map or Google API** (ADR-13.1, ADR-13.3): (a) "I'm at this branch now – use my location" (its words: DEC-112; one-shot GPS, preferred; accuracy worse than 100 m → retry), or (b) the typed address geocoded by our own Photon/OSM + `localities`. Stored with `location_source` (`OWNER_GPS` / `GEOCODED_ADDRESS`), `location_accuracy_m` and `location_confirmed_at`. A `GEOCODED_ADDRESS` branch gets a "Confirm this branch's location" task (tap once when there) and shows distances as "~". Reject (0,0). A GPS point > PROVISIONAL 300 m from the geocoded address is flagged for moderator review. Max 3 location changes per branch per 30 days without review |
| `private_address` | SERVICE_AREA_ONLY: optional, encrypted, visible only to owner/admin/moderator with audit; never public |
| `coverage` | SERVICE_AREA_ONLY/HYBRID: required: list of localities (1–30; **only localities with a mapped boundary are selectable**, else `422 locality_boundary_missing`, 07 SQ-8) or radius from a *generalized* anchor (1–25 km); stored as geography polygon; coverage must intersect Bengaluru boundary (outside portions trimmed with warning — J06 exception) |
| `public_phones` | 1–3 E.164 numbers; one primary; optional WhatsApp-capable flag (link out only, no chat) |
| `categories` | ⊆ business categories |

- PROV-04.1: Hybrid display shows "Shop location" (pin/address) and "Also serves: …" coverage distinctly.
- PROV-04.2: Max 5 branches per business on free tier (DEC-072, OD-12).
- PROV-04.3: Branch archive hides it from search; history retained.

### 4.5 Contacts & directions (PROV-05, D011)

- Phone with `tel:` action and Directions (external maps app with public point, STOREFRONT/HYBRID only) are available to **signed-in users only** (ADR-12). A guest tapping either gets OTP sign-in, then the action completes. Service-area-only: no Directions button.
- Phone change by provider of a VERIFIED branch: effective immediately; audit; if changed > PROVISIONAL 3 times in 30 days → moderator review flag.

### 4.6 Hours, holidays, emergency (PROV-05, D012)

| Element | Rule |
|---|---|
| Weekly hours | Per day 0–3 intervals `HH:mm–HH:mm` (IST); overnight allowed (end < start = next day); `CLOSED` or `OPEN_24H` |
| Service hours | Optional separate schedule for service availability (service-area) |
| Holiday/closure | Date range + optional partial hours + reason; overrides weekly hours; max 1 year ahead |
| Temporary closure | Sets `operational_state=TEMPORARILY_CLOSED` with optional reopen date; search shows "Temporarily closed" and excluded from "Open now" |
| Emergency availability | Flag + schedule (e.g. 24×7 emergency plumbing) shown as "Emergency service" with separate hours |
| Open-now computation | priority: operational_state closed → holiday override → emergency (only for "Emergency" filter) → weekly hours; evaluated in Asia/Kolkata |
| Unknown hours | Display "Hours not provided"; excluded from "Open now" filter |

AC-PROV-05: Given a holiday closure today, when filtering Open now, then branch excluded even if weekly hours say open.

### 4.7 Live status (PROV-06)

| Item | Rule |
|---|---|
| Values | `AVAILABLE`, `BUSY`, `UNAVAILABLE` |
| Set by | Owner/Branch Manager (Catalog Editor if delegated) |
| Stored | `status, set_at (server), expires_at, set_by` |
| Expiry | Provider chooses 1 h, 2 h, 4 h, 8 h, 12 h or 24 h (DEC-072), or until end of today's hours; default 4 h, max 24 h (DEC-072, OD-07) |
| After expiry | Displayed "Status not recently confirmed (last: Available, 3 h ago)"; excluded from "Available now" filter; never shown as current (INV-06) |
| Unmanaged | Live status suppressed entirely (D037) |

State machine: `NONE → ACTIVE(status) → EXPIRED`; `ACTIVE → ACTIVE(new status)`; `ACTIVE → CLEARED` by provider.

AC-PROV-06: Given status AVAILABLE expired 10 min ago, then UI shows "not recently confirmed" and API `isCurrent=false`.

### 4.8 Categories & taxonomy proposals (PROV-07)

- The taxonomy is **open-ended and admin-managed** (08 §1): 26 clusters at launch, extendable without code. Per-category rules (required credentials, restricted display, blocked categories) are in 08 §5. There are no online-only providers (08 G-2).
- Providers pick from canonical taxonomy (≤ 5 categories). Free-text "Suggest a category" creates `TaxonomyProposal(PENDING)`; never injected into canonical taxonomy until admin approves (map to existing / create new / reject).
- AC: Given unapproved free-text category, then it does not appear in public category lists or search aliases.

### 4.9 Ownership transfer (ID-04, D038 revised)

```
REQUESTED → PENDING_OWNER_APPROVAL ─┬─ owner approves (step-up OTP) → PREREQ_CHECK → TRANSFER_COMPLETED
                                    ├─ owner rejects → REJECTED
                                    ├─ timeout (PROVISIONAL 7 days, V2-open) → EXPIRED
                                    └─ flagged suspicious → SECURITY_HOLD → (review) → PENDING_OWNER_APPROVAL | REJECTED
REQUESTED → SUPPORT_EXCEPTION_REVIEW (P1, flag) → APPROVED_EXCEPTION → TRANSFER_COMPLETED | DENIED
```

- Initiators: current owner (offering to transfer to phone X) or claimant (requesting). Either way, the existing verified owner's approval is mandatory on the normal path.
- Rejection, silence, expiry MUST NOT change access (V2-OWN-02).
- Completion atomically: grant Owner to new user, revoke/retain old owner per request option, keep staff assignments unless owner opts to reset; audit; notify both parties.
- Suspicious signals (new account < 24 h, phone recently changed, multiple transfer requests) → SECURITY_HOLD (V2-OWN-04).
- Support exception: documented evidence, two authorized reviewers PROVISIONAL, decision + audit (V2-OWN-03).

AC: Given a transfer request with no owner response for 7 days, then state EXPIRED and roles unchanged.
AC: Given an approval token replayed, then rejected `TRANSFER_INVALID_STATE` and audited.

### 4.10 Unmanaged listings (D036/D037 forward compatibility)

- When the last owner account closes: `management_state=UNMANAGED`; operational state unchanged; listing discoverable; live status suppressed; stock claims suppressed; prices shown as "Historical price (last confirmed …)"; listing eligible for reclaim (4.3). New manager must reconfirm stock & status before current claims reappear.

### 4.11 Provider dashboard onboarding (D016)

Progressive checklist: business basics → location type → branch contacts → hours → categories → first offering → verification submission → publish. Drafts saved per step (autosave, `version` concurrency). Publishing requires: VERIFIED status, ≥ 1 branch with valid location/coverage, ≥ 1 public phone, ≥ 1 category.

---

## 5. Catalog (CAT)

### 5.1 Model

- `CatalogItem` (canonical, shared): `kind PRODUCT|SERVICE`, `category_id`, `canonical_name`, `brand?`, `model?`, `attributes jsonb` (validated against category `attribute_definitions`), `aliases`.
- `Offer` (branch-specific): `branch_id, catalog_item_id, status (DRAFT|PUBLISHED|PAUSED|ARCHIVED), title override?, description (≤ 2000), price_type, amount?, amount_max?, unit?, currency=INR, price_confirmed_at, stock_status, stock_confirmed_at, service_details_confirmed_at, provider_sku?, media[], offer(promo)?`.
- Items created by providers not matching canonical items become `provider-local` items pending normalization (A-06).

| ID | Requirement |
|---|---|
| CAT-01 | Branch-specific offers; updating one branch never changes another (copy-to-branches is explicit action creating independent offers). |
| CAT-02 | Price types (table below), INR only. |
| CAT-03 | Manual entry and templates; templates never assert price or stock. |
| CAT-04 | CSV/XLSX import with validation, mapping, duplicate detection, preview. |
| CAT-05 | Async, idempotent, permission-scoped, recoverable imports. |
| CAT-06 | Independent confirmation timestamps for price, stock, service details, live status. |
| CAT-07 | Category freshness rules, reminders, one-tap reconfirm, offer expiry. |

### 5.2 Price types (CAT-02)

| `price_type` | Required fields | Display | Validation |
|---|---|---|---|
| `FIXED` | amount | "₹2,499" | 0 < amount ≤ 10,000,000.00; 2 decimals |
| `STARTING_AT` | amount | "Starting from ₹299" + note "Final price depends on job" | same; optional `amount_max` ≥ amount ("₹299–₹999") |
| `HOURLY` | amount, unit=HOUR | "₹400 / hour" | same; optional min hours 1–24 |
| `QUOTE` | none | "Price on request — call for quote" | amount MUST be null; no number ever rendered |

**Price unit (approved 2026-11-27, 08 G-1):** FIXED, STARTING_AT and HOURLY may carry an optional **free-text unit** typed by the provider (1–20 characters, e.g. "month", "sq ft", "plate", "session"; no digits-only, phone numbers or URLs; optional KN version). Displayed as "₹1,500 / month". HOURLY defaults to "hour". QUOTE has no amount and no unit. Price filter and sort compare amounts only; the unit is always displayed.

**Class batches (08 G-3):** class offers may list `batches[]` (days, start–end time, age group, level, note), shown as information only. No booking or seats (D001).

Products allow FIXED or QUOTE (STARTING_AT for variants PROVISIONAL); services allow all four. Optional MRP (products) must be ≥ amount. Price change updates `price_confirmed_at` and appends `PriceHistory`.

AC-CAT-02: Given QUOTE service, then API `price.amount` is null and UI renders no numeric price.

### 5.3 Stock (products)

`stock_status`: `IN_STOCK`, `LOW_STOCK`, `OUT_OF_STOCK`, `ON_ORDER`, `UNKNOWN`. Quantity is not required (semantics PROVISIONAL OD-07). Stock displayed as current only while fresh.

### 5.4 Freshness rules (CAT-06, CAT-07, D017)

| Category group | Stock fresh window | Price fresh window | Service details | Reminder |
|---|---|---|---|---|
| Everyday retail (FMCG/grocery) | 1 day | 7 days | — | at expiry −12 h |
| Electrical / hardware | 1 day | 7 days | — | at expiry −1 day |
| Appliances (products) | 1 day | 7 days | — | −1 day |
| Home services / repair | n/a | 7 days | 90 days | −7 days |
| Default | 1 day | 7 days | 90 days | −1 day |

DEC-072: stock and price windows are decided (1 day and 7 days); the service-details window and the reminders are unchanged.

All values PROVISIONAL(OD-07), admin-configurable per category (inherit from parent).

Freshness states per field: `FRESH` (age ≤ window), `AGING` (window < age ≤ 2×window: show "Confirmed 9 days ago — may have changed"), `STALE` (> 2×window or unmanaged: stock shown as "Availability not recently confirmed", excluded from stock filter and alerts; price shown "Last confirmed price"). Fields are independent (CAT-06 AC: stale stock + fresh price displays each accordingly).

- One-tap reconfirm: from dashboard/notification, "Still correct" updates selected field timestamps without other changes; bulk reconfirm by branch/category.
- Promotional offer: `title ≤ 80, starts_at, ends_at (required, ≤ 90 days PROVISIONAL), promo_price?`; after `ends_at` the offer is hidden from "Current offers" or shown "Expired"; never shown as current (CAT-07 AC).

### 5.5 Templates (CAT-03)

- Admin-managed templates per category: canonical name, attributes, description, licensed representative image, suggested price_type. Provider adding from template MUST set price (or QUOTE) and stock themselves; offer cannot be published with template-inferred values (fields left empty until provider confirms).
- Template images labelled "Representative image" (IMG-01).

### 5.6 CSV/XLSX import column spec (CAT-04)

Downloadable template (EN headers; KN header aliases accepted). Header row required; column order free; unknown columns ignored with warning.

| Column | Req | Type / validation |
|---|---|---|
| `branch_code` | Y if business has > 1 branch | must match a branch the uploader is authorized for |
| `sku` | N (recommended) | 1–64 chars `[A-Za-z0-9._/-]`; unique within branch file; dedup key |
| `item_type` | Y | `PRODUCT` / `SERVICE` |
| `name` | Y | 2–150 chars |
| `category` | Y | category slug or name/alias; mapped; unmapped → mapping step |
| `brand` | N | ≤ 60 |
| `model` | N | ≤ 80 |
| `description` | N | ≤ 2000 |
| `price_type` | Y | FIXED / STARTING_AT / HOURLY / QUOTE |
| `price` | cond. | required unless QUOTE; decimal ≤ 2 dp; > 0; ≤ 10,000,000 |
| `price_max` | N | ≥ price; STARTING_AT only |
| `mrp` | N | ≥ price; products only |
| `stock_status` | products Y | IN_STOCK/LOW_STOCK/OUT_OF_STOCK/ON_ORDER/UNKNOWN |
| `unit` | N | e.g. piece, kg, hour |
| `attributes` | N | `key=value;key=value` validated against category attribute definitions |
| `image_url` | N | **ignored in V1** for SSRF safety (images uploaded separately) — PROVISIONAL |
| `action` | N | `UPSERT` (default) / `DELETE` (archive) |

File rules (PROVISIONAL A-13): `.csv` (UTF-8, BOM optional; comma) or `.xlsx` only (no `.xls/.xlsm`; macros rejected); ≤ 5 MB; ≤ 5,000 data rows; first worksheet only; formulas not evaluated — cells beginning with `= + - @` or tab/CR are treated as text and flagged (formula-injection guard); on export, such values are prefixed with `'`. Zip-bomb/XML entity protections for XLSX; malware scan before parse.

Row validation outcomes: `ADD`, `UPDATE` (matched by `branch+sku`, else `branch+normalized name+brand+model`), `UNCHANGED`, `ARCHIVE`, `ERROR` (with codes e.g. `REQUIRED_MISSING`, `INVALID_PRICE`, `UNKNOWN_CATEGORY`, `DUPLICATE_IN_FILE`, `BRANCH_FORBIDDEN`, `FORMULA_DETECTED`), `WARNING`.

### 5.7 Import job state machine (CAT-05)

```
CREATED(upload URL issued) → UPLOADED → SCANNING → (REJECTED_FILE | PARSING) → VALIDATED(preview ready)
VALIDATED → COMMITTING → (COMPLETED | COMPLETED_WITH_ERRORS | FAILED) ; VALIDATED → CANCELLED ; VALIDATED → EXPIRED (24 h PROVISIONAL)
```

- Preview shows counts and per-row details; category mapping editable; provider confirms with `Idempotency-Key`.
- Partial-apply policy (A-06): PROVISIONAL default = apply valid rows only, error rows skipped, explicitly stated in confirmation dialog ("412 rows will be applied, 8 rows skipped"). Provider can choose "Apply only if no errors".
- Preview/commit consistency: commit applies exactly the staged preview snapshot; if target offers changed since preview (version mismatch) the affected rows are marked `CONFLICT` and skipped.
- Idempotent: replaying commit with same key or same job returns the original result; no duplicates (CAT-05 AC).
- Recoverable: commit in batches of PROVISIONAL 500 rows with checkpoint; worker crash resumes; downloadable error report (CSV) .
- Completion emits `CatalogImportCompleted`, notification to uploader; imported rows set confirmation timestamps to commit time only for fields provided.
- Concurrency: one active committing import per branch.

AC-CAT-04: Given a file with 10 valid and 2 invalid rows, then preview lists 10 adds/updates and 2 errors with codes before commit.
AC-CAT-05: Given commit called twice with same key, then offer count increases once.

---

## 6. Media & AI (IMG)

| ID | Requirement |
|---|---|
| IMG-01 | Provider originals and licensed template images with provenance (`source PROVIDER|TEMPLATE_LICENSED`, license ID, attribution). Template/generic images show "Representative image". |
| IMG-01.1 | Provider uploads require rights attestation checkbox ("I own or have rights to this image"). |
| IMG-02 | Optional async AI: background cleanup, quality guidance (blur, low light, dimensions), duplicate detection (perceptual hash), category/attribute suggestions with confidence. |
| IMG-02.1 | AI suggestions stored as `AISuggestion(PENDING)`; never published until provider approves (approve / edit / reject). |
| IMG-02.2 | AI MUST NOT alter brand/model markings, text, or product identity; cleanup limited to background/crop/exposure. Original always retained; provider can revert. |
| IMG-02.3 | Quotas PROVISIONAL(OD-10, A-13): 100 AI operations/business/month free tier; global daily budget cap; over-quota → AI unavailable notice, original upload unaffected. |
| IMG-02.4 | AI failure → original image usable (degradation). |
| IMG-03 | Security: signed upload to quarantined storage; MIME sniff + decode validation; allowed JPEG/PNG/WebP/HEIC; ≤ 10 MB; ≤ 8000×8000 px; strip EXIF (incl. GPS) ; malware scan; moderation (nudity/violence/text-spam); variants (thumb 200, card 600, full 1600; WebP/AVIF) via CDN; originals private. |
| IMG-03.1 | Unsafe → `BLOCKED` with reason recorded; never public. |
| IMG-03.2 | Limits: 10 images per offer, 20 per branch gallery PROVISIONAL. |

Media state machine: `UPLOAD_PENDING → QUARANTINED → SCANNING → (BLOCKED | PROCESSING) → READY_PRIVATE → [AI_PENDING → AI_SUGGESTED] → APPROVED/PUBLISHED | REJECTED`; `PUBLISHED → REMOVED` (provider/moderator).

AC-IMG-02: Given AI suggests category "Ceiling fan" not confirmed, then the offer's category is unchanged publicly.
AC-IMG-03: Given an EICAR-infected file, then status BLOCKED, reason `MALWARE`, not served by CDN.

---

## 7. Reviews (REV)

| ID | Requirement |
|---|---|
| REV-01 | OTP-authenticated customer: one active review per branch (partial unique index), 1–5 stars, optional text 0–1000 chars, optional dimensions (e.g. price fairness, punctuality — PROVISIONAL per category), up to 3 photos. Re-reviewing edits the existing one with `ReviewRevision` history. |
| REV-01.1 | Users cannot review a business where they hold Owner/Staff role (`REVIEW_CONFLICT_OF_INTEREST`). |
| REV-01.2 | Rate limit PROVISIONAL: 5 new reviews/user/day; account age < 24 h reviews held for moderation. |
| REV-01.3 | Review states: `PENDING_MODERATION → PUBLISHED | REJECTED`; `PUBLISHED → HIDDEN (moderation) | DELETED (author)`. Text-free star reviews may auto-publish after automated checks; text/photos pass automated filters + sampling. |
| REV-02 | Moderation of abusive/fraudulent reviews; provider reply (one reply per review, editable, attributed "Response from owner", moderated); providers cannot edit customer text. |
| REV-02.1 | Provider can flag a review (reason codes) → moderation case; flagging does not hide it automatically. |
| REV-02.2 | Abuse signals: burst of reviews on one branch, shared device/IP clusters, new accounts → hold + review (review bombing). |
| REV-03 | Never "verified purchase/service"; label "Reviewed by itsNearby users". Third-party ratings (e.g. Google) displayed separately with source label, count and attribution; never averaged with platform rating. |
| REV-X1 | Platform rating = Bayesian average PROVISIONAL (prior 3.5, weight 5) for ranking; display shows simple average + count; < 3 reviews shows "New" (no average). |

AC-REV-01: Given an existing review, when the same user submits again, then the review is updated and a revision recorded.
AC-REV-03: Given Google 4.2 (120) and platform 3.8 (14), then two distinct labelled values shown.

---

## 8. Reports & moderation (RPT)

| ID | Requirement |
|---|---|
| RPT-01 | Structured reports: `WRONG_PRICE`, `WRONG_STOCK`, `WRONG_PHONE`, `CLOSED_PERMANENTLY`, `WRONG_LOCATION`, `WRONG_COVERAGE`, `SUSPICIOUS_OR_FRAUD`, `INAPPROPRIATE_CONTENT`, `OTHER`; target (branch/offer/review/media); optional note ≤ 500; optional evidence photo (signed-in only). *(ST-071, DEC-093:)* R0 takes a report of a shop or an item, with `WRONG_HOURS` added and no photo; the codes are 03 §3.6's. |
| RPT-01.1 | Guest reports: rate limit PROVISIONAL 3/day/device and 10/day/IP; CAPTCHA after threshold; duplicate reports on same target by same device within 7 days merged. *(ST-071, DEC-093:)* nobody needs to sign in and no captcha in R0; a device's repeat joins its own report for as long as the case is open. |
| RPT-01.2 | Reporter identity never exposed to provider. |
| RPT-02 | Workflow: `OPEN → TRIAGED → (PROVIDER_NOTIFIED → PROVIDER_RESPONDED) → RESOLVED_ACTION_TAKEN | RESOLVED_NO_ACTION | ESCALATED → …`; appeals for provider on action. *(ST-071, DEC-093:)* in R0 an ordinary mistake goes to the shop first, which has 3 days to answer; a possible fraud, "something else" and a shop nobody can answer for go to staff alone (`Docs/design/ST-071-reports.md` §2). |
| RPT-02.1 | Priority scoring: SUSPICIOUS/FRAUD high; N independent reports on same field auto-raise priority (PROVISIONAL N=3) and may mark field "Reported as possibly incorrect" pending review. |
| RPT-02.2 | Approved correction updates public data (e.g. phone) via audited admin edit and case history. *(DEC-093:)* comes with ST-083; until then the shop corrects it, and staff can suspend it. |
| RPT-02.3 | Moderation actions: hide content, edit factual field, mark stale, suspend offer, suspend branch/business, warn provider, ban user; all with reason code + audit. |
| RPT-02.4 | Moderation queue SLA PROVISIONAL(OD-09): high 24 h, normal 72 h. |

AC-RPT-01: Given an anonymous report, then provider's view shows the report reason but no reporter info.
AC-RPT-02: Given a resolved incorrect-phone report approved, then public phone updated and case history shows decision.

---

## 9. Customer engagement (ENG)

| ID | Requirement |
|---|---|
| ENG-01 | Home: search, categories, recent searches, nearby discovery; works for guests. |
| ENG-02 | Saved businesses (branch-level) and recent searches: guest local storage; signed-in synced. Max PROVISIONAL 500 saves, 50 recent searches (FIFO). User can clear history and disable history recording. |
| ENG-02.1 | Guest→account merge: on first login with local items, show "Sync N saved businesses and M recent searches to your account?" options Merge / Keep account only / Decide later. Merge = union by branchId (dedupe), earliest `saved_at` kept; never silently overwrites or deletes. Local data retained until merge succeeds. |
| ENG-03 | Availability alerts (authenticated, opt-in): target = catalog item (exact) or item+brand/model; area = origin point + radius (1–20 km PROVISIONAL) or specific branch. Max PROVISIONAL 20 active alerts; TTL PROVISIONAL 30 days (OD-07), renewable. |
| ENG-03.1 | Trigger only on provider-confirmed IN_STOCK/LOW_STOCK transition (from not-in-stock or stale) on a verified, published, managed branch within alert area; never from third-party or stale data. |
| ENG-03.2 | Dedup: one notification per alert per branch per PROVISIONAL 24 h; max 3 alert notifications per user per day; repeated confirmations do not re-notify. |
| ENG-03.3 | Consent checked at send time; unsubscribed/paused alert → no send. |
| ENG-03.4 | Alert states: `ACTIVE → (TRIGGERED → ACTIVE) | PAUSED | EXPIRED | CANCELLED`. |
| ENG-04 | Call and Directions buttons public; click events recorded as `CALL_CLICK`, `DIRECTIONS_CLICK`, `WHATSAPP_LINK_CLICK` (if present). Labeled "clicks"; no call outcome inferred. |

AC-ENG-02: Given guest with 3 saves logs into account with 2 saves (1 overlap), when Merge, then 4 saves.
AC-ENG-03: Given stock confirmed IN_STOCK twice within 1 h, then one notification only.

---

## 10. Notifications orchestration (NOT)

### 10.1 Channels & preferences

| Audience | Channels V1 |
|---|---|
| Customers | In-app inbox, push (alerts, review moderation outcomes). WhatsApp to customers for OTP (DEC-061). WhatsApp marketing to customers only with opt-in in its own preference category (DEC-061; the requirement and consent wording are still to be written under LEG-04). |
| Providers | In-app, push, WhatsApp (D021), and SMS only once the DEC-061 triggers are met |

Preferences per user per category: `CLAIM_STATUS`, `MODERATION`, `REPORTS`, `REVIEWS`, `CATALOG_FRESHNESS`, `IMPORT_RESULT`, `STAFF_INVITE`, `OWNERSHIP_TRANSFER`, `ALERT_MATCH`, `SYSTEM`. Security-critical (ownership transfer, staff Owner grant) cannot be fully disabled (at least in-app + one external channel).

### 10.2 Pipeline (NOT-01, NOT-02)

1. Domain event written to outbox in same transaction.
2. Notification worker builds `NotificationEvent` with `dedup_key = hash(eventType, recipient, target, window)`; duplicate → drop.
3. Always write in-app message (cheap, durable).
4. Channel selection by priority & cost: default order Push → WhatsApp → SMS (PROVISIONAL OD-05); filtered by preference, consent, quiet hours (PROVISIONAL 21:00–08:00 IST except security), channel budget.
5. Send via preferred; fallback to next only if: delivery failed, no push token, or (for `HIGH` priority) not delivered/read within PROVISIONAL 15 min. Never send all expensive channels for one event (NOT-01 AC).
6. Retry transient failures: exponential backoff (PROVISIONAL 30 s, 2 m, 10 m, 1 h; max 4), then dead-letter + alert.
7. Record `DeliveryAttempt(channel, status, provider_msg_id, cost?)` and receipts.

| Rule | Detail |
|---|---|
| Consent | WhatsApp/SMS require recorded consent; opt-out (STOP / settings) respected immediately, including in-flight retries |
| Templates | SMS DLT-registered templates; WhatsApp approved templates only; template ID versioned; free-form content forbidden (OD-05) |
| Privacy | No private address, no customer identity, no OTP in non-OTP messages; payload minimal; deep link to app |
| Locale | Template per language (EN/KN) per recipient preference |
| Degradation | Gateway outage → in-app retained; queue backlog alert |

AC-NOT-01: Given push delivered successfully, then no SMS/WhatsApp attempted for that event.
AC-NOT-02: Given SMS gateway 503 then opt-out before retry, then retry is cancelled and recorded `SUPPRESSED_OPT_OUT`.

---

## 11. Provider analytics (ANA)

### 11.1 Metric definitions (ANA-02)

| Metric | Definition | Never labelled as |
|---|---|---|
| Impressions | Count of times a branch/offer card was rendered in a search result page or map card (deduplicated per anon session per query per day) | views, leads |
| Profile views | Opens of branch detail page (dedup per anon session per 30 min) | visits |
| Call clicks | Taps on Call action | calls, leads, sales |
| Directions clicks | Taps on Directions | visits |
| Saves | Additions to saved businesses | — |
| Search appearances by category/term | Aggregated normalized query terms leading to impressions | individual searches |
| Demand insights | Aggregate count of searches in coverage area for categories the branch offers, including zero-result searches | customer lists |
| Freshness insights | % offers with FRESH stock/price; offers due for reconfirmation | — |
| Review summary | Average, count, distribution over period | — |

### 11.2 Rules

- ANA-01.1: No individual customer identity, phone, device, precise location or search history is exposed.
- ANA-01.2: k-anonymity: any cell (term, locality, time bucket) with fewer than PROVISIONAL k = 10 distinct anon sessions is suppressed (shown "< 10") or merged into "Other". Search-term insights only for terms with ≥ k sessions. Time granularity: daily minimum; ranges ≥ 7 days for term breakdowns.
- ANA-02.1: Branch-level and business roll-up; date-range presets 7/30/90 days + custom (max 365 days); timezone IST; data freshness "updated through <date>" (daily aggregation job; PROVISIONAL near-real-time not required).
- ANA-02.2: Each metric shows an info tooltip with its definition.
- ANA-02.3: Access by `analytics.view` scope; staff see only assigned branches.
- ANA-02.4: Export CSV of aggregates (P1) subject to same suppression.
- Platform analytics (internal): search success, search-to-contact click, verified coverage, catalog completeness/freshness, activation, retention, import quality, notification efficiency (PRD §10) computed from same minimized events.

AC-ANA-01: Given a term searched by 4 sessions, then it is not shown individually.
AC-ANA-02: Given dashboard, then label reads "Call clicks", never "Leads" or "Sales".

---

## 12. Entitlements (ENT)

| ID | Requirement |
|---|---|
| ENT-01 | Permanent free tier includes: verified listing, branches (≤ 5, DEC-072), basic catalog (PROVISIONAL ≤ 1,000 offers per branch), manual/template entry, CSV/XLSX import (V1 baseline, D032 note), baseline AI quota, hours/status, contact, reviews & replies, reports, analytics basic, in-app/push notifications. |
| ENT-02 | Configurable premium entitlements (feature keys + limits) modeled; no V1 billing, no payment UI; no organic ranking effect. |
| ENT-02.1 | Entitlement evaluation service `HasFeature(businessId, featureKey) / GetLimit(...)` with plan defaults and per-business overrides (admin, audited). |
| ENT-02.2 | Candidate premium features (PROVISIONAL OD-12): extended analytics history, higher AI/import quotas, extra photos, multi-channel SMS/WhatsApp volume. Not: ranking, visibility, review handling. |
| ENT-02.3 | Expiry/downgrade: features above free degrade gracefully (read-only extra data retained, no deletion); listing visibility & organic rank unchanged. |
| ENT-02.4 | Sponsored placement: model + label `SPONSORED` exists but feature flag OFF in V1. |
| ENT-02.5 | **V2 (approved 2026-11-28):** monetisation is a **hybrid**: an optional monthly plan (D039, 04 §18) plus usage credits (D032). **Provider coupons** with unique batch codes (D040, 04 §19). Customer-side coupons are out of scope. V1 keeps the data model only; no payment UI. |

AC-ENT-02: Given premium expired, then listing still appears with identical organic rank.

---

## 13. Admin & Audit (OPS)

| ID | Requirement |
|---|---|
| OPS-01 | Admin console (Next.js, restricted routes): taxonomy (categories tree, EN/KN names, aliases, attribute definitions, freshness rules, templates), locality gazetteer, verification queue, moderation queue (reviews, reports, media), appeals, user/business lookup & suspension, entitlements & overrides, feature flags, notification templates, search synonym management + relevance test runner, import/job monitoring & replay, audit log viewer. |
| OPS-01.1 | Every privileged change records `AuditEvent{id, actor_id, actor_role, action, target_type, target_id, before?, after? (redacted), reason_code, note, ip_hash, correlation_id, occurred_at}`; append-only (no update/delete permissions for app role); retention PROVISIONAL 3 years (OD-11). |
| OPS-01.2 | Evidence/private-address access by moderators is logged as `SENSITIVE_DATA_VIEWED`. |
| OPS-01.3 | Admin decisions require reason codes; destructive actions (suspend business, ban user) require confirmation step with typed reason. |
| OPS-01.4 | Four-eyes PROVISIONAL for: support-exception transfer, revoking verified owner, bulk taxonomy deletion. |
| OPS-01.5 | Taxonomy changes: categories never hard-deleted (deactivate/merge with redirect); IDs stable and language-independent. |
| OPS-01.6 | Feature flags per environment with audit; kill switches for third-party search, AI, WhatsApp, SMS. |
| OPS-01.7 | Grievance queue (05 LEG-01): grievances from the app/web form with ticket numbers, SLA timers (ack 24 h, resolve 15 days, provisional), assignment, decision with reason code, complainant notification, audit. Takedown of unlawful content uses the moderation actions in RPT-02.3. |

AC-OPS-01: Given a moderator hides a review, then audit shows actor, target, time, action and reason.

---

## 14. Journeys J01–J10 (step-by-step)

### J01 Guest discovers exact product
1. Guest opens app/web home (no login). 2. Location: tap "Use my location" → OS prompt; or choose locality/saved. 3. Types "Havells 1200mm fan" (suggestions shown). 4. Pipeline normalizes; intent PRODUCT, brand Havells. 5. AUTO radius 5 km. 6. Results: EXACT_OFFER cards first (price, stock "In stock · confirmed 2 h ago", verified badge), then POTENTIAL_SELLER labelled. 7. Opens branch → price freshness, hours, open-now. 8. Taps Call (tel:) or Directions (external maps); click logged.

| Exception | Handling |
|---|---|
| No precise match | Show providers in category + potential sellers + did-you-mean; never fabricate price |
| No permission | Manual selector; default city centre banner |
| Third-party rate limit/outage | First-party only + notice |
| Stale stock | "Availability not recently confirmed"; excluded from in-stock filter |
| Radius expansion | Banner + editable chip |

### J02 Customer discovers service in Kannada
1. Selects Kannada UI (optional). 2. Types "ವೈಟ್‌ಫೀಲ್ಡ್ ಹತ್ರ ನಲ್ಲಿ ರಿಪೇರಿ" or "whitefield nalli repair". 3. Normalize, transliterate, extract location Whitefield (source QUERY_TEXT, overrides device). 4. Map alias → Plumbing / Tap repair. 5. Retrieve service-area providers (coverage ∋ Whitefield) + storefronts. 6. Show cards with "Serves your area", starting price, live status if fresh. 7. Call.

Exceptions: transliteration ambiguity → did-you-mean chips; low confidence location → not applied silently; private address never present (privacy tests); no providers → potential sellers / widen.

### J03 Provider claims existing listing
1. OTP login. 2. Search business in "For business" flow. 3. "Claim this business" (if UNCLAIMED). 4. Select branches. 5. Upload evidence + optional OTP to listing phone. 6. Claim SUBMITTED; draft edits private. 7. Moderator reviews (IN_REVIEW). 8. APPROVED → Owner role, `ProviderVerified`, notification. 9. Owner publishes edits; verified badge appears.

Exceptions: duplicate claims → CONFLICT_REVIEW; listing already VERIFIED → ownership transfer (D038); malicious hijack signals → hold, no public change; insufficient proof → INFO_REQUESTED; rejection → appeal; transfer → 4.9.

### J04 Provider creates multi-branch business
1. OTP. 2. "Add my business" → duplicate check. 3. Draft business (name, categories). 4. Branch 1: location type, address/pin or coverage, phones, hours. 5. Add branches 2..n. 6. Submit verification. 7. On approval, invite staff per branch (roles). 8. Publish branches.

Exceptions: service-area branch address privacy (private field only); invalid coordinates (outside boundary/0,0) → validation error; staff privilege escalation → 403; suspended business → all provider writes blocked except appeal; duplicate branch detection.

### J05 Retailer imports catalog
1. Dashboard → Catalog → Import. 2. Download template (CSV/XLSX). 3. Request upload → signed URL; upload. 4. Scan + parse (status shown). 5. Map unknown categories. 6. Preview adds/updates/unchanged/errors. 7. Confirm (idempotency key; partial-apply choice). 8. Background commit; progress. 9. Outcome notification + error report. 10. Reconfirm freshness prompts.

Exceptions: oversized file/rows → rejected pre-parse with limit message; formulas → flagged as text; malformed rows → row errors; duplicate SKUs in file → `DUPLICATE_IN_FILE`; partial failure → checkpoint resume; retry → idempotent; preview expired → re-validate.

### J06 Service professional publishes offering
1. Choose Plumbing template "Tap repair". 2. Set price_type STARTING_AT ₹199 (or QUOTE). 3. Set coverage localities and service/emergency hours. 4. Upload original photo (attest rights). 5. Optional AI suggestions (crop/cleanup, category). 6. Approve/reject suggestions. 7. Publish.

Exceptions: AI misclassification → rejected, not applied; no exact quote → QUOTE; coverage outside Bengaluru → trimmed with warning / rejected if no intersection; stale live status → expires and shown not recent.

### J07 Customer reviews and reports
1. OTP. 2. Branch → "Write review" → stars, optional text/photos/dimensions. 3. Automated checks → published or pending moderation. 4. Edit later (revision). Alt: "Report an issue" → reason → note → submit (guest allowed) → moderator triage → provider notified (anonymized) → resolution.

Exceptions: review bombing → hold; provider conflict of interest → blocked; abusive photo → blocked; repeated guest reports → merged/rate-limited; appeals by provider on hidden content / by author on rejected review.

### J08 Saved alert fires
1. Signed-in customer on an item → "Notify me when available" → area/radius → consent. 2. Alert ACTIVE. 3. Provider confirms stock IN_STOCK. 4. `AvailabilityConfirmed` outbox → worker matches alerts (item, geo, verified, managed). 5. Check consent, freshness, dedup. 6. Push/in-app sent. 7. Customer opens listing.

Exceptions: stock already stale when processed → no send; notification permission off → in-app only; repeated confirmations → deduped; unsubscribed → suppressed; alert expired → no send, renewal prompt.

### J09 Provider notification and analytics
1. Owner sets channel preferences (push, WhatsApp, SMS) and consents. 2. Events (claim, report, review, freshness reminder, import result) notify via orchestration. 3. Owner opens analytics: impressions, profile views, call/directions clicks, demand, freshness, per branch and range.

Exceptions: gateway failure → retry/fallback, in-app retained; WhatsApp template not approved → skip channel to SMS; double-send → dedup key; low sample → k-anonymity suppression.

### J10 Administrator resolves verification dispute
1. Moderator opens case (evidence, history, conflicting claims, audit). 2. Access to evidence logged. 3. Request info / approve / deny with reason. 4. Applicant notified. 5. Existing listing and verified owner unchanged unless decision grants. 6. Appeal path to different reviewer.

Exceptions: conflicting ownership evidence → CONFLICT_REVIEW / four-eyes; insider misuse → audit anomaly alerts, moderator cannot decide own-related cases; unauthorized staff access → 403 + audit.

---

## 15. Cross-cutting business rules

| Concern | Rule (testable) |
|---|---|
| Trust boundaries | First-party and third-party data separate tables + labels; template images labelled; no purchase-verification language anywhere (copy review checklist). |
| Address privacy | INV-03; automated negative tests on DTOs, pins, notifications, exports, logs (log redaction filter). |
| Multiple roles | Every request authorized against tenant/branch/operation; tests across role combinations. |
| Duplicates | Normalize phone, coordinates, names, address; ambiguous → human review. |
| Availability | Hours ≠ live status; stale status never current. |
| Catalog truth | Price, stock, identity, coverage, offer expiry: separate fields + timestamps + source. |
| Search fallback | No exact match → potential sellers with uncertainty; never invent price. |
| Third-party data | Respect licensing, attribution, retention TTL (stored on provenance record); purge job enforces TTL (OD-04). |
| Multilingual | Language-independent IDs; all user-facing strings in EN & KN resource files; Kannada fonts (Noto Sans Kannada) bundled; mixed-language search tested. |
| Import correctness | Per-row status, preview/commit consistency, idempotency, secure parsing. |
| AI safeguards | Optional, approval-gated, quota-limited, no invented product details. |
| Notifications | Consent, priority, opt-out, DLT/WhatsApp templates, receipts, retry budgets. |
| Review abuse | Rate limits, coordinated-abuse signals, photo moderation, appeals, source attribution. |
| Saved location privacy | Explicit permission, minimization, encryption, deletion, no background collection. |
| Ranking integrity | INV-02 enforced by code structure + tests. |
| Low connectivity | Skeleton loaders, cached non-sensitive UI (categories, last results with "cached" label), retry with timeout explanations; never show cached stock/status as current confirmation. |
| Concurrency | Optimistic concurrency (`version`) on provider-editable records → `409 VERSION_CONFLICT`. |
| Idempotency | All retryable POSTs accept `Idempotency-Key` (24 h retention). |
| Localization of errors | Error `code` stable; message localized client-side. |
| V2 compatibility | No V2 payment dependency in V1 flows; entitlement model backward-compatible; `management_state` independent of `operational_state`. |

## 16. Open items referenced (provisional defaults in this doc)

| Ref | Topic | Provisional values used |
|---|---|---|
| OD-01 | Brand/domain | "itsNearby" working name |
| OD-02 / A-11 | Neighborhoods, boundary | BBMP + buffer polygon; city centre default origin |
| OD-03 | Taxonomy | Admin-seeded priority clusters |
| OD-04 / A-03 | Maps/places licensing | Third-party cap 40%/20 per query; TTL from provenance |
| OD-05 / A-04 | OTP/messaging vendors | OTP 6 digits/5 min/5 attempts; channel order Push→WhatsApp→SMS |
| OD-06 / A-05 | Load/limits | Rate limits in ID-01.2 |
| OD-07 | Freshness windows, alert TTL | Table 5.4; live status 2 h default; alert TTL 30 d |
| OD-08 / A-09 | Ranking rubric | Weights 3.6; MIN_COUNT 10 |
| OD-09 / A-02 | Verification evidence, SLAs | 4.3 evidence rule; 3 business days |
| OD-10 / A-07 | AI vendor/quotas | 100 ops/business/month |
| OD-11 / A-10 | Retention | Deletion 30 d; evidence 1 y; audit 3 y |
| OD-12 / A-12 | Entitlement matrix | 12 ENT-01 limits |
| A-06 | Item identity/import overwrite | sku or name+brand+model; apply-valid-rows default |
| A-13 | File/row limits | 10 MB / 5,000 rows (DEC-072); images 10 MB |
| V2-open | Transfer timeout, step-up | 7 days; OTP step-up 5 min |
