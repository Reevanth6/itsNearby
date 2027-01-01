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
- **With ST-084:** source maps. **c, before Android's launch (§9):** the service, native crashes, `reportError` behind the same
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

## 9. Slice c: the Android app

Status: **the choice of service is APPROVED by the owner, 2026-12-31 (DEC-118)**. This section was revised once after the architect
review and the security and privacy review of 2026-12-31: both APPROVE WITH CHANGES, all taken.

### 9.1 Who hears what

| What went wrong | Who tells us | What we learn |
|---|---|---|
| An error in our Dart code, handled or not. The app stays open | The app, to our own API, as the web does | What and where in the code |
| Android closed the app: a crash in Java, Kotlin or native code, or a freeze | The app, at its next start, on Android 11 and later | That it happened, which kind, and in which build |
| The same crash or freeze | Google Play's page of crashes (Android vitals) | The stack trace, from people who share diagnostics with Google, once there are enough of them |

No new company receives anything: the app's reports go where the web's do, and Google collects its own whether we look or not.
**What we give up**, against Crashlytics: a trace for every native crash, grouping by itself, and crashes on Android 10 and
older where the person shares nothing with Google. **A build that crashes at every start** is heard of only from Play, or once a
later build runs.

### 9.2 What the app sends

The same address, `POST /v1/events/client-error`, with `platform: "android"`. No `platform` means the web's report, and any other
value is refused. The app's report is a type of its own with rules of its own (`AndroidErrorRules`): a field it doesn't have is
refused, so none reaches the log unchecked. A value in no list is refused, or becomes `unknown` or `other`.

| Field | Rule |
|---|---|
| `kind` | `framework` (Flutter caught it), `uncaught`, `handled` (`reportError`, or a provider that failed), `crash`, `native-crash`, `freeze` |
| `name` | A listed Dart type, else `other`. Found with `is`, never from the type's own text |
| `problem` | `null-check`, `wrong-type`, `no-element`, `too-many-elements`: Dart's fixed messages, matched whole or by their fixed start. Nothing taken out of a message is sent, so there is no `symbol` |
| `frames` | Up to 10 of ours: the file under `package:itsnearby/`, and the line when there is one, up to 99,999. **No column:** a release build prints none, and now and then no line (tried on Dart's ahead-of-time compiler, 2026-12-31). A file is `main.dart` or up to 5 lower-case parts under `core`, `features` or `l10n`, with at most 4 digits in all |
| `route` | The app's screen, by a name from a list, else `unknown` |
| `steps` | The last 10 screens and calls, a call by its template |
| `correlationId` | Of the last call that failed with a 5xx, within 60 seconds, as on the web |
| `release` | The commit the app was built from, 40 characters; for a crash also `unknown` |
| `androidVersion` | The API level, 21 to 99 |
| `isSignedIn` | Yes or no. No `locale`: the app is in English only (DEC-071) |

- **Never sent:** an error's message, `reportError`'s `context` (some hold a path with an id), a `PlatformException`'s code, message
  or details (a plugin's own text), the phone's maker or model, an installation id, a token or a cookie.
- **A crash or freeze** has `kind`, `release` and `androidVersion` only, and the API refuses one with more. Android's description and
  trace of it are not read: both can hold text from the app's memory.

### 9.3 In the app

- **One place:** `mobile/lib/core/faults/`. Three sources: `FlutterError.onError` (which `reportError` already reaches: its
  `library` tells `handled` from `framework`), `PlatformDispatcher.instance.onError`, and a `ProviderObserver`, since Riverpod keeps
  a provider's error to itself and a changed answer would otherwise break a screen unheard. The hooks are set before
  `ensureReleaseConfiguration`, and call the handler that was there first; `PlatformDispatcher`'s returns what that one returned, or
  `false`.
- **Off unless the build turns it on:** `--dart-define=FAULT_REPORTS=on`, on Android, with an `https` API and a commit in `APP_RELEASE`.
  An installed app can't be changed in a day as the web can, so it stays off until the lawyer has answered (§9.5).
- **It never throws and never reports itself.** The interceptor and the navigator's observer record inside a guard too, and a
  call always goes on. The sending has a `Dio` of its own: no interceptor, token, device id, cookie or redirect, a short timeout.
- **Limits in the app:** the same fault once a run, and 20 a run. Crashes are outside both.
- **Not reported:** no network, a timeout or a call given up (`ApiProblem.network`, those types of `DioException`), and any answer
  the API gave with an error's status: it has its own alerts, and the call is a step. Offline, a Dart fault is lost: keeping it would
  mean a store of diagnostics on the phone.
- **Steps:** an interceptor on the app's `Dio` matches the path against the list of the app's own templates, by position; anything else
  is `unknown`. The navigator's observer follows the page on top, and ignores dialogs and sheets. The two modes' homes take their
  names from the app's mode. **A sign-out or another account clears the steps and the failed call**, and a call begun before it adds
  nothing after it.
- **Crashes:** a second channel in `MainActivity`, `app.itsnearby/exits`, which decides nothing, so that the rules are in Dart, where
  they are tested.
  - `mark(release)`, once a run and as early as Dart can: Android keeps up to 128 bytes for each run (`setProcessStateSummary`), so
    a crash is told against the build that crashed, not the one that starts next.
  - `read`, after the first frame: the API level, and every record's reason, time and those bytes. Nothing on Android 10 and older.
    Dart keeps crashes (4), native crashes (5) and freezes (6) newer than the last one told, and sends the oldest 5, one at a time.
  - `told(time)` after each, once the API has answered 202, 400 or 413. No answer or any other one ends the round until the next
    start. If the app stops between the answer and the mark, one crash is told twice. The mark is a time and nothing else, in a
    preferences file of its own that no backup takes; one later than now counts as none.
  - **Until the first is told**, one without a commit isn't: it is of a version that never reported, from before the notice.

### 9.4 In the API

- **The line** starts "App fault" and holds the app's checked fields only. `BrowserNames` isn't used: Dart's user agent names no
  system.
- **The log's room is counted for each platform**, so a flood of one can't hide the other's faults, and its key has the crash's release
  and Android version. One address gets at most 2 of a fault's 5 lines an hour, a web fault's too, so one address
  can't hide a real crash; many can (as in §5, only the lines: the counter and its alert go on). The limit of
  reports a minute stays shared, being checked before the body is read.
- **`client_errors_total`** has `surface="android"` with the app's kinds and `refused`, and only those pairs at zero. An app newer than
  the API is refused, and an alert of its own hears of that.
- **A place's file** is logged when it is in a folder of ours, by a list that a test holds to `mobile/lib`; else it is `unknown`.
- **The log's redaction leaves a whole commit alone**, as it does an id: 1 commit in 23 held ten digits that read as a phone.
- **Alerts:** "Web faults" leaves `android` out. Two new ones, each with its section in the runbook: "App faults" (P2),
  3 in 30 minutes, and "App reports refused" (P3), 3 in a day.
- **The lists only grow.** People keep old versions of the app for months, so a word it has once sent is never taken out of the
  API's lists, and the API is deployed before the app that uses a new one.

### 9.5 Privacy, and what waits for the launch

- No id of the phone or the person is sent. **What is left:** reports of one run can be matched by their steps, and a failed call's id
  leads to our own line about that call, which holds a signed-in user's id hashed (§5).
- **Before the first upload to Play, the lawyer answers (C5):** may the app and the web report faults without consent, guests under 18
  included, and with which words in the notice. Until then `FAULT_REPORTS` isn't set.
- **ST-087:** `APP_RELEASE` and `FAULT_REPORTS` in the release build, checked there; the API with this slice deployed first; no
  `--split-debug-info` or `--obfuscate` without a way to read the places again; the native debug symbols uploaded; Play's e-mail
  alerts for crashes and freezes switched on. Play's Data safety form: "Crash logs", "Diagnostics" and, for the steps, "App
  interactions"; collected, not shared, required, kept, encrypted on the way.

### 9.6 Tests

- **What never leaves:** a message, a context, a path with an id, a plugin's text, a `DioException` with an upload URL, a file's path and an
  error thrown while the session refreshes, each looked for in the request's whole body; and the request's exact headers.
- **The lists:** each is the API's own (a contract test reads both), and every page route in `lib` has a listed name.
- **Failures:** a sending, a channel, a recorder and a reporter that fail; a call always goes on.
- **At the same moment:** a call in flight at a sign-out, and at a change of account, that ends with a 500 afterwards.
- **Crashes:** two of one build both told; oldest first; stopped at a 429, a 503 and no answer; a mark in the future.
- **The API:** every field of one platform refused or absent for the other, other spellings of `platform`, the edges of each shape,
  forged crashes beside a real one, a full room beside the other platform's, both alerts.
- **On the emulator:** a build with reports on and an API of the test's own; the crash and the freeze are made from outside with `adb`,
  with no code in the app for them; then the next start's report.
