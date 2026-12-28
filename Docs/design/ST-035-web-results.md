# ST-035 design note: the web results page (SCR-WC-02, mirrors SCR-MC-05)

Status: reviewed by the architect on 2026-12-10 (APPROVE WITH CHANGES; the changes are in this text). Decisions:
DEC-026. Written before any code, as the developer skill asks when a page keeps state on the client.

Requirements: 01 §3.3-3.7 (SRCH-01, -03, -05, -06, -08, SRCH-X3, -X4, LOC-01.7, LOC-01.9, LOC-03), 02 §1.1, §1.2,
§1.4 (UX-ST-01, -03, -07, -08), SCR-MC-05, SCR-WC-02, 03 §4.7 (API-20.1), DEC-009, DEC-016, DEC-019, DEC-025 item 2.

## 1. What is built, and what waits

**Built (first slice):** `/{locale}/search` shows the results of `GET /v1/search` as a list.
- Groups: "Confirmed by providers", then providers, then "Businesses that may sell this". When only potential sellers
  are found, the heading "No provider has confirmed this item nearby" comes first.
- Cards with what the API sends today: title or name, categories, distance or "Serves your area", price by type,
  stock with its freshness, verified badge, platform rating, the "not managed" notice.
- Radius chip: Auto, 5, 10, 20, 50 km. Filters: price type, price range, rating. Sort: relevance, distance, price.
- Notices: radius expanded, outside Bengaluru, a place taken from the query, "Did you mean".
- States: loading, slow, empty, error, busy (503), too many requests (429), sign in for more (401 at 200 results).
- Infinite scroll by cursor. English and Kannada.
- Added on 2026-12-11 (DEC-027 step 1): with nothing typed, the page shows the visitor's recent searches and the
  home page's category shortcuts. The server sends the shortcuts after the frame, which never waits for them.

**Second slice, its own PR:** undoing a place taken from the query, and applying a place's "Did you mean" (section 4).

**Waits, with the reason:**
- Call, Directions, the branch name on an offer card, locality name, hours, live status, photo, and a card that opens a
  profile: the API has none of these until ST-040 and ST-051 (DEC-019). Cards are not links yet.
- Filters Open now and Live status: the API refuses them until ST-040. Emergency service and a Rating sort: not in
  API-20.1.
- Filters In stock only and Verified only: DEC-024 item 6 asks to measure them under load before a page offers them.
- The Result type filter: 01 §3.5 names Products, Services and Businesses, which the API's three result kinds don't
  map to. The groups already separate the kinds. Left out until the product owner names it (section 9).
- Category facets: the API sends none. A `categoryId` in the URL (the categories page links so) shows as a chip that
  can be removed.
- Analytics events: no pipeline yet. Offline results: the web has no offline mode (02 §1.3).

## 2. Who calls the search: the browser (a departure from "SSR" for the results)

02 §4.2 and ARC-07.1 say `/search` is server-rendered. The server renders the page's frame (header, search box with
the query, chip, skeleton, the category's name, `noindex,follow`), and the **browser** calls `GET /v1/search`:

1. **A signed-in search.** The access token lives only in the browser's memory (DEC-009). A search made by the Next.js
   server is always a guest's: nothing goes into the user's history (ENG-02), and the list stops at 200 results.
2. **The visitor's address.** The API limits guests by address: a burst of 20 requests, then 60 a minute, shared by
   everyone behind that address and by suggestions and the area lookup. From the server every visitor would share one
   address, unless the API trusted a forwarded header from the web server.
3. **It is how the page's other parts already work:** suggestions, the approximate area and the area search are
   browser calls, with CORS in place.
4. The page is `noindex`, so rendering results on the server gains nothing for search engines. Crawlers get the frame.

Cost: the first results appear after the script has started and one request has gone out, instead of with the HTML.
What keeps that short:
- The frame shows 6 skeleton cards at once (UX-ST-01). `/search` gets a `loading.tsx` with the same skeleton, so a
  move from the home page shows it while the server answers.
- **On the results page the URL changes without the Next.js server**: `window.history.pushState` and `replaceState`,
  which Next 15 keeps in step with `useSearchParams`. A filter, the sort, the radius, the area and the clean-up of a
  URL then cost no round trip before the API is asked. (`router.push` on this dynamic route would wait for the server
  each time.)
- A guest's request doesn't wait for a session check.
- Measured as in section 8. If the cold load misses the budget, the search box's submit starts the request before the
  page changes.

Because the URL changes without a server render, what reads it reads it live: the language switch and the sign-in
link's `returnTo` (`SiteHeader` takes a server-rendered `path` today), and the search box, which is keyed by `q` so
Back shows that entry's text.

Rejected: (B) the server fetches the first page. It needs a trusted forwarded address, can't act for a signed-in
user (the browser would have to search again to record history), and renders the list twice. (C) a server proxy that
holds the user's token: against DEC-009.

## 3. The search is the URL

`/{locale}/search?q=&lat=&lon=&r=&categoryId=&priceType=&minPrice=&maxPrice=&minRating=&sort=`

- One module (`lib/search-url.ts`) reads a URL into a `SearchState` and writes it back, always in one order, so equal
  searches have equal URLs. Every control changes the URL; the list shows what the URL says. Back, forward and reload
  therefore restore query, filters, radius and sort (SRCH-06).
- The API's own names instead of 02's `f=` (the categories page already links `?categoryId=`); `r` as 02 §4.2 names
  it. Noted for ST-086.
- **Not in the URL: `cursor` and the scroll position** (01 §3.7 lists both). A cursor is signed and dies after 30
  minutes, so a reloaded or shared link would answer `invalid_cursor`, and a keyset cursor can't load the cards before
  it. They are kept in the tab instead (section 5). `searchStateId` stays unused on the web for the same reasons.
- A parameter that is unknown, repeated, out of range or malformed (`r=7`, `lat` without `lon`, `minPrice` above
  `maxPrice`) is **taken out of the URL before the search runs** (`replaceState`), with a `console.warn` naming the
  parameter and never its value. The address bar then shows the search that ran. Nothing invalid reaches the API.
- `q` is cleaned as the API cleans it: control characters out, trimmed, cut to 200 UTF-16 units on a whole character
  (`cutToCodeUnits`). Cleaning a clean URL changes nothing, so the clean-up can't loop (tested).
- `categoryId`: the server frame asks the existing `getCategory` (cached 300 s). Found: the chip has its name. Not
  found: the parameter is removed. Unavailable: the chip says "Category" and the search still runs.
- No `q` and no `categoryId`: nothing to search. The page shows the search box, "Type what you are looking for",
  the visitor's recent searches and the home page's shortcuts (DEC-027 step 1).
- **What a change keeps:** choosing an area removes `r` (SRCH-LOC-03.2: a manual radius lasts until a new location is
  chosen) and keeps the rest. A new query from the search box keeps `r` and the origin, and starts without the
  category, the filters and the sort, which belonged to the previous results.

## 4. The origin (LOC-01.9 on this page)

The origin of a search is what its URL says. The visitor's own origin (the location store, ST-024) decides only where
a search without one starts. Points are rounded to 3 decimals before they are compared or sent.

| URL | Visitor's origin | The page |
|---|---|---|
| `lat`, `lon` | any | searches from that point |
| none | chosen (a fix, a locality, a saved place) | writes its point into the URL (`replaceState`), then searches. Section 4a changes this for a saved place and a fix |
| none | approximate area (IP) | sends the area's centre as `lat` and `lon` **in the API request only**. Nothing derived from the area goes into the URL, the history or either storage (LOC-01.7) |
| none | not known yet (storage not read, or the area lookup still running) | skeleton |
| none | none, with a `q` | sends the search **without an origin**: a place named in the query comes first (LOC-01.9), and the API answers it. If the API refuses (400), the page asks for an area |
| none | none, without a `q` (a category browse) | no search: "Choose your area to see results", with the picker open (DEC-016) |

- **Why a point and not the area's `localityId`:** the API writes a request's `localityId` into a signed-in user's
  search history. The history never keeps coordinates, so a point leaves nothing of the IP-derived area behind. The
  API is not changed, and the chip and the results can't disagree. This replaces the plan noted at ST-024 ("the search
  resolves the address itself").
- **Telling the refusal apart:** an origin-less search has had every other parameter checked by the page and its
  category settled by the frame, so a 400 `validation_failed` then means "no origin". With an origin sent, a 400 is
  the error state.
- The origin is read once, in the page's client component (`useOrigin`, moved out of `LocationChip`), and passed to
  the chip and the list. One owner, one area lookup, and neither can cancel the other's.
- Choosing an area on this page writes the new point into the URL, so the list follows.
- **The URL's point is not the visitor's own origin** (an old history entry, a link from someone else, another tab
  changed the area; the visitor's origin may be chosen, approximate or none): the results are those of the URL, and a
  notice says so, with one action when the visitor has an origin: "These results are for another place. Search from
  {my area}". A link's place never becomes the visitor's stored origin (LOC-01.8: only what they chose).
- **A place named in the query** wins in the API (SRCH-03.1). The header then says "Near {name}, from your search".
- **"Did you mean" for a category** searches it from the same place, as new words do (DEC-026 item 12; section 4a).
  **For a place** it is text in the first slice: sending its `localityId` would still require the misspelt word in
  every result (`SearchPlanner.KeywordsOf`).
- **Second slice:** one API parameter, `queryPlace`, with the value `OFF` (search the same text from the sent origin,
  without the query's place) or the offered `localityId` (applied only if the interpreter offers that place for this
  text; otherwise ignored). It is part of the cursor's hash. `OFF` for a query of only a place, and `OFF` with no
  origin, are defined there. Its own PR, with a search-relevance review and the note for 03 §4.7.

## 4a. A personal origin stays out of the URL (DEC-026 item 7; designed 2026-12-11, before its code)

Reviewed by the architect on 2026-12-11 (APPROVE WITH CHANGES; the changes are in this text), and built the same
day.

Until this is built, every chosen origin is written into the URL (section 4). The owner decided that a link must not
say where the searcher is: the point of a **saved place** or of a **GPS fix** is personal, an **area chosen by name**
is not (its point is the area's centre). Sections 3 to 5 hold for everything not said here.

**Where a search's origin is, in this order:**

| The entry | The page |
|---|---|
| `lat`, `lon` in its URL | searches from that point (a named area, or an older link) |
| no point in the URL, one kept with the history entry | searches from the kept point |
| neither, the visitor's own origin is a named area | writes its point into the URL (`replaceState`), as today |
| neither, the visitor's own origin is a saved place or a fix | keeps its point with the entry (`replaceState`, same URL), then searches |
| neither, an approximate area, or none | as section 4: sent with the request only, or the area is asked for |

- **Kept with the entry** means in `history.state`, beside the mark of section 5 and Next.js's own fields:
  `itsnearbyOrigin: { lat, lon }`, rounded to 3 decimals and checked when read (two numbers on Earth, else ignored).
  The browser keeps it across back, forward and a reload. It is in no URL, no storage of ours and no request but the
  search's own.
- **A link opened elsewhere** has no point and no kept one, so it starts from its reader's own origin (rows 3 to 5).
- **Another search from the same place** (a filter, the radius, the sort, new words) carries the kept point to its
  new entry. **Choosing a place on the page** makes a new entry: a named area with its point in the URL, a saved place
  or a fix with the point kept and none in the URL. That is a push also when the URL's query stays the same: the same
  words from another place are another search. Only the same query from the same point is "the same search again".
  With nothing typed, a place chosen replaces a point left in the URL or kept with the entry, as section 4 does today.
- **A category "Did you mean" offers** (DEC-026 item 12) is such a search: the origin and the radius stay; the words,
  filters and sort go (`withOfferedCategory`). Its link, for a new tab or a copied address, holds a named area and
  no kept point. A plain click is the page's own search, so the kept point goes to the new entry; a Next.js push
  would carry none. A click with a modifier key is the browser's. The server, which names the URL's category, never
  hears of the page's own push, so the page keeps the offer's name for the tab's life (`offered-categories.ts`,
  section 5) and names the URL's category by it when the server didn't.
- **The home page's form** sends `lat` and `lon` only for a named area. For a saved place or a fix it sends none, and
  the results page keeps the point itself (row 4). Taking the point out on the results page would be too late: the
  request for the page, and so the web server's log, would already hold it.
- **One function says what may go into a URL** (a named area's point) and another what a search starts from (any
  chosen point), so a caller can't write a personal point into a URL by taking the wrong one.
- **What drops a kept point, and what puts it back:** Next.js writes an entry's state anew with its own fields only
  whenever its router state comes from the server (`preserveCustomHistoryState` false): `router.refresh()`, a server
  action, a Next.js navigation to the same URL, and, after a reload, Back or Forward to an entry with another query or
  to a results entry from another page of the site. While the entry is on screen the page writes the point back
  (below), and so it does for an entry Back or Forward comes to from any page of the site: the store that hears Back
  is loaded on every page (`HistoryWatch` in the locale layout) and keeps the point the browser gave the entry until
  the site shows another URL. The mark goes the same way; it is put back only for an entry Back or Forward came to
  (section 4b). So a deliberate removal of a kept point (LOC-01.8's clearing on shared devices) must be a write
  through `results-history.ts`, or the page puts the point back. A kept point outlives a sign-out in the tab's older
  entries, until the tab closes: it goes with LOC-01.8's clearing, which has no story yet.
- **The notice "These results are for another place"** compares the search's origin, from the URL or the entry, with
  the visitor's own, as before.
- **The keys of section 5 don't change.** The search key already holds the point sent. The `sessionStorage` record
  already leaves it out, so two searches of the same words from two kept places share one record of how far the
  visitor was, as two approximate areas do today. Accepted.
- **Sign-in at 200 results** returns to the URL, which has no point: the search starts from the visitor's own origin
  again, the same place unless the entry's point was another.

**Reading the kept point (the shared state).** The URL comes from Next.js's `useSearchParams`, which follows a push
or Back in a transition; `history.state` changes at once. Read apart, a render could pair the new entry's point with
the old URL and start a search nobody asked for (as in section 5's race 9). So the page reads one value, the entry's
path, query and point together (`useSyncExternalStore` over `popstate` and the page's own history writes, as one
string, so it is the same value until it changes), and takes a new point only once that path and query are the ones
Next.js gives.
Until they agree the page goes on with the point it had: `useSearchParams` still gives the search on screen, so that
search stays as it is, without a skeleton between two lists on Back. On the first render there is none yet, and the
page waits as it does for the session. The queries are compared as `URLSearchParams` writes them.
While the point isn't known (no entry yet, or the entry is another URL's and none was agreed for this one, as when
Next.js hands on the first of two pushes), a control that would go on from it pushes nothing (`useSearchActions`,
added 2026-12-12 from a review of the merge into ST-034): a search from no point would run from the visitor's own
place, and would come after the entry about to be shown. A search whose URL names a place, or from a place the visitor
chooses, needs no kept point and is pushed.

Next.js's own history writes keep what the page put there: its patch passes a state with its own fields through
untouched, copies those fields into a state without them and then tells the router, and the router's write after a
push or Back spreads the entry's state (`preserveCustomHistoryState`, read in the installed 15.5.29). So a push with
the same URL and another kept point is a new entry the router leaves alone. The one write that drops the point is the
server patch above. The page counts its own writes and back and forward with the value it reads; a point gone without
such a change was dropped by someone else, so the page goes on with the point it had and, after the commit, writes it
back beside Next.js's fields (`restoreEntryState`), only while the URL and the count are still the same and the entry
keeps no point.

**Writing it.** Every write of the page's history goes through `results-history.ts`: a push or a replace carries the
kept point it is given, and a URL correction keeps the entry's own (with the mark). The write that keeps a point
(row 4) follows `correctSearchUrl`'s rules: in a microtask, and only if the address bar still holds the query its
effect read. It also writes only while the entry keeps no point: the same query from another point is another entry.

Races, each with a test that fails without its guard:
1. **Back to an entry with another kept point:** no search runs for the new point with the old URL.
2. **A place chosen while a search is in flight:** the run is stopped and the new entry's search starts (race 1 of
   section 5, with the point in the key).
3. **An effect that keeps a point after the visitor moved on:** dropped, as a URL correction is.
4. **A URL correction on an entry with a kept point** (an unknown parameter taken out): the point and the mark stay.
5. **A state someone else wrote** (not an object, numbers out of range): ignored, and the search starts from the
   visitor's own origin.
6. **A URL correction and a point to keep, both due on one entry** (an unknown parameter beside a saved place): the
   correction goes first, the keeping finds another query and is dropped, and the next render queues it again.
7. **Back to the other language's entry of the same query** (the language switch keeps the query): the entry is
   named by its path too, so the page that is leaving doesn't take that entry's point.
8. **A keep queued for an entry, then a newer entry of the same query with its own point:** the keep leaves that
   point alone.
9. **Next.js drops the point in the commit that first shows the entry,** after the page's render read it: the page's
   effect reads the entry as it is after that commit and writes the point back, also when the page mounts in that
   commit. Not after the page's own search again from no point, back or forward, another URL, or a point that is
   there.
10. **A Next.js link to another results URL** (the header's language switch is the one left): Next.js hands on the
    URL first and pushes the new entry in that commit, telling nobody, so the render reads the old entry. The page's
    effect reads the entry again and renders once more when it moved; without that the page waited on "Searching…"
    (seen in a browser with a saved place while "Did you mean" was such a link, before DEC-026 item 12;
    `use-kept-point.test.ts` holds it).
11. **Back to a results entry from another page of the site, after a reload there:** Next.js drops the point about
    250 ms after Back and the results page mounts about 300 ms later, with nothing left to read (seen in a browser;
    it then searched from the visitor's own place). The store, loaded on every page, keeps the point Back came to;
    the page reads it there and writes it back. The store forgets it once the site shows another URL and the browser
    has left that entry (`HistoryWatch` tells it of each URL), so a later Next.js link to the same URL (a recent search
    on the home page) has no point, also when the visitor left before the results page was there. Not after a write of
    the page's, or on another path or query. The browser is asked, as `HistoryWatch` goes live after the rest of a
    reloaded page: when Back comes in between, the first URL it tells is the one Back has just left (BUG-072).

Checked in a browser, as Next.js's handling can't be shown in jsdom: the visitor chooses another place and reloads;
Back to the older entry searches once, from the point that entry keeps, shows "These results are for another place",
and the entry has its point again after Next.js dropped it (`e2e/results-place.spec.ts`; it failed before the
write-back). The same from the home page after a reload there, for a search of words and of a category (race 11; they
failed before the store was loaded on every page).

Acceptance: DEC-026 item 7's three criteria, in unit tests and in browser journeys (a real history, a reload, a
second browser context for the shared link).

## 4b. The mark of a searched entry is put back as its point is (designed 2026-12-11, before its code)

Reviewed by the architect on 2026-12-11 (APPROVE WITH CHANGES; the changes are in this text).

Next.js drops the mark of section 5 with the kept point (section 4a, "What drops a kept point"). Before this design
the page put back only the point, so the visitor lost their place in the list:
- **Back from another page of the site, after a reload there** (race 11): Next.js writes the entry's state anew before
  the results page mounts, so even the first return found no mark. The search ran again from the top.
- **Back or Forward to an entry with another query, after a reload:** the page usually reads the mark before Next.js's
  answer arrives, about 250 ms later, so the first return was a return. Then the entry had no mark, and the next
  return to it (Forward and Back) searched again from the top.

Seen in a browser on 2026-12-11, before this change, for a search with its area in the URL and the visitor 25 cards
down (4,474 px): Back after a reload elsewhere came back at 4,474 px, and the entry had lost its mark 1.5 s later;
Forward and Back then came back at the top, searched again. From the home page after a reload there, Back came back
at the top on the first return.

**What the store keeps of the entry Back or Forward came to** (`cameBackTo` in `results-history.ts`): its revision,
path and query, the point and whether it was marked, as the browser gave them at `popstate`. Kept for every entry
now, not only one with a point. As today, it is forgotten once the site shows another URL (`urlShown`) and ignored
once the page writes the entry (the revision moves on).

**Arriving** (`arriveAtSearch`, which moves from `search-arrival.ts` to `results-history.ts`, as it writes the
entry's state): a return if the entry has the mark, or if it is the entry Back came to and that one had it. Otherwise
it is new, and the mark is written. In both cases the remembered entry counts as searched from then on, so a mark the
page wrote itself, and Next.js dropped after that, is put back too. `search-arrival.ts` keeps reading and writing the
fields; `search-run.ts` asks `results-history.ts`.

**Putting back** (`restoreEntryState`, which `restoreSearchOrigin` becomes; in `useKeptPoint`'s effect, after the
commit, as now): the mark is written back when the entry on screen is the one Back came to (the same revision, path and
query), that one was searched, and the entry's state has lost the mark. It is one `replaceState` with what is there
(Next.js's fields), the point and the mark. The listeners are told only for a point: what the page shows doesn't depend
on the mark, only the next arrival does. So the mark stays out of the snapshot the page reads (section 4a).

The arrival runs in a layout effect (`useSearchResults` starts the run), the putting back in a passive one, and either
can come first: the arrival asks the store as well as the entry, and the putting back looks at the entry as it is.
**The putting back needs the page to render after Next.js's answer**, so that its effect runs after the drop. For an
entry with a kept point the journeys of section 4a show it does. For an entry with its area in the URL nothing the page
reads changes when the mark goes, so race 13's journey uses such an entry; if it fails, this design changes.

Looked at and unaffected: React's double start in development (the second start finds the mark the first wrote); the
return from sign-in (no Back: it is resumed, section 5); the language switch (a Next.js link makes a new entry); two
tabs (each has its own history and its own copy of the store).

Not put back after one of the page's own writes (a push, or the same search again, which drops the mark on purpose:
the revision moves on), on another path or query, or when the mark is there. Accepted:
- Next.js's answer can still arrive after the visitor asked for the same search again within those 250 ms; that entry
  then loses its new mark, and a later return to it searches again from the top.
- The page's other writes also move the revision: keeping the visitor's own point with an entry that had none
  (`keepSearchOrigin`), or a URL correction (`correctSearchUrl`). On an entry Back came to, the cases known write
  only when its search now starts from another place than before (the visitor's chosen point, or their named area
  added to the URL), so its list is another one and is asked for anyway; a later return to it after Next.js's
  answer then searches again from the top too (read in the code, architect review of 2026-12-11; not seen in a
  browser).

Races, each with a test that fails without its guard:
12. **Back from another page after a reload:** the first return restores the list and the place, and the entry has its
    mark again once Next.js has dropped it.
13. **Back to an entry with another query after a reload, then Forward and Back:** the second return asks nothing, as
    the store still has the search, and keeps the place.
14. **The mark of an entry the page arrived at as new** (one that had lost it before), dropped by Next.js after that:
    put back.
15. **The page's own write between Back and Next.js's answer** (another search, the same search again): no mark is put
    on the newer entry's state from the entry Back came to.

Acceptance: races 12 and 13 in browser journeys (desktop and Pixel 7), the rest in unit tests. Security and privacy:
the mark is a `true` beside Next.js's fields; the point is kept and put back as section 4a says, in the same places.

Built on 2026-12-11: races 12-15 and the forgetting in `results-history.arrival.test.ts`, races 12 and 13 in
`e2e/results.spec.ts`. Race 13's journey counts Next.js's write without the mark after the return and sees the mark
back afterwards, so the page does render after Next.js's answer for an entry with its area in the URL.

## 4c. A query's place can be taken off, or an offered one taken (DEC-026 item 4; designed 2026-12-12)

Reviewed on 2026-12-12 by the architect and by search-relevance (both APPROVE WITH CHANGES; the changes are in this
text).

Section 4's "second slice". SRCH-03.1 wants the place a query names to be removable ("Showing near Whitefield ×";
02 SRCH-03.1: "In {place} · Use my location instead", which "reruns with the device or chip origin"), and SRCH-03.2
wants a place's "Did you mean" to be something the visitor can take. Neither can be done today: the API applies a
confident place whatever the client sends (`SearchService.OriginOf`), and sending an offered place's `localityId`
keeps the misspelt word as a required keyword (`SearchPlanner.KeywordsOf`). Sections 3 to 5 hold for everything not
said here.

### The API: one parameter, `queryPlace`

`GET /v1/search` gains `queryPlace`, with one of two values. Anything else is a 400 `validation_failed`: "queryPlace
must be OFF or a locality id." The value is checked whether or not `q` is sent. With no `q` (a category browse)
`SearchRequestReader` sets it to "no choice", so a stray value changes neither the fingerprint, nor the state token,
nor the history.

| `queryPlace` | The query's place is applied (confidence ≥ 0.7) | It is only offered (≥ 0.4, < 0.7; `Search:Query`) | No place |
|---|---|---|---|
| absent | as now: the place's centroid is the origin (`QUERY_TEXT`), and its words and marker leave the keywords | as now: offered as "Did you mean", the words stay keywords, the marker goes | as now |
| `OFF` | **not applied**: the origin is the one sent, but the place's words and marker still leave the keywords, so "tap repair near Whitefield" is "tap repair" from the sent origin | no change: still offered | no change |
| a `localityId` | no change (it is applied already) | **applied if it is the place offered for this text**: as if it were confident, with its own confidence reported | ignored |

- **The same text with the place removed.** OFF takes the place's words out exactly as applying it does, so the
  search is the rest of the text from the visitor's place. Keeping them as keywords would make "whitefield" a word
  every result must contain, and nearly every result would miss.
- **A query that is only a place** ("Whitefield") with OFF has no keywords left. It lists what is near the sent
  origin, as "Whitefield" alone lists what is near Whitefield (a place browse, `SearchPlan.IsPlaceBrowse`).
- **OFF with no origin sent** is the existing 400 (`OriginRequired`): the client asks for an area first (DEC-016).
  The rule "an origin is needed unless the query names a place" becomes "…names a place that is applied".
- **An offered place is applied only for this text.** The id must equal `LocationSuggestion.LocalityId` for the same
  `q`: a stale or edited link can't make any locality the origin through this parameter (`localityId` already does
  that, as `MANUAL`). An unknown or unrelated id is ignored, not refused, so an old link still searches.
- **A place taken is a place applied.** Its words leave `Normalized`, as an applied place's do, so the zero-result
  count merges it with the same search named confidently. `IsUncertain` loses its location part. If the category is
  only offered too, the answer stays uncertain (search-relevance, 2026-12-12).
- **The response** says what was applied, as now: `location.originSource` (`QUERY_TEXT`, or the sent origin's
  source with OFF), `query.interpretedLocation` (absent with OFF), and `didYouMean` (absent once the offered place is
  applied). Nothing echoes `queryPlace`, because the client has it in its URL.

**Where it is applied.** `QueryInterpreter.Interpret` takes the choice (`QueryPlaceChoice`: none, off, or a locality
id), and `TakePlace` decides there, because that is where the words leave the scan. The interpretation stays a pure
function of its inputs. `SearchService.OriginOf` and `SearchPlanner.KeywordsOf` need no change: they read
`Location` and `LocationSuggestion`, which now reflect the choice.

**Everything that reads the request.**
- **The cursor and `searchStateId`:** `SearchQuery.QueryPlace` is in the request fingerprint
  (`SearchTokens.RequestHashOf` hashes the whole query) and in the state token, with no change to either. A cursor
  from the search with the place doesn't page the search without it.
- **The history (ENG-02):** `SearchHistoryRecorder.FiltersOf` keeps `queryPlace` with the other API-20.1 names, so
  running an entry again gives the same search. It holds `OFF` or a locality id taken from the typed text, never a
  point (03 §3.7).
- **The 5 % interpretation sample** records a choice beside the interpretation, but only one that changed the
  outcome. `OFF` means an applied place was turned off; `OFFERED` means an offer was taken. A choice that was ignored
  (another id, no place, or OFF on an offer) records nothing. Without this, a place the visitor took at 0.55 would
  read as one the interpreter applied under A-09's threshold, and the tuning data would be wrong. With it, taken
  offers against offers shown, and OFF counts on confident places, are the signals the thresholds are tuned from
  (architect and search-relevance, 2026-12-12).
- **The zero-result count** keeps what it keeps now: with OFF, the sent origin's area, as for any search without a
  place.
- **Contract:** the OpenAPI document gains the parameter on its own, as it is generated from `SearchParameters`
  (`[AsParameters]`; there is no snapshot file), and 03 §4.7 (API-20.1) gets a note naming it, with DEC-026 item 4.

### The web: two actions, and one more URL key

- **The URL** carries `queryPlace` under its API name, after `q`. `readSearchState` keeps `OFF` or a UUID and takes
  anything else out (section 4's correction). New words (`withNewQuery`) and an offered category drop it, as it
  belongs to the text. A radius, filters, sort and another area keep it.
- **"Use my location instead"** sits on the "Near {place}, from your search" line. It runs the same search with
  `queryPlace=OFF` from the visitor's own origin, like the "search from mine" notice (`searchFromOwn`): a named area
  goes into the URL, a saved place's or a fix's point goes with the entry (section 4a), and an approximate area goes
  nowhere. With no origin at all, the API's 400 brings up the area picker, as for any search without one.
- **A place's "Did you mean"** becomes a link, like a category's: a plain click runs the same search with
  `queryPlace=<localityId>`, and its `href` holds that URL for a new tab. The origin stays, so taking the place off
  again ("Use my location instead") searches from where the visitor started.
- **The "another place" notice** (section 4) doesn't show while the answer applied a query's place. Its action keeps
  the query's place, which still wins (LOC-01.9), so a click would change nothing on screen. The place line's action
  is the one that moves the search.
- **Store and progress:** keyed by the URL's query, so each value is its own search. No change.
- **The language switch** keeps `queryPlace` with the rest of the query. The id is the same in both languages, and
  the API names the place in the new one. **A recent search** keeps the typed text, not `queryPlace`, so running it
  again applies the place, as typing the text would.
- **Copy (EN, KN draft):** `results.useMyLocation` "Use my location instead". The place's "Did you mean" reuses
  `search.didYouMean`. ux-localization reviews it with ST-035's other drafts.

### Races and cases

16. **A click while the entry's point isn't known** pushes nothing (section 4a, `useSearchActions`). Both actions go
    through the same `search`, so this holds for them.
17. **A cursor across the change.** Each value has its own request fingerprint, so a stale cursor answers
    `invalid_cursor`, and the page starts that search from the top (as for any edited URL).
18. **Two tabs.** The value is in each tab's URL, so nothing is shared.
19. **A history entry run again** sends `queryPlace` back with the other names it keeps. A client that doesn't know
    the name yet (Android, ST-036) leaves it out and gets the search as typed.

**Accepted.**
- After "Use my location instead" the answer names no place, so the page shows nothing to put it back with. Back
  does: each action is its own history entry. The API could offer the switched-off place as a "Did you mean" later
  (follow-up).
- Choosing another area while the query's place is applied still searches from the query's place, as now (LOC-01.9:
  the text wins). The visitor removes the place first. The chip shows the area they chose.
- The search box's chip *before* submission (02 SRCH-03.1, "In {place} · Use my location instead" while typing)
  belongs to the search box and the suggestions (ST-033's client), not to this slice.

### Tests and measures

- **Unit (backend):**
  - `QueryInterpreter` with each choice: OFF with an applied place, OFF with an offered one, the offered id, another
    id, and an id when the place is already applied;
  - `SearchRequestReader`: OFF, a UUID, anything else, and no `q`;
  - `SearchService`: OFF with no origin is a 400;
  - `RequestHashOf` differs by `queryPlace`;
  - the history keeps it, and the interpretation sample records the choice.
- **API tests:** "tap repair near Whitefield" from Koramangala with OFF is `DEVICE`, Koramangala's plumbers. A
  misspelt place with its offered id is `QUERY_TEXT`, and the misspelt word is no longer required.
- **Relevance corpus:** two judged queries, added before the code (search-relevance's rule), DRAFT, tagged
  `location` and `filter` (the corpus's own tags; `queryPlace` goes as a filter):
  - `eh-053`: "ceiling fan in Whitefield" from Koramangala with `OFF`. The fans in Jayanagar and Indiranagar are 3,
    and Whitefield's Volt Electricals is 0. The 0 is the guard: if OFF is ignored, Volt comes first.
  - `eh-054` (also `typo`): "ceiling fan whitfield" from Koramangala with Whitefield's id. Volt's fan is 3, and the
    fans near Koramangala are 0: a place not taken leaves the search at Koramangala, or "whitfield" finds nothing.

  Fans, because nothing city-wide sells them (a city-wide fan-installation service still comes up, graded 1 as in
  the other 15 "ceiling fan" queries; run of 53fcb4a). The first pair, plumbers (`hs-057`, `hs-058`), passed before the code:
  a city-wide plumber covering both areas comes first from either (run of 07ccd04). `filters` already passes any
  parameter. Before the code both fans fail. After it both pass, the other 217 give identical results, and the
  `filter` and `location` segments show them. NFR-05's metric doesn't change.
- **Perf:** `perf/run.sh search` once, as for any Search module change: the interpreter compares one more id.
- **Web:**
  - unit tests for the URL (read, write, drop, keep), the two actions and the notices, the "another place"
    notice hidden while a query's place applies;
  - two journeys in `e2e/results.spec.ts` with the scripted API, on desktop and Pixel 7.
- **Reviews:** the architect and search-relevance on this section before code; security-privacy confirms that
  nothing personal is added (a locality id from typed text, or OFF); ux-localization the copy.

## 4d. In stock only and Verified only, measured under load (DEC-026 item 5; designed 2026-12-12)

DEC-026 item 5 keeps the two filters off this page until they are measured under load, and DEC-024 item 6 asks for
it before ST-035 or ST-036 offers them. The API takes both today (`inStockOnly`, `verifiedOnly`); the page shows
neither. This section measures them and states what turns them on. Nothing in the API or the page changes until
the measurement says so; then the page gains two toggles in a PR of their own, with ux-localization's review.

### What is measured

- **A new scenario, `search-filters`** (`perf/k6/search-filters.js`): guests, the same queries and origins as
  `search` (`lib/search-mix.js`), each sent with one of three filter sets: `inStockOnly=true`,
  `verifiedOnly=true`, or both. That is what a visitor who turns them on sends. Measured runs pick the set at
  random; the plan pass takes each query once, with the set turning with the iteration, so every query and every
  set has plans (`planPassIterations` stays 24: it is shared). A filter the query already sends is not sent
  again: the place query with `minRating=5&verifiedOnly=true` would otherwise carry `verifiedOnly` twice, which
  the API refuses with a 400. A test builds every URL of the mix and checks it. A scenario of its own, so
  `search`'s history, gate and dataset version stay as they are; `search.js` sends what it sends now.
  `resultKinds=PROVIDER` with `inStockOnly` passes nothing (in stock is for offers only): a zero result every
  time, kept on purpose, as it is the uncapped read DEC-024 worried about.
- **What each request reports:** a `filterSet` tag (`stock`, `verified`, `both`) beside the query kind, with a
  p95 threshold per set (the decision is per toggle; a kind's p95 mixes the sets), and two k6 metrics per set: the
  share of answers with no results (a `Rate`) and the radius the answer used (`location.radiusKm`, a `Trend`).
  Only offers can be in stock, so under `inStockOnly` every service query of the mix ("plumber", "electrician",
  "ಕೊಳಾಯಿ", "nalli repair", "ac repair") passes nothing: it reads the whole ladder to 50 km and writes a zero-result
  count. That is the expensive path and a realistic one, as the toggle is on the page for every search; on the
  stale-stock dataset every query takes it.
- **The harness treats it as a search scenario:** `perf/gate.json` gets `"search-filters": 500` (NFR-01; without it
  the target would be the default 300 ms) and lists it in `probeFallbackScenarios` and `skippedWorkScenarios`.
  `perf/run.sh` reads those two lists from `gate.json` instead of naming the scenarios itself, so the API log's
  counts can't miss a search scenario again. `perf/test/run-sh.test.mjs` covers both.
- **Two datasets, the second one launch-like:**
  - *Fresh stock*, the baseline's 5 lakh documents as they are. The default stock window is 72 hours and the
    synthetic confirmations are 0-72 hours old, so every confirmation is fresh outside the groceries' 2-day
    window. With 80 % MANAGED and 3 offers in 5 in or low in stock, about half the offers pass `inStockOnly`.
    This is the easy case.
  - *Stale stock*, the same documents with every offer's `stock_confirmed_at` set to 8 days ago, past every
    window: nothing passes `inStockOnly`. This is the case DEC-024 item 6 asks to measure under load, and the
    likely one at launch, when few providers have confirmed stock yet. `perf/run.sh` takes it as
    `PERF_STALE_STOCK=1`: after loading the documents it runs that `UPDATE` and `VACUUM (ANALYZE)`, and it
    records the dataset version as `<n>-stale-stock`, so these runs are never compared with the others.
- **Under load, beside the plain search:** `bash perf/run.sh search search-filters --rates 10,20,30,40,50` over the
  fresh dataset, then `PERF_STALE_STOCK=1 bash perf/run.sh search-filters --rates 10,20,30,40,50`, in one session,
  so each rate has both scenarios on the same stack and day (local runs drift about 30 % between days, DEC-022).
  The query kinds' p95, the probe fallbacks and the CPU a request costs come from each run's own table.
- **Left for later:** `verifiedOnly` beside large unverified shops, and `NearestLookLimit` at 5,000 (DEC-024 item 6).
  30 % of the synthetic providers are verified, spread evenly, so that case needs a dataset of its own; it is 07
  SR-7's accepted fallback (10 km after a 200 ms probe), and the developer notes keep it open.

### What turns them on

- **On:** every step of `search-filters`, on both datasets, passes the gate's own limits at each rate `search`
  holds: p95 ≤ 500 ms for the run and each query kind (NFR-01), errors, dropped iterations, probe fallbacks and
  skipped work each under 1 %. `search`'s figures at the same rate are shown beside them, for information. Then
  the page offers both, and the backlog's ST-035 row and DEC-026 item 5 say so.
- **Off, for now:** any rate `search` holds where a step of `search-filters` fails. The records and the kinds that
  gave out go to the developer notes and DEC-024's "Under load", and the owner decides between tuning (the in-stock
  read has no index, on purpose: 07 SD-7's HOT updates) and leaving the filters off for R0.
- The result applies to ST-036 too: Android offers them on the same terms.

### Not changed

- No index, no SQL and no API setting changes in this round: it measures what is there. `NearestLookLimit` stays
  2,000 (raising it costs every filter that passes few documents, DEC-024 item 6).
- `search`'s mix, gate and history. `search-filters` starts its own history.
- Relevance: the filters only remove documents before ranking and the ranker gets no new input, so the corpus
  doesn't change and needs no run in this round. CI's `perf` job keeps running `search`
  only; a nightly `search-filters` run, if the filters go on, is for devops.

### Reviews

- Architect, 2026-12-12: APPROVE WITH CHANGES, all taken above (the gate's target and lists for the new scenario,
  run.sh reading them, the stale-stock dataset, no duplicate parameter, one fallback rule, the plan pass, the
  dataset's share of fresh stock).
- search-relevance, 2026-12-12: APPROVE WITH CHANGES, taken above (the `filterSet` tag and thresholds, the
  zero-result share and the radius per set, the service queries' zero results). Before the toggles go on, the
  seed gains a nearer "led bulb" offer from an UNMANAGED shop and one with stale stock, graded 0 in eh-052
  (`inStockOnly`) and 1 in a twin of eh-052 without the filter: no seed offer is either today, so nothing in the
  corpus shows a filtered page keeping them out of its top. A corpus change, with its own baseline; the toggle PR's
  prerequisite, not this round's.
- devops for the run's time: three runs at five
  rates over 5 lakh documents, about 25 minutes after the loads.

### Measured (2026-12-12)

| Dataset | search | search-filters | In stock only p95 | Verified only p95 | Probe fallbacks |
|---|---|---|---|---|---|
| Fresh stock (6b34537) | holds 50 req/s (p95 73-148 ms) | holds 50 req/s (p95 164-242 ms) | 183-266 ms | 92-148 ms | 0.1-0.9 % |
| Stock 8 days old (fd6a6ee) | not run | fails at 10 req/s | 512-984 ms | 133-355 ms | 5.8-17.6 % |

The turn-on rule isn't met, so both toggles stay off. The owner decides between tuning In stock only and leaving it
off for R0, and whether Verified only goes on alone (developer notes, "The filters under load").

**Decided by the owner, 2026-12-12:** In stock only stays off for R0 and is tuned after launch; Verified only goes
on alone. On the fresh dataset every step passed with all three sets mixed, and Verified only reads no stock, so
the stale dataset changes nothing it reads (its p95 there, 133-355 ms, is the same requests beside slower ones).

## 4e. Verified only on the page (DEC-026 item 5; designed 2026-12-12)

- **The URL:** `SearchState` gains `verifiedOnly: boolean` (false by default), written as `verifiedOnly=true` after
  `minRating` and left out when off, so a search without it keeps its URL. Only `true` is read; any other value,
  or the parameter twice, is invalid and taken out of the URL, as the other filters are.
- **The API:** `searchApiQuery` sends `verifiedOnly=true` when it is on (API-20.1), and nothing when off.
- **The page:** the filter form gains one checkbox, "Verified businesses only", after the rating, applied with the
  others; an active filter shows as a chip with one tap to remove it (01 §3.5). A new query starts without it, as
  without the other filters. The empty state's help already says to remove a filter.
- **Copy (ux-localization):** `results.verifiedOnly`, EN "Verified businesses only", KN "ಪರಿಶೀಲಿತ ವ್ಯಾಪಾರಗಳು ಮಾತ್ರ"
  (the trust badge's "ಪರಿಶೀಲಿತ ವ್ಯಾಪಾರ", plural, with "ಮಾತ್ರ").
- **Not changed:** the API, the ranking and the corpus (hs-013 and ar-014 already judge `verifiedOnly`). Android
  offers it on the same terms with ST-036. In stock only stays off.

## 5. What the tab keeps (the shared state)

| Kept | Where | Limit | Dropped |
|---|---|---|---|
| Loaded pages of a search: cards, `nextCursor`, notices, location, when it was answered | one module-level store, keyed by the search key | the 5 searches shown most recently; a search stops at the API's cap (200 guest, 1,000 signed in) | 30 minutes after its latest page (that page's cursor's life), on sign-out or a change of user, or when a sixth search is kept (the one shown longest ago goes) |
| How far the visitor was: cards loaded and `scrollY`, per search | `sessionStorage`, schema-versioned, try/catch as the location store | 5 searches | with the tab; on sign-out or a change of user |
| The name of a category "Did you mean" offered and the page searched itself (DEC-026 item 12) | one module-level map (`offered-categories.ts`), keyed by locale and category id, written only by the click | 50 names | with the tab, or when a 51st is kept (the one kept longest ago goes). Kept across a sign-out: catalog names, read only for an id the URL holds, and forgetting them would rename the page on screen "Category" |

- The **search key**: the locale, the canonical URL query, the origin sent, and who asks: "guest" or the user's id.
  The locale, because names and disclaimers come in the answer's language. The user's id, because another tab can
  replace one user with another without a guest state between. Effects watch the session's status and the user's id,
  never the session object, which is new at every token refresh.
- The `sessionStorage` record is keyed without the origin sent and without the user's id (the locale, the URL query,
  "guest" or "user"), so nothing derived from an approximate area and no id is stored.
- The store is written only from effects and event handlers. The module also loads on the Next.js server, where
  anything written during a render would be shared between visitors.

**Restore or start afresh.** The browser keeps a state object with every history entry, across back, forward, a reload
and an unloaded document. An entry whose search has run is marked there (`search-arrival.ts`), so coming to a marked
entry is a return, and the search is restored:
- from the store while it is kept: the same cards at the same place, and nothing is asked (AC-SRCH-06);
- otherwise (a reload, over 30 minutes, the sixth search since): the search runs again and loads the cards the visitor
  had, at most 100, with `limit=50` (two requests, one after the other), then goes to their place. If the second fails
  the list stays where it got to.

Everything else makes a new entry without a mark: a submit, a suggestion, a recent search, a category link, a typed
URL. Such a search drops what was kept of it, asks again and starts at the top, so the same words searched again show
fresh results and move to the top of the history.

The visitor's place is noted as they scroll and kept when the search or the page is left: by then the list has given way
to a shorter page, and reading the window's position would be too late. The browser's own scroll restoration is off
while the page is shown, as it would scroll before the list is there.

**Sign-in at the guest's 200 results.** The page notes that this search is waiting for sign-in and goes to sign-in
with `returnTo`. Back as a signed-in user, the guest's pages and `nextCursor` are handed to the new key and the next
page is asked for: the list continues (SCR-MC-05). The cursor allows it, as it isn't bound to the caller. A signed-in
next page that still answers 401 `sign_in_required` (an expired token is answered as a guest's) is retried once after
a token refresh; then sign-in is offered.

**A card shown twice.** A document can move across the cursor between two pages. When a page is appended, a card whose
`offerId` (an offer) or `branchId` and kind (a branch) is already listed is dropped. A page that adds nothing new
still moves the cursor on.

Races, each with a test that fails without its guard:
1. **A newer search while one is in flight:** each request belongs to a search key and has an `AbortController`. It is
   aborted when the key changes, and an answer for a key no longer shown is dropped. An abort is never shown as an
   error.
2. **Two "load more" at once** (the observer fires twice, or scroll and the button): one next-page request per key;
   the second is ignored while the first runs. A page is appended only if its cursor is still the store's
   `nextCursor`.
3. **Sign-in, sign-out or another user during a search** (this tab or another, through the existing channel): the key
   changes, so the answer in flight is dropped and the search runs for the new session. Sign-out or a change of user
   empties the store and the `sessionStorage` record first, on whatever page it happens (`ForgetSearches`, in both
   layouts), and until the page has followed, nothing more of the previous user's search is shown or kept.
4. **A token refresh during a search:** the user's id is the same, so nothing restarts.
5. **The language is switched:** another key; the store's English cards are not shown on the Kannada page.
6. **The area changes in another tab:** the chip updates (storage event). The URL, and so the list, doesn't change
   under the visitor; the "another place" notice of section 4 appears.
7. **React StrictMode's double mount, and unmount during a request:** the effect's cleanup aborts; a second mount
   finds the store's entry or starts one request.
8. **Start-up:** the server and the first client render know neither storage nor the session, so they render the
   skeleton. The search starts when the origin is settled and the session is no longer "unknown" (a guest's is known
   without a request).
9. **An effect that still sees the URL before a push:** Next.js hands a pushed URL to `useSearchParams` in a
   transition, so a newly chosen area can be rendered beside the old URL. A URL correction names the query its effect
   read and is dropped when the address bar has moved on (found in the review of dd63ce1).

## 6. Paging and the states

- 20 a page. The next page is asked for when the fifth card from the end comes into view (`IntersectionObserver`), and
  by a "Show more results" button that is always there (keyboard, no observer). Skeleton cards while it loads.
- **After a next page fails, only the button asks again**, and not before `Retry-After`. The observer never retries.
- End of the list: "Widen search to {next} km" unless at 50 km. At the signed-in cap of 1,000 the list says that it
  shows the first 1,000 results, and doesn't offer a wider radius.
- 401 `sign_in_required` on a next page: "Sign in to see more results" (section 5).
- 400 `invalid_cursor` on a next page (over 30 minutes old): the list starts again once from the first page; a second
  one in a row shows the error state.
- 503 with `Retry-After` (DEC-025 item 2; only on PR #39's branch until it merges, so tested against a stub): "Search
  is busy. Try again in a moment", with a Try again button that is enabled after `Retry-After` plus a random 0-2 s.
  Never "no results", and never retried by the page itself (security review ST-034, S-4).
- 429: "Too many searches. Try again in {mm:ss}" with a countdown; the button is enabled when it ends (UX-ST-07).
- Loading for 8 s: "Still loading… slow connection" with Retry (UX-ST-01). A request ends after 15 s, as `auth.ts`'s.
- Any other failure or an answer of another shape: the error state with Try again and, under "Details", the
  correlation id of the failed request (UX-ST-03). A failed next page keeps the cards and shows the error under them.
- A signed-in search whose token can't be refreshed for a reason other than a refused session shows the error state.
  It is not sent as a guest's search.
- No results: "No matches within {km} km" with what can help: the "Did you mean" line, widen the radius, remove a
  filter (each active filter one tap), change the area.

## 7. Inputs that can be wrong

- URL parameters: section 3.
- `sessionStorage`: another version, not JSON, wrong types, blocked or full: ignored, the list starts at the top.
- The store's clock: an entry "from the future" counts as expired.
- The API's answer. A wrong envelope (`results` not a list, no `location`, a `nextCursor` that isn't text or null) is
  refused: the error state, and a `console.warn` naming the field. One odd card (an unknown `resultKind`, no
  `branchId`, a price without a type, a number that isn't finite) is skipped and warned about; if every card of an
  answer was skipped, that is the error state, never "no results". An unknown notice is skipped, as the API may add
  one. A POTENTIAL_SELLER card that carries a price, stock or model is shown without them, and warned about: SRCH-05.1
  holds on the page whatever the API sends. So does LOC-05.1: a service-area-only provider's distance is dropped. A
  quote's amount is dropped, and a card with any other price and no amount, or with an unknown location type, is an
  odd card.
- `Retry-After` missing or not a number: 5 s.

## 8. How it is measured

- Unit and component tests at 100 % (Vitest, the web's gate): the URL module, the answer's check, the store and each
  race above, restore against start afresh, every state, each card kind in English and Kannada, SRCH-01.1's order,
  SRCH-05.1's DOM check, the accessible names (`a11y.result_card.*`), headings for groups. Each new test is seen to
  fail with its guard taken out.
- A signed-in search from an approximate area: nothing derived from the area is in the URL or either storage, and the
  request carries a point and no `localityId` (LOC-01.7).
- Playwright with the API stubbed, as the other web journeys: a search from the home page, back and forward, reload, a
  filter, the next page, the area asked for when none is known.
- First results: a Playwright run with 4x CPU and "Fast 4G" throttling records the time from pressing Search to the
  first card, for a search started on the home page and for a cold load of the URL. Budget: UX-WEB-10's 2.5 s. The
  figures go into the PR. If the cold load misses it, section 2's choice is looked at again.

**Measured, 2026-12-10** (production build, Pixel 7 emulation, Fast 4G, a stub API that answers in 150 ms, 5 runs
each, medians; on the development laptop while its antivirus took about 80 % of the CPU):

| CPU slowed | Search from the home page | Cold load of the URL |
|---|---|---|
| 4x | 2.0 s | 4.0 s |
| 2x | 1.2 s | 2.1 s |
| not slowed (3 runs) | 0.8 s | 1.3 s |

- UX-WEB-10 as written is met: the largest contentful paint is the heading, at 1.1-1.2 s with the CPU slowed 4x.
- This note's own target, the first card within 2.5 s, is met from the home page and missed on a cold load at 4x.
- The time is the script's, not the network's. At 4x the scripts have arrived after 0.8 s, React has the page ready
  after about 2.8 s, and only then can the search be sent. The request itself takes 0.3 s.
- So starting the request earlier saves at most those 0.3 s. Cards within 2.5 s on such a phone need the first page
  in the server's HTML (DEC-026 option 1B, for guests), or much less script. DEC-026 item 10 puts this to the owner.
- Repeated the same night with the laptop at 40-50 % CPU: 3.9 s and 1.9 s for the cold load at 4x and 2x, 1.9 s and
  1.1 s from the home page. So the miss is the page's, not the laptop's load.
- Still to do: the same on a real mid-range phone before launch.

## 9. Decisions

**Architect (2026-12-10, DEC-026):**
1. The browser calls the search. Approved; a departure from 02 §4.2 and ARC-07.1.
2. `cursor` and scroll are kept in the tab, not the URL, and the URL uses the API's names. Approved; a departure from
   01 §3.7, SCR-WC-02 and 03 SRCH-06.1.
3. The approximate area comes from the browser, as a point. Approved; no address lookup inside search.
4. The second slice with `queryPlace` is approved in principle and belongs in R0 (SRCH-03.1 requires a removable
   place).

**Approved by the owner on 2026-12-11** (DEC-026 items 5-12; they were built as recommended, except item 7; item 12
is section 4a's "Did you mean" bullet):
5. In stock only and Verified only stay off the page until they are measured under load (DEC-024 item 6).
   Recommended: yes.
6. What crawlers see on `/search`: the frame only, `noindex,follow`, as 02 §4.2 says. Recommended: yes. Category
   landing pages are SCR-WC-03, another story.
7. A link to results carries the searcher's point to 3 decimals (about 100 m), a saved Home included, as 02 §4.2's URL
   and ST-024's form already do. Sharing a link shares that. Security-privacy looks at it in the story's review, and
   the owner accepts it or asks for a change. **Decided: the point of a saved place or of a GPS fix is to stay out
   of the URL and go with the history entry (DEC-026 item 7); sections 3 and 4 change when that is built.**
8. The Result type filter: which labels, or none? Recommended: none for now; the groups show the kinds.
9. The price range: 01 §3.5 and the API apply it to fixed and "starting from" prices; 02 SRCH-08.1 says fixed only,
   labelled "Fixed prices between…". Recommended: follow the API, with the label "Price between … and …, fixed or
   starting from".

Also for the story's security review: the anonymous zero-result count keeps the nearest locality of a search sent
with a point; confirm that this may include a point that came from an approximate area.

Dependencies: the web's lint tools need `cross-spawn` 7.1.1 and `minimatch` 11.0.10 or later (security review ST-034,
S-5); raised in this story. ST-036 (Android) follows sections 4, 5 and 6 for the approximate area, a query's place
with no origin, sign-in at 200 results and repeated cards.
