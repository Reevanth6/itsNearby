# 02 — UX, Screens and Client Requirements

**Product:** itsNearby (working name, see OD-01), a Bengaluru local product, shop and service discovery platform
**Document:** 02 of the ReqSec requirement set, covering client surfaces
**Sources:** V1 PRD (D001–D030, ID/LOC/SRCH/PROV/CAT/IMG/REV/RPT/ENG/NOT/ANA/ENT/OPS, J01–J10, NFR-01–14, OD-01–14), V1 System Architecture (A-01–A-14), V2 Decisions 031–038 (V2-MON/WAL/BIL/REF/LIF/OWN/AUD, V2 J1–J7)
**Status:** This is the build baseline. Values marked **Build default (provisional)** are not confirmed product decisions. They let development continue and must be replaced once the referenced open item is closed.

---

## 0. How to read this document

### 0.1 Requirement ID scheme

| Prefix | Meaning | Example |
|---|---|---|
| Source IDs | Kept exactly as written in the sources | `SRCH-06`, `D019`, `J01`, `NFR-11`, `V2-OWN-01` |
| `UX-<AREA>-nn` | New UX requirement in this document | `UX-DS-04` |
| `<SourceID>.n` | Finer sub-requirement that refines a source requirement | `SRCH-06.3` |
| `SCR-<CLIENT>-nn` | Screen identifier | `SCR-MC-03` (Mobile Customer) |

Client codes: `MC` = Flutter mobile customer mode, `MP` = Flutter mobile provider mode, `WC` = Next.js customer web, `WP` = Next.js provider dashboard, `AD` = admin/moderator console.

### 0.2 Non-negotiable UX invariants

These apply to every screen. If any screen spec below seems to conflict with one of them, the invariant wins.

| ID | Invariant | Source |
|---|---|---|
| UX-INV-01 | No booking, appointment, checkout, payment, cart, delivery or in-app customer–provider chat UI in V1. The only customer contact actions are **Call** and **Directions**. | D001, §1.2 |
| UX-INV-02 | An exact provider-confirmed offer always looks different from a potential seller. A potential seller card never shows a price, a stock state or an exact model as fact. | D002, SRCH-01, SRCH-05 |
| UX-INV-03 | Subscription tier, premium entitlement or credit balance never changes organic order and never adds a visual emphasis to organic cards. Sponsored content, if added later, sits in a separate slot labelled "Sponsored". | D010, SRCH-04, ENT-02, V2 §3.2 |
| UX-INV-04 | A service-area-only branch never shows a pin, an address, a precise distance computed from a private point, or a map preview of a private location. This applies on every surface, including share links, push text, the provider's own public preview and analytics exports. | D008, LOC-05 |
| UX-INV-05 | Guests can search and view profiles with no sign-in wall. **Call and Directions require sign-in**: a guest tap opens OTP sign-in and, on success, completes the action with screen state preserved. Phone numbers are never shown to guests. | ID-01, ADR-12 (supersedes D011) |
| UX-INV-06 | Contact clicks are labelled "clicks". The UI never says "calls", "leads", "conversions" or "sales". | ENG-04, ANA-02, D022 |
| UX-INV-07 | Platform reviews are never labelled "verified purchase" or "verified service". Third-party ratings are shown separately, each with its own source label and count. | REV-03 |
| UX-INV-08 | Stale or expired live status, stock or price is never shown as current. It must carry the "Not recently confirmed" treatment. | PROV-06, CAT-06, V2-LIF-03 |
| UX-INV-09 | Missing payment, overdue invoices or zero credits never hide or degrade the free listing, and never block core provider tools. | ENT-01, V2-BIL-03 |
| UX-INV-10 | Ownership transfer on the normal path completes only with recorded approval from the existing verified owner. Silence, expiry or rejection never grants access. | D038 (revised), V2-OWN-01/02 |
| UX-INV-11 | The client never enforces permissions by itself. A hidden button is a convenience only, and every action must handle a server `403`. | ID-03, Arch §13 |
| UX-INV-12 | No continuous background location tracking. Location is read only during a foreground action the user started. | D029, LOC-01 |

---

## 1. Design system guidance

### 1.1 Trust and provenance labels (mandatory component: `TrustBadge`)

Every label below is a design-system token. Use only these labels. Do not create free-text variants.

| Token | EN string | KN string (draft, needs bilingual QA) | Visual | When shown | Source |
|---|---|---|---|---|---|
| `trust.provider_confirmed` | Provider confirmed | ಪೂರೈಕೆದಾರರಿಂದ ದೃಢೀಕರಿಸಲಾಗಿದೆ | Solid green-tone badge with check icon | EXACT_OFFER where the relevant field (stock or price) is within its freshness window | SRCH-05, CAT-06 |
| `trust.may_sell_unconfirmed` | May sell – not confirmed | ಮಾರಬಹುದು – ದೃಢೀಕರಿಸಿಲ್ಲ | Outlined neutral badge with "?" icon | Every POTENTIAL_SELLER result | SRCH-05, LOC-04 |
| `trust.illustrative_image` | Illustrative image | ಸಾಂಕೇತಿಕ ಚಿತ್ರ | Small overlay chip at the bottom-left of the image | Template or licensed generic images, and any image whose exact identity cannot be guaranteed | IMG-01 |
| `trust.not_recently_confirmed` | Not recently confirmed | ಇತ್ತೀಚೆಗೆ ದೃಢೀಕರಿಸಿಲ್ಲ | Amber outline with clock icon. Replaces the value's "current" styling | Stock, price, service detail or live status past its freshness window, and all claims on unmanaged listings | PROV-06, CAT-06, V2-LIF-03 |
| `trust.verified_provider` | Verified business | ಪರಿಶೀಲಿತ ವ್ಯಾಪಾರ | Shield icon with tooltip "Ownership verified. Individual items may not be current." | Business with approved claim or verification | Glossary, D004 |
| `trust.unverified_listing` | Unverified listing | ಪರಿಶೀಲಿಸದ ಪಟ್ಟಿ | Neutral text | Third-party or unclaimed listing | LOC-04 |
| `trust.unmanaged` | Not managed by owner | ಮಾಲೀಕರಿಂದ ನಿರ್ವಹಿಸಲಾಗುತ್ತಿಲ್ಲ | Neutral banner on the profile | ManagementState = Unmanaged | V2-LIF-02 |
| `trust.source_third_party` | From {source} | {source} ನಿಂದ | Attribution text, which must follow map/places licence rules | Third-party data, ratings and photos | REV-03, OD-04 |
| `trust.platform_reviews` | itsNearby reviews | itsNearby ವಿಮರ್ಶೆಗಳು | Next to the platform rating and count | Platform rating | REV-03 |
| `trust.price_starting_at` | Starting at ₹{amount} | ₹{amount} ರಿಂದ ಆರಂಭ | Price text | STARTING_AT | CAT-02, SRCH-08 |
| `trust.price_hourly` | ₹{amount}/hour | ₹{amount}/ಗಂಟೆ | | HOURLY | CAT-02 |
| `trust.price_quote` | Price on enquiry | ಬೆಲೆಗೆ ವಿಚಾರಿಸಿ | Never show a number | QUOTE | CAT-02 |
| `trust.historical_price` | Last listed price ₹{amount} ({date}) | | Strikethrough-free grey text | Unmanaged or expired price | V2-LIF-03 |
| `trust.expanded_radius` | Showing results within {km} km — few matches nearby | | Inline banner with "Change" link | Radius auto-expanded | LOC-03 |
| `trust.sponsored` | Sponsored | ಪ್ರಾಯೋಜಿತ | Reserved, not used in V1 | Future sponsored slot only | SRCH-04, OD-08 |
| `trust.ai_suggestion` | Suggestion – review before publishing | | Dashed border | Provider-side AI output only. Never shown to customers | IMG-02 |

**UX-DS-01.** Colour is never the only carrier of a trust state. Each badge needs an icon plus text, with WCAG AA contrast of at least 4.5:1 for text.
**UX-DS-02.** `TrustBadge` takes a required `state` enum and an optional `confirmedAt`. When `confirmedAt` is present it renders a relative time ("Confirmed 2 days ago" / "2 ದಿನಗಳ ಹಿಂದೆ ದೃಢೀಕರಿಸಲಾಗಿದೆ") with the absolute timestamp in a tooltip or accessibility label.
**UX-DS-03.** Freshness state is computed on the server (`fresh|stale|expired|unknown`). The client must not recompute it from thresholds. The only exception is offline display, where cached data shows the `trust.not_recently_confirmed` treatment whenever its cache age exceeds the server-provided `validUntil`.
**UX-DS-04.** Stock and price freshness render separately (CAT-06). A card with a fresh price and stale stock shows two different states.

### 1.2 Core components

| Component | Purpose | Key rules |
|---|---|---|
| `SearchBar` | Universal search input | Accepts EN, KN, mixed and transliterated text. Shows suggestions after 2 characters with a 250 ms debounce. Has a voice-input slot (P2, hidden). Clear button. Location chip next to it. |
| `LocationChip` | Shows the active search origin | Shows "Near {locality}" or "Current location". Tap opens the Location Picker. If the query contains a location (SRCH-03) the chip shows "In {Whitefield} (from your search)" with an undo option. |
| `ResultCard.ExactOffer` | EXACT_OFFER result | Product/service name, branch name, distance or coverage text, price by price_type, stock badge with freshness, verified badge, rating summary, Call and Directions buttons. |
| `ResultCard.PotentialSeller` | POTENTIAL_SELLER result | Business name, category, distance, `trust.may_sell_unconfirmed`, third-party attribution, Call and Directions (when a public phone or location exists). **No** price, stock or model fields. |
| `ResultCard.Business` | Business or service provider match | Name, categories, open/closed from hours, live status with freshness, coverage text for service-area providers ("Serves Indiranagar, Domlur"), rating. |
| `ContactActions` | Call and Directions | Call opens the `tel:` dialer. Directions opens an external maps app or URL with a public point. For service-area-only branches Directions is **hidden**, Call stays, and the reason is shown as "Serves your area – no shop visit". |
| `HoursBlock` | Hours | Today's hours are emphasised. Holiday or closure overrides normal hours (PROV-05). Shows emergency hours separately. |
| `LiveStatusPill` | Available / Busy / Unavailable | Shows "Updated {relative}". Expired status is replaced by `trust.not_recently_confirmed` (PROV-06). |
| `RatingSummary` | Ratings | Platform and third-party ratings appear in separate rows, each with its own source label and count (REV-03). |
| ~~`MapView`~~ | **Removed (ADR-13).** No in-app map anywhere | — |
| `RadiusSelector` | 5/10/20/50 km and Auto | Defaults to Auto (LOC-03). A manual choice stops auto-expansion. |
| `EmptyState`, `ErrorState`, `OfflineBanner`, `Skeleton` | State primitives | See §1.4. |
| `ConfirmSheet` | In-app confirmation | Used for destructive or step-up actions. Browser `confirm()` must not be used. |
| `OtpInput` | 6-digit OTP | Autofill (Android SMS Retriever, iOS one-time-code). Resend timer. Masked phone shown. |
| `FreshnessQuickConfirm` | Provider one-tap reconfirm | "Still in stock ✓" and "Price still ₹X ✓" (CAT-07). |

### 1.3 Visual tokens

**UX-DS-10.** Typography: Latin script uses the system stack (Roboto / SF Pro / Inter on web). Kannada uses **Noto Sans Kannada** (bundled in the Flutter app and served via Google Fonts on web with `font-display: swap`). Fallback stack: `"Noto Sans Kannada", "Tunga", "Nirmala UI", sans-serif`.
**UX-DS-11.** Kannada text needs a line-height of at least 1.5 (Latin uses 1.4). Base body size is 16 px or more, and Kannada body text must not go below 15 px. Kannada strings are not truncated mid-akshara (grapheme cluster). Ellipsis truncation must use grapheme-aware APIs (`characters` package in Flutter, `Intl.Segmenter` on web).
**UX-DS-12.** Layouts must tolerate 30–40% string expansion for Kannada. Buttons wrap to two lines rather than truncating. Fixed-width chips are not allowed.
**UX-DS-13.** Touch targets are at least 48×48 dp on mobile and 44×44 px on web (NFR-11).
**UX-DS-14.** Light and dark themes are both supported. Trust-state colours must meet AA contrast in both.
**UX-DS-15.** Numerals: Western Arabic numerals in both locales (Build default (provisional), OD-13). Currency displays as `₹1,499` using Indian digit grouping (`₹1,49,999`).
**UX-DS-16.** Distances: "1.2 km" and "850 m". Never show a distance for service-area-only branches. Show coverage text instead.

### 1.4 Standard states (applies to every screen)

| State | Required behaviour | ID |
|---|---|---|
| Loading | Skeleton that matches the final layout. No spinner-only full screens for more than 300 ms. After 8 s show "Still loading… slow connection" with Retry. | UX-ST-01 |
| Empty | Explains why it is empty and gives a next action (widen radius, change location, try a different spelling, browse categories). Never a blank list. | UX-ST-02 |
| Error | Maps the problem+json `code` to a localised message, offers Retry where idempotent, and shows the correlation ID under "Details" (for support). Never shows raw stack traces. | UX-ST-03 |
| Offline | Persistent banner "You're offline – showing saved info". Cached non-sensitive data is read-only. Mutations are disabled, except drafts saved locally where specified. | UX-ST-04 |
| Stale | Cached data older than its `validUntil`, or server freshness `stale/expired`, shows `trust.not_recently_confirmed`. Open/closed status is computed from cached hours with a "Hours may have changed" note. | UX-ST-05, PROV-06 |
| Permission denied (403) | "You don't have access to this branch/action". Links to the owner contact or to the home dashboard. The local role cache is refreshed. | UX-ST-06, ID-03 |
| Rate limited (429) | "Too many attempts. Try again in {mm:ss}" with a countdown. | UX-ST-07, ID-02 |
| Session expired (401) | Silent refresh once. If that fails, show OTP re-auth and keep unsaved form input. | UX-ST-08 |
| Feature flagged off | Hide the entry point. Deep links go to a "Not available yet" page. | UX-ST-09, OPS-01 |
| Third-party degraded | Show first-party results with the note "Some nearby listings couldn't load". Never an error page. | UX-ST-10, Arch §16 |

**Offline policy, Build default (provisional, OD-13):** the mobile app caches the last 20 viewed branch profiles, saved businesses, recent searches and the category tree. The cache TTL for display is 7 days, and anything older is hidden. The web has no offline mode beyond the browser cache.

---

## 2. Localization and i18n conventions

**UX-I18N-01.** Supported locales: `en-IN` (default) and `kn-IN`. Locale resolution order: explicit user choice (stored on the account when signed in, or locally for guests) → device/browser language → `en-IN`.
**UX-I18N-02.** UI language and search language are independent. A Kannada or transliterated query works in the English UI and the reverse also holds (SRCH-02, D013). Changing UI language never resets search state.
**UX-I18N-03.** Category, attribute and status names come from the API by stable ID plus a locale display name (`CategoryTranslation`). Clients never hard-code category names.
**UX-I18N-04.** Provider-entered content (business names, descriptions) is shown as entered. It is never machine-translated without a label. If machine translation is added later (P2), it must be labelled "Auto-translated".
**UX-I18N-05.** Missing Kannada key: fall back to English, log `i18n_missing_key` (deduplicated per key per session) in non-prod, and fail CI if any P0 screen key is missing in `kn`.
**UX-I18N-06.** Plurals and gender use ICU MessageFormat (`{count, plural, one {# review} other {# reviews}}`).
**UX-I18N-07.** Dates use the `kn-IN` and `en-IN` Intl formats. Relative times use the locale. Times use 12-hour format with AM/PM localised (ಬೆಳಿಗ್ಗೆ/ಸಂಜೆ) (Build default, provisional).

### 2.1 Key naming convention

```
<surface>.<screen>.<element>[.<variant>]
surface  ∈ common | mc | mp | wc | wp | ad | trust | err | a11y | notif
examples
  common.action.call                 = "Call" / "ಕರೆ ಮಾಡಿ"
  common.action.directions           = "Directions" / "ದಾರಿ"
  mc.search.placeholder              = "Search products, shops, services" / "ಉತ್ಪನ್ನಗಳು, ಅಂಗಡಿಗಳು, ಸೇವೆಗಳನ್ನು ಹುಡುಕಿ"
  mc.results.empty.title
  err.OTP_EXPIRED                    = maps to API problem code
  a11y.result_card.exact_offer       = "{name}, {price}, provider confirmed {time} ago, {distance}"
  trust.provider_confirmed
```

- Keys are lowercase snake_case segments, dot-separated. API error codes are uppercase under `err.`.
- Flutter uses ARB files (`app_en.arb`, `app_kn.arb`) generated with `flutter gen-l10n`. Next.js uses JSON message catalogs (`messages/en.json`, `messages/kn.json`) with `next-intl` (Build default (provisional)).
- One shared master catalog (`/i18n/master.{en,kn}.json`) is the source of truth, and CI converts it to ARB and JSON. The `common.*`, `trust.*` and `err.*` namespaces must be identical across clients.
- Every key has a `@description` giving context for translators.
- Kannada strings in this document are **drafts**. A native-speaker review is required before launch (PRD §12, NFR-11).

---

## 3. Analytics event conventions

**UX-AN-01.** Event names use `snake_case` `<object>_<verb>` (e.g. `search_submitted`, `call_clicked`). Every event carries: `event_id` (UUID), `ts` (UTC), `anon_session_id`, `client` (`android|ios|web`), `app_version`, `ui_locale`, `screen_id`, and `user_id_hash` only when signed in and consented.
**UX-AN-02.** Raw GPS, phone numbers, raw query text bound to user identity, and private addresses are **never** sent. Search query text goes to the search event store under minimisation (Arch §14). Provider analytics shows only aggregates (ANA-01).
**UX-AN-03.** Contact events are named `call_clicked` and `directions_clicked`. The names `call_made`, `lead` and similar are forbidden (ENG-04).
**UX-AN-04.** Low-sample privacy: provider-facing aggregates with fewer than **5** distinct sessions in a bucket render "<5" (Build default (provisional), J09 low-sample privacy, OD-11).
**UX-AN-05.** Consent: non-essential analytics on web needs a consent banner, and the mobile app needs a first-run consent toggle. The exact legal basis is pending OD-11. **Build default (provisional):** essential operational events are always on, and product analytics is opt-out on mobile and opt-in on web until legal review.

Common event catalog (screen sections reference these):

| Event | Props | Source |
|---|---|---|
| `screen_viewed` | screen_id, referrer_screen | NFR-09 |
| `search_submitted` | query_lang_detected, has_location_in_query, origin_type (device/manual/saved/query), radius_mode, filters_count | SRCH-01/02/03 |
| `search_results_shown` | result_count_exact, result_count_potential, radius_km_final, expanded (bool), latency_ms | LOC-03, NFR-01 |
| `search_suggestion_selected` | suggestion_type (category/provider/query/did_you_mean) | SRCH-02 |
| `result_impression` | result_kind, branch_id, position | ANA-01 |
| `result_opened` | result_kind, branch_id, position | ANA-01 |
| `call_clicked` | branch_id, surface, result_kind | ENG-04 |
| `directions_clicked` | branch_id, surface | ENG-04 |
| `radius_changed` | from, to, mode | LOC-03 |
| `location_set` | origin_type, permission_state | LOC-01 |
| `business_saved` / `business_unsaved` | branch_id, signed_in | ENG-02 |
| `alert_created` / `alert_deleted` | target_type | ENG-03 |
| `review_submitted` / `review_edited` | branch_id, stars, has_photo | REV-01 |
| `report_submitted` | reason_code, signed_in | RPT-01 |
| `otp_requested` / `otp_verified` / `otp_failed` | reason | ID-02 |
| `language_changed` | from, to | D013 |
| Provider: `claim_started`, `claim_submitted`, `business_draft_created`, `offer_published`, `stock_reconfirmed`, `price_reconfirmed`, `import_uploaded`, `import_committed`, `media_ai_suggestion_accepted/rejected`, `live_status_set`, `staff_invited` | scoped ids | PROV/CAT/IMG |
| Admin: logged as **audit events** (server), not analytics | — | OPS-01 |

---

## 4. Navigation maps

### 4.1 Flutter mobile – unified app (D015)

```mermaid
flowchart TD
  Launch[Splash / Cold start ≤3s NFR-04] --> FirstRun{First run?}
  FirstRun -- yes --> Lang[SCR-MC-01 Language + consent]
  Lang --> Loc[SCR-MC-02 Location setup]
  FirstRun -- no --> Home
  Loc --> Home[SCR-MC-03 Home]
  subgraph Customer mode - bottom nav
    Home --> Search[SCR-MC-04 Search input]
    Search --> Results[SCR-MC-05 Results list]
    Results --> Branch[SCR-MC-07 Branch profile]
    Branch --> Offer[SCR-MC-08 Offer detail]
    Branch --> Reviews[SCR-MC-09 Reviews list]
    Reviews --> WriteRev[SCR-MC-10 Write review]
    Branch --> Report[SCR-MC-11 Report issue]
    Home --> Cats[SCR-MC-12 Categories]
    Saved[SCR-MC-13 Saved] --> Branch
    Alerts[SCR-MC-14 Alerts]
    Account[SCR-MC-15 Account]
    Account --> SavedLocs[SCR-MC-16 Saved locations]
    Account --> Settings[SCR-MC-17 Settings and privacy]
  end
  WriteRev -.needs OTP.-> OTP[SCR-MC-18 OTP sign-in]
  Alerts -.needs OTP.-> OTP
  Account --> Switch[Mode switch]
  Switch --> PHome[SCR-MP-01 Provider home]
  subgraph Provider mode - bottom nav
    PHome --> Onb[SCR-MP-02 Claim or create]
    PHome --> PCat[SCR-MP-05 Catalog]
    PHome --> PStat[SCR-MP-04 Live status + hours]
    PHome --> PIns[SCR-MP-08 Insights]
    PHome --> PNot[SCR-MP-09 Notifications]
  end
```

Customer bottom nav: **Home · Search · Saved · Alerts · Account**. Provider bottom nav: **Today · Catalog · Status · Insights · More**.
**UX-NAV-01.** The mode switch shows only for users with at least one owner or staff role, or a pending claim. It keeps each mode's back stack separately. Switching back restores the previous customer screen and search state.
**UX-NAV-02.** Deep links (`https://<domain>/b/{slug}-{branchId}`, `/s?q=`) open the matching app screen if the app is installed (App Links / Universal Links), otherwise the web page.

### 4.2 Web URL structure (customer SSR, Next.js)

| Route | Screen | Render | Indexable |
|---|---|---|---|
| `/` and `/kn` | SCR-WC-01 Home | SSR + ISR (revalidate 1 h) | yes |
| `/search?q=&loc=&lat=&lon=&r=&f=` | SCR-WC-02 Results | SSR, `noindex,follow` | no |
| `/bengaluru/{category-slug}` | SCR-WC-03 Category city page | ISR | yes |
| `/bengaluru/{locality-slug}/{category-slug}` | SCR-WC-04 Category × locality page | ISR | yes, but only if at least 3 first-party results (Build default (provisional), else `noindex`) |
| `/b/{business-slug}-{branchShortId}` | SCR-WC-05 Branch profile | SSR + ISR (revalidate 10 min, plus on-demand revalidation via OfferChanged/BranchUpdated) | yes, if published and not suspended |
| `/b/{…}/reviews` | SCR-WC-06 Reviews | SSR | yes |
| `/b/{…}/o/{offer-slug}-{offerShortId}` | SCR-WC-07 Offer page | SSR | yes, only while published |
| `/report/{branchShortId}` | SCR-WC-08 Report | CSR | no |
| `/saved`, `/alerts`, `/account/*` | SCR-WC-09..11 | CSR, auth | no |
| `/signin` | SCR-WC-12 OTP | CSR | no |
| `/for-business` | SCR-WC-13 Provider landing | SSG | yes |
| `/legal/privacy`, `/legal/terms`, `/about/how-listings-work` | SCR-WC-14 Static | SSG | yes |
| `/kn/...` | Kannada mirror of every indexable route | same | yes, with `hreflang` |

**UX-WEB-01.** Locale uses a path prefix: English has no prefix and Kannada uses `/kn`. Every indexable page emits `<link rel="alternate" hreflang="en-IN">`, `hreflang="kn-IN"` and `x-default`.
**UX-WEB-02.** Slugs are generated from the English or transliterated name, lowercase and hyphenated, using ASCII only. The short ID is the canonical key. A changed slug returns a 301 redirect to the current slug.
**UX-WEB-03.** Suspended, unpublished or private-draft branches return `404` (or `410` if permanently removed). PermanentlyClosed branches return 200 with a "Permanently closed" banner and `noindex` after 90 days (Build default (provisional)).
**UX-WEB-04.** SSR HTML for service-area-only branches must not include coordinates or an address in markup, JSON-LD, OG tags or `__NEXT_DATA__`. Automated privacy regression tests are required (LOC-05, PRD §12).

**Metadata (per indexable page):**

| Page | `<title>` pattern | Description | JSON-LD |
|---|---|---|---|
| Branch | `{Business} – {Primary category} in {Locality}, Bengaluru \| itsNearby` | First 155 characters of description, or a generated "Call or get directions to {Business}…" | `LocalBusiness` (storefront/hybrid: `address`, `geo`). Service-area-only: `areaServed` only, with **no** `address`/`geo`. `aggregateRating` from **platform reviews only** (REV-03), `openingHoursSpecification` |
| Offer | `{Offer name} at {Business}, {Locality} \| itsNearby` | Price text based on price type | `Product`/`Service` + `Offer` **only if** the price is FIXED and confirmed fresh. Never `availability: InStock` unless stock is provider-confirmed and fresh. Quote or stale offers get no offer price |
| Category × locality | `{Category} near {Locality}, Bengaluru` | count + freshness summary | `ItemList` of first-party branches only |
| Home | `itsNearby – Find shops, products & services near you in Bengaluru` | — | `WebSite` + `SearchAction` |

OG/Twitter image: business photo if provider-original, otherwise a branded generic card. Template or illustrative images are not used as OG images (IMG-01).

### 4.3 Provider dashboard (Next.js, authenticated, `/provider/*`)

```
/provider                         SCR-WP-01 Overview (business switcher)
/provider/onboarding              SCR-WP-02 Claim or create wizard
/provider/claims/{id}             SCR-WP-03 Claim status / evidence / appeal
/provider/b/{businessId}/profile  SCR-WP-04 Business profile
/provider/b/{bid}/branches        SCR-WP-05 Branch list
/provider/br/{branchId}/details   SCR-WP-06 Branch details (location model, contact)
/provider/br/{id}/hours           SCR-WP-07 Hours, holidays, emergency
/provider/br/{id}/status          SCR-WP-08 Live status
/provider/br/{id}/catalog         SCR-WP-09 Catalog list
/provider/br/{id}/catalog/new     SCR-WP-10 Offer editor (manual/template)
/provider/br/{id}/imports         SCR-WP-11 Import list; /imports/{jobId} SCR-WP-12 Import preview/result
/provider/br/{id}/media           SCR-WP-13 Media library + AI suggestions
/provider/br/{id}/freshness       SCR-WP-14 Freshness center
/provider/br/{id}/reviews         SCR-WP-15 Reviews + replies
/provider/br/{id}/reports         SCR-WP-16 Reports about my listing
/provider/br/{id}/analytics       SCR-WP-17 Analytics
/provider/b/{bid}/team            SCR-WP-18 Team and roles
/provider/b/{bid}/ownership       SCR-WP-19 Ownership transfer (D038)
/provider/notifications           SCR-WP-20 Notification preferences + inbox
/provider/b/{bid}/plan            SCR-WP-21 Plan and entitlements
/provider/b/{bid}/billing/*       SCR-WP-22..25 V2 wallet/usage/invoices/refunds (flag `v2_billing`)
/provider/account/closure         SCR-WP-26 Close my provider account (V2, D036)
```

### 4.4 Admin console (`/admin/*`, separate auth policy, strong auth)

```
/admin                     SCR-AD-01 Queue overview
/admin/verification        SCR-AD-02 Claim/verification queue → /{caseId} SCR-AD-03
/admin/moderation/reviews  SCR-AD-04   /admin/moderation/media SCR-AD-05
/admin/reports             SCR-AD-06 → /{id} SCR-AD-07
/admin/appeals             SCR-AD-08
/admin/taxonomy            SCR-AD-09 (+ proposals SCR-AD-10, aliases/synonyms SCR-AD-11)
/admin/templates           SCR-AD-12
/admin/businesses/{id}     SCR-AD-13 Business 360 (lifecycle, management state)
/admin/users/{id}          SCR-AD-14 User + roles
/admin/entitlements        SCR-AD-15
/admin/flags               SCR-AD-16 Feature flags + freshness rules
/admin/notifications       SCR-AD-17 Templates/channels/delivery health
/admin/audit               SCR-AD-18 Audit log
/admin/ownership-exceptions SCR-AD-19 (V2-OWN-03/04)
/admin/billing/*           SCR-AD-20..22 V2 price catalog, postpaid approvals, refunds
/admin/search-quality      SCR-AD-23 Relevance fixtures & query inspector
```

---

## 5. Flutter mobile – customer mode

> Shared rules: every screen emits `screen_viewed`. Every screen supports the system text scale up to 200% without clipping. Every screen has TalkBack/VoiceOver labels from the `a11y.*` keys. Orientation is portrait only (Build default (provisional)).

### SCR-MC-01 Language and consent (first run)
- **Purpose:** Choose UI language and analytics consent. **Entry:** first launch, and Settings → Language.
- **Components:** two large language cards ("English", "ಕನ್ನಡ", each rendered in its own script); analytics toggle with short explanation and a link to privacy; Continue button.
- **Actions:** select language (switches the UI immediately), Continue.
- **States:** offline is allowed (uses bundled strings).
- **Validation:** a language must be selected (English is pre-selected if the device is not Kannada).
- **A11y:** language cards have `semanticsLabel` in both languages ("English / ಆಂಗ್ಲ").
- **Analytics:** `language_changed`, `consent_set`.
- **Links:** D013, NFR-11, NFR-14, UX-AN-05.

### SCR-MC-02 Location setup / Location picker
- **Purpose:** Set the search origin without blocking discovery. **Entry:** first run, `LocationChip`, Search.
- **Components:** "Use current location" button (one-shot OS prompt); locality search (autocomplete of Bengaluru localities); saved locations list (Home/Work/Other); "Skip – use Bengaluru centre" link. **No "Pick on map"** (ADR-13).
- **Actions:** grant permission → one-shot fix; select locality; choose saved location; save current as a named location (signed-in users sync, guests store locally, LOC-02).
- **Sub-requirements:**
  - LOC-01.1 A permission prompt appears only after the user taps "Use current location". Never at cold start.
  - LOC-01.2 Permission denied or permanently denied: show inline text "Location is off. Choose an area instead." with the locality search focused, plus an "Open settings" link. Discovery continues (LOC-01 AC).
  - LOC-01.3 The fix uses foreground, single-request mode. No background permission is requested on iOS or Android (D029).
  - LOC-01.4 Accuracy worse than 1 km shows "Approximate location" on the chip.
  - LOC-04.1 A location outside Bengaluru shows "itsNearby currently covers Bengaluru" with the nearest supported area. Searching is still allowed (results may be empty). Build default (provisional): the coverage boundary is the BBMP/BMRDA polygon supplied by the backend config (OD-02).
  - LOC-01.8 On later launches the picker is skipped. The chip shows the last-used origin ("{label} · last used"), with no GPS read and no prompt. A remembered GPS fix older than 24 h shows "Location may have changed – update?".
  - LOC-01.7 (web only) With no chosen or remembered location, the chip shows "Approximate area: {locality} · Change", derived from IP and not stored.
  - LOC-01.9 The chip always names its source: "Current location", "{locality}", "Home", "In {place} (from your search)", "{label} · last used", "Approximate area: …" or "Bengaluru centre".
- **States:** loading fix (spinner on the button, 10 s timeout → "Couldn't get location"); offline (only saved locations, plus last-used locality); error from locality autocomplete → free-text fallback.
- **Validation:** saved location name 1–30 characters, unique per user, types Home/Work max 1 each, Other max 10 (Build default (provisional)).
- **A11y:** the map picker has a non-map alternative (locality search), as required.
- **Analytics:** `location_set`, `location_permission_result`.
- **Links:** LOC-01, LOC-02, LOC-04, D029, ID-05.

### SCR-MC-03 Home
- **Purpose:** Unified discovery start (D009, ENG-01). **Entry:** app launch, Home tab.
- **Components:** `SearchBar` + `LocationChip`; category shortcuts grid (8 priority clusters: home services, electrical/hardware, appliance repair, everyday retail, then "All categories", D025); recent searches (max 10, removable); "Nearby" section (verified branches near origin, organic, horizontally scrolling `ResultCard.Business`); saved-businesses strip (if any); "Open now" quick filter chip.
- **Actions:** search, tap category → Results with category filter, tap recent → rerun, swipe to delete recent, "Clear all".
- **States:** loading skeleton; empty nearby → "We're still adding verified businesses near {locality}. Search to see more listings." (LOC-04); offline → recent + saved from cache, nearby hidden with banner.
- **A11y:** sections have headings, and the grid items are buttons with category names.
- **Analytics:** `home_section_impression`, `category_shortcut_clicked`, `recent_search_selected`.
- **Links:** ENG-01, ENG-02, D009, D024, D025.

### SCR-MC-04 Search input and suggestions
- **Components:** input auto-focused; suggestion list grouped as Categories / Businesses / Products / Recent; "Did you mean" row; detected-location hint ("Searching in Whitefield").
- **Sub-requirements:**
  - SRCH-02.1 Suggestions appear for Kannada script, Latin transliteration ("nalli repair", "plumber beku") and mixed text, regardless of UI language.
  - SRCH-03.1 When the parser extracts a location from the query, show the chip "In {place} · Use my location instead" before submission. After submission the results header reflects it, and tapping "Use my location instead" reruns with the device or chip origin.
  - SRCH-03.2 When interpretation confidence is below the threshold (returned by the API as `interpretation.confidence < 0.7`, DEC-072 and A-09), show "Showing results for '{x}'. Search instead for '{original}'". Never silently substitute.
- **Validation:** query trimmed, 1–120 characters, emoji stripped; empty submit is disabled.
- **States:** suggestion API failure → silently hide suggestions, submit still works; offline → recents only.
- **Analytics:** `search_suggestion_selected`, `search_submitted`.
- **Links:** SRCH-01, SRCH-02, SRCH-03, D028.

### SCR-MC-05 Search results – list (default)
- **Purpose:** List-first results (D019). **Entry:** search submit, category tap, deep link `/s`.
- **Components:** header with query, origin chip and result-count summary; filter bar (Category, Price type, Rating ≥, Open now, Live status Available, Distance/Radius, Verified only); `RadiusSelector`; results under the heading of each card's `group`, in the order they come (01 §3.3, DEC-117): **"Confirmed by providers"** (offers that name what was asked for), **"Businesses and services"**, **"Related results"** (offers and businesses that only mention it or are of its kind), then **"Businesses that may sell this"** (POTENTIAL_SELLER) with an explanatory info icon. A search that asks for shops starts with "Businesses and services" (DEC-110). **No map toggle** (ADR-13).
- **Sub-requirements:**
  - SRCH-01.1 For a precise brand/model query, all EXACT_OFFER results render above any POTENTIAL_SELLER results, regardless of distance.
  - SRCH-05.1 A POTENTIAL_SELLER card has no price, stock or model fields and always carries `trust.may_sell_unconfirmed` and source attribution.
  - LOC-03.1 When the server reports `radiusExpandedTo`, show the `trust.expanded_radius` banner. The manual radius chip selection is kept, and a manual selection disables auto-expansion.
  - SRCH-08.1 The price filter offers "Fixed price", "Starting at", "Hourly", "Quote" as types. A price-range filter applies only to FIXED and is labelled "Fixed prices between…". STARTING_AT values are listed with "from" and never summed or treated as totals.
  - SRCH-08.2 The "Open now" filter uses holiday/closure overrides (PROV-05) via server evaluation.
  - SRCH-04.1 No card styling depends on entitlement. Snapshot tests compare a free and a premium provider with equal data and expect visually identical output.
  - SRCH-06.1 Scroll position, filters, radius and query persist across profile visits (back) and app backgrounding of up to 30 min.
  - Pagination is infinite scroll by cursor, 20 per page, prefetched ~5 cards before the end (skeleton cards only on slow networks). The end of the list shows "Widen search to {next} km" if not at 50. **Guests** reaching 200 results see "Sign in to see more results" (opens SCR-MC-18 and continues the list after sign-in). Signed-in users can scroll to 1,000 results (SRCH-X4).
- **States:**
  - Loading: 6 card skeletons.
  - Empty (no exact and no potential results): "No matches within 50 km" with suggestions: check spelling (did-you-mean), browse category, change area.
  - Exact empty but potential present: section header "No provider has confirmed this item nearby", then potential sellers (J01 exception).
  - Third-party degraded: UX-ST-10 note.
  - Error: UX-ST-03. Offline: last results cache for that exact query (if any) with stale banner, otherwise the offline empty state.
  - Rate-limited third-party (J01): first-party results only, with the note.
- **A11y:** each card is read as one semantic node using `a11y.result_card.*` and Call/Directions are separate focusable actions. Group headers are headings.
- **Analytics:** `search_results_shown`, `result_impression` (≥50% visible for 1 s), `result_opened`, `call_clicked`, `directions_clicked`, `filter_applied`, `radius_changed`.
- **Links:** D002, D003, D010, D019, SRCH-01, -04, -05, -06, -08, LOC-03, LOC-04, J01, J02.

### ~~SCR-MC-06 Search results – map~~

**Removed (ADR-13, 2026-11-27).** There is no map view. Results are shown only as the list in SCR-MC-05.

### SCR-MC-07 Branch profile
- **Purpose:** Transparent listing data, Call and Directions. **Entry:** result, saved item, deep link, alert push.
- **Components (in order):** header (name, verified/unverified/unmanaged badges, categories, operational status: Active / Temporarily closed / Permanently closed); `ContactActions` (sticky bottom bar); `LiveStatusPill`; `HoursBlock` (today, week, holidays, emergency hours); location block: storefront → address text + locality + distance (no map, ADR-13); service-area-only → "Serves: {localities}" with **no address or map**; hybrid → shop address + "Also serves: …" shown as two distinct blocks (PROV-04); catalog section (offers with price type, stock badge and freshness per field, "See all"); photos (provider originals, template images with `trust.illustrative_image`); `RatingSummary` (platform plus third-party separately); provider replies visible beneath reviews; actions: Save, Share, Report an issue, Write review; "Is this your business? Claim it" link (unclaimed or unmanaged, PROV-01, V2-LIF-04); provenance footer ("Some info from {source}, retrieved {date}").
- **Sub-requirements:**
  - PROV-06.1 A live status past `expiresAt` renders `trust.not_recently_confirmed` and never "Available".
  - V2-LIF-03.1 Unmanaged listings: stock badges are suppressed (rendered as "Stock not confirmed"), prices appear as `trust.historical_price`, live status is hidden, and the `trust.unmanaged` banner reads "This business isn't currently managed on itsNearby. Details may be out of date."
  - ID-01.1 (ADR-12) Signed-in users see the phone in full and Call works directly. Guests see "Sign in to call" in place of the number. Tapping Call or Directions opens SCR-MC-18, and after sign-in the dialer or maps app opens automatically.
  - ENG-04.1 Call uses the `tel:` intent. After returning, nothing like "How was your call?" asks about the outcome (no inferred outcomes).
  - Directions launches an external maps app with the public point. It is hidden for service-area-only branches.
  - Share produces the web URL. The share text contains name + category + locality and no address for service-area branches.
- **States:** loading skeleton; 404/suspended → "This listing is no longer available" with Back; PermanentlyClosed → banner, Call/Directions hidden, and Report "Not closed?" offered; offline cached → stale banner and Call still allowed (dialer works offline).
- **A11y:** the sticky action bar is reachable and phone numbers are read digit-grouped.
- **Analytics:** `branch_viewed`, `call_clicked`, `directions_clicked`, `business_saved`, `share_clicked`, `claim_link_clicked`.
- **Links:** D008, D011, D012, D017, PROV-04/05/06, CAT-06, IMG-01, REV-02/03, V2-LIF-02/03/04, J01, J02.

### SCR-MC-08 Offer detail
- **Components:** images (illustrative label where applicable), name, brand/model, attributes, price by type, stock status + "Confirmed {time} by provider" or `not_recently_confirmed`, price confirmed time shown separately, current offer/promotion with expiry date ("Offer ends 30 Nov"), branch mini-card with Call/Directions, "Notify me when in stock" (ENG-03, signed-in).
- **Sub-requirements:** CAT-07.1 Expired promotions are not shown, or are shown with an "Offer expired" label (never as current). CAT-02.1 A QUOTE offer shows "Price on enquiry" with no numeric price anywhere, including JSON-LD.
- **States:** offer unpublished → "No longer listed by this business" with a link to the branch.
- **Analytics:** `offer_viewed`, `alert_cta_clicked`.
- **Links:** CAT-01/02/06/07, IMG-01, ENG-03.

### SCR-MC-09 Reviews list
- **Components:** platform rating distribution; sort (Recent/Highest/Lowest); review cards (stars, text, photos, date, "Edited" marker, provider reply attributed "Response from {Business}"); third-party rating summary shown separately with a link out per licence; "Write a review"; report-review action on each card.
- **Rule:** no "verified purchase" wording (REV-03).
- **States:** empty → "No reviews yet. Be the first."
- **Links:** REV-01/02/03.

### SCR-MC-10 Write / edit review
- **Entry:** profile or reviews. Requires OTP (redirect to SCR-MC-18 and return).
- **Fields and validation:**

| Field | Rule |
|---|---|
| Stars | Required, integer 1–5 |
| Dimension ratings (optional, e.g. price fairness, responsiveness) | 1–5 each, optional. The set comes from the category config (Build default (provisional)) |
| Text | Optional, 0–1000 characters. Profanity is checked server-side, with an inline warning client-side |
| Context | Optional chips: "Visited shop", "Called", "Used service". These are labelled as the customer's own statements, not verified (REV-03) |
| Photos | Optional, max 5, JPEG/PNG/HEIC/WebP, ≤10 MB each (Build default (provisional), A-13), rights attestation checkbox required when photos are present |

- **Behaviour:** REV-01.1 If an active review exists, the screen opens in edit mode with the existing content and submitting creates a revision. Submit → "Submitted – visible after checks" if held for moderation, otherwise published.
- **States:** upload progress per photo; failure on one photo still allows submitting the text; offline → draft saved locally, submit disabled.
- **Analytics:** `review_submitted`, `review_edited`.
- **Links:** REV-01, REV-02, IMG-03, J07.

### SCR-MC-11 Report an issue
- **Entry:** profile, offer, review overflow. Guests allowed (rate-limited, RPT-01).
- **Fields:** reason (required, single select): Wrong price, Out of stock / not sold, Wrong phone, Permanently closed, Temporarily closed, Wrong location, Wrong service area, Suspicious / fraud, Inappropriate content, Other. Target (auto). Details text (required for Other and Suspicious, 10–500 characters; optional otherwise, max 500). Optional suggested correction (e.g. new phone, E.164 validation). Optional photo (1, same rules as reviews).
- **Rules:** RPT-01.1 Show the notice "Your identity is not shared with the business." Guest submissions pass a captcha/attestation challenge (Build default (provisional): Play Integrity / App Attest on mobile, Turnstile-like challenge on web, OD-05). The guest limit is 5 reports per device per day (Build default (provisional)).
- **States:** success → "Thanks – our team will review this." with a reference number; 429 → UX-ST-07.
- **Analytics:** `report_submitted`.
- **Links:** D018, RPT-01, RPT-02, J07.
- **R0 as built (ST-071, DEC-093), which comes before the lines above:** a page of its own from a link at the end of a shop's and an item's page. For a shop: the phone number, the address (or the area), the opening hours, it has closed for good, this may be a fraud, something else. For an item: the price, it isn't sold here, this may be a fraud, something else. Two taps: choose, then "Send report"; the words go under the choice. No sign-in, photo, captcha or reference number; 3 a day for a device. After sending it says who looks at it: the shop, or our team alone.

### SCR-MC-12 All categories
- Tree from the API (locale names), with search-within-categories. Selecting a category opens Results. Empty subcategories are hidden. Links: D006, D025, PROV-07, OD-03.

### SCR-MC-13 Saved businesses
- Local list for guests, synced for signed-in users. Sort by recently saved or distance. Unsave with an undo snackbar.
- ENG-02.1 On sign-in when the local list is non-empty: show the sheet "Merge {n} saved businesses from this device?" with **Merge** (union, no deletions) and **Keep account list only** (the local list stays on the device and is not deleted). Never overwrite silently.
- Removed or suspended branches show as "No longer available" with a Remove option.
- Links: D020, ENG-02.

### SCR-MC-14 Availability alerts (signed-in, P1 per ENG-03 "optional")
- Create from an offer or exact product: target = catalog item (exact) + radius (5/10/20 km) + origin (saved location). The alert list shows status (Active, Expired), with delete.
- **Rules:** ENG-03.1 Alerts can target only exact catalog items or first-party offers, never potential sellers. ENG-03.2 Push permission is requested in context at alert creation, not at launch. If push is denied, show "We'll show alerts in your inbox". ENG-03.3 Alert TTL: Build default (provisional) 30 days with a renew action (OD-07).
- **Validation:** max 20 active alerts per user (Build default (provisional)).
- **Analytics:** `alert_created`, `alert_deleted`, `alert_opened`.
- **Links:** D020, ENG-03, J08, NOT-02.

### SCR-MC-15 Account
- Guest view: "Sign in to sync saved items and write reviews" with a Sign-in button, plus Language, Saved locations (local) and Privacy.
- Signed-in view: masked phone, display name (optional, 2–40 characters), saved locations, notification preferences, language, "Switch to business mode" / "List your business", privacy and data, sign out, delete account.
- Links: ID-05, D015.

### SCR-MC-16 Saved locations
- CRUD with rename and delete. Choosing a location sets the active origin without changing others (LOC-02 AC). Validation as in SCR-MC-02.

### SCR-MC-17 Settings and privacy
- Language; analytics consent; notification toggles (alerts, review replies); location permission status with a link to OS settings; clear recent searches and "Clear location data" (LOC-01.8); download/delete my data request; **Legal**: Privacy Notice and Terms with version and effective date (LEG-04), Grievance Officer contact and a **"Raise a grievance"** form with ticket status (LEG-01; also on web and reachable by guests).
- ID-05.1 Account deletion: a two-step `ConfirmSheet` → OTP re-auth → the request is submitted and the status is shown as "Deletion requested on {date}". The explanation text states the retention exceptions (copy pending legal review, OD-11). If the user is the last owner of a business, show the warning "Your business listing will stay public but become unmanaged" (V2-LIF-01), and offer a transfer link first.
- Links: ID-05, NFR-14, V2-LIF-01.

### SCR-MC-18 OTP sign-in
- **Step 1, phone:** country fixed to +91 (Build default (provisional)), 10-digit Indian mobile, regex `^[6-9]\d{9}$`, consent checkbox for terms/privacy (links open the current versions, LEG-04), and a required checkbox **"I am 18 or older"** (LEG-02). Without it the user stays a guest: "You need to be 18 or older to create an account. You can still search and browse."
- **Step 2, OTP:** 6 digits with autofill. Resend is enabled after 30 s. Maximum 5 verification attempts per challenge and maximum 3 resends per 15 min (Build defaults (provisional), ID-02, OD-05). The challenge expires after 5 min.
- **Errors:** `err.OTP_INVALID` "Incorrect code. {n} attempts left." / `err.OTP_EXPIRED` "Code expired. Request a new one." / `err.OTP_RATE_LIMITED` with countdown / `err.OTP_DELIVERY_FAILED` "Couldn't send the code. Try again shortly." / `err.OTP_PAUSED` with countdown "We can't send codes right now. Try again in {time}." (DEC-005, DEC-102)
- **Rules:** responses never reveal whether a phone is registered (enumeration safety). Return to the originating screen with preserved state.
- **Analytics:** `otp_requested`, `otp_verified`, `otp_failed` (with reason code only).
- **Links:** ID-02, NFR-08.

### SCR-MC-19 Notification inbox (customer)
- In-app list of alert matches and review-reply notices. Tapping opens the target. When the target no longer exists, show "This item is no longer available". Links: NOT-01, ENG-03.

---

## 6. Flutter mobile – provider mode

Provider mode is optimised for frequent, quick upkeep tasks (status, reconfirmation, simple offers, photos, alerts). Heavy tasks (bulk import, team management, billing) deep-link to the web dashboard with "Open on web" unless a mobile screen is listed below.

### SCR-MP-01 Provider "Today"
- **Components:** business/branch switcher (only branches the user is scoped to, ID-03); verification state card (Draft / Pending / Approved / Rejected / Needs info); live status quick control; "Needs your attention" list (stale stock count, stale prices, expiring offers, new reviews, open reports, pending invitations); 7-day snapshot (impressions, profile views, call clicks, directions clicks).
- **States:** no business → "List your business or claim it" CTA (→ SCR-MP-02); pending claim → read-only draft with the banner "Changes stay private until verification is approved" (PROV-02).
- **Links:** D015, D016, D017, ANA-01, PROV-02.

### SCR-MP-02 Claim or create (onboarding wizard)
- **Steps:**
  1. Search for an existing business by name, phone or map.
  2. Matches are shown → "Claim this" or "None of these – create new".
  3. Duplicate check on create (PROV-01.1): normalised phone or a name within 150 m shows "This may already be listed" with the Claim path.
  4. Business basics.
  5. Location model.
  6. Contact and hours.
  7. Evidence upload.
  8. Review and submit.
- **Fields and validation:**

| Field | Rule |
|---|---|
| Business name | Required, 2–100 characters, no URL or phone patterns |
| Primary category | Required, from taxonomy. Up to 5 additional categories (PROV-07) |
| Proposed new category | Optional free text 3–50 characters. Saved as a proposal and **not** added to the taxonomy (PROV-07 AC) |
| Location model | Required: Storefront / Service-area only / Hybrid (PROV-04) |
| Shop address + shop location | Required for Storefront/Hybrid. **No map and no Google** (ADR-13.1, ADR-13.3). **1.** Primary button "I'm at this branch now – use my location" (its words: DEC-112; one-shot GPS; if accuracy is worse than 100 m: "Move closer to the entrance and try again"). **2.** Address fields: line, landmark, locality (our locality search), pincode. This is the text customers see. **3.** Not at the shop → "Use my address instead": the point is geocoded from the address, and the owner later gets the task "Confirm its location. Tap once when you're there, so distances are exact". The point must be inside the service boundary, otherwise "Outside Bengaluru service area" (J06 exception). A GPS point > 300 m from the address is accepted but flagged for moderator review |
| Private base address | Service-area only, optional, with the label "Private – never shown to customers" and a lock icon (LOC-05) |
| Service area | Required for Service-area/Hybrid: choose localities (multi-select) or a radius from a public base locality (2–25 km, Build default (provisional)) |
| Public phone | Required, E.164 +91 mobile or landline, with an optional OTP check of the phone number (Build default (provisional): verify the mobile by OTP, landlines by moderator) |
| WhatsApp/alt phone | Optional |
| Evidence | Required for claim/verification: one or more files (PDF/JPG/PNG ≤10 MB, max 5). The accepted evidence types list is pending OD-09/A-02. Build default (provisional): GST certificate, shop & establishment licence, utility bill + storefront photo, or trade licence. Someone who has no shop sends a photo of their tools, or of them at work, in place of the storefront photo (DEC-106, DEC-108) |

- **Behaviour:** the draft autosaves every step server-side as a private draft (and locally when offline). Submitting creates a ClaimCase. Rejection shows the reason codes and the Appeal action (PROV-03).
- **States:** a claim closed because another claim was approved (`CONFLICT_RESOLVED`) → "This business has been verified for someone else, so this claim was closed. If you run it, contact support." (no claimant details are revealed; while claims are open nothing says another exists; DEC-059).
- **Analytics:** `claim_started`, `business_draft_created`, `claim_submitted`.
- **Links:** D004, D016, PROV-01/02/03/04/07, LOC-05, J03, J04, J06.

### SCR-MP-03 Claim status
- A timeline drawn from the claim state machine (§9.1). Actions depend on state: Upload more evidence (NeedsInfo), Appeal (Rejected, within 30 days, Build default (provisional)), Withdraw.
- Links: PROV-03, J03, J10.

### SCR-MP-04 Live status and hours
- **Live status:** three large buttons (Available / Busy / Unavailable) plus duration (1 h, 2 h, 4 h, 8 h, 12 h or 24 h). The default is 4 h and the maximum 24 h (DEC-072, OD-07). Shows "Expires at {time}". The server timestamp is authoritative.
- **Hours:** weekly grid (multiple intervals per day, overnight allowed), holidays (date + closed/special hours), emergency availability toggle with hours/phone. Validation: an interval's end comes after its start unless the overnight flag is set; no overlapping intervals; holiday dates are in the future or today.
- **Offline:** status change is queued with a visible "Pending – will send when online" label. It is discarded if the queued duration has already expired.
- **Links:** D012, PROV-05, PROV-06.

### SCR-MP-05 Catalog list (branch)
- Search and filter (in stock, stale, offers, unpublished). Each row shows name, price type/value, stock badge, freshness and a quick reconfirm. Bulk select → "Mark in stock", "Mark out of stock", "Reconfirm prices". Banner when an import or AI job is processing.
- CAT-01.1 Edits apply only to the selected branch. Copying to other branches is an explicit action ("Copy to branches…") that requires permission on each target branch.

### SCR-MP-06 Offer editor (manual / from template)
- **Fields and validation:**

| Field | Rule |
|---|---|
| Kind | Product / Service |
| Template (optional) | Search templates (CAT-03). Selecting one pre-fills name, category, attributes and illustrative image. **Price and stock fields are left empty** and must be entered by the provider (CAT-03 AC) |
| Name | Required, 2–120 characters |
| Category | Required, taxonomy leaf |
| Brand / model | Optional, 1–60 characters each. Model is required when the template defines it as an identifier |
| Description | Optional, ≤1000 characters |
| Price type | Required: FIXED / STARTING_AT / HOURLY / QUOTE (CAT-02) |
| Amount (INR) | Required unless QUOTE. 0 < amount ≤ 99,99,99,999.99, two decimals (numeric(12,2)). Hidden when QUOTE |
| Stock status (products) | In stock / Limited / Out of stock / Made to order (Build default (provisional) set, OD-07) |
| Service details (services) | Optional: duration estimate, coverage note |
| Promotion | Optional: text ≤80 characters, start date and **required** end date, end date at least today |
| Photos | Up to 8. Rights attestation required. AI cleanup is optional (IMG-02) |
| Publish | Toggle. Publishing requires a verified business (PROV-02) |

- **Behaviour:** saving stamps `price_confirmed_at` and `stock_confirmed_at` separately, and only for fields the user actually confirmed or changed (CAT-06).
- **Links:** CAT-01/02/03/06/07, IMG-01/02/03, J06.

### SCR-MP-07 Photo capture and AI suggestions
- Camera or gallery → upload (signed URL) → processing → show original versus cleaned version side by side with suggested category/name/attributes and their confidence. The provider must choose "Use cleaned", "Keep original" and accept or reject each suggested field. Nothing is published until accepted (IMG-02 AC). AI never edits brand/model markings, and any such change is flagged and rejected by default.
- **States:** AI unavailable or quota reached → "Enhancement unavailable – your original photo will be used" (Arch §16); scan blocked → "This image couldn't be accepted: {reason}" (IMG-03).
- **V2:** if extra AI capacity is chargeable, the estimated credits are shown before running (V2-MON-02). The V1 baseline allowance is never removed.

### SCR-MP-08 Insights (mobile summary of SCR-WP-17)
### SCR-MP-09 Provider notifications inbox and preferences (summary of SCR-WP-20)
### SCR-MP-10 Reviews and reply (mobile version of SCR-WP-15)
### SCR-MP-11 Freshness reminders (reconfirm list from a push deep link, CAT-07)

---

## 7. Next.js customer web

Web customer screens mirror the mobile customer screens in behaviour, labels and states (§5). Only the differences are listed here.

| Screen | Mirrors | Web-specific requirements |
|---|---|---|
| SCR-WC-01 Home | MC-03 | SSR. Location defaults to "Bengaluru" until the user acts. Geolocation is requested only on button click. Category links are crawlable anchors to `/bengaluru/{category}` |
| SCR-WC-02 Results | MC-05 | All search state lives in the URL (`q, loc, lat, lon, r, f, cursor`), so back/forward and reload restore state (SRCH-06). List only, no map (ADR-13). `noindex` |
| SCR-WC-03/04 Category pages | — | ISR landing pages listing first-party verified branches ranked by organic signals. Potential sellers are **excluded** from indexable lists. Includes a freshness summary and FAQ copy. Pagination uses `?page=` with canonical links |
| SCR-WC-05 Branch | MC-07 | `tel:` link works on desktop (shows the number prominently for copying). Directions opens the map provider URL. JSON-LD per §4.2. On-demand ISR revalidation is triggered by BranchUpdated/OfferChanged/ReviewPublished events |
| SCR-WC-06 Reviews | MC-09 | SSR paginated |
| SCR-WC-07 Offer | MC-08 | 404 when unpublished |
| SCR-WC-08 Report | MC-11 | Web challenge for guests |
| SCR-WC-09 Saved / 10 Alerts / 11 Account | MC-13/14/15–17 | Guests use localStorage with try/catch |
| SCR-WC-12 Sign-in | MC-18 | `autocomplete="one-time-code"` |
| SCR-WC-13 For business | — | Explains the free tier (ENT-01), states that paid plans never affect search ranking (D010), and links to sign-in → onboarding |
| SCR-WC-14 How listings work | — | Explains the trust labels in §1.1. Required for transparency and linked from every "?" info icon |

**UX-WEB-10.** Performance budget (supports NFR-01/04 intent): LCP ≤ 2.5 s on 4G mid-range Android emulation, JS for the branch page ≤ 150 KB gzipped excluding the map, and the map bundle loaded only on interaction (Build default (provisional), OD-13/OD-14).
**UX-WEB-11.** Responsive breakpoints: 360, 768, 1024, 1280. At 400 px or less: single column with a sticky bottom Call/Directions bar.
**UX-WEB-12.** The cookie/analytics consent banner appears only when non-essential analytics is enabled (UX-AN-05).

---

## 8. Next.js provider dashboard

Global: business switcher; branch switcher (scoped); role badge (Owner, Branch manager, Catalog editor); breadcrumb; persistent "View public listing" preview (rendered from the **public projection API**, so a privacy leak would be visible in testing). Every mutating form uses idempotency keys and optimistic concurrency (`409 Conflict` → "This was changed by {someone} – reload to see the latest").

### SCR-WP-01 Overview
- KPI tiles with explicit definitions on hover (ANA-02): "Impressions – times your listing appeared in results", "Profile views", "Call clicks – taps on Call; we can't see if a call happened", "Directions clicks". Attention list as in MP-01. Verification state. Free-tier status card ("Your listing is free forever", ENT-01).

### SCR-WP-02 Onboarding wizard / SCR-WP-03 Claim status
- Same fields and rules as SCR-MP-02/03, laid out in a multi-column form. Evidence viewer: the provider can see their own uploads only.

### SCR-WP-04 Business profile
- Name, description (≤2000 characters), categories, logo (rights attested), website (https URL validation), operational state request (Temporarily closed with an optional reopening date, Permanently closed → `ConfirmSheet` with reason; these are separate from account closure, D036). Edits while unverified are saved to the draft and marked "Not published".

### SCR-WP-05 Branches / SCR-WP-06 Branch details
- Branch list with status. Add branch (owner only). Branch details include the location model with the same privacy rules. A **privacy preview** panel shows exactly what customers will see (LOC-05.2: for service-area-only, the preview must display "No address or map shown publicly").

### SCR-WP-07 Hours / SCR-WP-08 Live status
- As in MP-04, plus bulk holiday import ("Apply to all branches", permission-checked per branch).

### SCR-WP-09 Catalog list
- Data grid: column sort, filters (category, stock state, freshness state, published, has promotion), inline edit price/stock with confirmation stamps, bulk actions, export CSV (own branch data). Empty state: "Add your first product or service" with three options: Manual, From template, Import file (D026).
- *(DEC-112:)* the page speaks of what the business does: "Services", "Items for rent" or "Rooms" when everything it does is that, else "Products and services".

### SCR-WP-10 Offer editor
- Fields as SCR-MP-06. Adds "Duplicate to branches" and an attribute editor driven by category attribute definitions.
- *(DEC-112:)* its words go by the category chosen. A service and a room have no Brand and Model; one saved before can still be corrected.

### SCR-WP-11 Imports / SCR-WP-12 Import preview and result (CAT-04, CAT-05, J05)
- **Step 1:** download template (CSV/XLSX, EN headers plus KN header comments).
- **Step 2:** upload. Validation: `.csv` or `.xlsx` only, ≤10 MB, ≤5,000 rows (Build defaults (provisional), A-13). Macros/XLSM are rejected. Formula cells are treated as literal text, and cells starting with `= + - @` are escaped on export (formula-injection safety).
- **Step 3:** column mapping UI (auto-mapped with confidence, user adjustable) and category mapping for unmapped values.
- **Step 4:** preview table with tabs **Adds / Updates / Unchanged / Errors / Duplicates**. Each row shows its row number, status and field-level error text (e.g. "Row 42: price_type 'fixd' not recognised. Use FIXED, STARTING_AT, HOURLY, QUOTE.").
- **Step 5:** commit. Options: "Apply valid rows only" or "Fix and re-upload". Partial apply requires an explicit choice (Arch §6.3).
- **Behaviour:** CAT-05.1 The commit button is disabled after the first click, and a replay with the same job ID is a no-op that shows the existing result. Progress shows a status (Queued / Processing n% / Completed / Completed with errors / Failed) and survives page reloads. Rows with errors are downloadable as a CSV with an error column. Imported price/stock rows set confirmation timestamps only when those columns are present and non-empty. After completion, a prompt offers "Review freshness".
- **States:** scan rejected → "File rejected for security reasons"; job failed → "No changes were applied" (when atomic) with Retry.
- **V2:** extra import capacity beyond the baseline quota shows a credit estimate first (V2-MON-02).

### SCR-WP-13 Media library
- Grid with provenance (Original / Template – illustrative / AI-processed), moderation status (Processing / Approved / Rejected + reason / Pending AI review), and per-image AI suggestion review (as MP-07).

### SCR-WP-14 Freshness center (CAT-07, D017)
- Lists of stale stock, stale prices, stale service details and offers expiring in 7 days. Each has one-tap "Still correct" and edit actions. Category freshness windows are shown from the server config (OD-07). Reminder settings link to SCR-WP-20.

### SCR-WP-15 Reviews and replies
- Review list with filters. Reply editor (≤1000 characters, one reply per review, editable). Customer text is read-only (REV-02). Reply status: Published / Under moderation. "Report this review" for abuse. Reviewer identity shows only the display name or initial.

### SCR-WP-16 Reports about my listing
- Shows reports **about factual data** with reason, status and resolution. Reporter identity is never shown (RPT-01). Provider can respond with "Fixed" (link to the edit) or "Dispute" with an optional note.
- **R0 as built (ST-071, DEC-093):** not a page of its own but rows of the overview's "Needs your attention": what customers say is wrong, how many, the day of the last report, a button to change it, "I have fixed it" and "It is right" (no note), and the day by which to answer. A possible fraud is never shown.

### SCR-WP-17 Analytics (ANA-01, ANA-02, J09)
- Date range (7/30/90 days, custom ≤ 12 months), branch selector. Charts: impressions, profile views, call clicks, directions clicks, top search *categories* bringing impressions (aggregate only), freshness score.
- A metric glossary is always visible. No individual queries or users. Buckets under 5 show "<5" (UX-AN-04). No "leads", "conversions" or "sales" wording (ANA-02 AC). Premium analytics extras, if gated by entitlement, show an upgrade prompt that never implies a ranking effect.

### SCR-WP-18 Team and roles (D005, ID-03, ID-04)
- Members table (name, masked phone, role, branch scopes, status). Invite: phone + role (Branch manager / Catalog editor) + branch scope (one or more). The invite expires in 7 days (Build default (provisional)). Change role or remove → `ConfirmSheet`. Staff cannot see this screen beyond their own entry. Owners cannot remove the last owner here; that requires a transfer (SCR-WP-19).

### SCR-WP-19 Ownership transfer (D038 revised, V2-OWN-01..04, ID-04)
- **Outgoing (current owner):** shows incoming requests with the requester's display name, masked phone and stated reason. Approve requires step-up OTP re-authentication followed by a final `ConfirmSheet` that summarises the role changes. Reject takes an optional reason.
- **Incoming (claimant):** "Request ownership" form with reason and optional evidence. Status follows the §9.3 states. The expiry countdown is shown with the text "If the owner doesn't respond, ownership does **not** change. You can contact support." → link to the support exception (V2-OWN-03).
- **Rules:** no auto-approval on timeout. Approval window: Build default (provisional) 7 days (V2 open item "ownership approval timeout"). A transfer flagged as suspicious shows "On hold for security review" and cannot be finalised (V2-OWN-04).
- Under V1 (pre-V2 flag) ID-04 transfer uses the same owner-approval UI, because D038 revised governs.

### SCR-WP-20 Notification preferences and inbox (NOT-01, NOT-02, J09)
- Per event type (verification, reports, reviews, freshness reminders, import results, transfer requests) × channel (In-app always on, Push, SMS, WhatsApp). Channel priority order is drag-sortable. Explanation: "We send through your first available channel and only fall back if it fails." WhatsApp/SMS opt-in requires explicit consent checkboxes recorded with a timestamp. Security-critical events (ownership transfer) are always delivered in-app and via SMS and cannot be disabled (Build default (provisional)).

### SCR-WP-21 Plan and entitlements (ENT-01, ENT-02, D023)
- Shows Free (permanent) features and premium features (read-only, "Coming soon" in V1). A mandatory statement: "Paid features never change your position in search results." No payment UI in V1.

### SCR-WP-22..25 V2 billing (feature flag `v2_billing`, off in V1)
| Screen | Contents | Source |
|---|---|---|
| WP-22 Wallet | Balances separated: Purchased (never expires), Promotional (with each lot's expiry date), Reserved, Available. Top-up (denominations OD/V2 open item) and ledger table | V2-WAL-01/02/03, J1, J2 |
| WP-23 Usage & price catalog | Feature list with unit price/version, usage history by feature, monthly cap setting | V2-MON-01/03 |
| WP-24 Invoices (postpaid accounts) | Invoices, status and overdue banner. Banner text: "Overdue: paid features paused. Your free listing stays live." | V2-BIL-01/02/03 |
| WP-25 Refunds | Select a purchase → eligible unused purchased credits (reserved on request) → reason → status timeline (§9.5) | V2-REF-01/02/03, J4 |

- **Pre-execution quote dialog (any chargeable action):** "This will use ~{n} credits (₹{x}). Available: {a}." with Confirm/Cancel. Insufficient balance → disabled with "Top up" (V2-MON-02).
- Credits-to-INR display format pending the V2 open item. Build default (provisional): show both credits and INR.

### SCR-WP-26 Close provider account (V2, D036, V2-LIF-01, J5)
- A checklist screen: outstanding invoices, pending refunds, roles held. If the user is the last owner, the warning reads "The business will remain listed as 'Not managed by owner'. It will not be marked closed." with options to transfer first or proceed. A separate link, "Is the business itself closing? Mark business closed", goes to SCR-WP-04. Requires OTP step-up.

---

## 9. State machines rendered in UI

Every status chip shown to users maps 1:1 to these states. Labels are i18n keys `common.state.<machine>.<state>`.

### 9.1 Claim / verification case (PROV-02/03, J03, J10)
```mermaid
stateDiagram-v2
  [*] --> Draft
  Draft --> Submitted: submit evidence
  Submitted --> InReview
  InReview --> NeedsInfo: moderator requests info
  NeedsInfo --> InReview: provider responds
  InReview --> Approved
  InReview --> Rejected
  Rejected --> Appealed: appeal within window
  Appealed --> Approved
  Appealed --> RejectedFinal
  Draft --> Withdrawn
  Submitted --> Withdrawn
  Approved --> Revoked: admin action
```
The UI shows Draft and Submitted/InReview as "Pending" to the provider, with the last-updated timestamp.

### 9.2 Offer field freshness (CAT-06/07, PROV-06)
`Fresh → Stale (window passed) → Expired (hard expiry: live status, promotions)`. `Unknown` = never confirmed. Each of stock, price, service details and live status has its own instance. UI: Fresh → `provider_confirmed`. Stale/Unknown → `not_recently_confirmed`. Expired promotion → hidden or "Offer expired".

### 9.3 Ownership transfer (V2-OWN, D038 revised)
```mermaid
stateDiagram-v2
  [*] --> Requested
  Requested --> PendingOwnerApproval
  PendingOwnerApproval --> Approved: owner approves after step-up
  PendingOwnerApproval --> Rejected
  PendingOwnerApproval --> Expired: timeout (no ownership change)
  PendingOwnerApproval --> OnHold: suspicious flag
  OnHold --> PendingOwnerApproval: cleared
  OnHold --> Rejected
  Approved --> TransferCompleted
  Rejected --> SupportExceptionReview: claimant opens case
  Expired --> SupportExceptionReview
  SupportExceptionReview --> TransferCompleted: authorised decision + evidence
  SupportExceptionReview --> Denied
```

### 9.4 Management vs operational state (V2-LIF-01, D036/D037)
Two independent chips are shown on Admin Business 360 and in the provider's profile: **Management**: Managed | Unmanaged. **Operation**: Active | TemporarilyClosed | PermanentlyClosed | Suspended. Customers see "Not managed by owner" only for Unmanaged, and only the operational states other than Suspended (a suspended listing returns 404).

### 9.5 Refund (V2-REF) and premium operation (V2-MON)
Refund: Requested → EligibilityReview → Reserved → Approved/Rejected → Processing → Completed | Failed (shown as "Needs attention – support is reconciling"). Operation: Quoted → Reserved → Executing → Settled | Released | Reversed. UI shows reserved credits as "On hold".

### 9.6 Import job (CAT-04/05)
Uploaded → Scanning → Parsing → AwaitingMapping → PreviewReady → Committing → Completed | CompletedWithErrors | Failed | Rejected(security). PreviewReady expires after 24 h (Build default (provisional)).

### 9.7 Review and report
Review: Pending → Published | Held → Published | Removed (author sees "Removed: {reason}"). Report: Open → Triaged → AwaitingProvider → Resolved(Corrected | NoChange) | Escalated.

---

## 10. Admin / moderator console

Global rules:
- UX-AD-01 Strong authentication: OTP plus a second factor (TOTP/WebAuthn, Build default (provisional)), session timeout 30 min idle.
- UX-AD-02 Least privilege: Moderator versus Admin role. Menu items appear by permission, and the server enforces them.
- UX-AD-03 Every decision needs a reason code plus an optional note, and creates an audit record (OPS-01, V2-AUD-01).
- UX-AD-04 Evidence documents open in a restricted viewer (watermarked with the moderator ID, download disabled by default). Each access is audited.
- UX-AD-05 PII is masked by default and revealed by "Reveal", which is audited.

| Screen | Purpose / components | Actions | Links |
|---|---|---|---|
| AD-01 Queue overview | Counts and SLA ageing per queue (verification, reviews, media, reports, appeals, ownership exceptions, imports failed) | Assign to me | OPS-01, OD-09 |
| AD-02/03 Verification queue/case | Applicant, business (existing listing vs new), evidence viewer, duplicate/conflict panel (other claims, same phone/name), risk signals, case history, audit | Approve, Reject (reason codes), Request info, Escalate, Link to existing listing | PROV-02/03, J10, D004 |
| AD-04 Review moderation | Flagged reviews, abuse signals (burst, same device cluster), revision history, provider reply | Publish, Hold, Remove (reason), Restore | REV-02, J07 |
| AD-05 Media moderation | Scan result, image, provenance, rights attestation, AI diff | Approve, Reject (reason) | IMG-03 |
| AD-06/07 Reports | Report details, target current data vs suggested correction, evidence, provider response | Apply correction (edits public data with diff preview), No change, Escalate, Notify provider. *(ST-071, DEC-093:)* in R0 the list shows what needs staff, what is with the shop and what is closed; staff close a case or ask the shop again, and suspend on the business's own page. Correcting comes with ST-083 | RPT-02 |
| AD-08 Appeals | Original decision, new evidence | Uphold, Overturn | PROV-03 |
| AD-09 Taxonomy | Tree editor with stable IDs, EN/KN names (both required for activation), attribute definitions, freshness window per category | Create, Rename, Deactivate (no hard delete), Move | D006, PROV-07, CAT-07 |
| AD-10 Category proposals | Provider free-text proposals with frequency | Accept as new / Map to existing / Reject | PROV-07 |
| AD-11 Aliases and synonyms | Locale, alias, normalised form, mapped concept. Test box shows how a query is parsed | CRUD | SRCH-02, D028 |
| AD-12 Templates | Product/service templates and licensed images with licence source and expiry | CRUD. An image is illustrative by default | CAT-03, IMG-01, OD-10 |
| AD-13 Business 360 | Branches, management + operational state, claims, roles, reports, audit timeline, public-projection preview | Suspend/unsuspend, set operational state (with evidence), set Unmanaged | V2-LIF, D036, D037 |
| AD-14 User | Roles across businesses, sessions, deletion requests | Revoke session, Remove role | ID-03/05 |
| AD-15 Entitlements | Plan matrix (OD-12), per-business overrides | Edit. The banner reminds that entitlements cannot affect organic ranking | ENT-02 |
| AD-16 Flags and config | Feature flags per environment, freshness windows, radius steps, rate limits | Toggle with reason | OPS-01, NFR-10 |
| AD-17 Notifications | Templates (EN/KN, DLT/WhatsApp approval status), channel health, dead-letter queue | Retry, Disable template | NOT-01/02, OD-05 |
| AD-18 Audit log | Filter by actor/target/action/time. Read-only, export restricted | — | OPS-01, V2-AUD-01 |
| AD-19 Ownership exceptions | Support case, evidence, current owner contact attempts, risk flags | Approve exception (requires a second authorised reviewer, Build default (provisional)), Deny, Hold | V2-OWN-03/04 |
| AD-20..22 Billing (V2) | Price versions with effective dates, postpaid applications and credit limits, refund decisions, reconciliation mismatches | Approve/Reject with reason | V2-MON-01, V2-BIL-01, V2-REF |
| AD-23 Search quality | Run a query as a given location/language, view interpretation, ranking features (excluding any entitlement feature), relevance fixtures with grading | Save fixture | NFR-05, A-09 |

---

## 11. Accessibility requirements (NFR-11)

| ID | Requirement | Test |
|---|---|---|
| UX-A11Y-01 | WCAG 2.2 AA for web, and the platform equivalents (TalkBack/VoiceOver) for Flutter | Automated axe/Flutter semantics checks plus a manual audit of J01, J02, J03, J07 |
| UX-A11Y-02 | Every icon-only control has a localised label (`a11y.*`) | Lint rule |
| UX-A11Y-03 | Trust badges are announced in full ("May sell, not confirmed") | Screen-reader script |
| UX-A11Y-04 | Dynamic text up to 200% without loss of content or functions | Golden tests at 1.0/1.5/2.0 |
| UX-A11Y-05 | Map is never the only way to reach a result | E2E test with map disabled |
| UX-A11Y-06 | Focus order follows visual order. Modals trap focus, and Esc/back closes them | Manual |
| UX-A11Y-07 | Kannada screen-reader output verified with Google TTS Kannada voice | Bilingual QA |
| UX-A11Y-08 | Motion respects reduce-motion settings | Manual |
| UX-A11Y-09 | Form errors are announced and linked to their fields (`aria-describedby`) | axe |

---

## 12. Cross-screen acceptance criteria (Given/When/Then)

| ID | Scenario |
|---|---|
| AC-UX-01 (SRCH-05) | **Given** a POTENTIAL_SELLER result, **when** rendered on any client, **then** no price, stock or model value is present in the DOM/widget tree and `trust.may_sell_unconfirmed` is visible. |
| AC-UX-02 (SRCH-04) | **Given** two branches with identical organic signals and different entitlements, **when** results render, **then** their order is the server order and their cards are pixel-identical apart from data. |
| AC-UX-03 (LOC-05) | **Given** a service-area-only branch, **when** its profile, map, share text, SSR HTML, JSON-LD and provider preview are inspected, **then** no address or coordinates appear and Directions is not offered. |
| AC-UX-04 (SRCH-06) | **Given** a filtered, scrolled list at radius 10 km, **when** opening a branch profile and pressing Back, **then** query, filters, radius and scroll position are restored. |
| AC-UX-05 (ADR-13) | **Given** any client build, **when** screens are inventoried, **then** no in-app map, pin or "Pick on map" control exists. |
| AC-UX-06 (LOC-03) | **Given** sparse results, **when** the server expands to 20 km, **then** the banner states 20 km and offers Change. **Given** the user then selects 5 km, **then** results stay at 5 km with no auto-expansion. |
| AC-UX-07 (PROV-06) | **Given** a live status that expired 1 minute ago, **when** viewed (online or offline cache), **then** "Not recently confirmed" is shown and not "Available". |
| AC-UX-08 (CAT-06) | **Given** fresh price and stale stock, **when** the offer is shown, **then** price shows `provider_confirmed` and stock shows `not_recently_confirmed`. |
| AC-UX-09 (ID-01, ADR-12) | **Given** a guest, **when** opening a branch, **then** no phone number is present in the UI, DOM or response, and Call shows "Sign in to call". **When** the guest taps Call and completes OTP, **then** the app returns to the branch and the dialer opens. **Given** a signed-in user, **when** tapping Call, **then** the dialer opens with no prompt. |
| AC-UX-10 (ENG-02) | **Given** a guest with 3 local saves signing into an account with 2 saves, **when** the merge sheet is shown and Merge is selected, **then** 5 (union) saves exist and none were deleted. |
| AC-UX-11 (CAT-03) | **Given** a template is selected, **when** the editor opens, **then** price and stock are empty and publish is blocked until the provider enters them. |
| AC-UX-12 (CAT-05) | **Given** an import commit is double-clicked or replayed, **then** one job result exists and no duplicate offers are created. |
| AC-UX-13 (V2-OWN-02) | **Given** a transfer request that expires, **when** the claimant views it, **then** the status is "Expired – ownership unchanged" with a support link, and the owner's access is unchanged. |
| AC-UX-14 (V2-BIL-03) | **Given** an overdue postpaid account, **when** customers view the listing, **then** it is fully visible, and the provider sees only premium features paused. |
| AC-UX-15 (REV-03) | **Given** platform and third-party ratings, **when** shown, **then** they are in separate rows with source labels and counts, and no "verified" wording appears. |
| AC-UX-16 (ANA-02) | **Given** the analytics page, **when** rendered, **then** the terms "lead", "conversion" and "sale" do not appear in any locale string used by the page. |
| AC-UX-17 (D013) | **Given** the English UI, **when** a Kannada-script query is submitted, **then** results are returned and the UI language does not change. |
| AC-UX-18 (UX-I18N-05) | **Given** a P0 screen key missing in `kn`, **when** CI runs, **then** the build fails. |
| AC-UX-19 (D001) | **Given** any client build, **when** screens are inventoried, **then** no booking, checkout, payment (V1) or chat screen exists. |

---

## 13. Provisional build defaults register (this document)

| Default | Value | Open item |
|---|---|---|
| Offline cache scope/TTL | 20 profiles, saved, recents, categories, 7 days | OD-13 |
| Numerals / time format | Western numerals, 12 h | OD-13 |
| Low-sample threshold | <5 | OD-11, J09 |
| Analytics consent | Opt-out on mobile, opt-in on web | OD-11 |
| Interpretation confidence threshold | 0.6 | A-09, OD-08 |
| Coverage boundary | Backend polygon config | OD-02 |
| OTP limits | 5 attempts, 3 resends/15 min, 5 min expiry, 30 s resend | OD-05 |
| Guest report limit / challenge | 3 per day per device, 10 per day per IP (DEC-072, RPT-01.1); attestation/captcha | OD-05, A-08 |
| Upload limits | Photo ≤10 MB; import ≤10 MB / 5,000 rows | A-13 |
| Live status max duration | 24 h | OD-07 |
| Alert TTL / max alerts | 30 days / 20 | OD-07 |
| Stock status set | In stock, Limited, Out of stock, Made to order | OD-07 |
| Evidence types | GST, S&E licence, utility bill + storefront photo (without a shop: a work photo, DEC-108), trade licence | OD-09, A-02 |
| Appeal window | 30 days | OD-09 |
| Staff invite expiry | 7 days | — |
| Ownership approval window | 7 days, never auto-approves | V2 open items |
| Ownership exception | Two-reviewer approval | V2 open items |
| Admin 2FA / idle timeout | TOTP/WebAuthn, 30 min | NFR-08 |
| Locality index threshold | ≥3 first-party results | OD-02 |
| Closed-page noindex | 90 days | — |
| Web perf budget | LCP ≤2.5 s, 150 KB JS | OD-14 |
| i18n library (web) | next-intl | OD-13 |
| Credits display | Credits + INR | V2 open items |
| Kannada strings | Drafts, need native review | NFR-11 |
| Brand name / domain | "itsNearby", `<domain>` placeholder | OD-01 |
