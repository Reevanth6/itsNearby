# ST-036 design note: the Android results screen (SCR-MC-05)

Status: reviewed by the architect on 2026-12-12 (APPROVE WITH CHANGES; the changes are in this text, section 10).
Written before any code (developer skill: design first).
Requirements: 01 §3.3-3.7 (SRCH-01, -03, -05, -06, -08, SRCH-X3, -X4, LOC-01.7, LOC-01.9, LOC-03), 02 SCR-MC-05,
UX-ST-01, -03, -07, 03 §4.7 (API-20.1), OD-13, DEC-009, DEC-016, DEC-019, DEC-025 item 2, DEC-026.
Mirrors the web page: [ST-035-web-results.md](ST-035-web-results.md). Where this note says "as the web", the web's
rule and its reason hold here unchanged; only what differs on the phone is written out.

## 1. What is built, in three slices, and what waits

**Slice 1 (first PR): the list.**
- Results open from a search (`searchFor`: the search screen's submit, a suggestion, a recent search) and from a
  category (`openCategory`: results filtered to `categoryId`, no text). The "results coming soon" snackbar goes.
- Header: the query (or the category's name), the location chip, the radius chip (Auto, 5, 10, 20, 50 km).
- Groups as the web: "Confirmed by providers", then providers, then "Businesses that may sell this" with an info icon.
  "No provider has confirmed this item nearby" heads the list when only potential sellers are found.
- Cards with what the API sends today (as the web, section 1): title, categories, distance or "Serves your area",
  price by type, stock and its freshness, verified badge, rating, the "not managed" notice, a potential seller's
  disclaimer. Cards are not tappable yet: no profile, Call or Directions until ST-040 and ST-051 (DEC-019).
- Notices: radius expanded (LOC-03.1), outside Bengaluru, a place taken from the query, "Did you mean" (shown only).
- Paging: 20 a page, the next page asked for when the fifth card from the end is built, "Show more results" button.
- States: loading (6 skeletons), slow, empty, exact-empty with potential, error with correlation id, busy (503),
  too many requests (429), sign in for more (guest at 200), the signed-in cap of 1,000, widen radius at the end.
- English and Kannada. Each card one semantic node (`a11y.result_card.*`), group headers as headings, 48 dp targets.

**Slice 2: filters and the query's place.** A filter sheet: price type, price range, rating, Verified only, sort.
Each active filter as a chip that removes it. A place taken from the query can be removed, and a place or category
that "Did you mean" offers can be taken (`queryPlace`, DEC-026 item 4, as the web's section 4c).

**Slice 3: what survives.** Offline: the last results of that exact search with a stale banner (OD-13). Coming back
after Android ended the app while it was in the background, within 30 minutes (SRCH-06.1).

**Waits, with the reason** (as the web):
- Open now, Live status: the API refuses them until ST-040. In stock only: off for R0 (DEC-026 item 5, owner
  2026-12-12). Result type: none (DEC-026 item 8).
- The deep link `/s` (SCR-MC-05's third entry): the app has no deep links yet; with ST-086's link work.
- Analytics events (`search_results_shown`, `result_impression`, ...): no pipeline yet.

## 2. Who calls the search, and the origin it sends

The app calls `GET /v1/search` itself, with the user's access token when signed in (`dioProvider`, the session's
token as the other calls), so a signed-in search goes into the user's history (ENG-02) and may pass 200 results.

The origin follows `activeOrigin` (LOC-01.9), with one change to `originPoint`:

| Origin | Sent |
|---|---|
| A query that names a place (the API finds it) | whatever below; the API applies the query's place (SRCH-03.1) |
| `ChosenOrigin` (chosen this session or remembered) | its point, 3 decimals |
| `ApproximateOrigin` (LOC-01.7, nothing chosen) | **the area's centroid, as a point** (as the web, DEC-026 item 3) |
| `NoOrigin` | nothing; see below |

`originPoint` today returns null for an approximate area, with a comment that "the search resolves the IP again".
The API doesn't: `SearchRequestReader` takes `lat`/`lon` or `localityId`, and a search without either is answered
only when the query names a place. So the phone sends the centroid as a point, rounded, as the web does. It is sent
as a point and not as `localityId`, so that nothing names the IP's area in a search history (LOC-01.7). The comment
and the function change with a test.

**No origin (DEC-016):** `searchFor` and `openCategory` look at the origin before the results open. With nothing
chosen, remembered or approximate, they open the location picker first; choosing an area opens the results, and
leaving the picker without a choice stays where the user was, so nothing is searched from nowhere. The results route
therefore always has an origin, with one exception: a search whose text may name a place is sent without one, and if
the API refuses it (400 `validation_failed`), the results screen opens the picker then.

**The token.** The session offers only calls that need a signed-in user. The search gets its own: a
`SignedInSession` sends `accessToken()`, a guest sends none. If the token can't be had while the session is still
signed in, the search shows the error state; it is never sent as a guest's (as the web).

A stale remembered fix (LOC-01.8, over 24 h) is still used, with the chip's "may be old" as today. A change of area
while the results show (the chip opens the picker) starts the search again from the top for the new area.

## 3. What a search is, on the phone

A `ResultsQuery` value (immutable, equality by value): text, `categoryId`, `radiusKm` (null for Auto), filters, sort,
`queryPlace`, and the origin point sent. The search key adds the language and who asks ("guest" or the user's id),
as the web's, because names come in the answer's language and another user must never see the previous one's list.

- The results screen owns one `ResultsController` (a Riverpod `Notifier`, `autoDispose`, family by search key). The
  controller holds the loaded cards, `nextCursor`, notices, the state, and the request in flight.
- **Requests run only in the controller's methods, never in `build`.** The app's `ProviderScope` retries a provider
  whose `build` fails with a 5xx (`appRetryPolicy`), which would send a refused search again twice (S-4). A test
  checks a 503 is asked exactly once. `appRetryPolicy` also stops retrying 503: it now means "refused, wait
  `Retry-After`" everywhere (DEC-025 item 2).
- Every control (radius, filters, sort, area) makes a new `ResultsQuery`: a new key, so a new controller and a list
  from the top. The previous controller is disposed and its request cancelled (`CancelToken`).
- No URL: the route carries the `ResultsQuery`. Back from a profile (later) or the filter sheet shows the same route,
  which kept its state and scroll (SRCH-06.1, within the process).

## 4. Paging and the states

As the web's section 6, with these phone specifics:
- The next page is asked for when the list builds the card fifth from the end (`ListView.builder`'s item builder
  notes it and asks after the frame, `addPostFrameCallback`, as a provider can't change while a widget builds;
  once per cursor), and by the "Show more results" button at the end, which is always there for
  TalkBack and switch users. Skeleton cards while it loads.
- **Two "load more" at once:** one next-page request per controller; another is ignored while it runs. A page is
  appended only if the cursor it was asked with is still the controller's `nextCursor`.
- **A card shown twice** (a document moved across the cursor): dropped by `offerId`, or by `branchId` and kind.
- After a next page fails, only the button asks again, not before `Retry-After`.
- 503 (DEC-025 item 2): "Search is busy. Try again in a moment", Try again enabled after `Retry-After` plus a
  random 0-2 s. Never "no results", never retried on its own (security review ST-034, S-4).
- 429: "Too many searches. Try again in {mm:ss}", a countdown (a `Timer` the controller cancels in `onDispose`).
- 8 s without an answer: "Still loading… slow connection" with Retry; the request ends after 15 s.
- 400 `invalid_cursor` (a cursor over 30 minutes old, as after a long time in the background): the list starts
  again once from the first page; a second in a row shows the error state.
- 401 `sign_in_required` at a guest's 200: "Sign in to see more results" opens sign-in (`ensureSignedIn`). The screen
  reads the guest controller's cards and `nextCursor` before the key changes and hands them to the signed-in
  controller as its starting state (the guest one is `autoDispose` and may be gone after); the next page is asked
  and the list continues. A
  signed-in next page answered 401 is retried once after a token refresh (the session's existing refresh), then
  sign-in is offered.
- Any other failure: the error state with Try again and the correlation id under "Details" (UX-ST-03). A failed
  next page keeps the cards and shows the error under them.
- No connection (a Dio connection error): slice 1 shows the offline empty state; slice 3 shows the kept results. A
  timeout is not "offline": it shows the slow or error state.
- A cancelled request (a newer search, the screen closed) is never shown as an error.
- Empty: "No matches within {km} km", with "Did you mean", widen the radius, change area (and, in slice 2, remove a
  filter).

## 5. The answer is checked (as the web's section 7)

A Dart `SearchPage.tryParse`, field by field, as `search-answer.ts`: a wrong envelope is the error state; one odd card
is skipped and reported (`reportError`, no personal data); if every card was skipped, the error state, never "no
results". SRCH-05.1 holds on the phone whatever the API sends: a potential seller's price, stock and model are not
shown. LOC-05.1: a service-area-only provider's distance is dropped. An unknown notice is skipped.

## 6. Sign-out, another user, the language

The key includes who asks and the language. The controller for a key that is no longer the session's is disposed:
a sign-out while the results show starts the search again as a guest, and no card of the previous user's is shown
(a test signs out during a request and checks the answer is dropped). A token refresh keeps the user's id, so
nothing restarts. The kept results of slice 3 are deleted on sign-out.

## 7. Slice 3: offline last results, and coming back after Android ended the app

**Offline (OD-13, SCR-MC-05 "last results cache for that exact query").**
- Kept: the first page (at most 20 cards, as checked) of the last **5** searches, with the notices, the radius and
  when it was answered. Keyed by the language, the query's canonical text (text, category, radius, filters, sort,
  `queryPlace`), the origin point and "guest" or "user". No user id is kept.
- Where: `flutter_secure_storage`, versioned JSON under `itsnearby.lastResults`, as recent searches and the location.
  No new package. About 20 KB a search; 5 searches stay under 100 KB.
- Shown when a search fails with a connection error (not a timeout) and that exact key is kept: the cards with a banner "You're
  offline. Showing results from {time}", no paging, Try again. Otherwise the offline empty state.
- Dropped: after **24 hours** (provisional), when a sixth is kept, on sign-out or a change of user, or when the data
  doesn't fit this version.
- Privacy: the same as recent searches, which already keep what a guest typed on the phone. The origin point is
  rounded to 3 decimals. The security review looks at it.

**Coming back after Android ended the app (SRCH-06.1, up to 30 min).** While the process lives, the route and its
state stay. When Android ends a backgrounded app, Flutter's state restoration brings the route back:
- `MaterialApp.restorationScopeId`, and the results route pushed with `Navigator.restorablePush`, whose arguments are
  the `ResultsQuery` as JSON, the category's name with it (no cards, no cursor).
- Flutter restores such a route only if every route below it is restored too. The routes that lead to results (the
  search screen, the category lists, all categories, the picker's way in) are pushed with `restorablePush` as well;
  their own state beyond that is not part of this story. A test restarts and restores from each entry.
- The screen restores the number of cards loaded, the scroll offset and when it was left (`RestorableInt`,
  `RestorableDouble`, the time as milliseconds since the epoch).
- Restored within 30 minutes, it searches again and loads as many cards as it had, at most 100 (`limit=50`, two
  requests one after the other), then scrolls to the offset. After 30 minutes it starts from the top. If the second
  request fails, the list stays where it got to.
- The screens before it (home, search) are restored only as far as they are today; the search screen's text is not
  part of this story.

## 8. Resources and concurrency (CS-40..48)

- Per controller: one `CancelToken` for the request in flight, cancelled when the key changes and in `onDispose`; one
  slow-connection `Timer` and one countdown `Timer`, cancelled on every path.
- The `ScrollController` of the list is disposed with the screen's state.
- The kept-results store is written by one notifier, one write at a time (a chained `Future`, as the location store),
  so two searches ending together can't overwrite each other's entry.
- Only one process: no cross-process exclusivity needed. Memory: at most one controller per screen shown, and a list
  of at most 1,000 cards (the signed-in cap), built lazily.

## 9. How it is tested

- Unit tests: `SearchPage.tryParse` (each odd field), the query and key, the outcome mapping (503, 429, 401, 400s,
  network, timeout), the store (version, expiry, the sixth entry, sign-out, a clock "from the future").
- Widget tests with a fake Dio adapter, as the other screens: each state, each card kind in English and Kannada,
  SRCH-01.1's order, SRCH-05.1 (no price, stock or model on a potential seller), LOC-05.1, the group headings'
  semantics, one semantic node per card, paging with the fifth-from-end trigger and the button, the two races (a
  newer search, two "load more"), sign-in at 200 continuing the list, sign-out during a request, no origin → picker.
- Restoration: `tester.restartAndRestore()` within and after 30 minutes.
- Coverage: 100 % lines and branches on the new code (`flutter test --coverage --branch-coverage`, as CI). Each new
  test is seen to fail with its guard taken out.
- A run on the Android emulator, from the home page to the second page, recorded in the PR.

## 10. Review (architect, 2026-12-12): APPROVE WITH CHANGES

Questions put: (1) the approximate area's centroid sent as a point; (2) no URL, the route carries the query, and
restoration through `restorablePush`; (3) the offline store in `flutter_secure_storage`, 5 searches, first page,
24 hours, no new package; (4) three PRs. Approved: 1 (`originPoint` has no caller outside its tests, and the API
records `localityId`, never a point, in a history), 3 and 4. 2 approved with the change below.

Changes, all made in this text:
- [MAJOR] Restoration: a restorable route comes back only over restored routes; the entries are now pushed
  restorably, and the time left is kept (section 7).
- [MAJOR] Riverpod's app-wide retry would repeat a 503: requests only in controller methods, and `appRetryPolicy`
  no longer retries 503 (section 3).
- [MINOR] A search call where the token is optional, never sent as a guest's when the token is lost (section 2).
- [MINOR] Sign-in at 200 hands the guest state over explicitly (section 4).
- [MINOR] The next page is asked after the frame, not during the build (section 4).
- [MINOR] Offline means a connection error, not a timeout (sections 4 and 7).
- [MINOR] The origin is checked before the results open (section 2).
- [NIT] A cancel is never an error (section 4).

Traced: per controller one `CancelToken`, two `Timer`s and a `ScrollController`; one chained write queue for the
offline store; the session's exclusive lock only through `accessToken()` and `refresh()`. All released on every
path named; one process, so nothing is exclusive across processes.

Next: security-privacy on the offline store (search text and a rounded point kept on the phone) before slice 3;
ux-localization on the Kannada copy of each slice.

## 11. Slice 2 in detail: filters, sort and the query's place (designed 2026-12-12, before its code)

Section 1's second slice, built as the web's (ST-035 design sections 4c and 4e; `SearchControls.tsx`,
`SearchNotices.tsx`). Sections 2 to 6 hold for everything not said here.

**What a search is.** `ResultsQuery` gains three values, all part of its equality, so each choice is its own list
from the top (section 3):
- `filters` (`SearchFilters`): the price types (in the API's order; none means any), a price range in whole rupees
  (0 to 1 crore, the lower first), a minimum rating (3 or 4 stars, or none) and Verified only. In stock only, Open
  now, Live status and Result type are not offered (DEC-026 items 5 and 8; the API refuses Open now and Live status
  until ST-040).
- `sort`: Relevance (the default, not sent), Distance or Price, low to high.
- `queryPlace`: `OFF` or a locality id "Did you mean" offered, sent only with words (the API ignores it for a
  category browse). It belongs to the words, so new words start without it.

The parameters are sent under their API-20.1 names, as the web sends them: `priceType` comma-separated,
`minPrice`, `maxPrice`, `minRating`, `verifiedOnly=true`, `sort`, `queryPlace`. Nothing personal is added: a
locality id taken from the typed text, or `OFF`.

**The screen.** (Since ST-097's slice A2, DEC-125: the distances are in the sheet; the row holds "Filters" and four quick choices, and the
chips under it are only the filters that have none. "Open now" and "Clear all" are in the sheet too.)
- Under the radius chips, a row: a "Filters" button, then one chip for each active filter and for a sort other
  than Relevance, each with one tap to remove it (01 §3.5; read as "Remove filter: …"). The row scrolls sideways
  as the radius chips do.
- "Filters" opens a bottom sheet: sort, price type (chips), price from and to (number fields), rating (Any, 3 and
  4 stars and up), Verified businesses only (a switch), and "Apply filters". The sheet edits a draft; only Apply
  makes a new search, and closing it without Apply changes nothing. A price that isn't whole rupees up to 1 crore,
  or a lower price above the higher, keeps the sheet open with "Enter whole rupees up to 1 crore, the lower price
  first." and nothing is searched.
- **"Near {place}, from your search"** gains "Use my location instead": the same words with `queryPlace=OFF`,
  from the origin on screen. With no origin, the API's 400 opens "Choose your area" as for any search without
  one (section 2).
- **"Did you mean"** can be tapped (SRCH-03.2). A place runs the same words with `queryPlace=<id>` from the same
  origin. A category opens that category's results from the same origin and radius, with no words and no filters,
  as the web does (DEC-026 item 12): the title is the category's name, as when it is opened from the categories.
- The language and another user keep the query with its filters, as the key already holds them. A recent search
  keeps only the typed text, so running it again applies the place, as typing it would (as the web).

**Not offered as a chip:** the category of a category's results. Its results have no words, so taking the category
away would leave nothing to search; the title names it.

**Tests.** Unit: the parameters for each filter, sort and `queryPlace` (and none of them by default, and
`queryPlace` left out without words); `SearchFilters` equality and its price check. Widget: the sheet applies, keeps
a draft until Apply, refuses a bad price; each chip removes its filter; "Use my location instead" and each kind of
"Did you mean" search what they say; each change is a new list from the top. Each guard is seen failing when
broken. EN and KN strings from the web's (the Kannada waits for ux-localization).

**Reviews.** The architect reviews the code in the commit hook. security-privacy: nothing personal is added
(section above). ux-localization with slice 1's strings.

## 12. Slice 3a in detail: the last results kept for offline (designed 2026-12-12, before its code)

Slice 3 comes as two PRs: 3a the offline results (this section), 3b coming back after Android ended the app.

**What is kept** (`mobile/lib/core/search/last_results.dart`, OD-13, SCR-MC-05):
- A first page that has at least one card: the answer as the API sent it, with its `nextCursor` taken out, and when
  it came. It is read again with `searchPageOf` when shown, so SRCH-05.1, LOC-05.1 and every card check apply to it
  as to a fresh answer; an answer that no longer reads is not shown. No conversion code to keep in step with the
  cards, and "data that doesn't fit this version" is the version number or a failed read.
- The key: the search's own parameters (`searchParametersOf` without `limit`: the words, category, radius, filters,
  sort, `queryPlace`, language and the origin already rounded to 3 decimals), sorted, with `who` set to `guest` or
  `user`. Nothing else about the user. Two origins that round alike are the same search to the API, so they share
  an entry.
- `{"version": 1, "items": [{"key": …, "keptAt": …, "answer": {…}}]}`, newest first, at most **5**; the same key
  again replaces its entry and moves it first.

**When it is shown.** A first page that fails with a connection error (`SearchOffline`) looks up its key. Found and
kept less than **24 hours** ago (and not "in the future", a clock moved back): the cards with their notices and a
banner at the top, "You're offline. Showing results from 3:05 PM." (or "from yesterday, 3:05 PM.") with Try again,
a live region. A new state, `offlineKept`: no paging, no end-of-list line (it would say "that is everything",
which offline it can't know). Try again asks the first page again from an empty list. Not found: the offline state
as today.

**Dropped.**
- After 24 hours: never shown; the first read drops it and writes the store back (S-5), so the first search,
  look-up or sign-out after that removes it.
- A sixth search pushes out the oldest.
- The `user` entries when the session is forgotten (sign-out, a dead refresh token, a start with no stored
  session: `SessionNotifier._forgetLocked`) and when another user signs in over a session
  (`_adoptLocked` with another id, which waits for the removal before it stores the new token: S-4). A signed-in
  user's page is kept only while their session is still the app's, so an answer that comes after the sign-out,
  before the list is closed, isn't written after the removal (architect review of the code). Queued on the
  store's one chain before anything after it, so a search answered
  just before a sign-out can't be written after the removal, and a new user's look-up runs after it. A start
  without a stored session runs it again, so an app ended in the middle of a sign-out still loses them.
- A store that can't be read (the Keystore key was reset) starts afresh and is reported, as recent searches; one
  that can't be decoded is reported with a fixed text, never the decoder's exception, which quotes the stored words
  (S-3).

**One writer** (CS-45): `LastResults`, an app-wide object, runs every operation (keep, look up, forget) one after
another on a chained `Future`; it reads the store once and then holds the entries in memory (at most 5 answers,
about 100 KB). The store and the clock are read when it is made, so nothing queued touches `ref` after it is gone.
A failure is reported and the chain goes on. Not a Riverpod notifier: nothing watches it, and the session calls it
without waiting (a guest's start must not wait for a Keystore read).

**Privacy.** As recent searches, which already keep a guest's words on the phone: the words, the filters, the
area's point to 3 decimals and public cards; in the Keystore-encrypted store. Android's backup may copy the
encrypted file, but its key stays in this phone's Keystore, so a restore elsewhere can't read it (the store then
starts afresh), as for the session token. A signed-in user's are kept like a guest's and go when the session does. Reviewed by security-privacy before the code: APPROVE WITH CHANGES, S-3 to S-7 in
`Docs/security/reviews/ST-036.md`, built in here.

**Tests.** The store: the version, a wrong shape, the order and the sixth entry, the same key replacing, 24 hours
either side, a time in the future, the forget and its order against a keep queued before it, an unreadable store
and a failing write, the key's parts. The controller: an offline first page with and without an entry, a kept
answer that no longer reads, Try again from the kept list, an offline next page (the cards stay, no look-up), a
guest's entry not shown to a user and the other way round, keeping only first pages with cards. The screen: the
banner today and yesterday in English and Kannada, its live region, no paging and no end line. The session: forget
on sign-out, on a dead token and on another user's sign-in; not on a refresh of the same user.

## 13. Slice 3b in detail: coming back after Android ended the app (designed 2026-12-12, before its code)

SRCH-06.1 on Android: Back to the results, or the app brought back, restores the list and its place for up to 30
minutes, also when Android ended the backgrounded app to free memory. While the process lives nothing is new: the
route and its controller stay. This slice covers the process ending.

**Which routes are restored.** `MaterialApp.restorationScopeId`. Flutter restores a restorable route only when every
route under it is restored too, so each way to the results is pushed with `Navigator.restorablePush` and a static
route builder that takes plain arguments:
- the search screen (no arguments); all categories (none); a category list (`{name, scope, parentId, isSearch}`;
  arguments that don't read open the root categories); the results (the query as JSON, below; arguments that don't
  read open an empty search), from `openResults`, and all categories from the empty results.
- The engine looks a route builder up through its class, so the class and its static `route` both carry
  `@pragma('vm:entry-point')` (without it a release build can't restore the route).
- Not restored, and nothing is ever pushed above them: the area picker (from the chip, from `openResults` before a
  category's results, from the results), sign-in, the filter sheet. Ended while one is open, the app comes back to
  the screen under it. `openResults` still awaits the picker with a plain `push`: its answer decides whether the
  results open.
- The home is the app's `home`; customer or provider mode is not part of this story.

**What the results screen keeps** (`RestorationMixin`, nothing personal beyond the query):
- the search as it is now (`ResultsQuery` as JSON: words, category id and name, radius, filters, sort, the query's
  place, the origin to 3 decimals), changed by a radius, a filter, an offer or an area chosen on the screen;
- how many cards were loaded, the scroll offset where the last scroll ended, and when the list was last used: the
  time of its last page or scroll, and the moment the app leaves the front, in milliseconds since the epoch. That
  moment is taken at `AppLifecycleState.inactive` with a frame asked for: saved state is sent to the engine after a
  frame, and Flutter stops frames once the app is hidden or paused, so a time written then would not be saved.
- A query that doesn't read (another app version) falls back to the route's own; a time missing, in the future or
  more than **30 minutes** old starts the list from the top.

**Within 30 minutes** the list searches again (a cursor is not kept: it would be over 30 minutes old by then, 07
SR-5) and loads as many cards as it had, at most 100: `limit=50`, then a second `limit=50` page when it had more than
50 and there is a next page; then normal pages of 20 go on from the cursor. The scroll offset is set once the cards
are in, after the frame. A lazily built list measures only what it has built and corrects its offset when it builds
the cards it estimated, so the jump (clamped to the extent) repeats a frame apart until the place holds, at most 10
frames; with fewer cards back it stops at the end. A failed
second page leaves the 50 with the error under them, as any failed next page. The page of 50 is a first page: the
signed-in user's history records it as any first page, and the offline store keeps its first 20 cards (section 12's
size holds).

**Tests.** `tester.restartAndRestore()` from each way in (search, a cluster's category, a sub-category, a category
search, all categories from the empty results); within 30 minutes with 45 cards (one request of 50) and with 70 (two),
the offset restored; after 30 minutes and with no time, from the top with one request of 20; a radius and a filter
chosen before the restart kept; the second page failing; a query that doesn't read; the offline store given 20 cards
of the 50. `tester.restartAndRestore` keeps the ProviderContainer and its live providers, so the old list would
answer without a request; the tests use `restartFromSavedState` (test/support/test_app.dart), which empties the app
inside the same provider scope first (Riverpod disposes on the scope's frames), then restores into a new tree. The
stores stand for the phone's, so the session and location are as they were.

**Reviews.** The architect in the commit hook; security-privacy on what Android keeps in the saved state (the words,
the filters and a rounded point, in the system's saved instance state of this app) before the PR merges.
