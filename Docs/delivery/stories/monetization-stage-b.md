# Selling to businesses: the stories for the public launch

**Status:** APPROVED by the owner on 2027-01-01, with all twelve answers of §3 (DEC-129). No code is written, and nothing is sold in the pilot (DEC-119).
**What it is:** the full stories for stage B of the [monetization plan](../proposals/monetization.md) §7: the Growth plan, payments, coupon codes,
vouchers, receipts, refunds and the staff switches. It replaces the one-line ST-401 to ST-406 of the backlog.
**Where papers differ:** [business-facts.md](../../legal/business-facts.md) is right on prices and rules, then the decision log (DEC-114, 119, 120,
121), then the requirements (`ReqSec/04`). The Terms and the Refund Policy are drafts until a lawyer approves them.

**Marks.** A rule with no mark is decided or already in the requirements. **[Q1]** to
**[Q12]** is the owner's answer in §3. **[P]** is a smaller proposal of ours, for the owner to see in that story's design.
**[L]** waits for the lawyer, **[A]** for the accountant.

## Contents

1. [The stories and their order](#1-the-stories-and-their-order)
2. [What the review found](#2-what-the-review-found)
3. [Decided by the owner](#3-decided-by-the-owner)
4. [Rules every story shares](#4-rules-every-story-shares)
5. [ST-409 Staff switches](#5-st-409-staff-switches)
6. [ST-410 Payments](#6-st-410-payments-through-the-gateway)
7. [ST-403 The Growth plan](#7-st-403-the-growth-plan-a-subscription-that-never-renews-by-itself)
8. [ST-411 The results promise and vouchers](#8-st-411-the-results-promise-added-months-and-vouchers)
9. [ST-404 Coupon codes](#9-st-404-coupon-codes)
10. [ST-405 Receipts and invoices](#10-st-405-receipts-and-invoices)
11. [ST-406 Refunds and bank disputes](#11-st-406-refunds-and-bank-disputes)
12. [ST-412, ST-413 and ST-414](#12-st-412-st-413-and-st-414-the-rest-of-stage-b)
13. [Every voucher and coupon case](#13-every-voucher-and-coupon-case)
14. [Messages to the business](#14-messages-to-the-business)
15. [How it is tested](#15-how-it-is-tested)

## 1. The stories and their order

| Order | Story | What a business or staff can do after it | Needs first |
|---|---|---|---|
| 1 | **ST-409** Staff switches | Staff turn each paid service on or off within a minute | ST-081's console (built) |
| 2 | **ST-410** Payments | A payment is taken, recorded once and never lost | ST-409; the gateway's test account |
| 3 | **ST-405** Receipts and invoices | A receipt for every payment | ST-410; the accountant's answers |
| 4 | **ST-403** The Growth plan | See the plans, buy one, see when it ends | ST-410, ST-405 |
| 5 | **ST-406** Refunds and disputes | Cancel within 7 days and get the money back | ST-403 |
| 6 | **ST-411** Results promise and vouchers | A quiet month earns a free month or a voucher | ST-403; the private way to count customers (§8.2) |
| 7 | **ST-404** Coupon codes | Staff make codes; a business uses one | ST-403, ST-411 |
| 8 | **ST-412** Promoted spots in turns | A plan's listing takes turns in a spot marked "Ad" | ST-403; BUG-099 |
| 9 | **ST-413** Verified Plus | Ask for the deeper check; the badge | ST-403 for the plan's check; ST-410 for the ₹299 fee |
| 10 | **ST-414** Set-up service | Buy the one-time set-up | ST-410, ST-406 |

**The plan can't go on sale until 1 to 6 and 8 are done:** refunds, the promise and the promoted spots are part of what is sold. Coupons could
follow, but the owner wants them at the public launch.

**Later (stage C), not written here:** ST-401 the prepaid balance, ST-402 charging per contact. **Unchanged:** ST-407 and ST-408 (listings without an
owner, ownership transfer).

**Before the first rupee, whatever is built:** the company may trade, its gateway account is open, the lawyer has approved the Terms and the Refund
Policy, and the accountant has answered on GST (plan §10).

## 2. What the review found

Read on 2027-01-01: the monetization plan, DEC-114 to DEC-121, `ReqSec/04` §6, §8, §13, §18 and §19, `ReqSec/03` (billing tables and APIs), the
draft Terms and the draft Refund Policy.

| # | Finding | What these stories do |
|---|---|---|
| F1 | **A 12-month plan can run 366 days, past the owner's limit of 365.** It happens to every plan that starts from 1 March 2027 to 28 February 2028, because of 29 February 2028 | A 12-month plan is 365 days (§3 Q1) |
| F2 | **Coupon codes aren't in the plan, the fact sheet or the draft Terms.** Only `ReqSec/04` §19 has them | ST-404, and a list of what the Terms must say (§9.7) |
| F3 | **`ReqSec/04` §18 describes another plan:** monthly, with auto-renewal, a grace period and allowances | §7 replaces it: 3 or 12 months, paid once, no renewal. `PAST_DUE`, `CANCEL_SCHEDULED` and mandates aren't used |
| F4 | **Nothing says what happens when a coupon and vouchers meet** | §3 Q2 and §13 |
| F5 | **The promise can't be counted today:** the record of taps has no customer in it | §8.2. Without it the plan can't be sold |
| F6 | **The plan's monthly credit has nothing to buy at the public launch:** charging per contact comes in stage C | Turns in the promoted spots take its place (§3 Q6) |
| F7 | **Lost days can't be added to a 12-month plan.** The draft Terms (16.6, 9.13(d)) add them; the 365-day limit forbids it | Money for the lost days (§3 Q7) |
| F8 | **The count for the promise is shown exactly, but figures under 10 are hidden everywhere else** | "Fewer than 10" until it reaches 10 (§3 Q8) |
| F9 | **Month 12 closes at the moment the plan ends.** A business that buys again at once could miss its last voucher | The month is counted before the price is shown (411-AC9) |
| F10 | **A plan with several branches:** nothing says whether the 10 customers are for each branch or for all | §3 Q9 |
| F11 | **Two people must approve a coupon campaign** (V2-CPN-02), and today there is one | The rule stays, so a second platform admin is needed before the first campaign |
| F12 | **The draft Terms (13.10) say that every business in a group pays the same price.** A coupon changes that | For the lawyer (§9.7) |

## 3. Decided by the owner

The owner said yes to all twelve on 2027-01-01. Q5 still waits for the lawyer, as it says.

| # | Question | Decided |
|---|---|---|
| Q1 | How long is a "12-month" plan? | **365 days**, said on the plan page. Never 366 |
| Q2 | May a coupon and vouchers be used on the same purchase? | **No: one or the other.** The page shows both totals with the lower one chosen, and the business may change it |
| Q3 | How large may a coupon be? | Free trial up to **90 days** (already the rule); discount up to **50 %**. Free plans are given as trials, never as a 100 % discount |
| Q4 | May a business have the opening offer's free months and a trial coupon? | **No: free months once** for each business |
| Q5 | May a business buy the next plan before the current one ends? | **3-month plan: yes, in the last 14 days;** it starts when the current plan ends. **12-month plan: only after the current plan has ended**, until the lawyer says that money may be held longer than 365 days from payment |
| Q6 | What does the plan give in the promoted spots at the public launch? | **Turns in the spots, no rupee credit.** The ₹150 or ₹300 a month, and the opening offer's ₹300, start with the prepaid balance (stage C) |
| Q7 | We lose a business days on a 12-month plan (our fault, or a wrong suspension). What does it get? | **Money for those days**, as no day can be added. On a 3-month plan the days are added |
| Q8 | May the business see the exact count while it is under 10? | **No: "Fewer than 10 so far".** Security-privacy confirmed it (2027-01-02). The alert on each tap has the same problem, and its own story must solve it |
| Q9 | One plan, several branches: what does it cover, and how are the 10 customers counted? | **One plan covers all branches**, and the customers of all branches count together, each once. Shop or service price by the business's main category |
| Q10 | A plan ends early. Are its vouchers kept? | **Yes, for 60 days from the real end**, unless it ended for fraud or a payment the bank took back |
| Q11 | A voucher is found due only after the next plan was bought (we had counted wrongly). Then? | **It stays usable until 60 days after that next plan ends** |
| Q12 | Three smaller rules: vouchers come back when the plan bought with them is refunded in full; days are added when we had stopped selling or suspended by mistake; one reminder 14 days before a voucher lapses | **Yes to all three** |

## 4. Rules every story shares

**Who.** Only the owner of a verified, managed, not suspended business buys, uses a code or cancels, and is 18 or older. The requirements also allow
staff with a billing permission (V2-CPN-06); that comes later **[P]**. Managers and editors see the plan's name and end date, not prices or receipts. Another business's ids are 404 (API-04.2). Everything belongs to the business, not to the person who
paid.

**Where.** The website only. The Android app shows the plan's name and its end date: no price, no buy button and no link to one.

**Prices.** Whole rupees, all taxes included. They are settings with a start date, and a rise is announced 30 days before.

| Plan | 3 months | 12 months | One voucher | Three vouchers |
|---|---|---|---|---|
| Shop | ₹1,499 | ₹4,999 | ₹417 | ₹1,251 |
| Service | ₹2,999 | ₹9,999 | ₹834 | ₹2,502 |

Never write "₹499 a month": three times ₹499 is ₹1,497, not ₹1,499. The total for the term is what is shown.

**Rounding.** A discount is rounded up to a whole rupee, in the business's favour. 20 % off ₹4,999 is ₹1,000, so ₹3,999. 10 % off ₹1,499 is ₹150, so
₹1,349. A part refund is exact to the paisa.

**Time.** Indian time. A plan starts at the moment its payment is confirmed and ends at the same time of day. Months are counted from the first day,
not from the month before: a plan of 31 May has months that start on 30 June, 31 July and 31 August. A deadline in days ends at 11:59 pm of that day.

**What paying never changes.** The normal order of results, the free listing, verification and reviews (INV-01, INV-02, D010). Search reads nothing
from billing.

**Words.** A tap is a "customer contact", never a "call", a "lead" or a "sale" (INV-07). English only for now (DEC-071); each text is a key, so Kannada
can follow.

**No page that tricks.** No ticked box for a purchase, no countdown, no second "are you sure?", no wording that shames. Cancelling takes no more steps
than buying (draft Terms 16.2).

**Definition of done for each story.** Its design is approved by the architect and by security-privacy, its screens are drawn first and approved by the
owner, its tests cite these criteria, every change is audited, and the coverage map has its rows.

## 5. ST-409 Staff switches

**As** a platform admin **I want** to turn each paid service on or off at once **so that** a fault or a legal question never keeps selling.
IDs: ENT-02, OPS-01, V2 §13, DEC-114 item 5, DEC-121 item 6. Release: R4.

**The switches:** one master ("Monetization"); Growth plan; promoted spots; coupon codes; the voucher offer; Verified Plus fee; set-up service; "pause
payments". The prepaid balance gets its own in stage C. The flag names in `ReqSec/04` §13 are mapped to these in the design.

- **409-AC1** Given a new or unreadable switch, then it counts as off. "Pause payments" counts as on when it can't be read.
- **409-AC2** Given the master is off, then no price, plan page, code box or buy button is shown, and each address for buying answers 404
  `feature_disabled`, whatever the other switches say. Receipts and refunds of earlier purchases still work.
- **409-AC3** Given an admin changes a switch with a fresh sign-in check and a reason, then every server follows within a minute without a restart, and
  the audit log has who, when, from, to and why.
- **409-AC4** Given a switch is on for named businesses or areas only, then only they see the service.
- **409-AC5** Given the Growth plan is switched off, then nobody can buy, running plans go on to their end or are refunded, and a payment already on its
  way is still recorded.
- **409-AC6** Given the voucher offer is switched off, then plan pages and order summaries stop naming it at once; a plan bought before keeps its
  promise to its end, and vouchers already earned keep their last day.
- **409-AC7** Given coupon codes are switched off, then no code can be used, and trials already running go on.
- **409-AC8** Given "pause payments" is on, then nobody can start a payment, and everything already bought works.
- **409-AC9** (error) Given a moderator, or an admin without a fresh check, then the change is refused (403) and nothing changes.

**Out of scope:** switches for features that aren't about money.

## 6. ST-410 Payments through the gateway

**As** a business owner **I want** to pay by UPI or card and know at once where my money is **so that** I never pay twice or lose a payment.
IDs: PAY-V2-01, 02, 04, V2-SUB-03, DEC-114, DEC-119. Release: R4. Razorpay first, Cashfree second, behind one `IPaymentGateway`.

**An order's states:**

```
CREATED --payment started--> PENDING --gateway confirms--> PAID --> what was bought is switched on
CREATED or PENDING --30 minutes--> EXPIRED        PENDING --gateway says no--> FAILED
EXPIRED or FAILED --the money arrives after all--> PAID_LATE --> switched on, or refunded in full
PAID or PAID_LATE --refund sent--> REFUNDED or PARTLY_REFUNDED        PAID --bank takes it back--> DISPUTED
```

- **410-AC1** Given an order summary, then it names what is bought, the term, the last day, the full price with any tax in it, each discount on its own
  line, "does not renew" and the refund rule, and the amount paid is exactly that total.
- **410-AC2** Given the browser comes back from the gateway saying "success" but the gateway hasn't confirmed to us, then the page says "Confirming your
  payment", and nothing is switched on yet.
- **410-AC3** Given the gateway confirms, then the purchase is switched on once, even when the message comes twice, out of order, or before the browser.
- **410-AC4** Given a message with a wrong signature, an unknown order, or another amount or currency, then nothing is switched on and staff are
  alerted.
- **410-AC5** Given no message came, then we ask the gateway ourselves until the answer is final.
- **410-AC6** Given two tabs or a double tap, then a business has one open order at a time; a second payment that still gets through is refunded in full
  within 7 days without being asked.
- **410-AC7** Given the order has ended and the money arrives after all, then the purchase goes through at the price of the order. If the business can no
  longer have it (suspended, closed, or another plan is running), the money goes back in full within 7 days.
- **410-AC8** Given a price, coupon or switch changes while an order is open, then the order keeps its price for its 30 minutes.
- **410-AC9** Given the gateway is down, then the page says so, the order ends by itself after 30 minutes, and the free listing isn't touched.
- **410-AC10** Given each day's settlement report, then every line matches a payment of ours and the reverse; a difference alerts staff with both sides.
- **410-AC11** (privacy) Given our database and logs, then no card number, UPI PIN or bank password is in them: the gateway's own page takes them.
- **410-AC12** (other tenant) Given another business's order id, then 404.

**Out of scope:** top-ups, auto-debit, cash, payment links sent by staff, paying inside the app.

## 7. ST-403 The Growth plan: a subscription that never renews by itself

**As** a business owner **I want** one price for a fixed time **so that** I reach more customers and am never charged by surprise.
IDs: V2-SUB-01, 03, 07, ENT-02.3, DEC-114, 119, 120. Journeys: V2-J8. Release: R4. It replaces V2-SUB-04 to 06 and the seed plan of `ReqSec/04` §18.

### 7.1 What is sold

One bundle, for 3 or 12 months, at the shop or the service price (§4). It holds: turns in the promoted spots (ST-412), the Verified Plus check (ST-413),
a richer page (more photos, pinned offers), an alert when a customer taps to contact, and a monthly view of what people nearby searched for and didn't
find, in groups of at least 10. Some of these need their own stories first. **The plan page lists only what works on that day.**

### 7.2 The states of a plan

```
NO PLAN --payment confirmed--> ACTIVE --term and added months over--> ENDED --> NO PLAN
NO PLAN --opening offer or trial code--> FREE MONTHS --over--> ENDED
FREE MONTHS --payment confirmed--> ACTIVE (the free days left end)
ACTIVE --cancelled within 7 days, first purchase--> REFUNDED
ACTIVE --we end it, no breach--> ENDED, the unused part is refunded
ACTIVE --bank takes the payment back--> ON HOLD --we win--> ACTIVE   or   --we lose--> ENDED
ACTIVE --business suspended or without an owner--> ACTIVE, its extras hidden, the time runs on
```

One plan at a time for each business. A next plan that is paid for early (Q5) waits as `SCHEDULED`.

### 7.3 Acceptance criteria

**Buying**

- **403-AC1** Given a business that may buy, then the plan page shows both terms side by side: the total price, the last day, what is in it, how the
  results promise differs (§8), the 7-day refund, "does not renew", and what stays free.
- **403-AC2** (error) Given a business that isn't verified, is suspended or has no owner, then it sees why it can't buy, and what to do. The API answers
  422.
- **403-AC3** Given the payment is confirmed on 10 April 2027 at 2:05 pm, then a 3-month plan ends on 10 July 2027 at 2:05 pm, and a 12-month plan on
  9 April 2028 at 2:05 pm: 365 days, not 366 **[Q1]**.
- **403-AC4** Given a main category in a service group, then the service price is shown before anything is bought **[Q9]**. Given the category changes
  during a plan, then the plan stays as bought, and the next one has the new price.
- **403-AC5** Given a price rise is announced, then plans already paid for don't change.

**While it runs**

- **403-AC6** Given an active plan, then the dashboard shows what is running, the last day, the months added, the count of this month (§8) and the
  receipts.
- **403-AC7** Given two businesses that differ only in their plan, then the normal order of results is the same.
- **403-AC8** Given the business is suspended for its own breach, then the extras stop and the time runs on. Given we suspended it by mistake, then the
  lost days are added to a 3-month plan, and paid back in money on a 12-month plan **[Q7]**.
- **403-AC9** Given the business changes owner, then the plan, its vouchers and its receipts stay with the business, and the new owner is told.
- **403-AC10** Given the owner deletes the account or closes the business, then the page first says that the plan stops, whether money comes back, and
  that vouchers are lost.

**The end**

- **403-AC11** Given 14 days and 3 days before the end, then the business is told once each time, with the price for buying again.
- **403-AC12** Given the end, then nothing is charged, the extras are hidden and kept for 90 days **[P]**, the Verified Plus badge stays until its check
  is 12 months old, and the free listing is exactly as before.
- **403-AC13** Given a business that buys again within the 90 days, then its pinned offers and photos are back.
- **403-AC14** Given the last paid month of a 3-month plan is a quiet one, then the added month follows with no gap: the month is counted before the plan
  is ended.

**Buying again**

- **403-AC15** Given a 3-month plan in its last 14 days, then the next 3-month plan can be paid for, and starts when the current one ends, added months
  included **[Q5]**.
- **403-AC16** Given someone wants a 12-month plan while a paid plan is running, then the page names the day from which it can be bought **[Q5] [L]**.
- **403-AC17** Given the business is in its free months, then it is told before paying that the paid plan starts today and how many free days end **[L]**.

**The opening offer**

- **403-AC18** Given a business verified before the first day of sales, when its owner accepts the offer and the terms, then it has 3 free months, with no
  payment details asked. They end by themselves, earn no voucher or added month, and aren't a "first purchase".
- **403-AC19** Given it was accepted once, or the business has used a trial code, then it can't be accepted again **[Q4]**.

**Errors**

- **403-AC20** Given a second purchase while a plan is running or another order is open, outside the cases above, then 409, and no money is taken.
- **403-AC21** Given a manager or an editor, then they can't buy or cancel (403). Given another business's owner, then 404.

**Out of scope:** automatic renewal, a monthly plan, moving from 3 to 12 months during a term, several plans.

## 8. ST-411 The results promise: added months and vouchers

**As** a business owner **I want** something back for a month that brought few customers **so that** I can trust the price.
IDs: DEC-119 item 3, DEC-120 item 4, DEC-121; draft Terms 11; proposed V2-SUB-08 (promise) and V2-SUB-09 (voucher). Release: R4.

### 8.1 The rule in one table

| | 3-month plan | 12-month plan |
|---|---|---|
| A paid month with fewer than 10 customers | One free month at the end | One voucher for the next 12-month plan |
| Worth | A month of the same plan | The plan's list price on the day it was bought, divided by 12, rounded up: ₹417 or ₹834 |
| At most | 3, so 6 months in all | 3, so ₹1,251 or ₹2,502 |
| Use it by | It follows by itself | 60 days after the plan ends |
| Money | Never | Never |

A **customer** is a signed-in person who taps Call or Directions on the listing, from a paid spot or not. Each counts once in a plan month, however often
they tap. WhatsApp taps, the business's own people, our staff and invalid taps never count. Free months (added, opening offer, trial) earn nothing.

### 8.2 Counting customers without knowing them

Today's record of taps has no customer in it, and must stay that way. **Designed and reviewed, waiting for the lawyer:** for a business with
a paid plan, a tap also stores a one-way mark made from the customer, the business and the plan month, with a secret key for that month. The same customer
gives the same mark in that month, and no link to another month or business. Marks and key are deleted when the month is settled, or 60 days later if it
had 10 customers or more; only the number stays. The Privacy Notice names it first **[L]**. The design:
[ST-411-counting-customers.md](../../design/ST-411-counting-customers.md).

### 8.3 The life of a voucher

```
EARNED --order opened for a 12-month plan--> HELD --payment confirmed--> USED
HELD --order fails or ends--> EARNED (same last day)
EARNED --60 days after the plan's end--> LAPSED
USED --that plan is refunded in full--> EARNED (same last day, and never less than 14 days) [Q12]
EARNED or HELD --fraud, or the bank took the plan's payment back--> CANCELLED
```

### 8.4 Acceptance criteria

**Counting**

- **411-AC1** Given 9 customers in a paid month, then the promise applies. Given 10, it doesn't. Given one customer who taps 12 times, that is 1.
- **411-AC2** Given the same customer in two plan months, then they count in both.
- **411-AC3** Given a tap one second before the month ends, and another one second after, then each counts in its own month.
- **411-AC4** Given the month is running, then the dashboard says "Fewer than 10 so far", then the number from 10 on, as of the end of yesterday **[Q8]** (DEC-130). It never
  says who.
- **411-AC5** Given a month closes, then within 3 days the dashboard and a message say whether something was earned, and its last day.
- **411-AC6** Given our fault or our switch hid the listing in a month, then the promise still applies to it. Given the listing was hidden for more than 7
  days because of the business's own breach, or because it marked itself closed, then the month earns nothing, and the page says why **[P] [L]**.

**Added months**

- **411-AC7** Given a 3-month plan from 10 April 2027 with two quiet months, then it ends on 10 September 2027 and not on 10 July. A third makes it 10
  October. The added months earn nothing.

**Earning a voucher**

- **411-AC8** Given a 12-month plan with quiet months 2, 5, 6 and 11, then months 2, 5 and 6 each give a voucher. Month 11 gives nothing, and the message
  says that 3 is the most.
- **411-AC9** Given the plan has just ended and month 12 isn't counted yet, when the owner opens the order summary, then month 12 is counted first. A
  voucher from it is in the price.
- **411-AC10** Given the plan was bought with a coupon, or the price has changed since, then the voucher is still a twelfth of the list price of the day it
  was bought.

**Using it**

- **411-AC11** Given a shop with 3 vouchers that buys a 12-month plan, then the summary shows ₹4,999, three lines of −₹417 and ₹3,748 to pay, without a
  code to type.
- **411-AC12** Given vouchers and a 3-month plan in the basket, then the page says before payment that vouchers work only on the 12-month plan, and on which
  day they lapse.
- **411-AC13** Given a plan that ended on 9 April 2028, then its vouchers can be used until 8 June 2028, 11:59 pm. An order opened before that moment keeps
  them, even if the payment is confirmed after it.
- **411-AC14** Given the payment fails or the order ends, then the vouchers are free again at once, with the same last day.
- **411-AC15** Given two orders at the same time, then a voucher is used once.
- **411-AC16** Given a business that became a service after it earned ₹417 vouchers, then they work on the service's 12-month plan, at ₹417 each **[P]**.

**The end of a voucher**

- **411-AC17** Given 14 days before the last day, then the business is told once **[Q12]**.
- **411-AC18** Given the last day passes, then the voucher is shown as lapsed, and nothing is owed.
- **411-AC19** Given we had switched off the sale of the plan on some of the 60 days, then that many days are added **[Q12]**.
- **411-AC20** Given a request to pay a voucher out, to move it to another business or to use it for something else, then no; the page says so before the
  plan is bought.

**Corrections**

- **411-AC21** Given the business asks about a count within 60 days of the month being settled (DEC-130), then it gets an answer with the number of customers and of taps, figures under 10 shown as in AC4,
  within 7 days, and never who they were.
- **411-AC22** Given a recount lowers a month to 9 or fewer, then the voucher or month is given late. If the next plan is already bought, the voucher works
  until 60 days after that plan ends **[Q11]**.
- **411-AC23** Given a recount raises a month to 10 or more, then what we already gave stays, except after fraud **[P]**.

**Out of scope:** a promise for free listings, vouchers as gifts, a voucher code to type.

## 9. ST-404 Coupon codes

**As** a billing admin **I want** to make single-use codes **so that** we can win shops in person, at a market or through a partner.
**As** a business owner **I want** to type a code and see what it gives before I say yes.
IDs: V2-CPN-01 to 10, D040, DEC-129. Journeys: V2-J9. Release: R4.

### 9.1 What is in the first version

| In | Later |
|---|---|
| **Free trial:** the Growth plan free for a number of days, 90 at most, no payment details | Credit codes: with the prepaid balance |
| **Discount:** a percentage or rupees off **one** purchase, 50 % at most **[Q3]** | Codes for a single feature |
| Codes made in batches, each used once | One shared code such as `LAUNCH500` |
| For businesses only | For customers at a shop |

A coupon is not a voucher. A **coupon** is a code that we hand out to win a business. A **voucher** is earned by a plan and has no code.

### 9.2 The life of a campaign and of a code

```
Campaign: DRAFT --> WAITING FOR APPROVAL --second admin--> ACTIVE <--> PAUSED --> ENDED
Batch:    BEING MADE --> READY --downloaded once--> EXPORTED        READY or EXPORTED --> REVOKED
Code:     ISSUED --discount, order opened--> HELD --payment confirmed--> USED
          HELD --order fails or ends--> ISSUED        ISSUED --trial confirmed--> USED        ISSUED --> REVOKED
```

`HELD` is new: `ReqSec/04` §19 has no step between typing a discount code and paying.

### 9.3 Staff: making codes

- **404-AC1** Given a billing admin, then a campaign has a name, a purpose, the kind, its size (days, percent or rupees), which plans it is for (shop or
  service, 3 or 12 months), first and last day (12 months apart at most), and the terms the business will read. A size over the limit is refused.
- **404-AC2** Given the admin who made it, when they try to approve it, then 403 `coupon.second_approver_required`. Approving and making codes need a
  fresh sign-in check.
- **404-AC3** Given an active campaign, then its size, kind and plans can't be changed: a change is a new campaign. Its end can be brought forward.
- **404-AC4** Given a batch of 1 to 10,000 codes (100,000 a campaign), then each is unique, can't be guessed, and reads `XXXX-XXXX-XXXX` without the letters
  I, L, O and U; the last sign catches a typing mistake.
- **404-AC5** Given a ready batch, then the list can be downloaded once, with a fresh check and an audit entry. A second try is 409
  `coupon.batch.already_exported`. After it we keep only a one-way mark of each code and its last 4 signs.
- **404-AC6** Given codes are lost or leaked, then staff revoke one code or all unused codes of a batch. What was already used stays.
- **404-AC7** Given a campaign, then staff see how many codes were made, used, revoked and left, the rupees of discount given, and how many trials became
  paid plans.

### 9.4 The business: using a code

- **404-AC8** Given "Have a code?" on the plan page, when the owner types a code, in small letters or without the dashes, then it is read the same way; a
  typing mistake is said at once.
- **404-AC9** Given a good code, then a preview shows what it gives, until when, and the terms. Nothing is used up by looking. A business with vouchers
  is told that their last day doesn't move.
- **404-AC10** (trial) Given the owner says yes, then the free days start at once, no payment details are asked, and the last day is shown. 7 days and 1 day
  before it, the business is told. At the end nothing is charged.
- **404-AC11** (trial) Given the free days, then they earn no added month or voucher, and a later purchase is still a first purchase with the 7-day refund.
- **404-AC12** (discount) Given a 20 % code and a 12-month shop plan, then the summary shows ₹4,999, "Code …7K2M −₹1,000" and ₹3,999 to pay. The code is used
  only when the payment is confirmed.
- **404-AC13** (discount) Given the payment fails or the order ends, then the code can be used again.
- **404-AC14** (discount) Given the campaign ends or the code is revoked while an order is open, then that order keeps its price.
- **404-AC15** Given vouchers and a discount code, then the page shows both totals, the lower one chosen, and says what happens to the vouchers **[Q2]**.
- **404-AC16** Given one business has used a code of a campaign, then another code of that campaign is refused. Given it has had free months of any kind,
  then a trial code is refused **[Q4]**.

### 9.5 When a code is refused

| What is wrong | What the business reads | API |
|---|---|---|
| Unknown, mistyped or revoked | "We don't know this code. Check it and try again." | 422 `coupon.invalid` |
| The campaign is over, paused or hasn't begun | "This code can't be used now." | 422 `coupon.expired` |
| Already used | "This code has been used." | 409 `coupon.already_redeemed` |
| This business used this campaign before | "You've already used this offer." | 409 `coupon.campaign_limit_reached_for_business` |
| Not verified, suspended, no owner | Why, and what to do | 422 `coupon.not_eligible` |
| For another plan; a plan is running; free months were had | Which plan it is for, or from which day it works | 422 `coupon.not_applicable` |
| Too many tries | "Too many tries. Try again later." | 429 |

The design checks these error names against `ReqSec/03` §4.2 before code. A refused code is never used up.

- **404-AC17** Given 5 wrong codes in an hour by one person, or 20 in a day for one business, then 429, with a limit for each internet address too. Unknown
  and revoked codes get the same answer, so nobody can search for real ones.
- **404-AC18** Given two businesses that confirm one code in the same moment, then one gets it and the other reads that it has been used.
- **404-AC19** Given a double tap, then one use and the same answer twice.

### 9.6 What a code never does

- **404-AC20** Given two equal businesses, one of which uses a code, then their place in the normal results, their verification and their reviews stay the
  same. A code is never money, never paid out and never moved.

### 9.7 What the Terms must say first **[L]**

A section on coupon codes (they aren't in the draft); that prices may differ by an offer (13.10 says they don't); how a discount is shown next to the
usual price (13.11); that a business may choose a code in place of its vouchers; that a refund is what was paid, not the list price; that a code isn't
given back when the business itself cancels; and whether a code handed out in person is an offer to the public.

**Out of scope:** credit codes, feature codes, shared codes, codes for customers, selling codes.

## 10. ST-405 Receipts and invoices

**As** a business owner **I want** a correct paper for each payment **so that** my accounts are right.
IDs: PAY-V2-03; draft Terms 14. Release: R4. All of it is **[A]** until the accountant has answered.

- **405-AC1** Given a confirmed payment, then a receipt is in the dashboard at once: our company's name and address, the business, what was bought, the
  term, the list price, each discount, the amount paid, the time and the gateway's reference.
- **405-AC2** Given we aren't registered for GST, then the receipt shows no GST and says that it isn't a tax invoice. Prices are the same.
- **405-AC3** Given we are registered, and the rate is 18 %, then a tax invoice shows the tax inside the price: of ₹4,999, ₹4,236.44 and ₹762.56 GST. With
  three vouchers, of ₹3,748, ₹3,176.27 and ₹571.73. The tax is on what is paid, not on the list price.
- **405-AC4** Given invoice numbers, then they follow one another in the financial year, with no gap and none twice, also when two are made at once.
- **405-AC5** Given the business gave its GSTIN before paying, then it is on the invoice. A badly formed one is refused with a reason.
- **405-AC6** Given a refund, then a paper for the refund names the first one. An issued paper is never changed.
- **405-AC7** Given a trial or an added month, then there is no invoice.
- **405-AC8** Given the account is deleted, then the papers stay as long as tax law asks, and nobody uses them for anything else.
- **405-AC9** (other tenant) Given another business's receipt, then 404.

**Out of scope:** paying later on a monthly bill, statements of the prepaid balance.

## 11. ST-406 Refunds and bank disputes

**As** a business owner **I want** my money back quickly when I am due it **so that** buying is safe.
IDs: V2-REF-01 to 03, DEC-119; draft Refund Policy. Release: R4.

| Case | What comes back | Who starts it |
|---|---|---|
| First purchase, cancelled by the end of the 7th day after paying | All that was paid | The owner, one button |
| The same, later; or a second plan | Nothing. The plan runs on | |
| We end the plan without a breach, stop the service, or can't keep the plan working | The unused part | We do, without being asked |
| We make the Terms worse during the term, and the owner says no | The unused part | The owner's answer |
| The law asks for it | What the law says | We do |
| Paid twice, or what was bought can't be given | All of that payment | We do |
| We lost days on a 12-month plan **[Q7]** | Those days | We do |
| We end it for fraud or a breach | As the lawyer decides **[L]** | Staff, two people |

**The unused part** is the price paid, times the paid days left, divided by all paid days. A shop's 12-month plan of ₹4,999, ended by us after 100 days:
265 of 365 days, ₹3,629.41. Bought with three vouchers for ₹3,748: ₹2,721.15, and the vouchers don't come back, as the plan was partly used.

- **406-AC1** Given a first plan paid on 10 April, then "Cancel and refund" works until 17 April, 11:59 pm, in no more steps than buying, without a reason.
  The plan stops at once.
- **406-AC2** Given that refund, then the money is sent within 7 days to the card or UPI it came from, and the business sees "sent" with the reference.
- **406-AC3** Given a business that was refunded once, when it buys again, then that is not a first purchase, and the summary says so before payment.
- **406-AC4** Given a discount code on that plan, then the ₹3,999 that was paid comes back, not ₹4,999. The code stays used when the business cancelled, and
  can be used again when we were the reason **[P]**.
- **406-AC5** Given the plan came after a free trial, then the trial doesn't come back.
- **406-AC6** Given the Verified Plus badge was given through that plan, then it stays **[P]**.
- **406-AC7** Given the gateway refuses or can't refund, then staff are alerted, and the business can name an account of its own for the money.
- **406-AC8** Given a refund is asked for twice, or the gateway reports it twice, then it is paid once.
- **406-AC9** Given staff start a refund over a set amount or for a reason outside the table, then a second person approves it, and both are in the audit
  log.
- **406-AC10** (bank dispute) Given the bank takes the payment back, then the plan goes on hold with its extras off, no penalty is added, and the free
  listing stays.
- **406-AC11** Given we win the dispute, then the plan goes on to its first end date. Given we lose, then the plan ends, and the vouchers it earned are
  cancelled **[P]**.
- **406-AC12** Given a refund and a bank dispute for the same payment, then the money goes back once.
- **406-AC13** Given a refused request, then the reason and the way to the Grievance Officer are in the answer.

**Out of scope:** refunds of the prepaid balance (ST-401).

## 12. ST-412, ST-413 and ST-414: the rest of stage B

These are complete enough to plan with. Each gets its own design before code.

### ST-412 Promoted spots in turns

**As** an owner with a Growth plan **I want** my listing in the marked spots for searches that fit it **so that** more customers see it.
IDs: DEC-114 items 1, 2 and 4, INV-02. Release: R4.

- **412-AC1** Given a search, category or area page, then at most 2 spots stand above the normal results, each marked "Ad" in words, also for a screen
  reader, and shown only for a match in an area the business serves.
- **412-AC2** Given more businesses than spots, then each gets an equal chance over time, whatever plan length or coupon it has.
- **412-AC3** Given a promoted business, then its place in the normal results is the same as without the plan, and it may show in both.
- **412-AC4** Given no plan, or a business whose plan ended or is on hold, or that is suspended, closed or without an owner, then no spot within 5
  minutes.
- **412-AC5** Given funeral services, a restricted category, suggestions, "Did you mean" or "Most searched near you", then never an ad.
- **412-AC6** Given nobody fits, then no empty box. Given the ads fail or are slow, then the normal results come as fast as without them.
- **412-AC7** Given the business's report, then it shows each day's times shown, opened and contacted, with figures under 10 as "fewer than 10".
- **412-AC8** Given a home-visit business, then its spot shows no address and no distance (LOC-05.1).

### ST-413 Verified Plus

**As** any verified business **I want** a deeper check **so that** customers see what was checked.
IDs: DEC-119 item 2, DEC-120 items 1 and 2. Release: R4.

- **413-AC1** Given a plan, then the check costs nothing more. Without one it is about ₹299 once, a setting, paid through ST-410.
- **413-AC2** Given the check passes, then the badge says what was checked and when, including the trade's licence where one is needed. It never says
  "trusted", "premium" or "top".
- **413-AC3** Given the check fails, then the business is told why and what it can send again. Paying never decides the result.
- **413-AC4** Given 12 months since the check, then the badge goes, unless it was done again. The business is told 30 days before **[P]**.
- **413-AC5** Given the address, the owner or the licence changes, then staff look again before the badge stays **[P]**.
- **Still for the owner:** is the ₹299 returned when the check wasn't started or isn't passed, and is it paid again each year?

### ST-414 Set-up service

**As** an owner without time **I want** someone to build my catalog, take photos and bring a QR kit. IDs: DEC-119 item 6. Release: R4.

- **414-AC1** Given the page, then it names the price, what is done, and when; payment only through ST-410, never cash.
- **414-AC2** Given a cancellation before the visit, then all of it comes back. Given we don't come, the same **[P]**.
- **414-AC3** Given the work is done, then the owner checks and publishes it: the agent never publishes or confirms a price for the owner.
- **Still for the owner:** the price, and who does the visits.

## 13. Every voucher and coupon case

For the builder and the tester: one line, one test. **V** is a voucher, **C** a coupon.

| # | Case | What happens | Rule |
|---|---|---|---|
| 1 | V: no quiet month | No voucher | 411-AC1 |
| 2 | V: exactly 9, exactly 10 customers | One; none | 411-AC1 |
| 3 | V: a fourth quiet month | Nothing more; said so | 411-AC8 |
| 4 | V: the last month is quiet and the owner buys at once | Counted first, then in the price | 411-AC9 |
| 5 | V: 1, 2 or 3 on a shop's plan | ₹4,582, ₹4,165, ₹3,748 | 411-AC11 |
| 6 | V: 1, 2 or 3 on a service's plan | ₹9,165, ₹8,331, ₹7,497 | 411-AC11 |
| 7 | V: buys the 3-month plan | Not used; warned before paying; may lapse | 411-AC12 |
| 8 | V: day 60 at 11:58 pm; a minute after midnight | Works; lapsed | 411-AC13 |
| 9 | V: lapses while the payment is on its way | Still used: the order was opened in time | 411-AC13 |
| 10 | V: payment fails on the last day | Free again, and lapses that night | 411-AC14 |
| 11 | V: two tabs | Used once | 411-AC15 |
| 12 | V: the price has gone up or down since | The voucher keeps its rupees | 411-AC10 |
| 13 | V: shop became a service | Keeps its rupees, works on the new plan | 411-AC16 |
| 14 | V: the offer was withdrawn after the plan was bought | Still earned and usable | 409-AC6 |
| 15 | V: the offer was withdrawn before the plan was bought | That plan earns none; its page never named it | 409-AC6 |
| 16 | V: plan sales are switched off during the 60 days | Those days are added | 411-AC19 |
| 17 | V: the plan bought with it is refunded in full | It comes back, same last day, at least 14 days **[Q12]** | §8.3 |
| 18 | V: that plan is refunded in part | It doesn't come back | §11 |
| 19 | V: the plan that earned it ends early, no breach | 60 days from the real end **[Q10]** | §3 Q10 |
| 20 | V: fraud, or the bank took the payment back | Cancelled | 406-AC11 |
| 21 | V: new owner | Stays with the business | 403-AC9 |
| 22 | V: the business is suspended or without an owner in the 60 days | It can't buy, and the days run on. A suspension that was our mistake adds its days **[Q12]** | §3 Q12 |
| 23 | V: account deleted or business closed | Gone, and said before | 403-AC10 |
| 24 | V: asks for cash, or to give it away | No; said before buying | 411-AC20 |
| 25 | V: a recount finds it late | Given late; a longer last day if the next plan is bought | 411-AC22 |
| 26 | V + C: both on one purchase | One of the two, both totals shown | 404-AC15 |
| 27 | V + C: a trial code is used during the 60 days | The days run on, and the preview says so | 404-AC9 |
| 28 | C: looked at, not used | Still good | 404-AC9 |
| 29 | C: discount, the payment fails | Good again | 404-AC13 |
| 30 | C: the money arrives after the order ended, and the code or voucher was used elsewhere | The late order keeps its price; staff see it in the report | 410-AC7 |
| 31 | C: revoked or ended while the order is open | The order keeps its price | 404-AC14 |
| 32 | C: two businesses at once | One gets it | 404-AC18 |
| 33 | C: a second code of the same campaign | Refused | 404-AC16 |
| 34 | C: trial after the opening offer, or the reverse | Refused, and why | 404-AC16 |
| 35 | C: a trial code while a plan is running | Refused, with the day from which it works; the code isn't used up | §9.5 |
| 36 | C: a discount code on a next plan that may be bought early (Q5) | Works, like any purchase | 403-AC15 |
| 37 | C: buys during the trial | The paid plan starts today; the free days left end, said before paying | 403-AC17 |
| 38 | C: the trial ends | Nothing charged; the free listing as before | 404-AC10 |
| 39 | C: cancels in the 7 days after a discount | What was paid comes back; the code doesn't | 406-AC4 |
| 40 | C: the business loses its verification after using it | What was given goes on, the extras hide while it is unverified | V2-CPN-09 |
| 41 | C: a discount over 50 % | Can't be made | 404-AC1 |
| 42 | C: a list of codes leaks | Unused codes are revoked; used ones stay | 404-AC6 |
| 43 | C: codes switched off during a trial | The trial goes on | 409-AC7 |

## 14. Messages to the business

Each is in the dashboard. On WhatsApp only with the business's yes and an approved template (ST-094); an account has no email address today.

| When | What it says |
|---|---|
| Payment confirmed, failed, or arrived late | What was bought and its last day; or that it isn't bought and what happens to any money taken |
| 14 and 3 days before a plan ends | The last day, "nothing will be charged", the vouchers ready to use |
| A paid month closes | Ten or more customers; or what was earned and its last day |
| 14 days before a voucher lapses | The rupees, the last day, and that it works only on the 12-month plan |
| 7 days and 1 day before a trial ends | The last day, and "nothing will be charged" |
| A refund is accepted, sent, or has failed | The amount, the reference, what to do |
| A plan is on hold, or a switch affects it | Why, and what stays |

## 15. How it is tested

- **The clock and the gateway are stand-ins** in tests, so a year passes in a second and each answer of the gateway can be given late, twice or never.
- **Each line of §13 is a test** that cites its rule. The dates: 31 January, 29 February 2028, the end of a month, and midnight in India.
- **At the same moment:** two orders, two codes, a refund with a dispute, a voucher's last second.
- **Money:** the sum of payments, refunds and papers agrees to the paisa after every run. The ranking test stays green with plans, codes and vouchers in the
  data.
- **Before the first sale [P]:** four weeks with the switches on for test businesses only, no difference in the daily settlement check, and one real
  payment and refund of our own.
