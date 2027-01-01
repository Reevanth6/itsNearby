# Monetization plan: sell businesses customers, priced on results

**Status:** DIRECTION APPROVED by the owner on 2026-12-31 (DEC-114). Prices, slot counts and dates are provisional.
The requirement changes in §12 are **not made yet**: each stream gets its own design, its architect and
security-privacy reviews, and the owner's go before it is built.
**Date:** 2026-12-31
**Sources:** the requirements, the decision log and the code on `main`, and the research in
[monetization-research.md](monetization-research.md) (findings MF-01 to MF-20, with sources and what could not be
verified). Prices marked "to test" are proposals, not researched rates.

The first version of this pack kept every earlier rule. The owner then asked for the best plan with no earlier
decision taken as given, and agreed to the one below.

## 1. The plan in short

Local search earns from businesses that pay to reach customers, not from tools: Justdial, Yelp, Sulekha and Google
all sell visibility and leads (MF-14, MF-15, MF-20). So:

1. **Listing stays free, and the normal order of results is never for sale.**
2. **Businesses pay to get more customers:** up to two spots above the normal results, marked "Ad", charged per
   customer contact; and a fixed monthly Growth plan for owners who want one price.
3. **Pay for results, see every rupee, stop any time.** That is the difference from the yearly packages shop owners
   know and distrust (MF-14).
4. **Later streams** add leads for service jobs, paid deal notifications, a set-up service, ads and a small paid
   plan for customers, and at scale commission, brand campaigns and referrals.

## 2. What changes, and what stays

| | Before | Now |
|---|---|---|
| Where a paid spot may sit | Only in a separate slot, policy open (OD-08); public promise "Nobody can pay to appear above you" | Up to 2 spots **above** the normal results, marked "Ad". The promise becomes: "The normal order can't be bought. Ads are always marked." |
| What a business buys | Capacity and tools (D039, 04 §18.3) | Customers: promoted spots and a Growth bundle. Limits stay generous |
| How it is charged | Monthly plan, credits for extra usage | Per customer contact from a prepaid balance (D032, D033 fit this), or a fixed prepaid bundle |
| A badge customers see | None (V2-SUB-07) | "Verified Plus", after a real check of documents and address. Still no "Premium" or "Pro" label |
| Customers paying | Never (INV-11, D001) | Not at first. An optional customer plan and booking commission are later streams; INV-11 is replaced when the first of them is designed |
| Ad networks | Not in the requirements | Later, on web pages for visitors who are not signed in |

**What stays as it is:**

- A free listing is permanent, and is never hidden or reduced for not paying (INV-01). Contacts from the normal
  listing are always free to the business.
- Payment never changes the **normal** order (INV-02, D010). Ads are chosen by a separate step after the results are
  ranked, so the ranking code still reads no billing data, and the existing test keeps guarding that.
- "Most searched near you", suggestions and "Did you mean" are never for sale (DEC-027).
- No ads for funeral services or the restricted categories (08 §5 Q14; DEC-078).
- Location is used only while searching; ads are chosen by what was searched and where, never by who the person is.
- No new company gets users' data during the pilot (DEC-080).

## 3. The numbers behind it

| Fact | Figure | Source |
|---|---|---|
| Running cost | ₹16,000 to ₹41,000 a month | 06 ADR-10 |
| Share of listed businesses that pay | Justdial 1.14 %, IndiaMART 2.4 %, Yelp 5.9 % | MF-20 |
| What a paying business pays Justdial | about ₹1,600–1,750 a month; small-business packages reported at ₹15,000–36,000 a year, sold by a salesperson, yearly, hard to cancel | MF-14, MF-15 |
| Other anchors | Google Ads ₹20–150 a click (agency guides); Meta Verified from ₹639 a month; Urban Company keeps 28.3 % of a partner's earnings | MF-14, MF-15 |
| Gateway fee | about 2 % plus GST on the fee: ₹118 on ₹4,999 | MF-01 |
| Selling inside the Android app | 15 % to Google | MF-09 |
| Ad-network income | about ₹1,300–6,600 a month per 1,000 daily users (estimate) | MF-12 |

Estimates: the first three months earn little under any model, perhaps ₹10,000–30,000 a month from set-up fees and
bundles sold in person. With 4,000 businesses and 3 % paying about ₹700 a month, income is about ₹84,000 a month.

## 4. The streams

### 4.1 Promoted listings (the main earner)

- **What:** up to 2 spots above the normal results on search, category and area pages, and a strip on the home
  screen. Each is marked "Ad" in the customer's language, where the customer sees it (MF-16).
- **Who can buy:** a verified, owner-managed business in good standing, shown only for searches it matches and areas
  it serves. Not funeral services or restricted categories. A spot stops when a listing becomes unmanaged.
- **Charged per customer contact:** a signed-in customer's tap on Call or Directions (and WhatsApp where a business
  lists it), made from the promoted spot or the page opened from it. One charge per customer per business in 7 days.
  Taps by the business's own people or by staff never count. A tap from the normal listing is never charged.
- **Prices to test:** shops ₹3–8 a contact; services ₹15–60; high-value services (interiors, movers, coaching)
  ₹80–300. **Starting prices (decided): ₹5, ₹35 and ₹150.** A fixed price per category group first, with promoters
  taking turns; bidding only if demand shows.
- **Paid from a prepaid balance:** from ₹200, by UPI, on the website. A daily limit, pause at any time, unused
  balance refundable (D035). The business sees how often it was shown, tapped and what it spent.
- **Why above the results:** that is where customers look first. Two spots at most keeps the page honest.
- **Why per contact:** sign-in is already required before Call or Directions (ADR-12), so every contact comes from a
  phone-verified customer and is counted once. Owners pay only when a customer reaches them.
- **Wording:** a tap is called a "customer contact" or "tap", never a "call" or a "sale" (INV-07): we cannot see
  whether a call happened.

### 4.2 The Growth plan (a fixed bundle)

- **For** owners who want one price a month.
- **Includes:** promotion credit worth about a third of the price each month; the **Verified Plus** badge after a
  check of business documents and address; a richer page (more photos, pinned offers); an alert on WhatsApp when a
  customer taps to contact (no customer details in it); a monthly view of what people nearby searched for and did
  not find, in groups of at least 10 (ANA-01.2).
- **Prices to test:** ₹499 a month for shops, ₹999 for services, sold prepaid for 3 or 12 months (shops ₹1,499 or
  ₹4,999; services ₹2,999 or ₹9,999). No monthly auto-debit at the start: small debits are the costliest and least
  reliable payment to collect (MF-02, MF-07, MF-08).
- **A results promise (decided):** a paid month with fewer than 10 customer contacts is added again free.
- **Cancelling:** runs to the end of the paid term; a first purchase is refunded in full within 7 days.

### 4.3 Get quotes, for service jobs

- **What:** a customer describes a job once ("AC service tomorrow, HSR") and picks up to 3 verified providers.
- **Charged:** each picked provider pays for the lead. Price to test: ₹30–150 by category.
- **Rules:** the customer's number goes only to the providers the customer picked, with the customer's yes at that
  moment; a provider may decline before paying; the customer can report a provider.
- **Needs** its own design and a security-privacy review. About six months after the public launch.

### 4.4 Deals broadcast

- **What:** a business sends one offer as a notification to customers nearby who chose to get deals, and it shows in
  a "Deals near you" list.
- **Charged:** about ₹1 a notification delivered, ₹199 minimum (to test).
- **Rules:** only customers who opted in (marketing consent is already separate, 05 §4); at most 2 a day per
  customer; quiet hours; chosen by area, never by person.
- **When:** once about 10,000 customers have opted in.

### 4.5 Set-up service

- **What:** we build the catalog, take the photos and give a QR kit. A one-time fee, ₹499–1,499 (to test), done by
  field agents on commission.
- **When (decided):** in the pilot only if the legal entity (launch blocker C7) and a receipt are settled in time;
  otherwise at the public launch.

### 4.6 Customers

- **Ad network** (Google AdSense) on web pages, for visitors who are not signed in, with a consent notice. It sends
  the visitor's network address and activity to Google (MF-13), so the Privacy Notice changes first, and it waits
  until the pilot rule on outside companies ends (DEC-080). Not in the app at first.
- **A "Plus" plan** at ₹49 a month (to test): no ads, alerts when a price drops or an item is back in stock.
  Bought in the Android app it goes through Google's billing at 15 % (MF-09).
- **When:** from about 25,000 monthly users. Expect little before that.

### 4.7 At scale (100,000 users and more)

Commission of 5–15 % on bookings and prepaid vouchers; brand campaigns on category pages; referral fees for
payments, loans and billing software; demand reports for brands, from grouped figures only. Each needs its own
proposal.

## 5. What we still will not do

- Charge a business to be listed, or reduce a free listing.
- Sell a place in the normal results, or show any paid spot without the "Ad" mark.
- Give a customer's number to a business the customer did not pick, or sell users' data.
- Take money to remove or change a review or a rating.
- Choose ads by who the customer is, or track location in the background.
- Put ads in "Most searched near you", in suggestions, or on funeral and restricted categories.

## 6. How free business accounts work

The free account stays the base of the product.

- **Free for good:** the verified listing; being found in the normal results by the same rules as everyone; hours,
  live status and contacts; products and services with prices and stock; the shop's own deals; reviews and replies;
  the weekly count of contact taps (ST-063); every contact from the normal listing.
- **Free limits (provisional settings):** 5 branches, 1,000 offers a branch. The other figures (staff, imports, AI
  clean-ups, history) are settled when those features are designed.
- **Paying adds reach, never a toll:** a business that stops paying loses its promoted spots and bundle extras, and
  keeps everything above.
- **Two mismatches to fix:** `ReqSec/04 §18.3` says 10 free branches where every other document and the public page
  say 5; the free AI quota is 100 in 01 and 05 and 200 in 03 and 04.

## 7. Order of work

| Stage | What | Needs first |
|---|---|---|
| A. Now, before 15 January | Reword the public promise (§11). Optional: the set-up service; a no-money question in the dashboard, "which of these would you pay for?" | The owner's yes to the wording |
| B. For the public launch | The staff switches (§8). The Growth plan as a fixed bundle whose promoted spots take turns; payment by gateway; the contact report | Entity, bank account, accountant and lawyer sign-off, gateway account (§10) |
| C. Next | The prepaid balance and pay-per-contact promoted listings | The ledger designed in 04 §4–5, run silently for 4 weeks with no mismatch |
| D. About 6 months in | Get quotes; deals broadcast | Their own designs and reviews |
| E. From 25,000 monthly users | Web ads for signed-out visitors; the Plus plan | Privacy Notice change and consent |
| F. At scale | §4.7 | Their own proposals |

Stage B sells the fixed bundle before per-contact charging because it is the least to build and can be sold in
person during field visits.

## 8. Staff control

**Today:** switches are lines in a configuration file, all off; changing one needs a restart; the staff screen for
them (part of ST-081) is paused; `ReqSec/04 §13` and `ReqSec/03 ARC-08.5` name them differently.

**To build first (stage B):**

- **One master switch, "Monetization"**, and one per stream: promoted listings, Growth plan, Get quotes, deals
  broadcast, customer ads, Plus plan, live payments. The master being off hides everything.
- **Changed in the admin console** by a platform or billing admin, with a fresh sign-in check, a written reason and
  an audit entry (SCR-AD-16, API-90.13); live within a minute on every server, without a restart.
- **Can be on for a named list of businesses or areas first.**
- **Off by default,** and anything unreadable counts as off.

| | When switched off |
|---|---|
| New purchases, top-ups and renewals | Stop at once; prices and buy pages disappear |
| Promoted spots and deal notifications | Stop being shown or sent at once; nothing is charged |
| Bundles already paid for | Keep working to the end of the paid term, or are refunded for the unused part |
| Prepaid balance | Kept; it never expires (INV-04) and can be refunded |
| Payments in flight | Still recorded when the gateway confirms them: money taken is never lost |
| Free listings, search, contact | Unchanged, always |

A separate **"pause payments"** switch stops the gateway alone, for an incident.

## 9. Collecting the money

- **Where:** on the website's business dashboard. The Android app shows a business's balance and plan with no price,
  no buy button and no link: Google requires its own billing for subscriptions and business software sold in an app,
  and in India an app may not link out to a web checkout (MF-09). Whether that covers buying advertising is
  unconfirmed: ask Google's policy support before the app says anything about it.
- **Gateway:** **Razorpay first, Cashfree second**, both behind the adapter the design already has
  (`IPaymentGateway`). List prices read on 2026-12-31, all plus 18 % GST:

| Gateway | Fee | Sign-up without a company or GST number | For | Against |
|---|---|---|---|---|
| **Razorpay** | 2 % on every method, UPI included; no set-up or yearly fee | Yes: PAN, Aadhaar, bank account | Clearest documents and sign-up; payment links and invoices included | Auto-debit price unpublished; complaints of held payouts (MF-06) |
| **Cashfree** | 1.95 %; 0 % on the first ₹20 lakh for new sign-ups (shown as running to 31 March 2027) | Yes; needs a live site | Cheapest | Flat auto-debit fee; the offer excludes subscriptions and may have ended |
| Instamojo | 2 % + ₹3 | Yes | Easiest start | No auto-renewal |
| PayU, PhonePe PG, Paytm PG, CCAvenue | about 2 % | Unclear or not verified | | Prices or terms unclear; CCAvenue has a yearly fee |
| Stripe | 2 % | By invitation only in India | | Not available |
| UPI straight to the firm's account | Free | Yes | No fee | No receipt, no automatic matching; a staff-recorded exception only |

- **Before choosing finally:** written auto-debit quotes from both, and any limits on an individual's account. An
  individual account works as a stopgap but cannot give a GST invoice (MF-03).

## 10. Tax, law and what must be true before the first rupee

| # | Item | Who |
|---|---|---|
| 1 | Legal entity decided (C7); PAN and a current account in its name | Owner, lawyer |
| 2 | GST: not needed below ₹20 lakh a year (MF-17); confirm, and confirm the platform is not an "e-commerce operator" that must register from the first rupee | Accountant |
| 3 | Terms for paid services: refunds, cancellation, what a "customer contact" is, the results promise; FAQ and Terms changed and accepted again (LEG-04) | Lawyer, product owner |
| 4 | Ad rules: every paid spot marked; the full price shown before paying; easy cancellation; no payment details for a free trial (MF-16). Confirm whether the consumer rules reported as in force from 1 January 2027 apply | Lawyer |
| 5 | Prepaid balance: balances usable only for our own services need no RBI licence (MF-19); confirm the refund rules | Lawyer |
| 6 | Privacy: a consent notice before any ad network, lead sharing or deal notification; the data-protection rules' main duties are reported to start on 13 May 2027 (MF-13) | Lawyer, security-privacy |
| 7 | Gateway account approved; Google's answer on the Android app | Owner |
| 8 | The staff switches built; billing run silently for 4 weeks | Build |

A business customer deducts tax only above ₹30,000 a payment or ₹1 lakh a year (MF-18).

## 11. Wording to change before the pilot launch

No ads exist at launch, so each line must be true both now and once they do. These need the ux-localization review
and updated tests; Kannada lines wait (DEC-071: English at launch).

| Where | Now | Proposed |
|---|---|---|
| "For businesses" page, title (`web/src/lib/copy-business.ts`) | Nobody can pay to appear above you | The order of results can't be bought |
| Same, body | …If we offer paid plans later, they won't change that order. | …Payment never changes that order. If we add advertisements later, each will be marked "Ad" and shown apart from these results. |
| Category FAQ, question (`web/src/lib/copy-profile.ts`) | Can a business pay to come first? | Are these results paid for? |
| Same, answer | No. The order comes from how well it matches, how near it is and how fresh its details are. Payment never changes it. | No. The order comes from how well a business matches, how near it is and how fresh its details are, and payment never changes it. Advertisements, when we add them, will be marked "Ad". |
| Marketing messages (`Docs/marketing/strategy.md`, "Providers: fairness") | Nobody can pay to appear above you. | The order of results can't be bought. Ads, when they come, are always marked. |
| Marketing plan, "Monetise" row | …paid extras are planned for later and never change who appears first | …paid extras are planned for later: marked ads and a Growth plan; the normal order is never for sale |

Unchanged for now, and still true: "Free, and stays free"; "Your listing is free forever"; "No commission… takes no
orders and no payments"; the Terms' "we do not sell, deliver, book or take payment for anything". The Terms and the
customer FAQ ("Does PeekNear charge me? No") change when the first paid stream is switched on.

**Applied on 2026-12-31** (branch `copy/order-cant-be-bought`), after the ux-localization review, with four differences
from the table. The FAQ's answer keeps "Payment never changes that order." as a sentence of its own, as the page for
businesses has it: in one sentence, "it" stood first for the business and then for the order. Its last sentence ends
"…will be marked “Ad” and shown apart from these results", as the page for businesses says: the architect's review found
that "Are these results paid for? No." would otherwise take in an advertisement shown on the same page. The page for
businesses says "When we add advertisements, each will be marked “Ad” and shown apart from the normal results.": "when"
as the FAQ has it, and no "these results" on a page that shows none (the owner was told, 2027-01-01). And the pages
write “Ad” with the curved quotation marks the site uses. The marketing skill's claims list and its pitch say the same
now, the strategy says "the order of results" where it said "position", and the Kannada draft of the old line waits for
a fluent reader.

## 12. Requirement changes that follow

Made stream by stream, with each design, not by this document.

- **`ReqSec/04`:** close OD-08 with the promoted-listing rules of §4.1; replace the seed plan (§18.3) with the Growth
  plan; add the billable "customer contact"; one set of switch names and the "off" behaviour (§13); fix the free
  branch figure; V2-SUB-07 allows the Verified Plus badge.
- **`ReqSec/01`:** ENT-01 and ENT-02 (what is free, what is sold); INV-01 and INV-11 when a customer stream is
  designed; a new area for Get quotes.
- **`ReqSec/02`:** the ad spots and their label (UX-INV-03, AC-UX-02), the buy and report screens, the admin
  switch screen.
- **`ReqSec/03`:** the promotion and balance tables, the contact-charge events, the switch store.
- **Discovery:** IDEA-001 (a page saying payment never changes the order) fits the new wording; IDEA-002 (never pass
  customers' numbers to businesses) becomes "never without the customer picking the business".
- **Backlog:** the R4 stories (ST-401 to ST-408) are re-cut when stage B is designed.

## 13. Decided by the owner on 2026-12-31

| # | Decision | Answer |
|---|---|---|
| 1 | Apply the wording of §11 before 15 January | Yes, now, as its own change with a copy review |
| 2 | The set-up service | In the pilot only if the entity and a receipt are settled in time; otherwise at the public launch |
| 3 | The results promise on the Growth plan (§4.2) | Yes: a paid month with fewer than 10 customer contacts is added again free |
| 4 | Opening offer for businesses verified before sales start | 3 months of the Growth plan free and ₹300 of promotion balance |
| 5 | Starting prices per customer contact | Shops ₹5, services ₹35, high-value services ₹150; the Growth plan ₹499 a month for shops, ₹999 for services |
| 6 | Gateway | Razorpay first, Cashfree second, checked against written auto-debit quotes before going live |

All prices stay settings that staff can change.

## 14. Not verified

- What leads and promoted spots sell for at Justdial, Sulekha or Magicpin: none publishes a price (MF-14).
- Auto-debit fees at any gateway, and limits on an individual's gateway account.
- Whether Google's billing rule covers a business buying advertising or listing tools in the app.
- Whether the consumer e-commerce rules and the GST "operator" rule apply to a platform that takes no orders.
- Real ad-network rates for India: the figure above is an estimate from third-party ranges.
- The income figures in §3: they are estimates built from other platforms' paying shares.
