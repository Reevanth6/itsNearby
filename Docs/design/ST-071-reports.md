# ST-071: "Report wrong info" and its staff queue (the part R0 needs)

RPT-01, RPT-01.1, RPT-01.2, RPT-02, RPT-02.1, RPT-02.4, OPS-01, INV-06, DEC-048, DEC-071, DEC-093. The owner approved the six
screens and the six answers on 2026-12-26 (DEC-093). **Not here:** reports on reviews and photos (ST-070), a photo as proof,
a captcha, staff correcting a shop's facts (RPT-02.2, with ST-083), a reply to the reporter and messages to the shop
(ST-070's notifications), appeals.

## 1. What a customer does

- **"Report wrong info"**, a link at the end of a shop's page and of an item's page, opens a page of its own,
  `…/report` (`noindex`). One choice, a text box, "Send report". No sign-in.
- **A shop:** the phone number, the address (or the area it serves), the opening hours, it has closed for good, this may be a
  fraud, something else. **An item:** the price, it isn't sold here, this may be a fraud, something else.
- The text is optional (up to 500 characters), and needed for a fraud and for "something else" (10 to 500; 02 SCR-MC-11).
- After sending: "We asked the shop to check its phone number", or "Our team looks at it. The shop isn't told."
- A complaint about oneself, or a legal one, is a grievance: the page links to that form.

## 2. A case, and who acts on it

People's reports of the same thing (the same shop or item, and the same reason) are **one case** (`trust.report_cases`), so
twenty people don't make twenty rows of work. Two things are stored, and no job moves a case:

- **Whose turn it is:** `staff_from`, the moment the case is the staff's. `OPEN` and ahead: it is with the shop. `OPEN` and
  passed: it is with staff, due by `staff_due_at` (RPT-02.4: 24 hours after `staff_from` for a fraud, 72 for the rest).
- **Whether the shop may answer:** a round. Asking sets `shop_asked_at` and clears the last answer. The shop answers a round
  once; with no round open it can't answer, and a case it was never asked about is a `404` to it.

| What happens | Then |
|---|---|
| A fraud, "something else", or a shop nobody can answer for (unmanaged, or closed for good) | the staff's now; the shop isn't asked |
| Any other first report | the shop is asked; the staff's in 3 days |
| The shop answers in time, "I have fixed it", or "It is right" with fewer than 3 people | closed by the shop (`SHOP_FIXED`, `SHOP_SAYS_RIGHT`) |
| Any other answer: late, to a round staff opened, or "It is right" with 3 people or more | recorded; the staff's now, or since when it was |
| A new person reports it within 30 days of the shop closing it | opens again. Fewer than 3 people: the shop is asked again. From 3 on: the staff's now, with no round |
| Someone who reported it before says it again after the shop closed it | opens again, and is the staff's now, with no round: the shop's word is what they dispute |
| Staff ask the shop again | a round; the staff's in 3 days, or when it answers |
| Staff close it: `NOTHING_WRONG`, `FIXED`, `STAFF_ACTED`, `NOT_GENUINE`, with an optional note | a later report opens a new case |

- **An answer never moves the staff's deadline back,** so a shop can't keep a case away from them by answering.
- **People are counted, not reports** (RPT-02.1 "independent"): the same device twice is one, and so are two devices at one
  internet address. Someone at an address already counted is treated as someone who reported before.
- While a case is open, a repeat by the same device replaces the text of its own report.
- The case keeps the item's title, as an item removed to put things right is no longer public.

## 3. Nobody learns who reported

- **No report holds an account.** The endpoint reads no session, and is marked `WithoutUserLogScope`, so a token sent by
  mistake reaches no log line either. The web sends none. Nothing to show to a shop or to staff, to export, or to purge when an
  account closes.
- **The device is known by an id of its own,** random, made for reports and used for nothing else: not the one that sign-in and
  grievances send. Its key has its own label (`GuestKeys.ReportKeysOf`), so it equals no key in another table.
- **What is kept is pseudonymous, and for a time:**

| Kept | Why | Until |
|---|---|---|
| `trust.report_attempts`: the device's and the address's keys, and a time | the day's limits. Not tied to a report | 1 day |
| `reports.reporter_key`, `network_key`: the same two, hashed again (HMAC) with the case's id | the same person isn't counted twice; they match nothing in another case | 90 days after the report |
| The text, and the staff's note, encrypted (`FieldEncryptor`) | staff read them | 90 days after the case closes, and never more than 180 days after the report |
| The case, without any of these | what was wrong and what was done | 2 years after it closes (05 §4) |

- **The shop sees** the reason, how many people, and the day of the last report, not the hour: a small shop knows who came in at
  four. Never the text, a fraud, or "something else" (RPT-01.2, AC-RPT-01).
- **Staff with a part in the business** (a role now or ever, its creator, a claim on it) don't see its cases in the list and get
  `403 conflict_of_interest` on one (J10). Accepted: as no reporter is stored, a staff member could close a case they reported
  themself.

## 4. API

| Call | Who | Rule |
|---|---|---|
| `POST /v1/reports` `{ branchId, offerId?, reason, details? }` | anyone | `202 { isShopAsked }`, worked out from the reason and whether the shop can answer, never from the case, so it tells nothing of earlier reports. `404` for a shop or item that isn't public, or an item of another shop. `400` for a reason the target doesn't take, or a missing text. `429` with `Retry-After` |
| `GET /v1/provider/reports?businessId` | `branch.profile.edit` | the cases with a round open, on the branches the caller may edit, earliest deadline first, at most 50: `{ id, branchId, offer?, reason, people, lastReportedOn, answerBy, currentPhone?, version }`. Nobody's business answers an empty list |
| `POST /v1/provider/reports/{id}/response` `{ answer: FIXED\|RIGHT }` | the same, `If-Match` | `204`; `404` (never asked too), `412`, `422` when suspended or already answered |
| `GET /v1/admin/reports?view=STAFF\|SHOP\|CLOSED&cursor` | staff | a page, by `staff_due_at`; closed ones newest first. Each names the shop and its public locality |
| `GET /v1/admin/reports/counts` | staff | `{ staff, shop }`: how many are theirs now, and with the shops |
| `GET /v1/admin/reports/{id}` | staff, no party to it | what customers see now, the texts with their dates, the history. For a report on an item also `offerNow` (BUG-055): the item's public card, with its price and when the shop confirmed it; null when customers can't see the item. The two actions below answer the same |
| `POST /v1/admin/reports/{id}/decision` `{ outcome, note? }` | the same, `If-Match` | audited `REPORT_DECIDED`, the note as its masked reason text |
| `POST /v1/admin/reports/{id}/ask-shop` | the same, `If-Match` | audited `REPORT_SHOP_ASKED`; `422` for a fraud, "something else", or a shop nobody answers for |

- **Limits (provisional, `Trust:Reports`),** counted from `report_attempts`, which has a row for every report taken, repeats
  too: 3 a day for a device and 10 for an internet address (RPT-01.1). For everyone together an hour: 300, and 100 more for frauds
  alone, so that a flood of one can't silence the other. **10 new cases a day for one branch,** counted apart for those the shop
  is asked about and those only staff see. No captcha in R0.
- The device's and the address's are exact, under a lock each. The other two are counted without a lock: a few too many at one
  moment do no harm, and nobody waits for anybody else's report.
- A case stores at most 100 reports. A later one changes nothing.
- **No `Idempotency-Key`:** sending twice is safe (§2), and no key row ties a person to a report.
- A grievance's `linkedModerationCaseId` must now name a real case (DEC-048): Support asks `IReportCases` (Trust's contract).

## 5. At the same moment

- **Two first reports of one thing:** intake takes an advisory lock on the case's subject, then reads. The partial unique index
  (one open case for a subject and reason) is the last word.
- **A report while the shop or staff act:** all three lock the case row before they read it, and re-check its state.
- **Order in intake:** the body, the `404`, then device, address, the subject, the case. A request that will be refused takes no
  lock but its own. The shop's answer: business, branch (Provider's order), the case. Staff: the case. Intake never locks a
  Provider row, so no circle can form (CS-45).
- The purge skips rows another transaction holds.

## 6. Screens

As approved (DEC-093), in `web/src/app/[locale]/b/…/report`, the owner's overview ("Needs your attention") and `/admin/reports`.
Android: the link and the form on a shop's page, and the owner's rows in Today, with the opening hours changed in the app and the
rest on the web. It has no page of an item yet (ST-066 s3), so none is reported there.

## 7. Observability

- Gauge `reports_overdue`: open cases past `staff_due_at`. Counter `reports_refused_total{limit}` (device, network, branch,
  everyone). Two working-hours alerts (DEC-049 Q3): a case is overdue; the limit for everyone was reached, as honest reports are
  then refused.
- No request body is logged. The worker registers Trust's purge and gauge (`TrustModule.RegisterJobs`).

## 8. Rolling deploy

Three new tables, no change to an old one. Nothing is sent until the web shows the link.

## 9. Departures from ReqSec, for ST-086

- **Reason codes** are 03's, with `WRONG_HOURS` new (DEC-093): `WRONG_PRICE`, `WRONG_STOCK`, `WRONG_PHONE`, `PERMANENTLY_CLOSED`,
  `WRONG_LOCATION`, `WRONG_COVERAGE`, `WRONG_HOURS`, `SUSPICIOUS_BEHAVIOR`, `OTHER`. 01's `CLOSED_PERMANENTLY` and
  `SUSPICIOUS_OR_FRAUD` are the same two under other names. Not offered: "Temporarily closed" (an hours mistake), "Inappropriate
  content" and `PRIVACY_EXPOSURE` ("something else", or a grievance), `FAKE_BUSINESS` and `SPAM` (a fraud).
- **Tables:** `report_cases`, `reports`, `report_case_events` and `report_attempts` in place of 03 §3.6's `reports`,
  `report_evidence` and `moderation_cases`: a review's or a photo's moderation has another life (ST-070). Paths: API-90.8's, not
  90.6 and 90.7.
- **No** `GET /v1/me/reports` (API-70.8; no report knows its sender), reference number, `proposedValue` (it is in the text), note
  from the shop, `report_submitted` event, or higher priority at 3 people before the shop answers (RPT-02.1): its three days run on.
- 3 a day for a device whether signed in or not; 03 has 20 for a signed-in person.

## 10. Review (architect and security-privacy, one combined, 2026-12-26: APPROVE WITH CHANGES)

All thirteen findings are taken above. The four that changed the design: a shop could hold a case back by answering again and
again (rounds, §2); after a false "I have fixed it", the person who reported it was silenced (§2); reports past the hundredth and
repeats counted towards no limit (`report_attempts`, §4); and the device's key was the one grievances keep beside a contact, so a
report could be joined to a person (§3).
