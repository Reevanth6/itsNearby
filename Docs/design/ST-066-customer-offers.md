# ST-066: what a business sells, for customers

Status: **revised after the reviews of 2026-12-23 (§10); the owner took §9's recommendations the same day, with Android
in R0 (DEC-073).** Before ST-061 (DEC-069). A rule that rests on an answer is marked (Q*n*).

Sources: 02 SCR-MC-07 (the catalog section), SCR-MC-08, SCR-WC-05, SCR-WC-07, §4.2 (UX-WEB-01 to 04, the metadata
table), AC-UX-03, AC-UX-08; 01 §5.2 to §5.4; 03 API-21.1 to API-21.3; CAT-01.1, CAT-02.1, CAT-06, LOC-05, INV-06,
V2-LIF-03.1, ADR-12, DEC-034, DEC-041, DEC-042. Builds on `ST-060-offers.md` §12 ("060"), `ST-042-web-profiles.md`
("042") and `ST-043-android-profile.md` ("043").

A customer who finds a fan in search taps its card and lands on a profile that doesn't mention the fan. This story shows
a business's products and services on its profile, and gives each one a page.

## 1. What exists today

- **The API is built** (060 §12) and unused by any screen: `offersPreview` (up to 10 cards, newest confirmation first)
  in API-21.1; API-21.2, a page of cards by title, with a cursor; API-21.3, the detail.
- **What those answers lack:** a slug (they have one `title`, already in the language asked for, so a Kannada page can't
  build the English path); labels and units for the attributes; the branch's contacts, closure and management.
- **The web profile** renders on the server from one cached guest read, with Call and Directions as a client component.
- **That cache can be any age (BUG-023).** `unstable_cache` answers with an expired entry at once and refreshes it
  behind; only the next visitor gets the new one. DEC-041 allows 5 minutes.
- **Android's profile** ignores `offersPreview`. Its card price has no maximum, unit or minimum hours, nor the words.
- **Search cards** link to the profile. The API's card has `offerId`; the web's card type drops it.
- **AGING is shown as FRESH** on both clients' search cards, though 01 §5.4 asks for "may have changed".

## 2. Slices

| Slice | Contents |
|---|---|
| s0, freshness of guest reads | BUG-023 in `guestRead`, for every page that uses it. First, as s1 puts prices there |
| s1, web profile | The section, the list `…/offers`, and the shared freshness words (search cards too). Titles are plain text |
| s2, slug and web page | `slug` in the API; `…/o/{offer}`, its metadata and JSON-LD; the cards link to it |
| s3, Android | The section, the list, the detail screen, the card price's missing parts, Share (needs s2 live) |

**The one API change (s2, additive):** `slug` on `OfferCard`, `OfferDetailDto` and search's offer card, computed once
in C# from the **English** title, capped at 60 characters as a business's is, and absent when nothing is left. 03 and
the contract tests move with it. No new endpoint and no migration.

**Not here:** photos (the media story); promotions (ST-061; the deal will sit above the price line); "Notify me when in
stock" (ENG-03); reviews; "Report an issue" (ST-071); price history; Save; search inside one shop (Q2); `offer_viewed`
(it waits for API-21.7). A Call from an offer's page is counted for the branch only, as API-21.6 takes no offer.

## 3. The profile's section and the list (s1)

- **After the hours**, headed "Products and services" (h2, each card an h3). 02's order is hours, location, catalog, and
  ten cards above the hours would push them several screens down a phone.
- **Up to 10 cards** in the API's order. With 10, "See all" links to the list, its name to a screen reader being "See
  all products and services from {name}". With exactly 10 offers the list shows nothing more: accepted.
- **None:** "No products or services listed yet."
- **A permanently closed business:** no section (Q3).
- The section is passed into `ProfileView` as a slot, as `actions` is: the provider's preview draws `ProfileView` too.
- **A card:** title, brand and model, the price line, the stock (products), each with its own freshness, and "Listed
  until {date}". One component with the search card's facts, taken out of `ResultCard`. The card's spoken name says each
  fact's freshness, which today's leaves out.

**One set of freshness words, web and Android, search cards included:**

| Price | Words |
|---|---|
| FRESH | "Confirmed {time}" (`card.confirmed`) |
| AGING | "Confirmed {time} – may have changed" |
| STALE with a date | "Last confirmed price ({date})" |
| STALE without one (never confirmed, or before a change of management) | "Not recently confirmed" |
| QUOTE | "Price on enquiry", and nothing else |

Stock keeps its own words, with AGING added. An unmanaged listing shows the last confirmed price and no stock line (Q4).

**The list, `/{locale}/b/{branch}/offers`:** an h1 "Products and services", the business's name as a link back, all
offers by title. The first 20 are drawn on the server; "Show more" reads the next 20 from the browser, on a tap only, so
no made-up cursor reaches the server's cache; a `?cursor=` in the page's own URL is ignored. After it, focus goes to the
first new card and "{count} more shown" is announced. A failed page keeps the cards and offers Try again. An empty list
has its line. `noindex, follow`.

## 4. The offer's page (s2)

**Path:** `/{locale}/b/{branch-slug}-{branchId}/o/{offer-slug}-{offerId}`, or the id alone without a slug. The canonical
path comes from **API-21.3's answer only**: the locale, the API's ids and slugs checked by `isSlug`. Anything else
redirects there once (308), keeping only the two known `?action=` values. It never redirects to the profile, so there is
no loop.

**Three guest reads:** the offer and the path's branch start together, then the category for labels, through `guestRead`
(which forwards the visitor's address) and `offerCategoryOf`. One lookup per request, shared with `generateMetadata` by
React's `cache()`.

| What fails | The page |
|---|---|
| The offer's branch isn't the path's | Redirect, the other answer dropped |
| Offer found, branch 404 | 404 |
| The category | Everything but the details, with "We couldn't load the details." |
| The offer or the branch, unavailable | "We couldn't load this page", with Try again, and a 5xx, so a crawler doesn't drop a live page |

**In this order:**

1. The title (h1), brand and model, category.
2. The price line, its notes (minimum hours, MRP) and its freshness.
3. Stock and its freshness, for a product (CAT-06: never one line for both). "Listed until {date}".
4. The branch: its name (a link to the profile), locality, verified badge, "open now", then the profile's own
   `ContactActions` with this page as its return path. At 640 px and under that is the bar at the bottom of the screen.
   The room left for it follows the bar's real height, not a fixed 96 px, and a failed contacts read says so.
5. The description, in the page's language, else the other one with its `lang`.
6. Details, as a `dl`: label and value, with units, in the category's order. A key the category doesn't define, or a
   code with no label in either language, isn't drawn.
7. Class batches: days, times, ages, level and note, "For information only. Call to join." For a service (an answer with
   `serviceDetails`), when its details were confirmed.

**Not listed now:** the page calls `notFound()`. The API doesn't tell a removed offer from an unknown id, so the words
claim nothing: "This isn't listed now." The not-found page parses the path and asks API-21.1 from the browser; for a
public branch it links to "See what {name} offers". It never repeats the path's slug, as anyone can write a link. No
`loading.tsx` sits above this route: streaming would lose the 404 and the 308.

**Closed, unmanaged:** a permanently closed branch has its banner, no Call or Directions, `noindex`, and no price or
stock (Q3). Its offer pages are `noindex` at once though its profile waits 90 days (DEC-042): on purpose, as nothing
there is for sale. A temporarily closed one has its banner and keeps Call. An unmanaged one has the notice and Q4's words.

**Metadata** (02 §4.2): `{Offer} at {Business}, {Locality} | itsNearby`, without ", {Locality}" when there is none; the
description from the price text; canonical and both `hreflang`s; a branded card. An English title shown on `/kn` can't be
marked `lang="en"`, as the API doesn't say it fell back: accepted.

**JSON-LD:** `Product` (with `brand`) or `Service` (with `provider`). An `Offer`, holding `seller`, **only** when the
price is FIXED, one amount, FRESH and without a unit, `validUntil` is ahead and the branch isn't closed; `availability`
only when stock is FRESH. The seller has a name and URL, never an address or point, whatever its location type.

**Links to it:** the titles of an offer's search card, the profile's cards and the list (Q1). A search card's Call and
Directions keep the profile as theirs, so it has two hrefs.

**Finding pages from outside:** beyond the first 10 of a profile and 20 of a list, no crawlable link exists, as the rest
come from "Show more". Google will find those only once there is an offers sitemap: a follow-up, due before launch SEO
work or when a real shop passes 20 offers, with a security review, as it lists every id.

## 5. Android (s3)

- **Profile section**, the list (more as it is scrolled), and the **detail screen**: the same order, words and states as
  the web, the profile's contact bar, and Share (name, category, locality, the page's URL; no address for a service area).
- **Search cards** of an offer open the detail (Q1); Back returns to the same place. The route carries the branch's id
  too, so an offer that has gone can link to its business.
- **States:** skeletons; offline ("You're offline", Try again, never an old price as current), which isn't "couldn't
  load"; not listed now.
- The card price's maximum, unit, minimum hours and MRP, with ARB strings that match the web's.
- Links from the web into the app stay out (043). Process death restores each screen from its ids.

## 6. The guest cache (s0) and shared state

- **`guestRead` gets a hard age.** The read's time is stored with the answer. Older than `GUEST_READ_REVALIDATE_SECONDS`
  (300) is read again **before** answering; if that fails, the page is unavailable, not old. This applies to every page
  that uses it: DEC-041 promised it.
- **A 404 is not kept** for an offer: each made-up uuid would be a new file on disk, and Next's file cache has no
  eviction. The function throws inside the cache and the 404 is mapped outside it.
- **Tags:** the offer read has the path's `branch:{id}` and `offer:{id}`. Tags are fixed before the read, so the first is
  right only on the canonical path; any other only redirects.
- Two visitors who miss at once both read: accepted for R0. No locks, no writes.

## 7. Security and privacy

- Provider text is drawn as text, isolated; JSON-LD goes through `jsonLdText`; clients never derive a slug.
- **LOC-05:** client components get named fields (id, name, location type, hours, status), never the `branch` object. The
  privacy scan (AC-UX-03) covers the list, the offer page, its not-found page and a branch that changed from a shop to a
  service area: HTML, JSON-LD, OG and the RSC payload.
- **ADR-12:** only the guest variant is cached; contacts come after sign-in, in the browser. `safeReturnTo` takes the new
  paths unchanged.
- **Scraping** (060 S-10): cache hits don't touch the per-IP limit. For ST-084: Cloudflare's rules cover `/b/*/offers`
  and `/b/*/o/*`, `WEB_CLIENT_IP_HEADER` is set, and the cache's disk use is watched.

## 8. Tests

Each slice: 100 % coverage, seen-failing tests, architect and security reviews, UX for s1 to s3.

- **AC-0 (s0, DEC-041, S-1):** an entry over 5 minutes old is read again before the answer; an offer or a branch removed
  meanwhile answers 404 on the **first** request.
- **AC-1:** 3 offers: 3 cards and no "See all"; 10: "See all"; none: the empty line.
- **AC-2 (CAT-01.1):** only this branch's offers, on the profile and in the list.
- **AC-3 (CAT-06, 01 §5.4):** an AGING price and FRESH stock: only the price says "may have changed", and JSON-LD has no
  price.
- **AC-4 (CAT-02.1):** a QUOTE offer reads "Price on enquiry" on the card, page and metadata, with no ₹, no amount and no
  JSON-LD `Offer`, even if the API sent a stray amount.
- **AC-5 (Q4):** an unmanaged listing shows "Last confirmed price ({date})" and no stock.
- **AC-6 (S-9):** a price with no counted confirmation reads "Not recently confirmed", never "Last confirmed" or a date.
- **AC-7:** an offer not listed answers 404 and links to its business when that is public; a made-up id says nothing
  about any shop.
- **AC-8:** a wrong slug, another branch's segment, and the language switch with a Kannada title each reach the canonical
  path in at most one redirect, `?action=` kept.
- **AC-9:** JSON-LD has a price only under §4's rule, and `InStock` only for fresh stock.
- **AC-10 (AC-UX-03):** no address or point anywhere for a service area.
- **AC-11:** a guest taps Call, signs in, and is back on the offer page with the call ready.
- **AC-12:** a description in the other language has its `lang`, both ways.
- **AC-13 (DEC-034):** permanently closed: the banner, no Call, no price, no JSON-LD `Offer`. Temporarily: the banner, and
  Call stays.
- **AC-14:** the category fails: price, stock and Call show, with the line about details.
- **AC-15:** page 2 of the list fails: the first 20 stay, with Try again.
- **AC-16 (08 G-3, D001):** a class shows its batches, with nothing to book online.
- **AC-17:** from a search card to the offer and back, the results are at the same place (web and Android).
- **AC-18 (Android):** an offer gone since the search, and a phone offline, each say so.
- **AC-19 (SCR-MC-07):** a service area's shared text has no address.
- Hostile text: `</script>` in every provider field; bidi characters in `<title>` and OG.
- axe on every state in both languages; 360 px, 200 % text, Kannada, one long word as every name, the last line above the
  contact bar, guest and signed in. Android goldens at 1.0, 1.5 and 2.0.
- **Performance:** API-21.3 joins the k6 reads (NFR-02).

## 9. Questions for the owner (answered in DEC-073)

| # | Question | Recommendation |
|---|---|---|
| Q1 | A search card for a product or service opens its own page, not the business? 02 and J01 say the business | **Yes** |
| Q2 | Search inside one shop's list? | **Not in R0**; again once a shop passes about 100 offers |
| Q3 | A permanently closed business's products? | **No section; an offer's page keeps its banner, with no price or stock** |
| Q4 | An unmanaged listing's words? 01: "Last confirmed price". 02: "Last listed price", "Stock not confirmed" | **01's price words, and no stock line** |
| Q5 | If R0's date holds, must Android (s3) be in it? | **Yes** (owner) |

The copy, English and Kannada, is the UX review's table, taken into each slice's plan (DEC-031 drafts for ST-106).

## 10. The reviews (2026-12-23)

Architect, security, UX and product owner: each APPROVE WITH CHANGES, no blocker.

| Finding | Where it went |
|---|---|
| A-1, U-1: no slug in any answer | §2, s2 |
| A-2, S-1: the cache has no upper age | s0, §6, BUG-023 |
| A-3: the tag | §6 |
| A-4, S-3: the 404 page's words and what it can know | §4 |
| A-5, A-6, A-7, A-9 | §4 |
| A-8, P-3: JSON-LD, closed businesses | §4, Q3 |
| A-10, P-2: the unmanaged words | §3, Q4 |
| A-11, A-12, P-4 | §3, §4 |
| S-2: made-up ids fill the disk | §6 |
| S-4, S-5, S-6 | §7, §4, §8 |
| U-2, U-3, U-12: freshness words, AGING | §3 |
| U-4: after the hours | §3 |
| U-5: the contact bar's room | §4 |
| U-6 to U-11 | §3, §4, §5 |
| P-1: Q1 changes 02 and J01 | §9 |
| P-5, P-6 | §2, §8 |
| Architect's Q3 and Q4 | §4: the sitemap is a follow-up; labels come from the category read |

## 11. Slice s1 as built (web: the profile's section and the list, 2026-12-23)

1. **The section (`ProfileOffers`, `OfferCard`)** is passed into `ProfileView` under the hours. `offersPreviewOf` checks
   the answer: a card of another shape is left out, but **what was sent** decides "See all" and "nothing listed", and an
   answer that can't be read says so. The section is drawn on the server, so "2 days ago" is right when the page is asked
   for; no client code comes with it.
2. **The list (`…/offers`, `OfferList`)**: the first 20 from the server, then 20 on a tap. Focus goes to the first card
   added, or the last one when nothing new came and the button goes. A failed page's button says "Try again". The page
   says when the business is closed or unmanaged, and keeps its heading and a way on when a read fails.
3. **One set of words (`priceConfirmedText`, `stockConfirmedText`, `OfferFacts`)** for the search card and these. The
   search card's spoken name now says each fact's freshness.
4. **`guestRead` keeps no 404**, for every page (S-7), brought forward from s2: §6's reason holds for the list too.
5. **The contact bar (U-5, brought forward from s2):** `useBarRoom` gives the page the bar's real height as its room and
   as its scroll padding, so neither the last line nor a focused link is under it.
6. **Found by the layout tests:** the site header ran past 360 px in Kannada at 200 % text; it wraps now, on every page.
7. **Q4 waits for the API:** `PublicOfferCards.Counted` leaves out a confirmation from before a management change, so
   an unmanaged listing would read "Not recently confirmed", not "Last confirmed price ({date})". No story makes a
   business with offers UNMANAGED yet; the one that does sends the date (developer notes).
8. **Reviews:** UX (W1-U1 to U11) and security (S-7 to S-11, `Docs/security/reviews/ST-066.md`), both APPROVE WITH
   CHANGES; all taken.
9. **Tests:** unit and page tests at 100 %; `profile-offers.spec.ts` (the journey, axe on each state in both languages
   and colour schemes, 360 px at 200 % text, the bar as guest and signed in) and `privacy.spec.ts` (the list, a shop that
   became a service area, a 404).

## 12. Slice s2 as built (the slug, and the web page of an offer, 2026-12-23)

1. **The slug (`OfferSlug`, Catalog's contracts):** one rule, from the English title, cut at a word within 60
   characters (a longer first word is cut inside), absent when nothing is left. It is on `OfferCard`, `OfferDetailDto` and the search card (`offerSlug`, as
   `slug` there is the business's). It is computed when read: no column, no migration.
2. **The page** as §4 says. The lookup ends in one of three: found, elsewhere (the path names another branch, so it only
   redirects) or unavailable. A hidden branch is a 404 **in the lookup**, not in the page: Next puts a found page's
   metadata into its 404's data, so the title and the business would still have been sent (S-12). A redirect reads the
   offer's own business first, as its address holds both names.
3. **Can't be read:** the page throws, so the answer is a 500 with `error.tsx`. Its error has a fixed digest
   (`OFFER_UNAVAILABLE`) and no stack, and `guestRead` logs the API's 429s once a minute with a count (S-13).
4. **What a search engine keeps:** a price in the description only while FRESH or on enquiry, as a snippet lives for
   days; "Call" alone for a service area (`offer-metadata.ts`).
5. **A closed business** also shows no batches: "Call to join" is no use when calls are off.
6. **"Service details: Confirmed…"** stands just above the first thing it covers, and is left out when there is none.
7. **On every page with the contact bar:** a contacts read that failed says so with Try again, where it was silent.
8. **`lib/shape.ts`** holds the field checks that were in `branches-api.ts`: a server page can't import that file, which
   brings the browser's session with it. Only `next build` says so, not the unit tests.
9. **Reviews:** UX (W2-U1 to U12) and security (S-12 to S-16), both APPROVE WITH CHANGES; all taken, S-15 on the page's
   own answer only (the lists' ids come from the same API and go under a fixed path).
10. **Tests:** `OfferSlugTests` and the contract tests; `offerPath]/page.test.tsx` and `states.test.tsx`,
    `offer-detail`, `offer-facts`, `offer-json-ld`, `offer-metadata`, `offer-page-api`, `business-link`; the e2e
    `offer-page.spec.ts` (search to offer and back, each redirect, the 404 and the 500, sign-in to call, axe on every
    state) and `privacy.spec.ts`.
11. **Left for later:** an offers sitemap (§4), and API-21.3 in the k6 reads (§8), which needs offers in the perf data
    (ST-060's open dataset v5).

## 13. Slice s3 as built (Android: the section, the list and the offer's page, 2026-12-27)

Built before the pilot after all, in the StepNear look, from screens drawn first and approved (DEC-095). §5 holds, with
what came after it was written: rentals (ST-110 to ST-112), rooms in a PG (ST-114) and "Report wrong info" (ST-071).

1. **The search card** names the shop, its area and the distance under the title, with the price at the end of the line;
   a tap opens the offer, or a business's page. Call and Directions are the business's, as buttons with their words.
2. **The shop's page** has open now with the address in a card, then what it sells (up to 10, "See all" when 10), then
   the hours: the order of the web since ST-097, not §3's.
3. **The list** asks for the next 20 as its last five rows are built. A page that fails keeps the rows and waits for "Try
   again".
4. **The offer's page** reads the offer as a guest and its business as whoever asks (ADR-12), together; then the category,
   without which it shows all but the details' labels. In order: what it is; the price, stock or whether a rental can be
   had; a rental's or a room's terms; who sells it; description; details; batches; "Report wrong info".
5. **When it can't be shown:** a 404 of the offer, or of its business, says "This isn't listed now" and names the business
   only if that is public (S-12's rule); an offer of another business than the page was opened from does the same. No
   connection says so. Nothing is kept from an earlier read, so no old price can stand in for a current one.
6. **One reader and one set of words** for price and stock (`card_facts.dart`, `fact_text.dart`), on the search card, the
   list and the page, in the web's words: the app now says "may have changed" and "Last confirmed price ({date})" too.
7. **"Report wrong info" on an item:** the price, that it isn't sold here (or offered), a fraud, something else. The
   question stands over its field, as drawn, so large letters don't cut it.
8. **Share:** the item's name, category and locality, and its page on the web. Hidden when a slug or an id isn't one.
9. **A shop without a phone** no longer asks a guest to sign in to call it (BUG-035, the app's half).
10. **Coming back to a page after half an hour, or past the shop's next opening or closing, reads it all again**
    (`ReadAgainOnReturn`): the API says how sure a price or a stock is when it answers, so a page left open would go on
    saying "In stock". While it is read, nothing old shows; without a connection it says so.
11. **Open now and the live status** come from one place (`openStateOf`), on the shop's page and an offer's: green only for
    open and neither busy nor away, with "Updated 1 hour ago", as drawn and as on the web.
12. **Reviews:** security (S-17) and UX (S3-U1 to U7), both APPROVE WITH CHANGES; all taken. U1: item 10. U2: the list of a
    shop that is gone said to try again. U3: item 11, missing on an offer's page. U4, U5: a service's ageing details, and
    where that line stands. U6: a branch named with its business. U7: offline on the shop's page.

**Different from the drawings:** the list shows the shop's name without its area, which the API doesn't send for a shop;
a fresh offer's search card also says "Provider confirmed" (02 §1.1), as on the web; WhatsApp, which the drawings left out,
shares the lower line with Directions, under Call.

**Instead of golden images (§8):** `offers_layout_test.dart` lays out every page at 1.0, 1.5 and 2.0 times the letters on a
phone 360 dp wide, in the app's own font, with 37-letter words in every field: nothing runs over an edge, every control has
its 48 dp, and the last line stands clear of the buttons. Images would differ between Windows and GitHub's Linux.

**Left:** seen only in tests and photographs of them, not on a real phone; API-21.3 in the k6 reads (§12).
