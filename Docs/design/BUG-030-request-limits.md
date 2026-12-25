# BUG-030 A signed-in person's own request limit

Status: **BUILT, 2026-12-25 (DEC-085).** The owner agreed that signed-in people get a limit of their own and visitors stay
limited. Architect and security review of the draft: both APPROVE WITH CHANGES (F1 to F14), taken as §8 says.

## 1. The problem

The API had one limit for every request: 20 at once and 60 a minute for each address. 03 §4.3 has that number for "guest search
(IP + device)" only. An owner's page makes 4 to 8 calls, so one owner opening a page every 4 seconds was refused after 33
seconds (measured, BUG-030), and a shop's Wi-Fi shares one count.

**What that limit protects,** and must go on protecting:

- **shops' phone numbers** (05 T-06): a signed-in caller gets them from a shop's page and up to 20 on a page of search (ST-041);
- the cost of guests' searches, and the public catalogue from being copied;
- sign-in codes and grievances, beside limits of their own.

## 2. The buckets

| Bucket | Counted by | Paths | At once | A minute |
|---|---|---|---|---|
| `SignedIn` | the person | `/v1/provider`, `/v1/admin`, `/v1/me`, `/v1/media` | 60 | 300 |
| `Lists` | the address | `/v1/categories`, `/v1/category-clusters`, `/v1/localities` | 100 | 300 |
| `Refresh` | the address | `/v1/auth/token/refresh` | 20 | 60 |
| `Guest` | the address | everything else, **signed in or not**: search, shops' pages, sign-in, contact clicks | 20 | 60 |

All provisional, in `RateLimiting`, and checked when the host starts. At 8 calls a page, a page every 2 seconds is 240 a minute.

- **Lists and Refresh are apart** because an owner's pages call them without a token: guests on the same Wi-Fi could otherwise
  empty an owner's forms, or make the owner look signed out.
- **Who is a person:** the caller of a valid access token. A missing, forged or expired one is an address; so is the refresh
  token, as a caller can make one up.
- **The 120 changes a minute** each person has (ST-060 S-5) now hold on all four of the person's paths, not only the provider's.
- **`Retry-After` is the wait for the next request,** a second at least, where it was always a minute.

## 3. How

`RequestLimits` in Infrastructure: one partitioned limiter whose key is the bucket and the person or address. Authentication
(03 §1.4 step 5) runs before it (step 4), as it needs the person; it reads no database, and the live session is still checked at
authorization, after the limit. Buckets are per process until ADR-08's shared store. `requests_refused_total{limit}` counts
refusals by bucket, never by whom. A refusal on an endpoint with a limit of its own (checking a code) counts as `endpoint`,
whichever of the two refused it, so `guest` is a little low.

**A new path under the person's four is counted by the person,** so a test lists every read there: adding one fails until
someone has decided that it shows nobody else's phone, or has a limit of its own.

## 4. What it opens, and why that is acceptable

- **300 a minute instead of 60 on a person's own data.** None of it is another customer's or shop's phone.
- **Staff pages read five times faster,** also for whoever stole a staff session. `/v1/admin/branch-contacts` shows the full
  numbers of shops waiting for a check, without an audit row. The second factor stands before it.
- **Several accounts behind one address** each have a bucket. An account needs a phone number and a code, and codes are limited
  to 20 an hour for each address.
- **DEC-067's cycling of evidence files** was accepted as "bounded by the per-IP limiter". Its bound is now the 120 changes a
  minute of the person, from any number of addresses, where it was also 60 from one.
- **A flood of bad tokens** costs a signature check each before the address limit refuses it. It reads no database, and the
  server's own limit on a request's headers (Kestrel's 32 KB) bounds each one; ADR-08's shared store could count the address first.

## 5. Not in this change

- **People behind one shared address** (a mobile network, a mall) still share 60 a minute for search and shops' pages, signed in
  or not (§7).
- 03 §4.3's 120 a minute for shops' pages, and the edge's own limits (ST-084).

## 6. Tests

`UnitTests/RequestLimitTests` (whose count, the wait, the settings) and `ApiTests/RequestLimitTests` (the pipeline: guests don't
use up an owner's, a shop's page stays by address, bad tokens, a preflight, the changes' limit, the metric, what ships, the list
of reads). Then BUG-030's own steps on the real local stack.

## 7. For the owner

| # | Question | Recommendation |
|---|---|---|
| Q1 | Visitors sharing one mobile network's address may be refused when many use the site at once. Raise their limit now? | **No.** See `requests_refused_total{limit="guest"}` in the pilot first, then set it from that |

## 8. The review of the draft

F1 (the lists carry no token) and F2 (refresh) made two buckets of their own. F3: the sentence about new paths, and the test
that lists the reads. F4: the changes' limit on all four paths. F5, F8: §4 says them. F6: `/v1/media`. F7, F11, F12: the tests.
F9: `Retry-After`. F10: 60 at once, not 100, as a burst goes ahead of searches for the database's connections. F13: one limiter,
which the tests' hosts dispose. F14: 03's §1.4 and §4.3, and the comments.
