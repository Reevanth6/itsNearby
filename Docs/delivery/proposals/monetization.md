# Proposal: how PeekNear earns money, and the decisions that needs

**Status:** PROPOSED. Not approved. Nothing here changes a requirement until the owner decides (§12) and the
decision is recorded in `Docs/decision-log.md`.
**Date:** 2026-12-31
**Prepared as:** a decision pack for the owner. Sources: the requirements (`ReqSec/04` above all), the decision log,
the code on `main`, and the research in [monetization-research.md](monetization-research.md) (findings MF-01 to
MF-20, each with its sources and what could not be verified). Not yet reviewed by the architect or security-privacy
roles: those reviews belong to the design of the first story that builds any of this.

## 1. The short version

1. **Keep the model already approved** (D031, D039): every business lists free, for good; an optional paid plan adds
   tools and capacity. Money never changes the order of search results (INV-02).
2. **Earn from businesses in two ways:** a paid plan first, then clearly labelled "Sponsored" spots that sit outside
   the ranked list. Customers never pay.
3. **No advertising network** (Google AdMob or AdSense) for now. At this size it earns a few thousand rupees a month,
   and it would break the Privacy Notice as published.
4. **Start charging on conditions, not on a date:** the firm exists and can invoice, businesses can see what the
   listing brings them, enough businesses are active, and the paid tools are built. The earliest that can be true is
   Q2 2027 (R4).
5. **Sell on the website only**, as one prepaid payment for 3 or 12 months, through a payment gateway (Razorpay first
   choice, Cashfree second). Selling inside the Android app would cost 15 %.
6. **Staff get one master switch and one switch per income stream**, changed in the admin console. Switching off
   stops new sales at once and never takes away what a business has paid for.

What early charging can and cannot do: on the big local platforms only 1 to 6 % of listed businesses pay (MF-20).
With 1,000 listings that is 10 to 60 payers. The first year of charging tests what businesses will pay for; it will
not fund the product.

## 2. What is already fixed

These are approved and this proposal keeps every one of them.

| Rule | Where |
|---|---|
| A free business listing is permanent. Listing, being found and being contacted are never removed, hidden or reduced for non-payment. | 04 INV-01; 01 INV-10 |
| Purchases, plans and balances never influence search ranking. Search has no access to billing data, and a test enforces it. | 04 INV-02; D010; SRCH-04.1 |
| Only businesses pay the platform. No customer payments, booking, checkout or chat. | 04 INV-11; D001 |
| The model is a free tier plus an optional monthly plan, with pay-per-use credits on top. | D031, D032, D039 |
| No customer-visible "Premium" or "Pro" badge. | V2-SUB-07 |
| Sponsored content may exist only as a separate slot labelled "Sponsored" that never alters the organic order. The policy is still open. | 01 ENT-02.4; 02 UX-INV-03; OD-08 |
| A plan starts only on a confirmed payment; auto-renewal is opt-in; when a plan ends the business returns to FREE and nothing is deleted. | V2-SUB-03..06 |
| Real payments stay off until a legal, tax and GST sign-off. | 04 §2, `wallet.live_payments` |
| Plans, credits and coupons are planned for R4 (Q2 2027), entitlements for R3. | 06 ADR-01; backlog ST-305, ST-401..408 |

**Promises already published** (they bind any choice below):

- "For businesses" page: "Free, and stays free… up to 5 branches"; "Nobody can pay to appear above you… If we offer
  paid plans later, they won't change that order"; "No commission" (`web/src/lib/copy-business.ts`).
- FAQ: "Can a business pay to come first? No"; "Does PeekNear charge me? No" (`web/src/lib/copy-profile.ts`).
- Terms: "a directory: we do not sell, deliver, book or take payment for anything".
- Privacy Notice: location is used "only while you search"; the only outside parties named are the hosting and
  messaging providers; "We do not sell your data".

**Not built yet:** the billing and plan modules are empty shells; switches are settings in a configuration file,
all off, with no staff screen (that part of ST-081 is paused until after the launch); businesses have no screen
showing how many people tapped Call or Directions on their listing (ST-063, after the launch).

## 3. The numbers that frame the decisions

| Fact | Figure | Source |
|---|---|---|
| Running cost | ₹16,000 to ₹41,000 a month (hosting ₹11–16 thousand, sign-in codes ₹5–25 thousand) | 06 ADR-10 |
| Share of listed businesses that pay | Justdial 1.14 %, IndiaMART 2.4 %, Yelp 5.9 % | MF-20 |
| What local businesses pay elsewhere | Justdial about ₹1,600–1,750 a month per paid campaign; IndiaMART from ₹4,000 a month; Meta Verified from ₹639 a month | MF-15 |
| Gateway fee | about 2 % plus GST on the fee: ₹118 on ₹4,999, ₹35 on ₹1,499 | MF-01 |
| Selling inside the Android app | 15 % to Google (11 % plus the gateway with a second billing system); no link out to a web checkout in India | MF-09 |
| Income from an ad network | about ₹1,300 to ₹6,600 a month per 1,000 daily users (an estimate from third-party ranges) | MF-12 |
| GST registration | needed above ₹20 lakh a year: about 334 businesses at ₹499 a month | MF-17 |

Worked out from these (estimates):

- One paying business brings about ₹407 a month on a yearly payment of ₹4,999, and about ₹488 on ₹1,499 a quarter,
  after the gateway fee.
- Covering the running cost needs 33 to 101 paying businesses. At a 2 % paying share that is 1,650 to 5,050
  owner-managed businesses; at 5 %, 660 to 2,020.
- An ad network would need roughly 2,400 to 31,500 daily users to cover the same cost.

## 4. Every way to earn, and a verdict on each

| # | Stream | Who pays | Fits the rules? | Verdict |
|---|---|---|---|---|
| 1 | Paid plan (more capacity, tools, insight) | Business | Yes: D039 | **Yes, first** |
| 2 | Sponsored spots, labelled, outside the ranked list | Business | Yes, once OD-08 is closed | **Yes, second** |
| 3 | Pay-per-use credits and a prepaid wallet | Business | Yes: D032, D033 | **Later**: it adds a ledger, refunds and a legal question on stored value (MF-19) for little early income |
| 4 | Monthly invoice for chains (postpaid) | Business | Yes: D033 | **Later**, with the first chain that asks |
| 5 | Paid set-up help (staff build the catalog and photos for a fee) | Business | Yes | **Not now**: it sells the founder's hours; look again if field visits show demand |
| 6 | A brand sponsoring a category or area page | Brand | Only under the sponsored rules of §7 | **Later**, at city scale |
| 7 | Ad network (AdMob, AdSense) | Advertiser | No: breaks the Privacy Notice, the pilot's "no new company gets users' data" (DEC-080) and the site's security policy (DEC-094) | **No for now** (§7.3) |
| 8 | Customers pay to remove ads | Customer | No: INV-11, D001, the Terms | **No** (§7.4) |
| 9 | Paying for a higher place in results | Business | No: INV-02, D010, the public promise | **Never** |
| 10 | Paid "verified" or "trusted" badges, or faster verification | Business | No: verification means ownership was checked | **Never** |
| 11 | Selling leads, calls or customers' phone numbers | Business | No: INV-07, the Privacy Notice | **Never** |
| 12 | Selling users' data or reports built from it to outsiders | Third party | No: "We do not sell your data" | **Never** |
| 13 | Commission on sales | Business | No: D001 (no transactions) | **Never** in this product |
| 14 | Other businesses' ads on a business's own page | Business | Doubtful: "never degraded" (INV-01) | **Never**, for free and paying businesses alike |

## 5. How free business accounts work

The free account is the product, not a trial. A business with one shop should never need to pay.

**Free, permanently:** the verified listing; being found in search with the same ranking rules as everyone; hours,
live status and contacts; products and services with prices and stock; the shop's own deals; reviews and replies;
reports; the weekly count of taps on Call and Directions (ST-063); notifications.

**Free limits (provisional, each a setting):**

| Limit | FREE | Enforced in code today |
|---|---|---|
| Branches per business | 5 | Yes |
| Offers per branch | 1,000 | Yes |
| Catalog items per business | 5,000 (a safety cap, not a plan limit) | Yes |
| Staff accounts | 10 | Not built (ST-102) |
| Imports a month | 20 | Not built (R2) |
| AI image clean-ups a month | 100 or 200: the documents disagree | Not built (R2) |
| Analytics history | 90 days | Not built (R2) |

**When a paid plan ends** the business returns to FREE: everything stays public and nothing is deleted; editing
above the free limits is paused until it fits or pays again (V2-SUB-05).

**Two mismatches to fix:** `ReqSec/04 §18.3` says 10 free branches where every other document, and the public page,
say 5; the free AI quota is 100 in 01 and 05 and 200 in 03 and 04.

## 6. Paid plans: what can be sold, and the levels

### 6.1 What a plan may and may not contain

- **May:** more branches, offers, staff, imports and AI clean-ups; longer analytics history; demand insight ("what
  people near you searched for and didn't find", in groups of at least 10, ANA-01.2); exports; scheduled offers and
  deals; days in a sponsored spot (§7).
- **Never:** ranking, visibility, verification or its speed, how reviews are handled, any badge customers see, the
  weekly count of contact taps, exporting one's own data.

Under the no-pay-for-rank rule the list of things a single small shop will pay for is short: insight, time-saving
tools and sponsored spots. That is why the paying share is planned at 1 to 2 %, not Justdial's kind of sale.

### 6.2 Possible levels

| Level | For | Price idea | Adds |
|---|---|---|---|
| FREE | Every business, for good | ₹0 | §5 |
| PLUS | One shop that wants more customers | about ₹199 a month | Demand insight, a year of history, scheduled offers and deals, a few sponsored-spot days |
| PRO | Several branches or a large catalog | ₹499 a month (the provisional price, V2-OI-10) | Up to 50 branches, 5,000 offers a branch, 50 staff, larger import and AI allowances, exports, all of PLUS |
| BUSINESS | Chains, 50 branches and more | By quote, monthly invoice (D033) | Custom limits, a GST invoice each month |

**Recommended:** build for several levels (the requirements already allow it, V2-SUB-06), and **open with one paid
plan, PRO**. Decide on PLUS once it is clear which PRO tools single shops use, and add BUSINESS when the first chain
asks.

### 6.3 Price and term

- **Prepaid terms, no monthly auto-debit at the start:** ₹1,499 for 3 months or ₹4,999 for 12 months (two months
  free). A small monthly debit is the costliest and least reliable payment to collect in India: each debit has a
  flat fee, may be tried at most four times, and the bank reminds the payer a day before that they can opt out
  (MF-02, MF-07, MF-08). Add a monthly auto-renewing option later, on written fee quotes.
- **The price shown is the price paid**, GST included once the firm is registered (no added lines at checkout, MF-16).
- **Cancelling:** any time; the plan runs to the end of the paid term. A first purchase is refunded in full within
  7 days. Auto-renewal, when it exists, is opt-in and as easy to stop as to start. A free trial takes no payment
  details (MF-16).
- **Founding offer:** every business verified before plans go on sale gets PRO free for 12 months from that day,
  then returns to FREE unless it chooses to pay. It rewards the pilot's shops and shows which tools get used.

## 7. Ads

### 7.1 Where a paid spot could go

| Place | Verdict | Why |
|---|---|---|
| A "Sponsored near you" strip on the home screen | **Yes** | The home is not a ranked list, so nobody is pushed down |
| A "Sponsored" strip after the search results, and on category and area pages | **Yes** | Outside the ranked list, so the public promise holds word for word |
| A card inside the ranked list (for example after the third result) | **No, unless the public promise is reworded** | It would appear above lower organic results: "Nobody can pay to appear above you" |
| The top of the results | **Never** | Pay-for-place |
| Another business's profile page | **Never** | §4 row 14 |
| "Most searched near you", suggestions, "Did you mean" | **Never** | DEC-027 item 6; these must stay neutral |
| Messages to customers (WhatsApp, push) on a business's behalf | **No** | Customers gave their number to sign in, not for marketing |

### 7.2 Rules for sponsored spots (this would close OD-08)

1. Always marked "Sponsored", in the customer's language, where the customer sees it (MF-16).
2. Never changes the organic order or score; shown in its own strip (INV-02, ENT-02.4).
3. Chosen by what was searched and where, never by who the customer is. No personal data is used or shared.
4. Only verified, owner-managed businesses in good standing; none in restricted or sensitive categories (funeral
   services, 08 §5 Q14); a spot stops when the listing becomes unmanaged (V2-LIF-03.3).
5. At most one strip a page, and the business must serve the searched area and category.
6. A published price, bought by the business itself on the website, stopped in one tap. No sales calls, no yearly
   lock-in: that is the visible difference from what shop owners know today (MF-14).
7. The buyer sees how often the spot was shown and tapped, as totals.

Sponsored spots are worth buying only once an area has enough searches, so they come after plans (§8).

### 7.3 Advertising networks (Google AdMob, AdSense)

Not recommended now.

- **Little money:** about ₹1,300 to ₹6,600 a month per 1,000 daily users (MF-12).
- **It breaks what is published:** the ad software sends the phone's advertising ID, a location worked out from
  the network address and in-app activity to Google by default (MF-13). The Privacy Notice names no such party, the
  pilot rule is that no new company gets users' data (DEC-080), and the site's security policy admits no outside
  images or frames (DEC-094).
  Users would have to be asked to consent again.
- **It costs speed and trust:** the page-weight and start-up targets (UX-WEB-10, NFR-04) have no room for it, and the
  product's pitch against cluttered directories is that it is clean.

Look again at 25,000 daily users, or if plans and sponsored spots have not covered costs a year after they start.

### 7.4 Ad-free accounts

- **For customers:** with no ad network there is nothing to remove, so there is nothing to sell, and "customers never
  pay" stays true (INV-11). If network ads are ever added, an ad-free plan bought in the Android app must go through
  Google's billing at 15 % (MF-09). No local-search app selling one was found (MF-15).
- **For businesses:** a business's page carries no one else's ads, whether it pays or not. That is a promise to
  every business, not a paid feature.

## 8. When to start charging

Charging starts when **all** of these hold, not on a date:

1. **The firm can take money:** the legal entity is decided (launch blocker C7), it has a current account, and a
   chartered accountant and the lawyer have signed off the tax treatment and the paid-plan terms.
2. **Businesses can see the value:** the weekly count of contact taps has been live for at least 8 weeks.
3. **Enough businesses are active:** at least 300 verified, owner-managed businesses, and at least 100 of them with
   10 or more contact taps in a week (10 is the smallest number the privacy rule lets us show, ANA-01.2).
4. **There is something worth paying for:** the paid tools exist (staff accounts R1, import and analytics R2, plan
   limits R3).
5. **The billing has run silently for 4 weeks** with no mismatch (04 §14 item 5).

| Stage | What is on | Roughly when |
|---|---|---|
| 0 | Everything free. Measure contact taps. In the dashboard, a "paid extras are coming, which would you use?" question that takes no money | Now to the public launch |
| 1 | The staff switches and silent billing; the founding offer announced | R3 |
| 2 | PRO on sale, website only, prepaid | When the five conditions hold; earliest Q2 2027 |
| 3 | Sponsored spots, in areas with enough searches | After stage 2 has run for a quarter |
| 4 | Credits, monthly invoices for chains, a monthly auto-renewing plan | When demand shows |

## 9. Staff control: switching monetization on and off

**Today:** switches are lines in a configuration file, all off; changing one needs a restart. `ReqSec/04 §13` and
`ReqSec/03 ARC-08.5` name them differently, and neither defines what switching off does to a business that has paid.

**Proposed:**

- **One master switch, "Monetization"**, and one switch per stream: plans, sponsored spots, credits, coupons, live
  payments. The master being off hides everything, whatever the others say.
- **Changed in the admin console** by a platform or billing admin, with a fresh sign-in check, a written reason and
  an audit entry (SCR-AD-16, API-90.13). It takes effect within a minute on every server, without a restart.
- **Can be on for a named list of businesses first**, so a stream is tried with 20 shops before everyone
  (04 §14's "internal, then pilot providers, then everyone").
- **Off by default,** and anything unreadable counts as off.

**What "off" does:**

| | Switched off |
|---|---|
| New purchases and renewals | Stop at once; prices and plan pages disappear |
| Sponsored spots | Stop being shown at once; unused paid days are refunded or kept for later |
| Plans already paid for | Keep working to the end of the paid term |
| Auto-renewals | No debit is taken while off |
| Payments in flight | Still recorded when the gateway confirms them: money taken is never lost |
| Credits already bought | Kept; they never expire (INV-04) and can be refunded |
| Free listings, search, contact | Unchanged, always (INV-01) |

A separate **"pause payments"** switch stops the gateway alone, for an incident, without hiding anything.

This is the first monetization story to build, before any charging, and it gives the other V2 switches a screen too.

## 10. Collecting the money

### 10.1 Where it is sold

On the **website's business dashboard only**. The Android app shows which plan a business has and what it includes,
with no price, no buy button and no link. Google requires its own billing for subscriptions and business software
sold inside an app (15 %), and in India an app may not link out to a web checkout (MF-09). Whether Google counts
listing tools as such software is unconfirmed: ask Google's policy support before the app says anything about plans.

### 10.2 Gateways compared (list prices read on 2026-12-31; all fees plus 18 % GST)

| Gateway | Fee | Auto-renewal | Sign-up without a company or GST number | For | Against |
|---|---|---|---|---|---|
| **Razorpay** | 2 % on every method, UPI included; no set-up or yearly fee; payout in 2 days | Cards +0.9 %; UPI AutoPay "on request" | Yes: PAN, Aadhaar, bank account | Clearest documents and sign-up; payment links and invoices included; the name shop owners know | AutoPay price unpublished; complaints of held payouts on review sites (MF-06) |
| **Cashfree** | 1.95 %; 0 % on the first ₹20 lakh for new sign-ups (offer shown as running to 31 March 2027) | Flat fees per debit, published | Yes; needs a live site or published app | Cheapest; published recurring fees | Flat debit fee is heavy on small amounts; the offer excludes subscriptions and may have ended by the time we sell |
| PayU | 2 %; UPI "varies" | Not published | An "individual" type exists | | Prices unclear |
| PhonePe PG | 1.99 %, shown as free for an unstated period | Not published | Unclear | | Terms unknown |
| CCAvenue | 2 %; ₹1,200 a year after the first year | Card ₹15 a mandate | Not verified | | The only one with a yearly fee |
| Paytm PG | 1.99 % | Not published | Not verified | | Its own pages disagree on UPI |
| Instamojo | 2 % + ₹3; payout in 3 days | None | Yes: PAN and bank proof | Easiest start | No recurring; the ₹3 adds up |
| Stripe | 2 % | | **By invitation only in India** | | Not available |
| UPI straight to the firm's account | Free | None | Yes | No fee | No receipt, no automatic matching, no auto-renewal; a plan would start on a person's say-so |

**Recommended:** **Razorpay first, Cashfree as the second**, both behind the gateway adapter the design already has
(`IPaymentGateway`), so switching is a configuration change. The fee difference is ₹3 on ₹4,999; documents, sign-up
and a name businesses trust matter more. Open the account in the firm's name once the entity is decided; an
individual account works as a stopgap but cannot give a GST invoice (MF-03). Don't run plans on plain UPI transfers:
a plan must start on a confirmed payment (V2-SUB-03). Staff may record a transfer by hand as an audited exception.

**Before choosing finally:** written quotes for UPI AutoPay from both; any limits on an individual account.

### 10.3 Tax and law

- **GST:** not needed below ₹20 lakh a year. Unregistered, the firm charges no GST and gives plain receipts, but a
  registered customer gets no input credit, and the firm cannot reclaim the 18 % it pays on hosting and fees (MF-17).
  Register when a customer asks for a GST invoice or the threshold nears. **For the accountant:** whether a listing
  platform must register from the first rupee as an "e-commerce operator" (the reading found says no).
- **Tax deducted by customers:** only above ₹30,000 a payment or ₹1 lakh a year, so small plans are untouched (MF-18).
- **Credits:** credits usable only for our own services need no RBI licence (MF-19); the refund rules need the lawyer.
- **Consumer rules:** label paid spots; show the full price; easy cancellation; no payment details for a free trial
  (MF-16). Rules reported as in force from 1 January 2027 add a yearly self-check: the lawyer should confirm whether
  they apply to a platform that takes no orders.

## 11. What must be true before the first rupee

| # | Item | Who |
|---|---|---|
| 1 | Legal entity decided and registered (C7); PAN and a current account in its name | Owner, lawyer |
| 2 | Accountant's view on GST registration, the "operator" question and receipts | Owner, accountant |
| 3 | Paid-plan terms: refunds, cancellation, auto-renewal wording; the Terms and FAQ changed from "takes no payment" to "listing is free; optional paid extras", with users asked to accept again (LEG-04) | Lawyer, product owner |
| 4 | Google's answer on showing plan status in the Android app | Owner |
| 5 | Gateway account approved (it checks the site's pricing, refund, contact and terms pages) | Owner |
| 6 | The staff switches, plan limits and billing built, reviewed and run silently for 4 weeks | Build |
| 7 | The weekly count of contact taps live for businesses (ST-063) | Build |

## 12. Decisions needed

Each has a recommendation; "as recommended" accepts all of them.

| # | Decision | Recommendation |
|---|---|---|
| M-1 | The model | Keep D039: free for good, optional paid plan. Plans first; credits and wallet later |
| M-2 | The "never" list (§4 rows 9 to 14) | Adopt it as a standing rule, so these are not proposed again |
| M-3 | Advertising networks | No for now; look again at 25,000 daily users (§7.3) |
| M-4 | Customers paying, including an ad-free plan | No: customers never pay (§7.4) |
| M-5 | Sponsored spots (closes OD-08) | Yes in principle, under the rules of §7.2, in a strip on the home screen and after the results; never inside the ranked list |
| M-6 | The free account | Confirm §5: permanent, 5 branches, 1,000 offers a branch; fix `04 §18.3`; settle the AI quota when R2 designs it |
| M-7 | Plan levels | Open with one paid plan, PRO; PLUS and BUSINESS later (§6.2) |
| M-8 | Price and term | ₹1,499 for 3 months, ₹4,999 for 12; no monthly auto-debit at the start; all provisional |
| M-9 | Cancelling and refunds | Runs to the end of the term; full refund within 7 days of a first purchase; trials take no payment details |
| M-10 | Founding offer | PRO free for 12 months, from the day plans go on sale, for every business verified before then |
| M-11 | When to start | On the five conditions of §8, not a date; earliest Q2 2027. A no-money interest question in the dashboard meanwhile |
| M-12 | Staff control | Master switch plus one per stream, in the admin console, with the "off" behaviour of §9; built first |
| M-13 | Where plans are sold | Website only; the apps show status, no price or link |
| M-14 | Gateway | Razorpay first, Cashfree second, both behind the adapter; final choice on written quotes |
| M-15 | GST | Stay unregistered until a customer needs a GST invoice or the threshold nears, subject to the accountant |
| M-16 | Paid set-up help, and brand sponsorship of pages | Not now; look again after the public launch |
| M-17 | A public "how we earn" page stating these rules | Yes, when plans go on sale |

## 13. What follows if approved

Not done by this proposal: a decision-log entry; changes to `ReqSec/04` (the sponsored policy, the levels and terms,
the switch behaviour, one set of switch names, the free-branch figure), `ReqSec/01` ENT-01 and `ReqSec/02` (the
strips and their label); future-backlog entries for the switch story and the interest question; a note in the
marketing strategy for the founding offer; and, when plans go on sale, new Terms and FAQ wording.

## 14. Not verified

Check each before acting on it (details in the research file):

- what UPI AutoPay costs per mandate and per debit at any gateway, and limits on an individual gateway account;
- whether Google treats a business's listing tools as software that must use its billing;
- whether the consumer e-commerce rules and the GST "operator" rule apply to a platform that takes no orders;
- how credits may be refunded under RBI's closed-system rule;
- real ad fill and rates for India (the ad income above is an estimate from third-party ranges);
- how long comparable platforms stayed free before charging.
