# ADR-19 Where the Android app's errors and crashes go

Status: **ACCEPTED** (2026-12-31, owner, DEC-118). Scope: the Android app. The web's are ADR-18.

## Context

`reportError` writes to the phone's own log, so nobody hears of a fault in the app, and nothing sees a crash. CS-17 and NFR-09 ask
that faults reach the team, and ARC-09.1 that logs hold nothing personal. DEC-080 left the choice until just before the launch.

## Decision

1. The app sends its Dart errors to our own API, as the web does (ADR-18): from lists and strict shapes, never a message.
2. At its next start it tells the same API that Android closed it for a crash or a freeze (`ApplicationExitInfo`, Android 11 and
   later), and in which build. No trace is read or sent.
3. The traces of crashes and freezes are read on Google Play's own page (Android vitals).

Details: `Docs/design/ST-088-error-reporting.md` §9.

## Options not taken

- **Firebase Crashlytics:** free, with a trace for every crash and grouping by itself. But its data is kept worldwide, with an
  installation id for each phone, and the Privacy Notice would name a new receiver.
- **Sentry:** a new company, whose storage is in the US or the EU, and paid beyond one user or 5,000 errors a month.

## Consequences

- No new library, permission or receiver of users' data.
- A native crash can be counted at once, but its place in the code is known only when Play shows it: from people who share
  diagnostics with Google, and once there are enough.
- On Android 10 and older the app can't tell why it was closed, and a build that crashes at every start never gets to tell.
- Similar errors are grouped by hand, and the counts can be forged, as with the web's.
- Reports are off unless the release build turns them on: the lawyer answers on consent before the first upload to Play (C5).
- **Revisit** when a crash that people meet can't be found from Play's page, or grouping by hand becomes work: Crashlytics first.
