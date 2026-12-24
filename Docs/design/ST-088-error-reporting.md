# ST-088 Crash and error reporting

Status: **APPROVED by the owner, 2026-12-23 (DEC-080)**, who asked for more detail (§3). Revised once after the architect review (A-1 to A-10) and the security, privacy and UX
review (S-1 to S-6): both APPROVE WITH CHANGES.

Scope: CS-17, ARC-09.1, NFR-09; the pilot needs it (R0 launch list, item 8). The pilot is web only (DEC-071), so the web
comes first and Android before its own launch.

## 1. What exists, and what is missing

- **The API and worker are covered** (ST-082): logs, traces and metrics go to Grafana Cloud through a redactor, with alerts.
- **The web tells nobody.** A page that fails in a browser writes at most to that browser's console.
- **A failed page has no screen of its own.** Only the offer page has an `error.tsx`; elsewhere a render error leaves
  Next.js's bare text, with no way on.
- **The web's own server** writes to its console only, handled faults included (`guestRead`, `getTaxonomy`).
- **Android** gathers handled errors in `reportError` and writes them to the phone's log.

## 2. Which service

| | Our own API into Grafana | Grafana Faro | Sentry | Firebase Crashlytics |
|---|---|---|---|---|
| Web errors | Yes | Yes | Yes | Not on its main list of platforms |
| Android native crashes | No | Not checked | Yes | Yes |
| New company with personal data | None | None: Grafana is chosen already | Yes | Yes |
| What leaves the browser | Only §3's fields | More by default, past our redactor | More by default | — |
| Grouping, reading minified code | By hand | Built in | Built in | Built in |
| Cost | Within the free allowance at pilot size | A free allowance of sessions | Free for one user, about 5,000 errors a month; then from about $26 a month | Not confirmed |

**Recommendation: our own API for the web now; choose Android's service before the Android launch.** No company joins the
Privacy Notice a week before the pilot, and nothing leaves the browser that we didn't choose. **What we give up:** the
error's own words, automatic grouping, and replays; and the counts can be forged, as anyone can call the endpoint. Faro is the
next step if grouping by hand becomes work. Vendor facts are from searches on 2026-12-23; check them again before paying. An
ADR records this with slice a (A-7).

## 3. What is reported

`POST /v1/events/client-error`, open to guests. Every field is from a list or a strict shape; anything else is refused, and
the refusal logs the reason only, never the value (S-3).

| Field | Rule |
|---|---|
| `kind` | `render`, `script`, `promise`, `unreadable-answer` |
| `name` | A listed error type (`TypeError`, …), else `other` |
| `reactCode` | 1 to 4 digits, from React's exact prefix: a minified React error means nothing without it (A-5) |
| `problem`, `symbol` | The kind of failure, from a list the browser matches the message against (`read-of-undefined`, `not-a-function`, `not-defined`, `load-failed`, `chunk-failed`, `too-deep`), and the name in our code it is about, as an identifier: "read-of-undefined, `offers`" |
| `code` | From a list: which of our answers couldn't be read, as that has no error object (A-4); an unknown one is `other` |
| `steps` | Up to 10 before it, oldest first: a page (its template) or a call to our API (its template and status), and how many seconds before |
| `correlationId` | Of the last call that failed: the API's own log holds the rest |
| `screen`, `locale`, `isOnline`, `isSignedIn` | `small`, `medium` or `large`; `en` or `kn`; yes or no |
| `route` | A known page template, else `unknown`; never an address or query. A test finds every `page.tsx` in the list (A-9) |
| `release` | The git commit the web was built from, 40 characters, or `local` |
| `frames` | Up to 10 of `/_next/static/…` script, line, column: the build's own file names, with the folders of a page we know |
| `digest` | Next.js's, when the server failed. The server reports those itself, so the browser sends none that has one |

- **Never the message.** It can hold what someone typed, a phone or an address, and no pattern finds those. `problem` and
  `symbol` keep what is useful in the engines' own messages; any other message is `other`.
- **The person:** no user id, session or device id. The API sees the IP and user agent as for any call; it uses them for the
  limit and for the browser's and system's family and version, and stores neither.

## 4. How it works

- **Browser:** one `reportClientError`, called by the error screens, `window.onerror`, `unhandledrejection` and the reads that
  warn today. `fetch` with `keepalive` and `credentials: "omit"` (a beacon always sends cookies, A-8). It never throws or
  reports itself, sends the same error once a page view and 5 at most. An error before it loads stays unseen.
- **Screens:** an `error.tsx` for the customer site and one for the consoles, and `app/global-error.tsx` for a failing layout,
  with its own `<html lang>`. Heading focused, page title, English and Kannada, Try again (a fresh read, not only `reset()`)
  and Home. The consoles' says that unsaved changes may be lost. The offer page keeps its own.
- **The web's server** sends the same shape straight to Grafana's OTLP address, not through our API, which may be what is down
  (A-3): from `onRequestError` and from the handled faults, one a minute for each. Without an address it writes one JSON line
  to its console. Traces from the web's server (NFR-09) are a story of their own.
- **API:** `client_errors_total` by `kind` and `surface` (customer, provider, admin), at 0 from the start, and one log line with
  the rest (A-1). No table.
- **Limits (S-2):** 8 KB, checked before the body is parsed; a small allowance of its own for each IP prefix, **outside the
  visitor's search allowance**, so an error never causes a 429; log lines capped an hour for each distinct error, with room
  kept for new ones, so a flood can't hide a real one. Each replica counts its own.
- **Alert:** 3 in 30 minutes, not urgent (P2 by day), with a dashboard panel by surface and kind; the release is in the log line. Tuned in the pilot. Real alerts need
  staging (ST-084) and ST-082's last slice; until then the rule runs in the local stack.
- **Minified places:** source maps come from the deployed build, kept in private storage and never served (ST-084). Not as CI
  artifacts: **the repository is public**, so its artifacts can be downloaded (S-1).

**Slice b as built (2026-12-24), where it says more than the above:**

- `web/src/lib/faults/`: `report.ts` sends, `describe.ts` reads the error, `steps.ts` remembers pages and calls (`apiFetch`
  replaces `fetch` in the readers), `unreadable.ts` hears of answers in an unknown shape, `server.ts` is the web server's half.
- **Languages:** the admin console's screen is in English, as its frame is; a provider page's is in the language chosen for
  those pages; the last screen (`global-error.tsx`) takes its language and its way home from the address.
- **The web server's lines wait in memory and a timer sends them every 2 seconds:** a request made while a page is drawn
  turns a static page into a dynamic one, and Next.js then stops redrawing it. A stop loses 2 seconds of them, not the console's.
- **Not reported:** a call the page gave up, anything while offline, a script error with no place of ours in it, and in the
  browser an error the server has already reported (it has a `digest`).
- **The server's faults are log lines, not counts:** `client_errors_total` and its alert are about browsers. A line starts
  with "Web server fault".
- **Settings, set with ST-084:** `NEXT_PUBLIC_RELEASE` (the full commit, at build; else `local`), and
  `OTEL_EXPORTER_OTLP_ENDPOINT` and `OTEL_EXPORTER_OTLP_HEADERS` when the web server runs.

## 5. Privacy

- Whether guests may be reported without consent, and the words for the Privacy Notice, go to the lawyer (C5): nothing in the
  notice mentions diagnostics today.
- **What is left (code review S-3, S-4):** `symbol` could hold a typed word if our code looked something up by it, so slice b leaves
  out computed names; and a failed call's correlation id leads to our own line about that call, which holds a signed-in
  user's id hashed. The lawyer is told both.
- The privacy canary watches these log lines too.

## 6. Slices

- **a, API:** the endpoint, counter, limits, alert, ADR. **b, web:** the reporter, the three screens, the server's half. Both
  before the pilot.
- **With ST-084:** source maps. **c, before Android's launch:** the service, native crashes, `reportError` behind the same
  redaction.

## 7. Tests

A message, address, phone, query, foreign script or control character never leaves the browser, and is refused by the server; a
report never spends the search allowance; a flood of one error leaves room for another; labels pass `MetricTags`; the alert fires
and stays quiet; the preflight; the API down; an error that isn't an `Error`; Safari's and Firefox's stacks; no report twice or
about the reporter; each screen with axe, keyboard and its Try again, in both root layouts of a production build.

## 8. The owner's answers

Both agreed, with more detail in the reports (DEC-080).

| # | Question | Recommendation |
|---|---|---|
| Q1 | Our own API into Grafana for the web's errors, giving up messages, automatic grouping and replays, instead of Faro or Sentry? | **Yes, for the pilot** |
| Q2 | Choose Android's service before its launch, not now? Until then its native crashes stay unseen | **Yes**: the pilot is web only |
