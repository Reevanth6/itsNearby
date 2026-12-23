# ST-088 Crash and error reporting

Status: **DRAFT for review, 2026-12-23.** No code before the reviews and the owner's answers in §7.

Scope: CS-17, ARC-09.1, NFR-09; the pilot needs it (R0 launch list, item 8). The pilot is web only (DEC-071), so the web
comes first and Android before its own launch.

## 1. What exists, and what is missing

- **The API and worker are covered** (ST-082): logs, traces and metrics go to Grafana Cloud through a redactor, with alerts.
- **The web tells nobody.** A page that fails in a browser writes at most to that browser's console. Nobody learns that Call or
  sign-in is broken on some phone unless a person complains.
- **A failed page has no screen of its own.** Only the offer page has an `error.tsx`; anywhere else a render error leaves
  Next.js's bare "Application error" text, with no way on.
- **The web's own server** (rendering) logs to its console only.
- **Android** gathers handled errors in `reportError` and writes them to the phone's log.

## 2. Which service

| | Our own API into Grafana | Sentry | Firebase Crashlytics |
|---|---|---|---|
| Web errors | Yes | Yes | Its main page lists Apple, Android, Flutter and Unity, not web |
| Android native crashes | No | Yes | Yes |
| Personal data to a new company | None | Yes: IP address and device, unless configured off | Yes: device and installation |
| Our redaction and alerts | Used as they are | Set up again there | Set up again there |
| Grouping, and reading minified code | We do it, more simply | Built in | Built in |
| Cost | Within Grafana's free allowance at the pilot's size | Free for one user and about 5,000 errors a month; then from about $26 a month | Not confirmed |

**Recommendation: our own API for the web now; choose Android's service before the Android launch.** It adds no company to the
Privacy Notice or the lawyer's work (C1, C5) a week before the pilot, and reuses alerts that work. What we give up is Sentry's
grouping and replay, which matter more at a larger size. Vendor figures come from search results of 2026-12-23, not checked
on their own pages; check them again when choosing for Android.

## 3. What is reported (the web)

`POST /v1/events/client-error`, open to guests, `{ kind, name, route, release, frames[], digest? }`:

- **Never the error's message.** It can hold what someone typed, a phone or an address, and no pattern finds those. The error's
  type, the place in our code and the page's template are enough to find it.
- `route` is the template (`/[locale]/b/[branchPath]`), never the address or its query. `frames` are up to 10 places in our own
  scripts (`file:line:column`); others (extensions) are dropped, and an error with none of ours isn't sent.
- No user id, session, IP, device id or full user agent: only the browser's family and major version, worked out by the server.
- The server checks every field against a pattern and refuses anything else, so the endpoint can't be used to write text into
  our logs.

## 4. How

- **Web:** one `reportClientError`, called by the error screens, `window.onerror`, `unhandledrejection` and the few places that
  now `console.warn` an answer they can't read. It never throws, sends with `sendBeacon` or `fetch(keepalive)`, sends one
  error once per page view and at most 5 in all, and nothing while offline.
- **Error screens:** one shared screen for the customer site and one for the consoles ("Something went wrong", Try again, Home),
  and a last one for a failure in the layout itself, in plain HTML.
- **The web's server:** `onRequestError` in `instrumentation.ts` reports the same shape.
- **API:** a counter `client_errors_total` by kind, route and release (values from known lists, so nobody can grow it without
  end), and one log line. No table.
- **Limits:** 10 a minute for each IP, a body of 4 KB, and a total cap an hour after which only the counter moves.
- **Alert:** more than 20 in 10 minutes, or a new release with more than twice the last one's rate. Runbook entry in
  `alerts.md`.
- **Reading a minified place:** the build keeps its source maps as a private CI artifact, never on the site; a script turns a
  frame into a file and line.

## 5. Privacy and abuse

- Guests are reported without consent, as it holds nothing about them: what is broken, not who saw it. The Privacy Notice
  already has to name diagnostics; the lawyer's list says exactly what is sent (C5).
- A flood is stopped by the limits, and can at worst set off a false alert.
- The privacy canary (ST-082) also watches these log lines.

## 6. Slices and tests

- **a:** the endpoint, its counter, limits and alert. **b:** the web's reporter and screens. **c, before Android:** choose the
  service, an ADR, `reportError` and native crashes behind the same redaction.
- **Tests:** a message, address, phone, query or foreign script never leaves the browser and is refused by the server; the caps;
  a reporter that fails changes nothing for the person; each error screen with axe and keyboard, and its Try again; a thrown
  error in a real page reaches the stub API (e2e).

## 7. Questions for the owner

| # | Question | Recommendation |
|---|---|---|
| Q1 | Our own API into Grafana for the web's errors, instead of a new service? | **Yes** |
| Q2 | May Android's service be chosen before the Android launch, not now? | **Yes**: the pilot is web only |
