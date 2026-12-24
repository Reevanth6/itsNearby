# ST-042 Web profile pages, category and locality pages, JSON-LD, sitemap; Call and Directions

Status: DRAFT for review (architect, security-privacy, ux-localization), 2026-12-13. Branch `st-042-web-profiles`.

Sources: 02 §4.2 (UX-WEB-01..04, metadata table), SCR-WC-03..05, SCR-MC-07, ARC-07.1, ADR-12, ADR-13 (no map;
Directions deep link only), ID-01.1, ENG-04, API-21.0, API-21.1, API-21.6, API-20.1, LOC-05, DEC-033, DEC-041,
security review ST-041 S-4, ST-040 architect follow-up (forwarded address), ST-004 follow-up (hreflang).

## 1. Scope (DEC-041: one PR)

1. **Branch profile page** `/{locale}/b/{business-slug}-{branch uuid}` (SCR-WC-05), server-rendered from
   `GET /v1/branches/{id}` as a guest, cached up to 300 s.
2. **Call and Directions** on profiles and on first-party result cards (DEC-033): signed-in callers see the phone
   and can call or get directions; guests see "Sign in to call" and, after sign-in, the dialer or maps opens
   (ID-01.1). Each tap sends `POST /v1/events/contact-click` (API-21.6).
3. **Result cards link to the profile** (DEC-019 said cards are not links until the branch pages exist).
4. **Category pages**: city `/{locale}/c/{category-slug}` (SCR-WC-03) and category × locality
   `/{locale}/c/{category-slug}/{locality-slug}` (SCR-WC-04), from `GET /v1/search` as a guest; indexable only with
   at least 3 first-party results (02 §4.2, provisional).
5. **Metadata on every indexable page**: title and description per 02 §4.2, canonical, `hreflang` en-IN, kn-IN and
   x-default (UX-WEB-01), Open Graph with the branded generic card (no provider photos yet, ST-051).
6. **JSON-LD**: `LocalBusiness` on profiles (storefront and hybrid: `address`, `geo`; service area: `areaServed`
   only), `openingHoursSpecification`, no `telephone` (ADR-12), no `aggregateRating` until platform reviews exist
   (ST-070); `ItemList` of first-party branches on category × locality pages; `WebSite` + `SearchAction` on home.
7. **Sitemap** `/sitemap.xml`: home, category city pages, profiles, and category × locality pages that pass the
   3-result rule, each in both locales with alternates.
8. **The visitor's address reaches the API** (S-4, ST-040 follow-up): the web server is a trusted proxy of the API
   and forwards the visitor's address, so guest limits apply per visitor, not to the web server.

Out of scope: offer pages and the catalog section (ST-060), reviews and ratings (ST-070), photos (ST-051), Save,
Share sheet and Report (their stories), the instant refresh on `BranchUpdated` (DEC-041: ST-051/ST-053), Android
(ST-043).

## 2. Routes and rendering

| Route | Render | Data (as a guest) | Indexable |
|---|---|---|---|
| `/{locale}/b/{slug}-{uuid}` | dynamic page; the API fetch is cached 300 s (`next.revalidate`) | API-21.1 | yes unless 404; a permanently closed branch is `noindex` once its last update is over 90 days old (UX-WEB-03, provisional) |
| `/{locale}/b/{uuid}` and a stale slug | 308 to the canonical URL (UX-WEB-02) | API-21.1 | no |
| `/{locale}/c/{category-slug}` | dynamic; fetches cached 300 s | category by slug, search with the category filter from the city centre at 50 km | yes |
| `/{locale}/c/{category-slug}/{locality-slug}` | dynamic; fetches cached 300 s | category, locality by slug, search from the locality | only with ≥ 3 first-party results, else `noindex,follow` |
| `/sitemap.xml` | dynamic, cached 1 h | §7 | n/a |

- **Why "dynamic" and not ISR.** Forwarding the visitor's address (§6) reads the request headers, which makes the
  page dynamic. The API answer is still cached per URL for 300 s in Next's data cache, so the API sees at most one
  guest read per branch and locale every 5 minutes, and the page renders from the cache. DEC-041's 5 minutes holds.
- **Live status and open now are worked out in the browser** from the hours, special hours and `expiresAt` in the
  cached answer (DEC-041), so a 5-minute-old answer never shows "Open" or "Available" wrongly. The server renders
  the week's hours; a small client component shows today's state. Same rules as the API's `OpeningHours`
  (Asia/Kolkata, special hours over weekly, a holiday closes the night before's hours after midnight; 01 §4.6) in
  a web port with its own tests against the API's cases.
- **404:** a non-uuid id or an API 404 renders `notFound()` ("This listing is no longer available", SCR-MC-07).
  410 for permanently removed needs a tombstone the API doesn't have yet: not in this story.
- **Slug:** the canonical path takes the API's `slug` (the business slug, ASCII, 03 §3). The page compares it with
  the path and redirects when they differ. The redirect is a 308 (Next's `permanentRedirect`), which search
  engines treat as a 301.

## 3. Profile page content (SCR-MC-07, web)

In order: header (the business's name, then the branch's unless one holds the other (DEC-084), badges: verified / unmanaged; categories; operational status);
`ContactActions`; live status and open now (client); hours (week, special days); location block (storefront: the
public address text and locality, no map; service area: "Serves: {localities}" and approximate radius, no address;
hybrid: both blocks); "Is this your business? Claim it" link to `/provider/onboarding` when unmanaged (PROV-01);
provenance footer when a third party supplied data (not yet: no third-party rows).

- **Unmanaged** (V2-LIF-03.1): the `trust.unmanaged` banner, live status hidden.
- **Permanently closed:** banner, Call and Directions hidden (SCR-MC-07 states); DEC-034 keeps the API's contacts
  for signed-in users, so the page hides the buttons, not the data.
- **Nothing private in the HTML** (UX-WEB-04, LOC-05): for a service area there is no point and no address in the
  markup, JSON-LD, OG tags or the RSC payload; the server passes the client components only what they show. A test
  scans the rendered HTML (§9).

## 4. Call and Directions (ADR-12, ID-01.1, ENG-04, DEC-033)

`ContactActions` is a client component on the profile and on first-party result cards.

- **Signed in** (`useSession()` is signed in):
  - On the profile, it fetches `GET /v1/branches/{id}` **in the browser** with the session (`getWithSession`), never
    on the server (S-4: no server render or cache ever holds a contact). It shows the primary phone in full,
    digit-grouped for screen readers, with a `tel:` link; WhatsApp as a `https://wa.me/{digits}` link; Directions
    as a link to `https://www.google.com/maps/dir/?api=1&destination={lat},{lon}` (ADR-13.3: the deep link is the
    only allowed Google touchpoint; no API key, no embed), only when `directionsAvailable`.
  - On a result card, the signed-in search answer already carries `primaryPhone` and `directionsAvailable`
    (ST-041); Directions needs the point, which cards don't carry (LOC-05.1 for service areas; storefront cards have
    distance only), so the card's Directions opens the profile with `?action=directions`, where the point is read.
- **Guest:** "Sign in to call" and "Sign in for directions" buttons. A tap goes to
  `signInHref(locale, returnTo)` with `returnTo` = the profile path plus `?action=call` or `?action=directions`
  (ST-013 keeps the query). Back on the profile, signed in, once the contacts arrive the action runs once
  (`window.location.assign("tel:…")` or opening the maps URL), then the `action` parameter is removed from the URL
  (`history.replaceState`) so a reload doesn't call again. A result card's guest tap goes to sign-in with the
  profile as `returnTo`.
- **A signed-in user without consents** gets the guest variant from the API (`SIGN_IN_REQUIRED`); the button then
  sends them to sign-in, whose consent step records them (DEC-006, the web consent gate noted at ST-013).
- **Click events:** each Call, WhatsApp or Directions tap by a signed-in user sends
  `POST /v1/events/contact-click` `{branchId, kind, anonSessionId, resultKind?, rankPosition?}` with
  `sendWithSession`, `keepalive: true`, fire and forget (a failure never blocks the call; nothing is retried).
  `anonSessionId` is a per-tab random uuid in `sessionStorage`. Result cards send `resultKind` and the 1-based
  rank; the profile sends neither. Guests send nothing (the endpoint is for signed-in users; the tap after sign-in
  is counted).
- **ENG-04.1:** nothing asks about the call afterwards.

## 5. Category pages (SCR-WC-03, SCR-WC-04)

- **Lookup by slug:** the web has `GET /v1/categories/{id}` only. Proposal: resolve the slug from the categories
  list the web already caches (`getCategories`, 300 s), walking the tree lazily is too slow; instead **add
  `slug` lookup to the API**: `GET /v1/categories/by-slug/{slug}` and `GET /v1/localities/by-slug/{slug}`
  (question q1). Localities need a `slug` column if they don't have one (check `taxonomy.localities`).
- **Results:** `GET /v1/search` as a guest with `categoryId`, `lang`, and the locality (`localityId`) or the city
  centre with `radiusKm=50`, first page only (20). The page lists first-party cards with links to their profiles;
  potential sellers are left out of the page and of `ItemList` (02 §4.2).
- **Title and description:** "{Category} near {Locality}, Bengaluru" and a count and freshness summary
  ("12 places · updated this week"); the city page "{Category} in Bengaluru".
- **3-result rule:** fewer than 3 first-party results → `noindex,follow`, and the page is left out of the sitemap.
- **Guest limit:** these pages are what crawlers fetch most; the forwarded address (§6) charges the crawler, and
  Cloudflare's bot rules sit in front (ADR-03).

## 6. The visitor's address (S-4, ST-040 follow-up)

- The API trusts `X-Forwarded-For` only from addresses in `TrustedProxies` (Infrastructure, already used for the
  load balancer). Add the web server's network (compose: the `web` service's subnet; production: ST-084's private
  network) to it by configuration, no code change in the API.
- Every server-side API call of the web sets `X-Forwarded-For` to the visitor's address as Next sees it
  (`headers().get("x-forwarded-for")`'s first entry from Cloudflare/the load balancer, else none). A server call
  made to fill the cache charges the visitor who caused the miss; cache hits cost the API nothing.
- Server-side calls never carry the visitor's token or cookies (S-4).

## 7. Sitemap

- `app/sitemap.ts` (Next's sitemap route), cached 1 h. Entries: home, each category city page, each public branch,
  each category × locality pair with ≥ 3 first-party branches; both locales with `alternates.languages`.
- **The API has no list of public branches or of category × locality counts.** Proposal (q2):
  `GET /v1/sitemap/branches?cursor=` (id, slug, lastUpdatedAt; 1000 a page, from `provider.v_public_branches`) and
  `GET /v1/sitemap/category-localities` (category slug, locality slug, first-party count ≥ 3; one aggregate over
  `search.search_documents`, cached). Both guest-readable, cached by the API, no contacts, no points. A sitemap
  over 50 000 URLs is split into an index (`generateSitemaps`).

## 8. Resources and concurrency (CS-40..48)

- The browser's contact fetch and click post use the existing `auth.ts` helpers (one refresh shared by callers).
  The profile's fetch is cancelled with an `AbortController` when the component unmounts (effect cleanup).
- The "run the action once" step is guarded by a ref and by removing `action` from the URL; React's strict-mode
  double effect must not call twice (a test runs it twice).
- No server state beyond Next's data cache (bounded by URL count; the sitemap's pages are paged).

## 9. Tests (each AC cites its ID)

- **Unit / component (Vitest):** slug and id parsing; canonical redirect; metadata per page (title, description,
  canonical, hreflang, robots); JSON-LD for storefront, hybrid and service area (no `address`/`geo`/`telephone`
  for a service area, no `telephone` ever); the open-now port against the API's cases (holiday night, special
  hours, closed); `ContactActions` for guest, signed in, no consents, permanently closed, service area (no
  Directions), the action-after-sign-in running once (strict mode), the click event body and its failure ignored.
- **Privacy scanner (UX-WEB-04, LOC-05):** render the profile of a service-area branch and of a storefront from
  fixtures and scan the whole HTML (markup, JSON-LD, meta, RSC payload) for a coordinate, the private address and
  any phone; the guest render of every page holds no phone.
- **E2E (Playwright, scripted API):** guest taps Call on a profile → sign-in → back on the profile, the dialer link
  is followed once (`tel:` navigation captured); a result card's Call for a signed-in user; Directions hidden for a
  service area; Kannada page with `lang="kn"`, hreflang links; 404 page; slug redirect.
- **API (if q1/q2 are accepted):** slug lookups, sitemap endpoints (allowlists, 3-result rule, paging), contract.
- **Server forwarding:** a test that server-side API calls carry `X-Forwarded-For` and no `Authorization`.

## 10. Questions for the reviews

1. (architect) Category and locality slugs: new API lookups by slug (and a locality `slug` column if missing), or
   resolve slugs in the web from the cached lists?
2. (architect) The two sitemap endpoints in §7: names, module (Provider for branches, Search for the pairs),
   caching; or build the sitemap from search pages instead (no new API, but incomplete)?
3. (security-privacy) S-4 as designed (server never fetches contacts; browser fetch with the session); the
   `X-Forwarded-For` trust; the `wa.me` and Google Maps links (what they reveal to those services: only the
   branch's public number or point); `anonSessionId` in `sessionStorage`.
4. (ux-localization) Copy (EN and draft KN) for: "Sign in to call", "Sign in for directions", "Call", "WhatsApp",
   "Directions", "Serves: …", "Also serves: …", "Permanently closed", "This listing is no longer available",
   the category page titles and summaries; the sticky action bar on small screens; phone numbers read
   digit-grouped.
5. (product owner) A permanently closed branch's `noindex` "after 90 days": the API has no closure date; use
   `lastUpdatedAt` as the proxy (proposed) until one exists.

## 11. Architect review (2026-12-13)

Verdict: **APPROVE WITH CHANGES**

Summary: the shape is right. The server renders the guest variant only, and contacts are read in the browser with
the session (S-4). Directions is a deep link (ADR-13.3), and no map SDK, tiles or Google API is added. The pages
read public DTOs only, through existing guest endpoints. Three things need changes before code:
- **Caching:** the design's cache would not survive forwarding the visitor's address.
- **Forwarded address:** a visitor could forge it.
- **Search load:** category × locality pages are an unbounded source of searches.

What I traced:
- Next's data cache, the browser's `AbortController` and session subscription, `sessionStorage`, and keepalive
  posts.
- No locks, transactions or server singletons are added on the web.
- On the API, one new migration column and one daily worker job (q2) with its table write.

Findings (most severe first):

- [MAJOR] §2/§6: Next 15 builds a `fetch` cache key from the URL **and the request's headers**, so a fetch that sets
  `X-Forwarded-For` per visitor is cached per visitor. That means one API read per visitor, not one per 5 minutes.
  → Wrap each server read in `unstable_cache` keyed on the URL alone (path, `lang`), with `revalidate: 300` and a
  tag per branch (ready for the refresh hook, DEC-041). Inside it, call `fetch` with `cache: "no-store"` and the
  forwarded header. The visitor whose request misses the cache is charged. A test with two visitors from different
  addresses shows one API call. (ARC-07.1, DEC-041, search speed first)
- [MAJOR] §6: "the first entry of `x-forwarded-for`" is whatever the client sent, so a visitor could forge any
  address. The API trusts the web server, so the forged address would pass on and bypass the guest limit.
  → Read the visitor's address from one configured header set by the trusted edge (`WEB_CLIENT_IP_HEADER`, for
  example `cf-connecting-ip` behind Cloudflare). Without that header, use the right-most `x-forwarded-for` entry,
  which Next's own server appends. Never take a client-supplied leftmost entry. Escalate to security-privacy (q3).
  (S-4, CS-46 spirit: trust only what the trusted hop wrote)
- [MAJOR] §5: the category × locality routes cover 375 categories × 1632 localities × 2 locales, about 1.2 million
  URLs. Each one is a full search on a cache miss, and crawlers or scrapers walk them. → A pair page runs a search
  only when the pair is in the precomputed table (q2). Any other pair renders "No places listed here yet" with
  `noindex,follow` and no search. The city page (375 × 2) stays as designed. (search speed first, NFR-01)
- [MAJOR] §1/§3 JSON-LD: names and descriptions come from providers. JSON inside `<script>` must escape `<`, so that
  `</script>` can't end the block (stored XSS). → Serialise with `<`, `>` and `&` escaped (`<`…) in one
  helper, and test it with a name holding `</script><script>`. (05 security, OWASP A03)
- [MINOR] §2: the open-now rules would exist in C# (`OpeningHours`) and in TypeScript, and the two can drift.
  → One JSON file of cases (`backend/tests/fixtures/opening-hours-cases.json` or similar), read by both the xUnit
  and the Vitest tests, so a rule change fails both until both are updated. (01 §4.6)
- [MINOR] §4: result cards link to `/b/{uuid}`, which then redirects. That is an extra round trip per tap, and the
  "slug as canonical" text overstates the redirect's job. → Add the branch's `slug` to `BranchCard` and
  `ResultCard` (Provider's batch already reads `provider.v_public_branches`, so it adds one column and no
  statement). Cards then link straight to the canonical path. (search speed: no new query)
- [MINOR] §7 and §5: the sitemap's pair counts and the pair page's own search can disagree, because the count
  covers the locality's documents while the page's search runs the radius ladder. → Define the pair as
  "first-party documents whose locality is the pair's, or whose coverage includes it", and use the table for both
  the sitemap and the page's `noindex` decision. The search fills the page but doesn't decide whether it is indexed.
- [MINOR] §4 click events: `keepalive` with a refresh first. If the access token is near expiry, the refresh runs
  before the post, and the `tel:` navigation may unload the page first. → Send the post with the current token at
  once, never awaiting a refresh, and start the navigation in the same click handler. A lost click is acceptable;
  a delayed dialer is not (ENG-04).
- [NIT] §2: say 308 is used for the slug redirect because App Router's `permanentRedirect` emits 308, which search
  engines treat as 301.

Answers:
- **q1 (slugs):** add `slug` to `taxonomy.localities` in a new migration, backfilled from `name_en`: lowercase
  ASCII words joined by hyphens, with a numeric suffix on a clash, a unique index and the same `CHECK` as
  categories. Add guest lookups `GET /v1/categories/by-slug/{slug}` and `GET /v1/localities/by-slug/{slug}`,
  served from the in-memory taxonomy (no query on a hit, DEC-010) and numbered as sub-IDs of API-20.6/20.7 by the
  product owner. Don't resolve slugs in the web: the category list is only paged by parent.
- **q2 (sitemap):** yes to both.
  - `GET /v1/sitemap/branches?cursor=` (Provider): keyset on branch id over `provider.v_public_branches`, 1000 a
    page, `{id, slug, lastUpdatedAt}`, `Cache-Control: public, max-age=3600`.
  - The pair counts are **not** computed on request. A daily worker job writes
    `search.sitemap_category_localities (category_id, locality_id, first_party_count, refreshed_at)`, with a
    statement timeout, in one transaction (delete and insert). `GET /v1/sitemap/category-localities` reads that
    small table. The worker runs once a day for all replicas (recurring job dedup), and the read path never
    aggregates over `search_documents`.
- **Rendering:** a dynamic page plus `unstable_cache` (above) is the right choice over ISR, since ISR can't forward
  the visitor's address. Next's file cache grows with the URLs served. That is acceptable at launch; devops is to
  watch the cache volume (follow-up).

Follow-ups (non-blocking): devops sizes the web's cache volume and sets `WEB_CLIENT_IP_HEADER` in ST-084, and adds
the web server's network to the API's `TrustedProxies`. The product owner numbers the new endpoints.

## 12. Security review (2026-12-13)

`Docs/security/reviews/ST-042.md`: **APPROVE WITH CHANGES.**

- **S-1 (HIGH):** no contact in a server render or cache, with a header test and a scanner.
- **S-2 (HIGH):** the visitor's address comes only from the configured `WEB_CLIENT_IP_HEADER`. Without that
  setting, nothing is forwarded. The edge firewall is ST-084's work.
- **S-3:** `action` is a choice of two, never a value.
- **S-4:** JSON-LD escaping.
- **S-5:** `noopener noreferrer` and no prefetch to maps or WhatsApp.
- **S-6:** `anonSessionId` is never logged with a user id.
- **S-7:** no phone in browser storage.

This answers q3 and replaces §6's "first entry".

## 13. UX and localization review (2026-12-13)

**Verdict: APPROVE WITH CHANGES.** The Kannada copy below is a draft and needs a native speaker's review before
launch (NFR-11, ST-106).

### Copy (web keys, camelCase as in `web/src/lib/i18n.ts`; `common.action.*` from 02 §2.1)

| Key | English | Kannada (draft) |
|---|---|---|
| `common.action.call` | Call | ಕರೆ ಮಾಡಿ |
| `common.action.whatsapp` | WhatsApp | ವಾಟ್ಸ್‌ಆ್ಯಪ್ |
| `common.action.directions` | Directions | ದಾರಿ |
| `profile.signInToCall` | Sign in to call | ಕರೆ ಮಾಡಲು ಸೈನ್ ಇನ್ ಮಾಡಿ |
| `profile.signInForDirections` | Sign in for directions | ದಾರಿ ನೋಡಲು ಸೈನ್ ಇನ್ ಮಾಡಿ |
| `profile.noPhone` | This business hasn't shared a phone number | ಈ ವ್ಯಾಪಾರ ಫೋನ್ ಸಂಖ್ಯೆಯನ್ನು ಹಂಚಿಕೊಂಡಿಲ್ಲ |
| `profile.serves` | Serves: {localities} | ಸೇವೆ ನೀಡುವ ಪ್ರದೇಶಗಳು: {localities} |
| `profile.alsoServes` | Also serves: {localities} | ಈ ಪ್ರದೇಶಗಳಿಗೂ ಸೇವೆ: {localities} |
| `profile.approxRadius` | Up to about {km} km away | ಸುಮಾರು {km} ಕಿ.ಮೀ. ವರೆಗೆ |
| `profile.permanentlyClosed` | Permanently closed | ಶಾಶ್ವತವಾಗಿ ಮುಚ್ಚಲಾಗಿದೆ |
| `profile.permanentlyClosedBody` | This business has closed, so calls and directions are turned off. | ಈ ವ್ಯಾಪಾರ ಮುಚ್ಚಿರುವುದರಿಂದ ಕರೆ ಮತ್ತು ದಾರಿ ಲಭ್ಯವಿಲ್ಲ. |
| `profile.temporarilyClosed` | Temporarily closed | ತಾತ್ಕಾಲಿಕವಾಗಿ ಮುಚ್ಚಲಾಗಿದೆ |
| `profile.unmanagedNotice` | This business isn't currently managed on itsNearby. Details may be out of date. | ಈ ವ್ಯಾಪಾರವನ್ನು ಸದ್ಯ itsNearby ನಲ್ಲಿ ನಿರ್ವಹಿಸಲಾಗುತ್ತಿಲ್ಲ. ವಿವರಗಳು ಹಳೆಯದಾಗಿರಬಹುದು. |
| `profile.claim` | Is this your business? Claim it | ಇದು ನಿಮ್ಮ ವ್ಯಾಪಾರವೇ? ಹಕ್ಕು ಸಾಧಿಸಿ |
| `profile.notAvailableTitle` | This listing is no longer available | ಈ ಪಟ್ಟಿ ಈಗ ಲಭ್ಯವಿಲ್ಲ |
| `profile.backToSearch` | Back to search | ಹುಡುಕಾಟಕ್ಕೆ ಹಿಂತಿರುಗಿ |
| `hours.title` | Opening hours | ತೆರೆಯುವ ಸಮಯ |
| `hours.special` | Holidays and special hours | ರಜೆ ಮತ್ತು ವಿಶೇಷ ಸಮಯ |
| `hours.openNow` | Open now | ಈಗ ತೆರೆದಿದೆ |
| `hours.closedNow` | Closed now | ಈಗ ಮುಚ್ಚಿದೆ |
| `hours.closesAt` | Closes {time} | ಮುಚ್ಚುವ ಸಮಯ: {time} |
| `hours.opensAt` | Opens {day} {time} | ತೆರೆಯುವುದು: {day} {time} |
| `hours.closedDay` | Closed | ಮುಚ್ಚಿರುತ್ತದೆ |
| `hours.notProvided` | Hours not provided | ಸಮಯ ನೀಡಿಲ್ಲ |
| `live.AVAILABLE` | Available now | ಈಗ ಲಭ್ಯ |
| `live.BUSY` | Busy right now | ಈಗ ಕಾರ್ಯನಿರತ |
| `live.UNAVAILABLE` | Not available right now | ಈಗ ಲಭ್ಯವಿಲ್ಲ |
| `live.updated` | Updated {time} | {time} ನವೀಕರಿಸಲಾಗಿದೆ |
| `category.cityTitle` | {category} in Bengaluru | ಬೆಂಗಳೂರಿನಲ್ಲಿ {category} |
| `category.localityTitle` | {category} near {locality}, Bengaluru | ಬೆಂಗಳೂರಿನ {locality} ಬಳಿ {category} |
| `category.summaryOne` / `category.summaryOther` | 1 place · updated {when} / {count} places · updated {when} | 1 ಸ್ಥಳ · {when} ನವೀಕರಿಸಲಾಗಿದೆ / {count} ಸ್ಥಳಗಳು · {when} ನವೀಕರಿಸಲಾಗಿದೆ |
| `category.empty` | No places listed here yet | ಇಲ್ಲಿ ಇನ್ನೂ ಯಾವುದೇ ಸ್ಥಳ ಪಟ್ಟಿಯಾಗಿಲ್ಲ |
| `category.searchCity` | Search all of Bengaluru | ಇಡೀ ಬೆಂಗಳೂರಿನಲ್ಲಿ ಹುಡುಕಿ |
| `a11y.phone` | Phone {digits} | ಫೋನ್ {digits} |
| `a11y.contactBar` | Contact {name} | {name} ಸಂಪರ್ಕಿಸಿ |

Expired live status shows `trust.notRecentlyConfirmed` and never "Available now" (PROV-06.1). The unmanaged notice
replaces the shorter `trust.unmanaged` label on the profile only (V2-LIF-03.1 wording); cards keep the label.

### Findings

- [MAJOR] **A guest can't know whether a phone exists.** "Sign in to call" may lead, after sign-in, to a branch
  with no public phone. → After sign-in with `action=call` and no PHONE contact, show `profile.noPhone` where
  the button was, never nothing. For a signed-in user, hide Call when there is no phone and WhatsApp when there is
  no WhatsApp (ID-01.1, honesty).
- [MAJOR] **Directions for a service area is hidden, not disabled** (SCR-MC-07): a disabled button invites a
  tap and says nothing. Guests see no "Sign in for directions" on a service-area profile either (the page knows
  the location type).
- [MINOR] **Sticky action bar** on screens ≤ 640 px: at the bottom, with `env(safe-area-inset-bottom)` padding.
  Each target is at least 48 × 48 px, and the page gets bottom padding so the bar never covers the last content.
  On wider screens the actions sit under the header, and the phone number shows in full, large, so it can be
  copied (SCR-WC-05: `tel:` on desktop). Its region is labelled `a11y.contactBar`.
- [MINOR] **Phone numbers** are shown as `+91 98765 43210`. The `aria-label` uses `a11y.phone` with the digits
  spaced in groups ("9 8 7 6 5, 4 3 2 1 0"), so screen readers don't read "ninety-eight thousand…"
  (SCR-MC-07 a11y).
- [MINOR] **Actions are links, not buttons:** `<a href="tel:…">` and `<a href="https://…">`, because they
  navigate. Guest actions link to sign-in. Each link's accessible name includes the business ("Call Sharma
  Plumbing") through a visually hidden suffix.
- [MINOR] **Times** are formatted with `Intl.DateTimeFormat` in `en-IN` / `kn-IN`, 12-hour, Asia/Kolkata
  (UX-I18N-07). Day names come from Intl too, not from keys.
- [MINOR] **Open now and live status** are text plus colour, never colour alone (UX-DS-01). Until the client has
  worked them out they show nothing, not a skeleton that jumps: the line keeps its height.
- [MINOR] **The result card's title links to the profile.** The Call action sits inside the card but outside the
  link, so they aren't nested interactive elements.

## 14. Product owner (q5)

DEC-042 (provisional): `noindex` once the branch is `PERMANENTLY_CLOSED` and its `lastUpdatedAt` is more than
90 days old (a web setting), until the tables record a closure date.

## 15. City pages list their areas (DEC-043, 2026-12-14)

**Problem (found against the local API, 2026-12-14):** the city page `/c/{category}` searches from the city centre
at 50 km. A service-area provider matches only where its coverage includes the origin (LOC-05, 07 SD-3), so for a
service category the city page shows the few providers that serve the centre: "Plumbing in Bengaluru" had 2 places
and was `noindex`, while one counted pair page had 4. The sitemap lists the city page of every category with a
counted pair, so the sitemap pointed at a `noindex` page.

**Decision (owner, DEC-043):** the city page also lists the category's counted areas, "{Category} by area", each a
link to its pair page. Search and ranking don't change.

**API, additive:** `GET /v1/sitemap/category-localities/{categorySlug}?lang=en|kn` (guest, `public,
max-age=3600`), answered by `SitemapPairReader` from the same table and the cached vocabulary:

```json
{ "items": [{ "localitySlug": "jayanagar", "localityName": "Jayanagar", "firstPartyCount": 12 }],
  "refreshedAt": "2026-12-14T00:00:00Z" }
```

- Items ordered by `firstPartyCount` descending, then locality slug; the name in `lang` (Kannada when the
  gazetteer has it, else English, D013); a locality the vocabulary doesn't show is left out.
- A category slug the taxonomy doesn't show is 404 `not_found` (no cache header, as the slug lookups); a shown
  category with no counted pairs is `items: []`.
- Bounded: one category has at most one row per locality (about 1 600 in the gazetteer); the SQL reads by
  `category_id` (the table's primary key starts with it).

**Web:**
- The city page reads its category's areas (one `guestRead`, 5 minutes, tag `sitemap`) beside its search, and shows
  up to `CITY_PAGE_AREA_LIMIT` (60) of them, most places first, as links named by the locality under a heading
  "{Category} by area" (`category.byArea`; no counts, UX review §17). It shows none when the read fails: the places
  still show.
- Indexing: the city page is indexed when it shows at least 3 places **or** lists at least one area (each counted
  area has at least 3 places), so it matches the sitemap. The pair page's rule is unchanged.
- The pair page takes its count from its category's list instead of the whole table: a smaller answer per
  category, which also lifts the 2 MB data-cache limit for pair pages (developer notes, bcf91c0). The sitemap
  still reads the whole table.
- `ItemList` JSON-LD stays the places only.

**Tests:** API: the order, the names in both languages, a hidden category's 404, a hidden locality left out, an
empty list, the cache header. Web: the city page's area links and their limit, the heading in both languages,
indexing with areas but under 3 places, a failed areas read still showing the places, the pair page's count from
the category list; E2E: the city page's areas linking to the pair page.

## 16. Architect review of §15 (2026-12-14)

**Verdict: APPROVE WITH CHANGES**

**Summary:** the change adds one guest read to the Search module, which owns `search.sitemap_category_localities`.
It names the localities from the cached vocabulary (Taxonomy's contract), as `SitemapPairReader` already does, so
the module boundaries hold (ARC-02.1/02.3). Search and ranking are untouched, and the read is a primary-key range
(`category_id` leads the key): at most one row per locality, about 1 600, so no paging is needed (owner rule:
search speed first). Moving the pair pages from the whole table to one category's list also retires the 2 MB
data-cache trigger recorded for bcf91c0, for pair pages. The indexing rule now matches the sitemap: the sitemap
lists a category's city page only when the category has a counted pair, and that page now lists the pair, so it is
indexed. The table is rewritten once a day in one transaction (DELETE then INSERT), so a reader sees the old pairs
or the new ones, never none in between (architect lesson "find what deletes those rows": the daily job, in its own
transaction).

Resources and concurrency: one connection per request, opened and disposed with `await using` as in `ReadAsync`;
`SitemapPairReader` stays a stateless singleton; the vocabulary snapshot is immutable and shared. No locks,
transactions or writes are added. Two API replicas answer independently from the same table, and the worker's
daily rewrite is atomic. Nothing new to trace on the web side beyond one more `guestRead` (5 minutes per URL).

**Findings (most severe first):**
- [MINOR] §15 API: say how the slug is matched and what a bad one answers. Match it as the category's by-slug
  lookup does (the taxonomy's own slug lookup, case-insensitive), and answer 404 with the shared `not_found` code
  (03 §4.2) without touching the database when the vocabulary has no such category. A slug that isn't one (a line
  break, a dot) is simply not found: it is only a dictionary key, never in SQL (architect lesson "read a validation
  pattern for what it lets through"). (CS-17, API-20.6)
- [MINOR] §15 Web: the pair page must read its category's list **in the page's language**, so the city and pair
  pages of one language share one cached answer, and each language costs one read per category per 5 minutes.
  (DEC-041)
- [MINOR] §15 Web: when the areas read fails and the page shows under 3 places, the page is `noindex` for up to 5
  minutes while the sitemap lists it. Accept it and say so in the design: a failed read isn't cached, so the next
  render corrects it. (UX-WEB-01)
- [MINOR] §15 Tests: add a test that a parent category's list counts its children's places (the job counts every
  category above a document's own, through `v_public_category_ancestors`), and one that a hidden locality's row is
  left out while the others stay in order. (CS-48 n/a; test layering)
- [NIT] §15: name the limit `CITY_PAGE_AREA_LIMIT` in the web's constants with a comment saying why 60 (a page of
  links a visitor can scan; the rest are in the sitemap). (CS-16)

**Follow-ups (non-blocking):**
- The sitemap still reads the whole pairs list through the 5-minute data cache: the 2 MB limit now applies to the
  sitemap alone. Keep the 20 000-pair trigger in the developer notes, reworded to the sitemap.
- If areas outgrow one page of links (most of the gazetteer counted for a category), group them by the gazetteer's
  `area` (e.g. "Koramangala") rather than paging.

## 17. UX and localization review of §15 (2026-12-14)

**Screen:** SCR-WC-03, the category city page, server-rendered. The new section comes after the places (or after
"No places listed here yet" when there are none), so a visitor sees places first.

**Copy (draft Kannada, for the native-speaker pass, ST-106):**

| Key | English | Kannada (draft) |
|---|---|---|
| `category.byArea` | `{category} by area` | `ಪ್ರದೇಶವಾರು {category}` |

**Structure and accessibility:**
- An `<h2>` with `category.byArea` (the page's `<h1>` is the city title), then a `<ul>` of links, one `<li>` each,
  in the API's order (most places first). The section is a `<section aria-labelledby>` of its heading.
- Each link's text is the locality's name alone; its purpose is clear from the heading (WCAG 2.4.4, in context).
  The link goes to `/{locale}/c/{category}/{locality}`.
- Targets at least 48 px tall (padding on the link, not the item), wrapping across the width on a phone; at 200 %
  text the names wrap, never clip.
- No section when the list is empty or the read failed: no empty heading.

**Findings:**
- [MINOR] §15 "{Locality} · N places": drop the count from the links. The count comes from the daily table, so it
  can differ from what the area's page shows the same moment (it counts live), and a number that disagrees with
  the page it leads to costs trust (D017, freshness). The order already puts the busiest areas first. So no
  `category.areaCount*` keys.
- [MINOR] A locality without a Kannada name shows its English name on a Kannada page. Acceptable as the fallback
  (D013); the list stays in the API's order, not re-sorted by name, so mixed scripts don't scatter. Follow-up: when
  the API tells which language a name is in, mark English names `lang="en"` for screen readers.
- [NIT] Keep the section's heading the same on the pair page if pair pages later link to their neighbours (not in
  this change).

Verdict: approve with the findings above.
