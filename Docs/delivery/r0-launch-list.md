# R0 launch list: what must be done, what can wait

Status: **APPROVED (owner, 2026-12-23, DEC-071).** The plan to try for 1 January is §6.
**The launch is on 15 January 2027** (owner, 2026-12-28, DEC-102). The dates below are of the earlier plan, for 1 January:
they no longer hold, but what each step needs first still does.
Sources: [backlog](backlog.md), [launch-readiness](../launch-readiness.md), `Docs/decision-log.md`, the code on `main`
at 6099bab7. Requirements marked P0 block launch (01, "Priority"); DEC-071 is the written exception for those in §3.

## 1. The date

**A public launch on 2027-01-01 isn't possible under the launch rule** (every row `DONE`, owner, 2026-11-27). The
tracker has 28 rows: none is `DONE`, one is `IN_PROGRESS`. Several depend on other people, whatever is built:

- the lawyer's sign-off on the privacy notice, the terms and the legal assessment (C1, C5);
- a penetration test (B1);
- WhatsApp Business API access and approved message templates (C6, DEC-061);
- 500 search queries judged by two people fluent in Kannada (A6), and the Kannada pass (A3);
- the Play Store: a personal developer account opened after 2023-11-13 needs a closed test of 12 testers for 14 days
  in a row first (`Docs/marketing/strategy.md` §12, no. 6).

**Decided:** two steps, each with its own gate.

1. **Closed pilot:** invited providers in three areas (DEC-113), on three conditions (marketing strategy §12, no. 3): listing built and tested, the lawyer's sign-off on the notice and the
   terms (C5), and the security review of how evidence is handled.
2. **Public launch:** when `launch-readiness.md` reads READY.

## 2. Must be built before the public launch

"Pilot" marks what the closed pilot needs too. In the proposed order:

| # | Work | Pilot | Why |
|---|---|---|---|
| 1 | **ST-094** Send real sign-in codes on WhatsApp (DEC-061) | yes | The only sender in the code is the test one, and the API and the worker refuse to start in production with a test adapter (`AdapterRegistration`, ARC-06.3). Push has the same gap: nothing uses it in R0, so it only needs an "off" setting. Needs the provider chosen (Interakt or Gupshup) |
| 2 | ST-084 Staging on DigitalOcean, deploys, rollback | yes | Nothing runs outside a developer's computer. The Terraform is a skeleton, and D1, D2, D6 to D8 and A5 wait for it |
| 3 | **ST-095** Backups and a restore drill | yes | D1 had no story |
| 3a | **ST-096** Hide Kannada: the language switch, `/kn` pages and Kannada text | yes | DEC-071: English only |
| 4 | ST-066 A shop's products and services on its page | yes | Search shows them, but the shop's page doesn't (DEC-069) |
| 5 | ST-064 Category rules: the credentials | yes | Offers are already refused in restricted and directory-only categories. The credential a category requires (a medical registration, RERA, FSSAI; 08 §5 Q2, Q5, Q8, Q9) is stored and not checked at verification. For the pilot these categories are closed to businesses (DEC-078); the check itself comes after it starts |
| 6 | ST-081, trimmed: find a user or business, and suspend it | yes | Without it there is no way to stop a fraudulent listing or a stolen account. Feature flags and taxonomy editing can wait |
| 7 | ST-082 and ST-090, the rest: alerts and the audit log | yes | D3, B4: an outage or a failed deletion must be noticed |
| 8 | ST-088 Crash and error reporting | yes | Built; the app's reports stay off until the lawyer has answered (C5) and ST-087 switches them on |
| 9 | ST-060, the rest: the search speed runs with offers | yes | A gate before that part is deployed. Run on 2026-12-31, with the judged queries (design §23.17, §23.18) |
| 10 | ST-071, trimmed: "Report wrong info" and its staff queue | no | P0. In the pilot, the grievance form covers it |
| 11 | ST-083 Seed listings, for all of Bengaluru (DEC-113) | no | An empty search gives a new visitor no reason to return |
| 12 | ST-092 Safer scripts on customer pages | no | B6; the owner accepted the risk only until launch (DEC-059) |
| 13 | ST-087 Play Store release setup | if on Android | The app's permanent ID. Start early if the 14-day test applies |
| 14 | ST-085 Full regression (its privacy crawl and access checks are done, 2026-12-30) | part | A1, A2, B1; last, on staging |

ST-054 (Android provider mode) has every planned part merged and is `IN_TEST` since 2026-12-28. The stories there wait for
the tester, and A1 needs them verified.

## 3. Can wait until after the launch

| Work | What users miss | Decision needed |
|---|---|---|
| ST-061 Offer promotions (designed) | A shop can't show a time-bound deal | Yes: part of CAT-07 |
| ST-062 One-tap "All still correct" | Prices are confirmed one by one | Yes: part of CAT-07 |
| ST-063 "N people called you this week" | Shops don't see their calls | No: an added idea |
| ST-065 A shop's own spelling of a brand | Some exact-model searches miss an item | No |
| ST-070 Reviews | No ratings. They also need moderators from the first day | Yes: P0 |
| ST-072 Saved shops, synced | Saved places stay on the device | Yes: P0 |
| ST-086 Requirement wording clean-up | Nothing | No |
| ST-118 What the first stories left: filters by live status, emergency and rating; a "don't remember my searches" switch; "Clear location data"; branches in a claim | They search and claim without them | No (DEC-101) |

## 4. Only the owner can start these

The slow ones first, as each holds up something above.

1. **Lawyer:** hire one and share the drafts (C1, C5). It holds up the pilot too. Also ask, for the rental stories: may a
   PG be listed before it shows a registration, and which one (ST-064, ST-114); may a rental shop or a PG ask for Aadhaar; and
   does the rental page need a warning (ST-110)?
2. **WhatsApp:** choose Interakt or Gupshup, open the account and submit the sign-in template (item 1).
3. **Penetration test:** book it for when staging runs (B1).
4. **Play Store:** say whether the account is personal and when it was opened (item 13).
5. **Hosting:** a DigitalOcean account with billing, and Cloudflare for the domain (item 2).
6. **People:** the Grievance Officer is the product owner (DEC-079); the name, email and postal
   address to publish come just before deployment (ask then: ST-084). Still needed: who moderates, answers
   support and is on call (C2, D5).
7. **Pilot areas:** decided 2026-12-30 (DEC-113): Jayanagar, Bellandur and Koramangala. Still open: A8's thresholds.

## 5. Decisions (all approved, DEC-071)

1. A closed pilot first, then the public launch; the public launch has no fixed date.
2. The "can wait" list (§3).
3. The missing stories: ST-094 and ST-095, with ST-096 for no. 4.
4. English only at launch; Kannada hidden.

## 6. Can anything go live on 1 January?

| Version | 1 January? | Why |
|---|---|---|
| Full public launch, web and Android | **No** | The outside items of §1. If Google's 14-day test applies, Android can't be public before 6 January even if the test began on 23 December |
| **Pilot: invited shops and customers, web only** | **Possible, if every row below is met** | A small group, nothing advertised |
| Public web without sign-in | Not recommended | A guest can't see a phone number or directions (ADR-12), so a visitor could find a shop and not reach it |

What the pilot needs, and by when. A row missed moves the pilot; it isn't waived.

| By | Who | What |
|---|---|---|
| 24 Dec | Owner | The WhatsApp provider account opened and Meta's business verification submitted; the lawyer engaged and given the drafts; the DigitalOcean and Cloudflare accounts with billing; the domain's DNS |
| 28 Dec | Developer | ST-094, ST-084's pilot part, ST-095, ST-096, ST-066 on the web, suspend (ST-081), alerts and error reports, deployed on staging |
| 29 Dec | Owner | Meta's verification and the sign-in template approved; the lawyer's sign-off on the notice and terms (C5); a Grievance Officer named (C2) |
| 30 Dec | Owner and tester | The sign-in, list a shop, search and call journeys pass on staging; a restore has worked; **go or no-go** |

**The main risk is WhatsApp.** Meta starts a new business at 250 messages a day and raises it after verifying the
business, with no stated time ([Meta, messaging
limits](https://developers.facebook.com/documentation/business-messaging/whatsapp/messaging-limits)). A WhatsApp
partner, 360dialog, says sign-in code templates need that verification and a limit of 2,000 a day
([360dialog](https://docs.360dialog.com/docs/resources/authentication-messages)); Meta's own template page doesn't
say so. Ask the provider this first: "Can a newly verified business send authentication templates, and how long does
verification take?" SMS is no faster: it needs DLT registration (DEC-061).
