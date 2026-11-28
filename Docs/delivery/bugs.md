# itsNearby bug tracker

The tester **reports** bugs here and **verifies** them once they are fixed. The developer fixes them and links the fix.

**Rule:** a bug is closed only after the tester has verified the fix **and** an automated regression test exists.

Last updated: 2026-11-28

## Summary

| Severity | Open | Fixed, awaiting verification | Closed |
|---|---|---|---|
| S1 blocker | 0 | 0 | 0 |
| S2 major | 0 | 0 | 0 |
| S3 minor | 0 | 1 | 0 |
| S4 cosmetic | 0 | 0 | 0 |

## Lifecycle

```
NEW → TRIAGED → IN_PROGRESS → FIXED → VERIFIED → CLOSED
                      ↑           │
                      └─REOPENED←─┘   (verification failed)
```

| Step | Who | What |
|---|---|---|
| NEW | tester | Files the bug using the template below, with severity and violated IDs |
| TRIAGED | developer + product owner | Confirms it, sets the story and priority. An invariant violation is always S1 |
| IN_PROGRESS | developer | Branch `fix/bug-<nnn>-<slug>`. **First** writes a failing test that reproduces the bug |
| FIXED | developer | Merged; adds the PR/commit and the regression test path |
| VERIFIED / REOPENED | tester | Re-runs the original steps on the stated client and the regression test. VERIFIED → CLOSED |

**S1/S2** bugs block their story from `DONE` and block release go/no-go.

## Open bugs

| ID | Title | Sev | Status | Story | IDs violated | Found (date, client) | Fix (PR / commit) | Regression test | Verified (date, by) |
|---|---|---|---|---|---|---|---|---|---|
| BUG-001 | Kannada pages declare `<html lang="en">` | S3 | FIXED | ST-004 | 02 §11 (WCAG 2.1 AA 3.1.1), D013 | 2026-11-28, web (code review) | branch st-004-web-build | `web/src/app/[locale]/layout.test.tsx`, `web/e2e/home.spec.ts` | |

## Closed bugs

| ID | Title | Sev | Story | Fix | Regression test | Closed |
|---|---|---|---|---|---|---|

## Bug template (copy into a section below)

```
### BUG-<nnn>: <short title>
Severity: S1 | S2 | S3 | S4        Status: NEW        Story: ST-<nnn>
IDs violated: <e.g. LOC-05.1>
Client / version: <web sha | Android x.y.z (build n) | API sha>
Role / language / location: <guest / kn / manual Jayanagar>
Steps to reproduce:
  1. …
Expected (cite doc §): …
Actual: …
Evidence: <screenshot path, response body with phones/OTP redacted, X-Correlation-Id>
Fix: <PR link, commit>          Regression test: <path::test name>
Verification: <date, client, result>
```

## Bug details

<!-- Add BUG-nnn sections here, newest first. -->

### BUG-001: Kannada pages declare `<html lang="en">`
Severity: S3        Status: FIXED        Story: ST-004
IDs violated: 02 §11 accessibility (WCAG 2.1 AA 3.1.1 "Language of page"), D013 bilingual
Client / version: web, main @ 081f074
Role / language / location: guest / kn / any
Steps to reproduce:
  1. Open `/kn`.
  2. Inspect the `<html>` element.
Expected: `lang="kn"` on Kannada pages, so screen readers use Kannada pronunciation and browsers offer the right fonts and translation.
Actual: `lang="en"` on every page. The single root layout hard-codes it.
Evidence: `web/src/app/layout.tsx` rendered `<html lang="en">` for all routes.
Fix: the customer routes get their own root layout, `app/[locale]/layout.tsx`, with `lang={locale}`. Provider and admin move to the `(console)` route group with their own root layout. URLs are unchanged.
Regression test: `web/src/app/[locale]/layout.test.tsx::sets the page language to the route locale`, `web/e2e/home.spec.ts::Kannada home declares lang=kn`.
Verification: pending tester.
