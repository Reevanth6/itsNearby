# ADR-18 Where the web's errors go

Status: **ACCEPTED** (2026-12-23, owner, DEC-080). Scope: the web. Android's crash service is chosen before its launch.

## Context

A page that failed in a browser told nobody. CS-17 and NFR-09 ask that faults reach the team, ARC-09.1 that logs hold nothing
personal, and the pilot is a week away. ADR-03 already sends the API's logs and metrics to Grafana Cloud, with a redactor
and alerts.

## Decision

The browser posts a report to our own API, `POST /v1/events/client-error`: fields from lists and strict shapes only, never the
raw message. The API counts it for an alert and writes one log line, which goes to Grafana as every other. Nothing is stored
in our database. Details: `Docs/design/ST-088-error-reporting.md`.

## Options not taken

- **Sentry, Firebase Crashlytics:** a new company would receive users' data, a week before the pilot and before the lawyer has
  seen the notice (C1, C5). Crashlytics doesn't list the web among its main platforms.
- **Grafana Faro:** no new company, but by default it sends more than we allow, straight from the browser and so past our
  redactor.

## Consequences

- Similar errors are grouped by hand, and a minified place is read with source maps kept in private storage (ST-084).
- Reports are unauthenticated: the counts can be forged, so the alert is P2 and its runbook says to check.
- **Revisit** when a fault can't be found from its report, or grouping by hand becomes work: Faro first.
