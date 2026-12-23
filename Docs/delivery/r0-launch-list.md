# R0 launch list: what must be done, what can wait

Status: **PROPOSED (2026-12-23), for the owner's approval.** Nothing in the backlog's order or scope changes until then.
Sources: [backlog](backlog.md), [launch-readiness](../launch-readiness.md), `Docs/decision-log.md`, the code on `main`
at 6099bab7. Requirements marked P0 block launch (01, "Priority"), so each P0 story put in §3 needs a written decision.

## 1. The date

**A public launch on 2027-01-01 isn't possible under the launch rule** (every row `DONE`, owner, 2026-11-27). The
tracker has 28 rows: none is `DONE`, one is `IN_PROGRESS`. Several depend on other people, whatever is built:

- the lawyer's sign-off on the privacy notice, the terms and the legal assessment (C1, C5);
- a penetration test (B1);
- WhatsApp Business API access and approved message templates (C6, DEC-061);
- 500 search queries judged by two people fluent in Kannada (A6), and the Kannada pass (A3);
- the Play Store: a personal developer account opened after 2023-11-13 needs a closed test of 12 testers for 14 days
  in a row first (`Docs/marketing/strategy.md` §12, no. 6).

**Proposal:** two steps, each with its own gate and no fixed date until the outside items have dates.

1. **Closed pilot:** invited providers in one area. It needs the owner's decision (marketing strategy §12, no. 3,
   not answered yet), with its three conditions: listing built and tested, the lawyer's sign-off on the notice and the
   terms (C5), and the security review of how evidence is handled.
2. **Public launch:** when `launch-readiness.md` reads READY.

## 2. Must be built before the public launch

"Pilot" marks what the closed pilot needs too. In the proposed order:

| # | Work | Pilot | Why |
|---|---|---|---|
| 1 | **New story: send real sign-in codes on WhatsApp** (DEC-061) | yes | **No story covers it.** The only sender in the code is the test one, and the API and the worker refuse to start in production with a test adapter (`AdapterRegistration`, ARC-06.3). Push has the same gap: nothing uses it in R0, so it only needs an "off" setting. Needs the provider chosen (Interakt or Gupshup) |
| 2 | ST-084 Staging on DigitalOcean, deploys, rollback | yes | Nothing runs outside a developer's computer. The Terraform is a skeleton, and D1, D2, D6 to D8 and A5 wait for it |
| 3 | **New story: backups and a restore drill** (or a named part of ST-084) | yes | D1 has no story |
| 4 | ST-066 A shop's products and services on its page | yes | Search shows them, but the shop's page doesn't (DEC-069) |
| 5 | ST-064 Category rules: the credentials | yes | Offers are already refused in restricted and directory-only categories. The credential a category requires (a medical registration, RERA, FSSAI; 08 §5 Q2, Q5, Q8, Q9) is stored and not checked at verification. For the pilot, invite no one from those categories instead |
| 6 | ST-081, trimmed: find a user or business, and suspend it | yes | Without it there is no way to stop a fraudulent listing or a stolen account. Feature flags and taxonomy editing can wait |
| 7 | ST-082 and ST-090, the rest: alerts and the audit log | yes | D3, B4: an outage or a failed deletion must be noticed |
| 8 | ST-088 Crash and error reporting | yes | App faults reach only the phone's own log today |
| 9 | ST-060, the rest: the search speed runs with offers | yes | A gate before that part is deployed |
| 10 | ST-071, trimmed: "Report wrong info" and its staff queue | no | P0. In the pilot, the grievance form covers it |
| 11 | ST-083 Seed listings for the pilot area | no | An empty search gives a new visitor no reason to return |
| 12 | ST-092 Safer scripts on customer pages | no | B6; the owner accepted the risk only until launch (DEC-059) |
| 13 | ST-087 Play Store release setup | if on Android | The app's permanent ID. Start early if the 14-day test applies |
| 14 | ST-085 Full regression, privacy crawl, access checks | part | A1, A2, B2, B3; last, on staging |

ST-054 (Android provider mode) has every planned part merged: propose `IN_TEST`. 26 stories already wait there for the
tester, and A1 needs them verified.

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

## 4. Only the owner can start these

The slow ones first, as each holds up something above.

1. **Lawyer:** hire one and share the drafts (C1, C5). It holds up the pilot too.
2. **WhatsApp:** choose Interakt or Gupshup, open the account and submit the sign-in template (item 1).
3. **Penetration test:** book it for when staging runs (B1).
4. **Play Store:** say whether the account is personal and when it was opened (item 13).
5. **Hosting:** a DigitalOcean account with billing, and Cloudflare for the domain (item 2).
6. **People:** a Grievance Officer, and who moderates, answers support and is on call (C2, D5).
7. **Pilot area:** the marketing plan proposes Jayanagar (OD-02, A8).

## 5. Decisions asked for

1. Drop the 1 January public date and go in two steps: closed pilot, then public launch (§1).
2. Approve the "can wait" list (§3).
3. Add the two missing stories: WhatsApp sign-in codes, and backups (§2, items 1 and 3).
4. **Kannada:** DEC-031 puts it aside, but A3, A6, C4 and C5 still require it. Either take it out of the launch rows,
   or keep it as a launch condition. Recommended: launch in English, and hide Kannada until it is ready.

Once approved, the answers go in the decision log, and the backlog's order and the launch tracker follow.
