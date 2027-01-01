# Payment gateway quote requests: Razorpay and Cashfree Payments

> **DRAFT.** Prepared by the product team with AI assistance on 2026-12-31 and revised on 2027-01-01, for review by
> a payments professional and the lawyer before use. **The owner must check every line before anything is sent.**
> Nothing here is a quote, a contract or legal or tax advice. Items in [SQUARE BRACKETS] are placeholders for the
> owner to fill. The file holds no personal data, and none should be added to it: fill the placeholders in the email
> you send, not here.

**For:** the owner, who sends the two requests and fills the comparison sheet with the answers.
**Why:** DEC-114 (decision 6) chose Razorpay first and Cashfree second, "checked against written auto-debit quotes
before going live". This file is that check, widened so that nothing has to be asked twice.
**Changed on 2027-01-01:** the owner's decisions of that day are applied (the merchant is a One Person Company;
nothing is sold before it may trade; the prepaid balance is returned at 5 months; prices include GST), and the file
was reviewed strictly. The findings are in the last section, "Review (strict, 2027-01-01)".
**Facts used:** `Docs/legal/business-facts.md` (as of 2027-01-01; where this file disagrees, that page is right),
`Docs/delivery/proposals/monetization.md` (§4, §8, §9), `Docs/delivery/proposals/monetization-research.md` (MF-01 to
MF-08, MF-17 to MF-19), `ReqSec/04_V2_Monetization_and_Lifecycle.md` (§4 to §6, §8, §18).
**Public pages:** each gateway's own pages and the RBI and NPCI pages were read again on 2026-12-31. What they say is
in §5 with a source for each line (R = Razorpay, C = Cashfree, G = regulator; the list is in §5.4). The pages were
read with an automated page reader, so check a figure on the page itself before quoting it back to a gateway.

**Contents:** §1 Business summary · §2 The two requests · §3 Comparison sheet and scoring guide ·
§4 Before sending · §5 What the public pages already answer, what we could not find, sources · Review.

---

## 1. Business summary for a payment gateway (one page; attach it to each request)

Everything from here to the line "Notes for the owner" is written for the gateway. It names no internal document.

| | |
|---|---|
| Trading name | PeekNear (a provisional brand) [CONFIRM THE BRAND AND THE WEBSITE ADDRESS BEFORE SENDING] |
| Legal entity | [ENTITY NAME], a One Person Company: a private company under the Companies Act, 2013 with one member and one director. CIN [CIN]. Incorporated on [DATE]; declaration of commencement of business filed on [DATE] |
| PAN and GST | PAN of [ENTITY NAME]. No GST registration at the start [ACCOUNTANT TO CONFIRM]; a GST number will be added when the company registers |
| Place | Bengaluru, Karnataka. Registered office: [REGISTERED ADDRESS] |
| Signatory | The sole director, [DIRECTOR NAME], [PHONE], [EMAIL] |
| Website and app | [WEBSITE URL]. An Android app shows a business its plan and balance, with no price and no way to buy |
| Settlement bank account | [BANK NAME], current account in the name of [ENTITY NAME] |
| Documents in hand | [LIST: certificate of incorporation, memorandum and articles, company PAN, the director's PAN and address proof, the director's signed resolution, bank proof, the commencement filing] |

**What the product is.** A website and an Android app on which people in Bengaluru search for products, shops and
services near them. A business lists free, for good. The product takes no orders, no bookings and no delivery, and
has no chat. A customer calls or visits the business. **No customer pays anyone through us.**

**Who pays us.** Small businesses in Bengaluru (shops and service providers) that we have verified, buying our own
advertising and tools. Every payment is from a business to us, in rupees, from India. We hold no money for anyone
else and pass no money on.

**What we sell, in order of time.** Nothing is on sale yet, and nothing is sold in the invited pilot that comes
before the public launch. Prices are starting prices and may change. The price shown is the price paid: once the
company registers for GST, the same prices include the tax.

| When | What is sold | How it is paid | Amount |
|---|---|---|---|
| From the public launch (no date yet) | **Growth plan:** a fixed bundle of promotion and tools | One payment in advance for 3 or 12 months. No automatic renewal at the start | Shops ₹1,499 or ₹4,999; services ₹2,999 or ₹9,999 |
| After the Growth plan | **Prepaid advertising balance** (an advance for advertising), used only for our promoted listings | The business tops up from ₹200. We draw it down at ₹5, ₹35 or ₹150 for each chargeable contact: a signed-in customer's tap on Call or Directions from a promoted spot | From ₹200 a top-up |
| From the public launch | **Verified Plus check** for a business not on the Growth plan (the plan includes it): a deeper check of its papers, address and licence | One payment for each check | About ₹299 |
| From the public launch | **Set-up service:** we build a shop's catalog and give a printed QR kit | One payment | ₹499 to ₹1,499 |
| About 6 months after the public launch | **Per-lead fee** for service jobs a customer asks quotes for | Per lead [HOW IT IS CHARGED IS NOT DESIGNED YET] | ₹30 to ₹150 a lead |
| Once about 10,000 customers have opted in | **Paid notifications:** a business sends an offer to customers who chose to get deals for that area | Per notification delivered | About ₹1 each, minimum ₹199 |
| Later, **not through a gateway** | A customer "Plus" plan | Bought in the Android app through Google's billing | ₹49 a month |
| Much later, not planned in detail | **Commission** of 5 to 15 % on bookings and prepaid vouchers: a customer would pay a business through us | Would need a split-settlement product | Not known |

**The prepaid advertising balance, exactly.** It is an advance a business pays us for our own advertising; our terms
call it an "advertising advance". The business pays through the gateway's hosted checkout, and we add the balance
only after the gateway confirms the payment. The balance pays only for our own services. It cannot be sent to
another business, cannot be taken out as cash and cannot pay any third party. The oldest money is used first. **Any
paid balance still unused 5 months after its top-up is returned automatically to the original payment method**, and
a business may ask for its unused paid balance back at any time, with nothing deducted. No paid balance is ever
forfeited, and none is held for longer than 5 months. Free promotional balance (for example ₹300 for early
businesses) is not money paid to us: it is never refunded and lapses on a date shown when it is given.

**Ticket size.** ₹200 to ₹9,999 a payment, GST included once we are registered. Prices do not rise on registration.

**Volume in the first year of selling.** We expect tens to a few hundred paying businesses, and well under
₹20 lakh in the year. The three cases are our own estimates, not forecasts.

| Case | Paying businesses | Value a month | Value a year | Payments a month |
|---|---|---|---|---|
| Low | about 20 | about ₹14,000 | about ₹1.7 lakh | up to about 20 |
| Middle | about 120 | about ₹84,000 | about ₹10.1 lakh | up to about 120 |
| High | about 200 | about ₹1,40,000 | about ₹16.8 lakh | up to about 200 |

Payments come in lumps, because a plan is paid for 3 or 12 months at once. The first three months may bring only
₹10,000 to ₹30,000 a month.

**Payment methods wanted.** UPI first. Then domestic debit and credit cards, and net banking. Not needed:
international cards, EMI, pay later, cash on delivery.

**Automatic renewal.** None at the start. A monthly plan at ₹499 or ₹999 with UPI AutoPay or a card mandate may come
later, if the price and the success rate make it worth building.

**Refunds expected.** (1) A first purchase of the Growth plan, in full, if the business cancels within 7 days of
paying. (2) Unused paid balance, on request at any time. (3) Unused paid balance at 5 months, automatically: these
will be part refunds of one top-up, often small, sent by API in a run each [DAY OR WEEK]. (4) A payment made twice by
mistake. (5) One month's share of a Growth plan's price, where a month had fewer than 10 customer contacts and the
plan cannot be made longer because no plan runs past 365 days from its start (owner, 2027-01-01). This is a part
refund of the plan's payment, a twelfth of it on a 12-month plan, and there can be several for one payment. All go
to the original method, and we send each within 7 calendar days of the day it falls due. Cases 1, 2 and 4 should be
few. Case 3 depends on how much balance is left unused, and once top-ups are on sale it may be the largest count
[OWNER TO GIVE A FIGURE FOR EACH: a gateway will ask]. Case 5 can fall due up to 12 months after the payment, which
is later than the six months in which both gateways' pages allow a refund to source (§5.1); question 20 asks about
that limit and question 62 about a refund that cannot reach its source.

**Disputes expected.** Rare: the payers are businesses, every payment is authenticated, and we keep a record of
what each rupee bought.

**No physical goods.** Nothing is shipped. The service is delivered on the website. The set-up service is done at
the shop.

**How we will integrate.** The gateway's hosted checkout on our website; we never see or store card or UPI details.
A plan or balance is given only after a signed webhook or a server-side status check, never on the browser's
redirect alone. Every call that moves money carries an idempotency key. We match the gateway's settlement report to
our own records every day. Refunds go through the gateway's refund API. Staff can switch all selling off at once.

**Notes for the owner (do not send).**

- **Where the volume cases come from.** The fact sheet (§5) says "tens to a few hundred paying businesses; income
  well under ₹20 lakh a year at first". `monetization.md` §3 gives about ₹700 a month from each paying business,
  3 % of 4,000 listed businesses paying (about ₹84,000 a month), and ₹10,000 to ₹30,000 a month in the first three
  months. Low is 20 businesses, middle is 120, high is 200, each at ₹700 a month. "Payments a month" assumes at
  most one payment from each paying business. All of it is estimate.
- **Net banking** is in this summary because the brief for this file asked for it. The fact sheet (§5) says "by
  UPI or card". Settle which is right before sending.
- **Refund of unused balance.** The owner decided on 2027-01-01: oldest money first, an automatic return at 5 months
  to the original method, and a refund on request at any time. The requirements still allow a refund only for a
  duplicate purchase, a discontinued service or account closure, or at staff discretion, and say the balance never
  expires (04 §8, D035, INV-04). They change with the design of the balance; until then this summary is ahead of them.
- **Why 5 months.** Both gateways' pages stop a refund to source at six months (§5.1). Returning at 5 months keeps
  every refund inside that window, and well inside the 365 days after which a company's advance may count as a
  deposit (`Docs/legal/entity-decision.md` 3.10). Question 20 asks whether the six months holds for every method.
- **The entity.** The company must exist, hold its current account and have filed its commencement declaration
  before an account is applied for. No account is opened in the owner's own name, even for a day: it would show a
  personal name to payers and could use up a new-merchant offer for that PAN (§4.3).
- **The Android app.** Whether the app may show or sell anything is Google Play's question, not a gateway's. It is
  not asked here beyond question 35(e).
- **Ticket size.** ₹200 to ₹9,999 follows the fact sheet's prices. The requirements still carry an older default
  of ₹100 to ₹50,000 for one top-up (04 §2, V2-OI-03). Tell the gateway the real upper limit once it is fixed.
- **The summary must match the website.** A gateway's risk team compares the two.

---

## 2. The two requests

Both emails carry the **same 66 numbered questions**, so each answer goes into one row of the sheet in §3. The
wording differs only where a gateway's own pages differ. Each question says what the public page already shows, so
the gateway only has to confirm it or fill the gap. Questions 61 to 66 were added on review; question 60 stays last
in each email, so the numbers of 1 to 60 did not move.

**Send it in two steps.** Sixty-six questions are more than a sales desk answers for an account of this size. Put
the **fourteen that decide the choice** in the body of the first email, with their numbers unchanged: 5, 7, 18, 20,
21, 28, 30, 34, 37, 38, 40, 58, 61 and 62. Attach the full list and the summary, and ask for the rest within a
further [10] working days or on a call that is confirmed in writing. The lists below are the full version.

How to send: use the gateway's sales contact (Razorpay's pricing page points to `razorpay.com/contact-sales`;
Cashfree's pricing FAQ points to its Contact Sales form), ask for a named person, then send the email to that
person with the summary in §1 attached. Do not start KYC or sign up through a reseller just to get a quote: see §4.

### 2.1 Email to Razorpay

**To:** [RAZORPAY SALES CONTACT]
**Subject:** Written quote and terms for a new Bengaluru merchant: one-time payments, prepaid balance, UPI AutoPay

Dear [CONTACT NAME],

We are a Bengaluru startup preparing to take payments from small businesses for our own advertising and listing
services. A one-page summary of the business is attached. We expect ₹14,000 to ₹1,40,000 a month in the first
year, in payments of ₹200 to ₹9,999, mostly by UPI.

We are comparing two gateways and will choose on written answers. Please reply in writing against each number
below. Where your public page already gives the answer, "as published" is enough. We will be a newly formed
One Person Company (a private company with one member and one director), with a new current account and, at first,
no GST number: please answer for that. Please also send your merchant agreement and schedule of charges.

We would be grateful for a reply by [DATE, 10 WORKING DAYS AHEAD]. I am glad to take a call first if that is
quicker, as long as the answers follow in writing.

**A. Fees for one-time payments**

1. Your pricing page (read on 31 December 2026) shows a platform fee of 2 % on UPI, RuPay debit cards, other
   domestic cards, net banking and wallets, 2.15 % on corporate cards and up to 3 % on international cards, plus
   18 % GST on the fee. Please confirm each rate for our account, and say whether any method has a fixed rupee part
   or a minimum fee. Please give separately: UPI from a bank account; UPI with a RuPay credit card; UPI with a
   credit line; American Express; Diners.
2. Is any fee charged on a payment that fails, is abandoned or is declined? Is the fee worked out on each payment
   or on a day's total, and how is it rounded?
3. Can we show only UPI, domestic cards and net banking on the checkout, with UPI first, and switch off
   international cards, EMI, pay later and wallets? Is there any charge or condition for that?
4. UPI: (a) a merchant discount rate on UPI payments above ₹2,000 was announced in September 2026 and then
   deferred. If it comes into force, will you add it to the 2 % or absorb it? (b) What is the largest single UPI
   payment our category can take? (c) Does your checkout show a QR code on a desktop browser and open the UPI app
   on a phone?
5. Please list every other charge that could apply to us, with its amount: the KYC processing fee (your offer terms
   mention ₹199 plus taxes: when is it charged, and is it returned if the account is not approved?), set-up,
   annual, minimum monthly, dashboard, reports, settlement, notifications by SMS, WhatsApp or email, and any other.
   If there is none, please say "none".
6. At what monthly volume do your rates change? Your pricing page mentions custom pricing above ₹5,00,000 a month.
   What would our rates be at ₹14,000, ₹84,000 and ₹1,40,000 a month?

**B. Automatic debits (UPI AutoPay, card and bank mandates)**

We will not use automatic debits at the start. We ask now because the price decides whether we build monthly
renewal at all.

7. Your pricing page says subscriptions on UPI, NACH and e-mandate are "Pricing available on request". Your blog of
   8 June 2026 says mandate set-up is bundled and there is no per-retry charge "up to standard limit". Please give
   the price for UPI AutoPay: (a) to register a mandate; (b) the authorisation amount (your FAQ says ₹5, your blog
   says ₹1) and whether it is refunded automatically; (c) for each successful debit; (d) for each failed debit;
   (e) for each retry, and what the "standard limit" is; (f) for the pre-debit notice; (g) whether the 2 % platform
   fee also applies to each debit. Please work one example: 12 monthly debits of ₹499, one of which fails once and
   succeeds on a retry.
8. Please answer the same seven points for (a) card mandates (your page shows 0.9 % plus platform fees) and
   (b) e-mandate by net banking, debit card or Aadhaar, with the days a registration takes. Which card networks and
   banks support recurring debits on debit cards, and on credit cards?
9. Limits: please confirm ₹15,000 a debit with no further step by the payer for our category, the largest mandate
   amount, the frequencies allowed (monthly, quarterly, yearly, as presented), the longest validity, and whether a
   variable amount under a cap is allowed.
10. Pre-debit notice: who sends it, when, and what happens to the debit if it is not delivered? Can we see its
    status by API or webhook? Must we send a notice of our own as well?
11. Retries: how many attempts are made for one debit, how far apart, who starts them and in which hours? What is
    the state of the subscription after the last attempt fails? (Your documents say "pending", then "halted", but
    give no count.)
12. Stopping and changing: (a) how does a payer cancel or pause in the UPI app or at the bank, and which webhook
    tells us? (b) NPCI's UPI consolidated circular of 18 September 2026 (§14.21) says a merchant must offer
    revocation on its own website and send it to the UPI AutoPay channel. Which API call does that, and how long
    does it take? (c) Your FAQ says a subscription authorised by UPI or e-mandate cannot be updated. To change the
    amount or the plan, must the payer register a new mandate?
13. Success rates: for merchants with small tickets (₹500 to ₹1,000 a month), what share of mandates register, what
    share of first debits succeed and what share of later debits succeed? What are the main reasons for failure?
14. Are automatic debits available to a newly formed company from the day of activation? Must the feature be
    requested, and how long does that take? Can mandates be moved to another Razorpay account, or to another
    gateway?

**C. Subscription product**

15. What does your Subscriptions product add over plain mandates (plans, trials, add-ons, pro-rata changes, emails
    after a failed payment, a hosted page, links)? Does it carry any fee beyond the answers to 7 and 8? Can we
    instead use the recurring-payment APIs and keep the billing rules in our own system?

**D. Payment links, hosted pages and invoices**

16. Payment links: your pricing page lists them as included at no extra cost. Please confirm, and say: (a) which
    methods a link can take, and whether a link can be UPI only; (b) the settings for expiry and part payment;
    (c) what reminders cost by SMS, email and WhatsApp; (d) whether our own reference and notes come back in the
    webhook; (e) whether links can be made by API, and any limit; (f) your documents say links and invoices made in
    the dashboard work before the website is approved: does that hold for us? (g) may our field staff send a link
    to a shop owner they are meeting in person?
17. Payment pages and buttons: your page shows 0.2 % on top of the gateway fee. Is that right, and is the standard
    hosted checkout free of it? Invoices: can your invoice tool issue an invoice in our name before and after we
    register for GST, and at what cost?

**E. Refunds**

18. Your page shows no fee for a normal refund, and ₹7.99, ₹11.99 or ₹14.99 for an instant refund by amount. We
    could not read, on a page opened in full, whether the fee and GST charged on the original payment are returned
    when it is refunded. Please state it for a full refund and for a part refund, and for a refund made during the
    welcome offer.
19. How long does a normal refund take for each method (your documents say 5 to 7 working days)? Which methods
    support instant refunds? Do you give us the bank's reference (ARN or RRN) for each refund?
20. (a) May we make several part refunds of one payment, and is there a limit on their number? (b) Your documents
    say a normal refund is not possible for a payment more than 6 months old. We return unused prepaid balance
    automatically 5 months after the top-up. Is the 6 months counted from the payment or from its settlement, and
    does it hold for every method: UPI from a bank account, UPI with a credit card or credit line, debit cards,
    credit cards, net banking? Is any method's window shorter than 5 months? (c) Can part of a top-up always be
    sent back to its source, whatever the method?
21. Where does refund money come from: payments not yet settled, or a balance we must fund? What happens if that is
    too low, and can the account go below zero?

**F. Chargebacks and disputes**

22. What do you charge for a retrieval request, a chargeback, pre-arbitration and arbitration? Is it charged when
    we win? Your blog says these fees are "disclosed at onboarding". Please disclose them now.
23. How many days do we have to send evidence at each stage, for cards, UPI and net banking? How are we told
    (email, dashboard, webhook)? What happens if we miss the date?
24. Is the disputed amount held when the dispute opens, or taken only if we lose? Who bears the loss when the payer
    authenticated the payment (3-D Secure or UPI PIN)? How is it recovered if our balance is too low?
25. What evidence do you accept for a prepaid plan, and for a prepaid advertising balance that is used up over
    time? At what dispute rate or refund rate do you review, hold or close an account?

**G. Settlement, holds and reserves**

26. Your documents say settlement is T+2 working days for domestic payments. Is that the cycle for a newly formed
    company and for every method? What is the cut-off time, when does a new account get its first settlement, and
    is there a minimum amount? We will settle to a current account in the company's name.
27. Instant settlement: your pages give no price. What is the fee, who is eligible, and what are the limits?
28. Holds and reserves. **This matters most to us.** (a) In which cases do you hold a settlement, freeze an account
    or set a fixed or rolling reserve on a domestic account? (Your reserves page covers international payments
    only.) (b) For a new, small merchant in our category, is any reserve or delayed settlement applied from the
    first day, at what percentage and for how long? (c) How are we told, what must we send to release the money,
    and in how many working days do you decide? (d) To whom do we escalate? (e) After the account is closed, by you
    or by us, how much do you keep back and for how long?
29. Reports: what does the settlement report show for each payment (gross amount, fee, GST, refund, chargeback,
    UTR), when is it ready, and is there an API? Our system matches your settlements to our records every day. How
    long are reports kept?

**H. Account types, and changing from one to another**

30. We will be a newly formed One Person Company: a private company under the Companies Act, 2013 with one member
    and one director, a new current account and, at first, no GST number. (a) Do you onboard an OPC exactly as a
    private limited company? If not, what differs? (b) What is the largest single payment, and any monthly or
    yearly limit, for a company a few weeks old with no trading history? (c) Is any feature closed to it (automatic
    debits, links, instant settlement, Route, international cards)? (d) Can the account be activated before the GST
    number exists? What changes in price, offer, settlement or review when the number arrives?
31. RBI's Payment Aggregator Directions (paragraph 13(b)) allow a simpler check for a merchant with turnover up to
    ₹40 lakh: PAN, a contact point verification and one official document. Do you use this route? Does it mean a
    visit to our address? What changes if our turnover later passes ₹40 lakh?
32. Within a year or two the OPC may convert to a private limited company. We understand that the company and its
    PAN stay the same and that its name and CIN change. (a) Is that an update to the same account or a new account?
    (b) Which papers do you need, how long does it take, and are payments or settlements paused meanwhile? (c) If a
    new account is needed: what carries over (the account ID, API keys, webhook settings, price, offer, limits,
    standing with your risk team, saved cards, mandates, links), can both run side by side, and for how long can we
    refund old payments, answer old disputes and download old reports and fee invoices?
33. What name does the payer see on the checkout, in the UPI app and on a bank or card statement: the company's
    registered name or our brand name? Can we choose, and what proof of the brand do you need?

**I. Approval**

34. Documents: we read your list for a company as the certificate of incorporation, MOA, AOA, company PAN, the
    signatory's PAN and address proof, a board resolution and the owners' declaration. (a) Is that complete for an
    OPC in our category? (b) An OPC with one director holds no board meeting: is a resolution signed by the sole
    director and entered in the minutes book accepted as the authority? (c) Do you ask for the declaration of
    commencement of business (Form INC-20A), proof of the current account, or a Udyam or Shops and Establishments
    registration? (d) Is a video or in-person check of the director needed? (e) Is anything more asked of an
    advertising and listing service?
35. Website: your dashboard asks for About us, Contact us, Pricing, Terms and conditions, Privacy policy and
    Cancellation and Refund policy pages, and one of your pages adds Shipping. (a) What must each page say for a
    service with nothing to ship? (b) Our site will be in an invited pilot when we apply: is that enough? (c) Buying
    happens inside a signed-in dashboard: do you need a test sign-in? (d) Must the checkout be built before
    approval? (e) Our Android app shows no price and no way to buy: does it need a review?
36. Which business category and merchant category code would you give us? Is any part of our plan on your
    restricted or prohibited list? Please send the current list; we could not find it on your site.
37. How many working days do KYC, the website review and activation take in the usual case, and for a company a few
    weeks old with no trading history? (One of your blogs says
    a website is verified within three working days.) What are the common reasons for rejection? How often is KYC
    repeated?

**J. The prepaid advertising balance**

38. A business pays us an advance for our advertising, from ₹200. It is used only to pay our own advertising
    charges, oldest money first. It cannot be sent to anyone, cannot be taken out as cash and cannot pay any third
    party. Any part still unused 5 months after its top-up is returned automatically to the original payment
    method, and the business may ask for its unused balance back at any time. We read this as an advance for our
    own service and, at most, a closed system instrument under paragraph 2.1 of RBI's Master Directions on Prepaid
    Payment Instruments, which needs no RBI authorisation. Your KYC page asks for a PPI certificate from
    "Pre-paid/E-wallet" businesses and an RBI certificate for gift vouchers. Please confirm in writing (a) that our
    prepaid balance is allowed on your gateway without such a certificate, and (b) whether you class it as a
    wallet, as a restricted or higher-risk category, or as an ordinary advance payment.
39. What do you need to see to confirm it: our terms, the screens, a description of the ledger, a legal opinion, an
    undertaking?
40. Do you set any condition: a cap on one top-up or on the balance; methods that may not be used to top up (for
    example credit cards); a different category code or fee for top-ups; rules for refunding unused balance; rules
    for free promotional balance; wording you need on our Refund and cancellation page?

**K. Later products**

41. Much later we may take a customer's payment for a booking or a voucher and pass it to the business, keeping a
    commission. (a) Is Route open to us? Your Route page asks for turnover above ₹40 lakh shown by GST returns, and
    proof that we deal directly with the payer. (b) Your pricing page shows 0.25 % plus platform fees: please
    confirm. (c) What KYC does each business need, when is it paid, and who bears refunds and chargebacks? (d) What
    do paragraphs 10(b) and 13(f) of RBI's Directions, on marketplaces, require of us?
42. Before that we will add a per-lead fee, a fee for each notification sent and a one-time set-up fee, all paid by
    businesses for our own services. Can these run on the same account without a new approval? What must we tell
    you before adding a product?

**L. Tax**

43. Fee invoices: how often do you issue a tax invoice for your fees, where do we get it, and in whose name and PAN
    is it before we have a GSTIN? When we register for GST in the middle of a year, how is the GSTIN added and from
    which invoice does it show? During the welcome offer, on what amount is GST charged?
44. Tax deducted at source: do you expect us to deduct tax on your fees, given that you take the fee before you
    settle? If so, how is it handled? Do you deduct any tax from our settlements?

**M. Data and card details**

45. Is all payment data for our transactions stored only in India, as RBI's circular of 6 April 2018 requires? Is
    anything processed abroad?
46. Please send your current PCI DSS attestation of compliance. With your standard hosted checkout, do any card
    details touch our pages or servers, and which self-assessment form applies to us? Who holds the tokens for
    saved cards?
47. Personal data: what do you collect from the people who pay us, and for what purpose? Do you offer your own
    products (loans, cards, offers) to our payers? Do you sign a data processing agreement, how soon do you tell us
    of a breach, and what is deleted when we leave?

**N. Integration**

48. Webhooks: your documents say each call carries the X-Razorpay-Signature and x-razorpay-event-id headers, a
    failed delivery is retried with growing gaps for 24 hours, and the webhook is then switched off. Please add:
    (a) the signing method, and how to change the secret; (b) the retry timetable and the response time you expect;
    (c) whether events can arrive out of order; (d) the source IP addresses; (e) which events exist for payments,
    refunds, settlements, disputes and mandates; (f) how to fetch or replay the events of a time window after an
    outage.
49. Idempotency: which calls accept an idempotency key (create order, refund, mandate debit), under which header,
    for how long is the key remembered, and what happens when the same key arrives with a different body?
50. Payment states: (a) can a payment succeed after our order has timed out, and do you then refund it by yourself
    or wait for us? (b) How long can a UPI payment stay pending? (c) Can one order ever have two successful
    payments? (d) Which API gives the final status?
51. Test mode: what can we simulate (UPI success, failure and pending; cards; net banking; refunds; disputes;
    mandate registration and debits; settlements; every webhook)? How does test mode differ from live? Is it open
    before KYC?
52. Rate limits: your checkout guide mentions about 100 requests a minute for each key on the Orders and Payments
    APIs. Please give the limit for each API we will call, and how to raise it. How much notice do you give before
    an API version is withdrawn? Do you maintain SDKs for .NET and JavaScript?
53. Uptime: what do you commit to, how is it measured and what is the remedy? Does status.razorpay.com keep a
    public history? How much notice of planned maintenance do you give?

**O. Support**

54. For a merchant of our size: the support channels and hours (your page says chat is for selected accounts, from
    10 a.m. to 10 p.m. on working days), response and resolution times by severity, the escalation path, and the
    volume at which a named account manager is given. Who is our contact for a held settlement?

**P. Contract**

55. Is there a minimum monthly fee, a lock-in or any exclusivity? We will keep a second gateway account as a
    standby.
56. How much notice do you give of a change in price or terms? Will you hold the quoted prices for 12 months?
57. Leaving: the notice needed from either side; whether an account with no payments for some months is closed; how
    long money is kept after closing; how we export our data; your limit of liability. Please send the merchant
    agreement we would sign; we could not open it on your site.

**Q. Offers and programmes**

58. Your welcome offer (terms page): no platform fee for 90 days from activation or on the first ₹5,00,000, whichever
    ends first, for accounts activated on or after 1 July 2026; GST still charged; prepaid cards, corporate cards,
    American Express, Diners and EMI left out; one per PAN or bank account. (a) Does a newly formed company without a
    GST number qualify? (b) The 90 days start at activation, and we will start selling some weeks after approval. Can
    activation, or the start of the 90 days, be set to our first sale? (c) Is there a last date to join? (d) If the
    OPC later converts to a private limited company, does the offer carry on unchanged? (e) Does asking for this
    quote, or for a custom price for automatic debits, remove the offer?
59. Startup programmes: is Rize, or any other programme of yours, open to a newly formed company that does not
    yet have DPIIT recognition? What does it give for payments, and can it be combined with the welcome offer?

**R. Refund runs, complaints and the quote itself**

61. Automatic refunds. Each [DAY OR WEEK] we will return, by your refund API, every paid balance that is still
    unused 5 months after its top-up. These are part refunds of one payment, from a few rupees to ₹9,999, and there
    may be some hundreds in a month. (a) Is there a smallest refund amount, a limit on refunds in a day, or a batch
    API or file upload? (b) Is any fee charged for each refund? (c) Do you treat a high count of small refunds as a
    risk signal that can lead to a review or a hold? If so, what should we tell your risk team in advance?
62. A refund that cannot reach its source (a closed bank account, a cancelled or expired card, a UPI address that no
    longer exists). (a) How and when are we told: a webhook, a status, a report? (b) Does the money come back to our
    balance, and after how long? (c) May we then pay it by bank transfer to an account in the same payer's name, as
    paragraph 10(f) of RBI's Payment Aggregator Directions allows at the payer's request? Do you offer that payout,
    and at what price? (d) What record should we keep to show the refund was made?
63. UPI and RuPay debit cards. The Government's rule of 2019 set the merchant discount rate on both to zero. How
    does your platform fee on these two methods stand with that rule? May any of it be passed on to the payer? (We
    do not intend to pass it on.)
64. Complaints about you. Who is your nodal or grievance officer for merchants, what are the escalation steps and
    the days for each, and can a merchant take an unresolved complaint to the Reserve Bank's ombudsman?
65. The people who pay us. What do you tell our payer when a payment fails after money has left the account, and
    within how many days is it returned without our action? Which of your contact details may we show on our
    Refund and cancellation page for a refund that is delayed at the bank?
66. This quote. Until what date are the prices in your reply valid? Will they be written into the schedule of the
    agreement we sign, and who on your side signs it? If our account is later moved to another plan or price list,
    how are we told?

**S. Anything else**

60. Is there anything we have not asked that we should know before we choose? Please list any fee, limit or
    condition not covered above.

Thank you. I look forward to your reply.

[OWNER NAME]
[ROLE], [ENTITY NAME]
[PHONE] · [EMAIL] · [WEBSITE URL]

### 2.2 Email to Cashfree Payments

**To:** [CASHFREE SALES CONTACT]
**Subject:** Written quote and terms for a new Bengaluru merchant: one-time payments, prepaid balance, UPI AutoPay

Dear [CONTACT NAME],

We are a Bengaluru startup preparing to take payments from small businesses for our own advertising and listing
services. A one-page summary of the business is attached. We expect ₹14,000 to ₹1,40,000 a month in the first
year, in payments of ₹200 to ₹9,999, mostly by UPI.

We are comparing two gateways and will choose on written answers. Please reply in writing against each number below.
Where your public page already gives the answer, "as published" is enough. We will be a newly formed One Person
Company (a private company with one member and one director), with a new current account and, at first, no GST number:
please answer for that. Please also send the service agreement we would sign and your schedule of charges.

We would be grateful for a reply by [DATE, 10 WORKING DAYS AHEAD]. I am glad to take a call first if that is
quicker, as long as the answers follow in writing.

**A. Fees for one-time payments**

1. Your charges page and pricing FAQ (read on 31 December 2026) show 1.95 % on UPI, domestic credit and debit cards
   including RuPay, net banking and wallets; 2.15 % on UPI with a RuPay credit card; 2.25 % on corporate cards;
   2.95 % on American Express and Diners; 2.99 % on international cards; GST extra. The charges page also shows
   "1.95% 2.0%" side by side with no labels, and 2.0 % against American Express in one table. Please confirm each
   rate for our account, explain the second figure, and say whether any method has a fixed rupee part or a minimum
   fee. Please give UPI with a credit line separately.
2. Is any fee charged on a payment that fails, is abandoned or is declined? Is the fee worked out on each payment
   or on a day's total, and how is it rounded?
3. Can we show only UPI, domestic cards and net banking on the checkout, with UPI first, and switch off
   international cards, EMI, pay later and wallets? Is there any charge or condition for that?
4. UPI: (a) a merchant discount rate on UPI payments above ₹2,000 was announced in September 2026 and then
   deferred. If it comes into force, will you add it to the 1.95 % or absorb it? (Your charges page says UPI
   charges are "as per the applicable law".) (b) What is the largest single UPI payment our category can take?
   (c) Does your checkout show a QR code on a desktop browser and open the UPI app on a phone?
5. Please list every other charge that could apply to us, with its amount: the KYC verification fee (your fee terms
   say ₹199 for each account of a merchant without GST registration, returned once ₹25,000 is processed within 180
   days of activation, and not returned if the account is declined: is GST added, and when is it charged?), the
   "annual maintenance charge" your charges page mentions for premium services (which services, and is any of them
   on by default?), set-up, minimum monthly, dashboard, reports, settlement, notifications by SMS, WhatsApp or
   email, and any other. If there is none, please say "none".
6. At what monthly volume do your rates change? What would our rates be at ₹14,000, ₹84,000 and ₹1,40,000 a month?

**B. Automatic debits (UPI AutoPay, card and bank mandates)**

We will not use automatic debits at the start. We ask now because the price decides whether we build monthly
renewal at all.

7. Your charges page shows, for UPI AutoPay, "₹7.5 + ₹7.5" under platform fee, and "₹7.5 + ₹5" (a debit under
   ₹1,000) or "₹7.5 + ₹15" (₹1,000 and above) under "mandate creation / per presentation". It does not say which
   figure is which. Please give the price for UPI AutoPay: (a) to register a mandate; (b) the authorisation amount
   (your documents say ₹1) and whether it is refunded automatically; (c) for each successful debit; (d) for each
   failed debit; (e) for each retry; (f) for the pre-debit notice; (g) whether the 1.95 % platform fee also applies
   to each debit. Please work one example: 12 monthly debits of ₹499, one of which fails once and succeeds on a
   retry.
8. Please answer the same seven points for (a) card mandates (your page shows "₹7.5 + ₹7.5" and says "Platform
   fees per transaction applies separately") and (b) e-NACH and physical NACH, with the days a registration takes.
   Which card networks and banks support recurring debits on debit cards, and on credit cards?
9. Limits: your UPI AutoPay page gives, for "all other categories", ₹15,000 a debit without a PIN and a largest
   registration of ₹25,000 (on-demand) or ₹1,00,000 (periodic). Which category would we be in? Please confirm the
   frequencies allowed (monthly, quarterly, yearly, on demand), the longest validity, and whether a variable amount
   under a cap is allowed.
10. Pre-debit notice: your page says you send it at least 24 hours before the debit and retry it each hour, up to 7
    attempts, and that the debit is not tried if none succeeds. Is there a fee for the notice? Can we see its
    status by API or webhook? Must we send a notice of our own as well?
11. Retries: your documents say a failed UPI AutoPay debit is retried up to 3 times on the same day, at least an
    hour apart; your recurring-payments page says up to 10 retries. Which is right for us, and is any attempt
    charged? In which hours are debits tried? What is the state of the subscription after the last attempt fails?
    (One page says it stays ACTIVE, another says ON_HOLD.)
12. Stopping and changing: (a) your page says a payer can pause or revoke in the UPI app, and that we learn of it
    from the SUBSCRIPTION_STATUS_CHANGED webhook. Please confirm, and say how it works for cards and NACH.
    (b) NPCI's UPI consolidated circular of 18 September 2026 (§14.21) says a merchant must offer revocation on its
    own website and send it to the UPI AutoPay channel. Does the "cancel" action of your Manage Subscription API
    revoke the mandate at NPCI, and how long does it take? (c) Your page says the amount is changed by a new plan
    and the CHANGE_PLAN action. Does that work on a UPI AutoPay mandate without the payer acting again?
13. Success rates: for merchants with small tickets (₹500 to ₹1,000 a month), what share of mandates register, what
    share of first debits succeed and what share of later debits succeed? What are the main reasons for failure?
14. Are automatic debits available to a newly formed company from the day of activation? Must the feature be
    requested, and how long does that take? Can mandates be moved to another Cashfree account, or to another
    gateway?

**C. Subscription product**

15. What does your Subscriptions product add over plain mandates (plans, trials, pro-rata changes, messages after a
    failed payment, a hosted subscription checkout, links)? Does it carry any fee beyond the answers to 7 and 8?
    Can we use on-demand subscriptions and keep the billing rules in our own system?

**D. Payment links, hosted pages and invoices**

16. Payment links: your charges page says Payment Links and Payment Forms come at no extra cost with the gateway.
    Please confirm, and say: (a) which methods a link can take, and whether a link can be UPI only; (b) the
    settings for expiry and part payment; (c) what reminders cost by SMS, email and WhatsApp; (d) whether our own
    reference and notes come back in the webhook; (e) whether links can be made by API, and any limit; (f) can
    links be used before the website is approved, and within which limit? (g) may our field staff send a link to a
    shop owner they are meeting in person?
17. Payment Forms: is there any fee on top of the gateway fee, and is the standard hosted checkout free of it?
    Invoices: do you offer a tool that issues an invoice in our name before and after we register for GST, and at
    what cost?

**E. Refunds**

18. Your pages show no fee for a standard refund, and say an instant refund carries a fee shown in the dashboard.
    Please state both fees. Are the platform fee and GST on the original payment returned to us on a refund, in
    full or in part?
19. Your guide says a refund takes up to 5 working days by UPI, up to 7 by card and 7 to 10 by net banking or
    wallet. Please confirm. Which methods support instant refunds? Do you give us the bank's reference (ARN or RRN)
    for each refund?
20. (a) May we make several part refunds of one payment, and is there a limit on their number? (b) Your guide says
    a refund can be started only within six months of the payment. We return unused prepaid balance automatically
    5 months after the top-up. Is the six months counted from the payment or from its settlement, and does it hold
    for every method: UPI from a bank account, UPI with a credit card or credit line, debit cards, credit cards,
    net banking? Is any method's window shorter than 5 months? (c) Can part of a top-up always be sent back to its
    source, whatever the method?
21. Where does refund money come from: payments not yet settled, or a balance we must fund? (One of your pages says
    the refund option shows only for settled payments.) What happens if the balance is too low, and can the account
    go below zero?

**F. Chargebacks and disputes**

22. What do you charge for a retrieval request, a chargeback, pre-arbitration and arbitration? Is it charged when
    we win? Your page says only that "arbitration involves additional fees for the losing party". How much?
23. Your disputes page gives 3 days to answer a dispute, a retrieval or a chargeback (1 day for fraud), 2 days for
    pre-arbitration and 1 day for arbitration. Are these calendar days, and do they apply to UPI and net banking?
    How are we told (email, dashboard, webhook)? Your page says we lose if we miss the date: is there any grace?
24. Is the disputed amount held when the dispute opens, or taken only if we lose? Who bears the loss when the payer
    authenticated the payment (3-D Secure or UPI PIN)? How is it recovered if our balance is too low?
25. What evidence do you accept for a prepaid plan, and for a prepaid advertising balance that is used up over
    time? Your terms let you end the agreement if chargebacks pass 1 % of transactions: over what period is that
    measured, and at what refund rate do you review or hold an account?

**G. Settlement, holds and reserves**

26. Your terms and settlement FAQ give T+2 as the default; your offer gives T+1 by 8 p.m. to GST-registered
    businesses. Which cycle would a newly formed company get before and after it has a GST number, during and after the
    offer, and for every method? What is the cut-off time, when does a new account get its first settlement, and
    is there a minimum amount? We will settle to a current account in the company's name.
27. Instant settlement: your pages show 0.30 % plus GST, "may vary", and a ₹50,000 limit switched on for every
    account. Please confirm the fee for us, the daily limit, and how the limit is raised.
28. Holds and reserves. **This matters most to us.** (a) Your terms allow settlements to be withheld for fraud,
    high chargeback risk or "any other reasonable reasons" (Schedule A, clause 10.3). In which cases do you in fact
    hold a settlement, suspend an account, set a fixed or rolling reserve or ask a merchant to pre-fund? (b) For a
    new, small merchant in our category, is any reserve or delayed settlement applied from the first day, at what
    percentage and for how long? (c) How are we told, what must we send to release the money, and in how many
    working days do you decide? (d) To whom do we escalate? (e) Clause 2.7 speaks of holding money for at least 180
    days after termination. In which cases does that apply, and what is kept back after an ordinary closure?
29. Reports: what does the settlement report show for each payment (gross amount, fee, GST, refund, chargeback,
    UTR), when is it ready, and is there an API? Our system matches your settlements to our records every day. How
    long are reports kept?

**H. Account types, and changing from one to another**

30. We will be a newly formed One Person Company: a private company under the Companies Act, 2013 with one member
    and one director, a new current account and, at first, no GST number. (a) Do you onboard an OPC exactly as a
    private limited company? If not, what differs? (b) What is the largest single payment, and any monthly or
    yearly limit, for a company a few weeks old with no trading history? (c) Is any feature closed to it (automatic
    debits, links, instant settlement, Easy Split, international cards)? (d) Can the account be activated before
    the GST number exists? What changes in price, offer, settlement or review when the number arrives? (e) Your
    payments FAQ says a partly activated account is limited to ₹50,000 a month: what is partial activation, and
    how long does it last?
31. RBI's Payment Aggregator Directions (paragraph 13(b)) allow a simpler check for a merchant with turnover up to
    ₹40 lakh: PAN, a contact point verification and one official document. Do you use this route? Does it mean a
    visit to our address? What changes if our turnover later passes ₹40 lakh?
32. Within a year or two the OPC may convert to a private limited company. We understand that the company and its
    PAN stay the same and that its name and CIN change. (a) Is that an update to the same account or a new account?
    (b) Which papers do you need, how long does it take, and are payments or settlements paused meanwhile? (c) If a
    new account is needed: what carries over (API keys, webhook settings, price, offer, limits, standing with your
    risk team, saved cards, mandates, links), can both run side by side, and for how long can we refund old
    payments, answer old disputes and download old reports and fee invoices? (d) Is the KYC verification fee
    charged again?
33. What name does the payer see on the checkout, in the UPI app and on a bank or card statement: the company's
    registered name or our brand name? Can we choose, and what proof of the brand do you need?

**I. Approval**

34. Documents: we read your list for a company as the incorporation papers, the business PAN, the owner's PAN,
    website details, a declaration of beneficial ownership and a signed service agreement. (a) Is that complete
    for an OPC in our category? (b) An OPC with one director holds no board meeting: is a resolution signed by the
    sole director accepted as the authority, if you ask for one? (c) Do you ask for the declaration of commencement
    of business (Form INC-20A), proof of the current account, or a Udyam or Shops and Establishments registration?
    (d) Is a video or in-person check of the director needed? (e) Your FAQ lists "AOC for PCI-DSS compliance" for
    SaaS businesses: does that apply to us when we use your hosted checkout?
35. Website: your FAQ says the site must be live and show terms and conditions, about us, contact us (an email and
    a working phone number), a privacy policy and the registered business name; and, "based on business model", a
    refund policy, a shipping policy, products or services and pricing. (a) Which of these apply to a service with
    nothing to ship, and what must each say? (b) Our site will be in an invited pilot when we apply: is that
    enough? (c) Buying happens inside a signed-in dashboard: do you need a test sign-in? (d) Must the checkout be
    built before approval? (e) Our Android app shows no price and no way to buy: does it need a review?
36. Which business category and merchant category code would you give us? Is any part of our plan in the negative,
    risky or restricted lists of Attachment A to your terms?
37. Your FAQ says an account is activated within 24 to 48 working hours after documents are verified. How long does
    the verification itself take, and the website review, for a company a few weeks old with no trading history? What
    are the common reasons for rejection? How often is KYC repeated?

**J. The prepaid advertising balance**

38. A business pays us an advance for our advertising, from ₹200. It is used only to pay our own advertising
    charges, oldest money first. It cannot be sent to anyone, cannot be taken out as cash and cannot pay any third
    party. Any part still unused 5 months after its top-up is returned automatically to the original payment
    method, and the business may ask for its unused balance back at any time. We read this as an advance for our
    own service and, at most, a closed system instrument under paragraph 2.1 of RBI's Master Directions on Prepaid
    Payment Instruments, which needs no RBI authorisation. Your terms say a merchant shall not offer "any wallet
    services" outside bill and utility payments (clause 8.1, item 20), and Attachment A lists gift cards as a risky
    category. Please confirm in writing (a) that our prepaid balance is neither of these and is allowed on your
    gateway, and (b) whether you class it as a restricted or higher-risk category or as an ordinary advance
    payment.
39. What do you need to see to confirm it: our terms, the screens, a description of the ledger, a legal opinion, an
    undertaking?
40. Do you set any condition: a cap on one top-up or on the balance; methods that may not be used to top up (for
    example credit cards); a different category code or fee for top-ups; rules for refunding unused balance; rules
    for free promotional balance; wording you need on our Refund and cancellation page?

**K. Later products**

41. Much later we may take a customer's payment for a booking or a voucher and pass it to the business, keeping a
    commission. (a) Is Easy Split open to us, and from which account type or turnover? (b) Your FAQ gives 0.2 % for
    each split on top of gateway charges, and your charges page shows "0.20%" and "0.25%" with no labels: which
    applies, and what do vendor payouts cost? (c) What KYC does each business need, when is it paid, and who bears
    refunds and disputes? (Your FAQ says a disputed amount is withheld from the merchant.) (d) What do paragraphs
    10(b) and 13(f) of RBI's Directions, on marketplaces, require of us?
42. Before that we will add a per-lead fee, a fee for each notification sent and a one-time set-up fee, all paid by
    businesses for our own services. Can these run on the same account without a new approval? What must we tell
    you before adding a product?

**L. Tax**

43. Fee invoices: your FAQ says an invoice appears in the dashboard on or after the 5th of the next month. In whose
    name and PAN is it before we have a GSTIN? When we register for GST in the middle of a year, how is the GSTIN
    added and from which invoice does it show? During the zero-fee offer GST is charged as if the fee were 1.95 %:
    is a tax invoice issued for that GST?
44. Tax deducted at source: do you expect us to deduct tax on your fees, given that you take the fee before you
    settle? If so, how is it handled, and how do we send the certificate? Do you deduct any tax from our
    settlements?

**M. Data and card details**

45. Is all payment data for our transactions stored only in India, as RBI's circular of 6 April 2018 requires? (One
    schedule of your terms says data is hosted on servers only in India: does that cover the payment gateway?) Is
    anything processed abroad?
46. Please send your current PCI DSS attestation of compliance. Your documents say the hosted checkout removes the
    PCI DSS requirement at the merchant's end. Please confirm that for our integration, and say which
    self-assessment form, if any, applies to us. Who holds the tokens for saved cards?
47. Personal data: what do you collect from the people who pay us, and for what purpose? Do you offer your own
    products (loans, cards, offers) to our payers? Do you sign a data processing agreement, how soon do you tell us
    of a breach, and what is deleted when we leave?

**N. Integration**

48. Webhooks: your documents say each call carries the x-webhook-signature and x-webhook-timestamp headers,
    delivery is at least once, and a failed delivery is retried three times at 2, 10 and 30 minutes, or on a plan
    we set with up to 10 retries. Please add: (a) the signing method, and how to change the secret; (b) the
    response time you expect, and what happens after the last retry; (c) whether events can arrive out of order;
    (d) the source IP addresses; (e) which events exist for payments, refunds, settlements, disputes and mandates;
    (f) how to fetch or replay the events of a time window after an outage; (g) the exact name of the header that
    marks a repeated webhook (your page calls it "x-idempotency-header").
49. Idempotency: your documents mention an x-idempotency-key on Create Order. Which other calls accept it (refund,
    subscription charge), for how long is the key remembered, and what happens when the same key arrives with a
    different body?
50. Payment states: (a) can a payment succeed after our order has timed out, and do you then refund it by yourself
    or wait for us? (b) How long can a UPI payment stay pending? (c) Can one order ever have two successful
    payments? (d) Which API gives the final status?
51. Sandbox: what can we simulate (UPI success, failure and pending; cards; net banking; refunds; disputes; mandate
    registration and debits; settlements; every webhook)? How does the sandbox differ from production? Is it open
    before KYC?
52. Rate limits: your table shows, each minute in production, 200 for Create Order, 400 for Get Order, 100 for
    Initiate Refund and 30 for Get Settlements, raised on request in 1 to 2 business days. Does that apply to a new
    account, and what are the limits for the subscription APIs? How much notice do you give before an API version
    is withdrawn? Do you maintain SDKs for .NET and JavaScript?
53. Uptime: your terms promise "reasonable efforts" and no figure. What do you commit to, how is it measured and
    what is the remedy? Does status.cashfree.com keep a public history? How much notice of planned maintenance do
    you give?

**O. Support**

54. For a merchant of our size: the support channels and hours, response and resolution times by severity, the
    escalation path, and the volume at which a named account manager is given. Who is our contact for a held
    settlement?

**P. Contract**

55. Is there a minimum monthly fee, a lock-in or any exclusivity? We will keep a second gateway account as a
    standby.
56. Your pricing FAQ says "Charges can change without prior notice", and your terms may change at any time (clause
    16.6). Will you give us written notice of a change in price or terms, of how many days? Will you hold the
    quoted prices for 12 months?
57. Leaving: (a) your terms let you end the agreement on 30 days' notice (Schedule A, clause 16.1): what notice do
    we give? (b) Clause 7 lets you close an account that is inactive for 3 months. We may keep this account as an
    idle standby: would it be closed, and what keeps it open? (c) How long is money kept after closing? (d) How do
    we export our data? (e) Your terms cap liability at one month's fees: please confirm.

**Q. Offers and programmes**

58. Your zero-fee offer (charges page and pricing FAQ): no platform fee on the first ₹20,00,000 for new merchants who
    sign up on or after 21 July 2026; campaign to 31 March 2027; GST still charged as if the fee were 1.95 %; American
    Express, Diners, corporate cards, EMI, prepaid cards, pay later, subscriptions, international cards and any method
    with a standard rate of 3 % or more left out; withdrawn if credit cards are 60 % or more of the value; one per PAN
    or bank account; not for merchants with custom pricing or referred by a partner. (a) Does a newly formed company
    without a GST number qualify? (b) Is 31 March 2027 the last day to sign up, the last day to be activated, or the
    last day the zero fee applies? If our first sale is after that date, do we get anything? (c) Is the ₹20 lakh
    counted without a time limit? (d) The charges page checks the card share once the value reaches ₹1 lakh; the FAQ
    says after 5 transactions and ₹5,00,000. Which is right? (e) If the OPC later converts to a private limited
    company, does the offer carry on unchanged? (f) Does asking for this quote, a custom price for automatic debits,
    or signing up after speaking to your sales team count as "custom pricing" or "referred by a partner" and remove
    the offer? (g) Is T+1 settlement open to a business without GST?
59. Startup programmes: your "DPIIT Startup India" and "TIDES IIT Roorkee" pages offer up to ₹20 lakh in gateway
    credits. Are they open to a newly formed company that does not yet have DPIIT recognition? How do they differ
    from the zero-fee offer, and can they be combined with it?

**R. Refund runs, complaints and the quote itself**

61. Automatic refunds. Each [DAY OR WEEK] we will return, by your refund API, every paid balance that is still
    unused 5 months after its top-up. These are part refunds of one payment, from a few rupees to ₹9,999, and there
    may be some hundreds in a month. (a) Is there a smallest refund amount, a limit on refunds in a day, or a batch
    API or file upload? (b) Is any fee charged for each refund? (c) Do you treat a high count of small refunds as a
    risk signal that can lead to a review or a hold? If so, what should we tell your risk team in advance?
62. A refund that cannot reach its source (a closed bank account, a cancelled or expired card, a UPI address that no
    longer exists). (a) How and when are we told: a webhook, a status, a report? (b) Does the money come back to our
    balance, and after how long? (c) May we then pay it by bank transfer to an account in the same payer's name, as
    paragraph 10(f) of RBI's Payment Aggregator Directions allows at the payer's request? Do you offer that payout,
    and at what price? (d) What record should we keep to show the refund was made?
63. UPI and RuPay debit cards. The Government's rule of 2019 set the merchant discount rate on both to zero. How
    does your platform fee on these two methods stand with that rule? May any of it be passed on to the payer? (We
    do not intend to pass it on.)
64. Complaints about you. Who is your nodal or grievance officer for merchants, what are the escalation steps and
    the days for each, and can a merchant take an unresolved complaint to the Reserve Bank's ombudsman?
65. The people who pay us. What do you tell our payer when a payment fails after money has left the account, and
    within how many days is it returned without our action? Which of your contact details may we show on our
    Refund and cancellation page for a refund that is delayed at the bank?
66. This quote. Until what date are the prices in your reply valid? Will they be written into the schedule of the
    agreement we sign, and who on your side signs it? If our account is later moved to another plan or price list,
    how are we told?

**S. Anything else**

60. Is there anything we have not asked that we should know before we choose? Please list any fee, limit or
    condition not covered above.

Thank you. I look forward to your reply.

[OWNER NAME]
[ROLE], [ENTITY NAME]
[PHONE] · [EMAIL] · [WEBSITE URL]

---

## 3. Comparison sheet and scoring guide

### 3.1 The sheet

One row for each question. Copy each written answer into its cell with the date and the role of the person who gave it
(not the name: this file holds no personal data). The "public page" columns show what each gateway's own pages said on
2026-12-31; the letters in brackets are the sources in §5.4. Rows 61 to 66 were added on review and nothing was read
for them. "Not stated" means the pages we read did not say. "Via search" means the line came from a search summary of
the page, not from the page opened in full.

| # | Topic | Razorpay: public page | Cashfree: public page | Razorpay: written answer | Cashfree: written answer | Note |
|---|---|---|---|---|---|---|
| 1 | Fee by method | 2 % on UPI, RuPay debit, other domestic cards (Amex and Diners included), net banking, wallets; corporate cards 2.15 %; international up to 3 %; plus 18 % GST on the fee [R1] | 1.95 % on UPI, domestic cards including RuPay, net banking, wallets; UPI with RuPay credit card 2.15 %; corporate 2.25 %; Amex and Diners 2.95 %; international 2.99 %; GST extra; an unlabelled "2.0%" is also shown [C1, C2] | | | At ₹84,000 a month the two list prices differ by about ₹50 a month (estimate, §3.2). Not a deciding row |
| 2 | Fee on failed payments; rounding | Fee is "per successful transaction" [R1] | Not stated | | | |
| 3 | Choosing and ordering methods | Not stated | Not stated | | | Keeps cost down. Cashfree's offer is withdrawn if credit cards reach 60 % of the value |
| 4 | UPI: possible MDR, limit, QR and app | UPI is "MDR-free"; the 2 % platform fee applies [R1] | UPI charges "as per the applicable law" [C1] | | | The MDR on UPI above ₹2,000 is deferred with no date [G5; MF-05] |
| 5 | Other charges | Set-up ₹0, annual ₹0; a KYC processing fee of ₹199 plus taxes "may" apply [R1, R16] | No set-up or annual fee; KYC verification fee of ₹199 for a merchant without GST, returned after ₹25,000 in 180 days, not if declined [C2, C4] | | | New since MF-01 |
| 6 | Volume tiers | Custom pricing above ₹5,00,000 a month [R1] | Custom pricing for enterprise merchants [C2] | | | We are far below both |
| 7 | UPI AutoPay price | "Pricing available on request" [R1]. Blog: set-up bundled, no per-retry charge "up to standard limit" [R20]. Authorisation ₹5 (FAQ) or ₹1 (blog), refunded automatically [R8, R20] | "₹7.5 + ₹5" under ₹1,000 and "₹7.5 + ₹15" from ₹1,000, unlabelled [C1]. A Cashfree blog reads it as ₹7.5 a mandate plus ₹5 or ₹15 a debit (via search) [C20]. Authorisation ₹1 [C6] | | | Decides whether monthly renewal is built (MI-1). Insist on the worked example |
| 8 | Card mandates and bank mandates | Cards 0.9 % plus platform fees; NACH and e-mandate on request [R1]. Recurring on debit cards of 4 banks only [R8] | Cards and NACH "₹7.5 + ₹7.5"; "Platform fees per transaction applies separately" [C1] | | | |
| 9 | Mandate limits | UPI ₹15,000 a debit for subscriptions; mandate up to ₹1,00,000; e-mandate up to ₹1 crore; all frequencies on UPI [R8, R9] | Other categories: ₹15,000 without PIN; registration up to ₹25,000 (on-demand) or ₹1,00,000 (periodic); daily to yearly [C6] | | | RBI: ₹15,000 without a second factor [G2] |
| 10 | Pre-debit notice | Cards: debit raised 36 hours ahead, the bank sends an SMS [R8]. UPI not stated | Cashfree sends it at least 24 hours ahead; retried each hour, 7 attempts; no notice, no debit [C6] | | | RBI: the issuer sends it at least 24 hours ahead [G2] |
| 11 | Retries | No count given; "pending", then "halted" [R10] | UPI: 3 retries the same day, an hour apart; none for cards and NACH [C6, C7, C8]. A marketing page says up to 10 (via search) [C20] | | | NPCI: 1 attempt and 3 retries, outside peak hours [G4] |
| 12 | Cancel, pause, change | Payer cancels in the UPI app, or at the bank for cards and e-mandate; merchant by API; a UPI or e-mandate subscription cannot be updated [R8] | Payer pauses or revokes in the UPI app; merchant cancels, pauses or changes plan by API; whether that revokes at NPCI is not stated [C6, C8] | | | NPCI §14.21: revocation on the merchant's site must reach the AutoPay channel [G4] |
| 13 | Success rates | One lender at "approximately 97 %" (blog) [R20] | Not published | | | No official rate exists (MF-08) |
| 14 | Auto-debit for a new company; moving mandates | Not stated | Above ₹15,000 only on request [C6]; otherwise not stated | | | |
| 15 | Subscription product | Plans, add-ons, pause, cancel [R7]. Blog says no separate fee; pricing page says 0.9 % on cards [R20, R1] | Periodic and on-demand subscriptions [C6, C7] | | | Our design keeps the billing rules in our own system (04 §18) |
| 16 | Payment links | Included at no extra cost; part payment, expiry, SMS reminders, API; links made in the dashboard work before website approval [R1, R14, R15] | Free with the gateway; sent by email or SMS, no integration needed [C1, C13] | | | Useful for selling the Growth plan in person (stage B) |
| 17 | Hosted pages, forms, invoices | Payment pages and buttons 0.2 % extra; invoices included [R1] | Payment Forms free [C1] | | | |
| 18 | Refund fees | Normal ₹0; instant ₹7.99, ₹11.99 or ₹14.99 by amount [R1]. Fee and GST on the original payment are not returned (via search) [R6] | Standard: none listed. Instant: a fee, amount not listed. Return of the original fee: not stated [C11] | | | If the fee is kept, each 7-day refund and each return of balance costs us the fee on the money returned. Reported for Razorpay through a search summary only; not stated by Cashfree. Ask both; assume nothing |
| 19 | Refund speed | Normal 5 to 7 working days; instant "almost immediately" [R6] | UPI up to 5 working days, cards up to 7, net banking and wallets 7 to 10 [C11] | | | |
| 20 | Part refunds; refund window by method | Several part refunds; no normal refund after 6 months; to the source only [R6] | Part refunds; only within six months [C11] | | | Our automatic return at 5 months sits inside the six months only if the window is the same for every method and runs from the payment. RBI: original method unless the payer asks otherwise [G1 ¶10(f)] |
| 21 | Where refund money comes from | From the current balance; add funds if short (via search) [R6] | Not stated | | | |
| 22 | Chargeback fees | Not published; "disclosed at onboarding" (blog) [R20] | Not published; arbitration costs the loser a fee, no amount [C12] | | | |
| 23 | Days to send evidence | Not on the pages read | 3 days (1 for fraud); pre-arbitration 2; arbitration 1; miss it and lose [C12] | | | Someone must read dispute mail every day |
| 24 | Held or debited; who bears the loss | A lost dispute is deducted from the account [R11] | A lost dispute is debited; unpaid sums carry interest [C5] | | | Our design locks the matching balance (04 §5.6) |
| 25 | Evidence; thresholds | Not stated | May end the agreement above a 1 % chargeback ratio [C5] | | | |
| 26 | Settlement cycle | T+2 working days, domestic [R3] | T+2 by default (terms and FAQ); T+1 by 8 p.m. during the offer, for GST-registered businesses [C5, C9, C2] | | | RBI sets no period; the agreement must state it [G1] |
| 27 | Instant settlement | On request; from ₹100; fee shown before confirming, not published [R4] | 0.30 % plus GST, "may vary"; a ₹50,000 limit is on by default [C1, C10] | | | Not needed at our size |
| 28 | Holds and reserves | A settlement can be held "if Razorpay detects risk"; the reserves page covers international payments only [R3, R5] | May withhold for fraud, chargeback risk or "any other reasonable reasons"; at least 180 days after termination in some cases; may ask a merchant to pre-fund [C5] | | | The main risk (MF-06). Mark a vague answer down |
| 29 | Settlement reports | Report with settlement ID and UTR; reconciliation API; webhook [R3] | Report with UTR, fee and GST fields; settlement webhooks [C9] | | | Needed for PAY-V2-02 |
| 30 | A new One Person Company: onboarding, limits, features, no GST yet | The limit "depends on your business category" [R23]. No amount limit after activation; an unregistered business needs PayPal for international payments (both via search) [R29] | Partial activation ₹50,000 a month; after full activation "limits are set by your bank" [C13] | | | Neither gateway's pages name an OPC. The entity is decided (an OPC); this row tests that a company weeks old is taken |
| 31 | RBI's simpler check up to ₹40 lakh | A blog says it is not a general exemption [R19] | Not stated | | | The check includes a physical check of the address [G1 ¶4(b), ¶13(b)] |
| 32 | Conversion of the OPC to a private limited company | Not stated | An unregistered business signs up as Individual, then must "create a new account" [C3] | | | Cashfree's line is about an unregistered business, which is not our route. Same company and PAN after conversion: **[Likely]** (`entity-decision.md` 3.12) |
| 33 | Name the payer sees | Not stated | Not stated | | | The owner's own name must not show; the company's name or the brand should |
| 34 | Documents for an OPC; the sole director's authority | By type: see §5.1 [R2] | By type: see §5.1 [C3] | | | |
| 35 | Website pages | About us, Contact us, Pricing, Terms, Privacy, Cancellation and Refund; Shipping in some flows [R15] | Terms, about us, contact us, privacy, registered name; refund, shipping, products and pricing "based on business model" [C3] | | | A launch task of its own (§4) |
| 36 | Category; prohibited list | Merchant terms not found on the live site [R24] | Attachment A: negative, risky and restricted lists; gift cards are "risky" [C5] | | | |
| 37 | Days to approve | "No single completion time"; website verified within 3 working days (blogs) [R18, R19] | Activated 24 to 48 working hours after documents are verified [C3] | | | |
| 38 | Prepaid balance (advertising advance) allowed; how it is classed | KYC page asks a PPI certificate of "Pre-paid/E-wallet" businesses and an RBI certificate for gift vouchers [R2] | Terms: no "wallet services" outside bill and utility payments (clause 8.1, item 20); gift cards "risky" [C5] | | | **A gate.** RBI: a closed system instrument needs no authorisation [G3 ¶2.1; MF-19] |
| 39 | What they need to see | Not stated | Not stated | | | Goes to the lawyer with item 5 of `monetization.md` §10 |
| 40 | Conditions on the balance; wording on the refund page | Not stated | Not stated | | | |
| 41 | Split settlement | Route: 0.25 % plus platform fees; needs turnover above ₹40 lakh by GST returns, or exports above ₹5 lakh, and direct dealing with the payer [R1, R12] | Easy Split: 0.2 % a split (FAQ); "0.20%" and "0.25%" unlabelled (charges page); on request; up to 5 vendors a payment; money held up to 45 days [C14, C1] | | | Far off. RBI ¶10(b), ¶13(f) [G1] |
| 42 | New products on the same account | Not stated | Not stated | | | |
| 43 | Fee invoices | Monthly invoice report in the dashboard; GSTIN set in account settings (via search) [R30] | Invoice on or after the 5th of the next month; GST on 1.95 % is charged even during the offer [C2] | | | For the accountant (MF-17) |
| 44 | Tax deducted at source | Not stated | FAQ describes Form 16A claims [C2] | | | For the accountant (MF-18) |
| 45 | Data kept in India | PCI DSS Level 1; a statement on data location only in blogs (via search) [R26] | One schedule of the terms: servers "located only within India" [C5] | | | RBI requires it of the aggregator [G1 ¶9(c)] |
| 46 | Card details and PCI scope | Blog: hosted checkout "likely" SAQ A (via search) [R26] | Hosted checkout removes the PCI DSS need at the merchant's end; PCI DSS v4.0.1 Level 1 (via search) [C17] | | | We hold no card data (PAY-V2-01) |
| 47 | Personal data | Privacy policy not read | Privacy policy not read | | | For the security-privacy review |
| 48 | Webhooks | X-Razorpay-Signature; x-razorpay-event-id; retried with growing gaps for 24 hours, then the webhook is disabled; duplicates possible [R13] | x-webhook-signature and x-webhook-timestamp; at least once; 3 retries at 2, 10 and 30 minutes, or custom up to 10 [C15] | | | V2-WAL-01.3 needs a signature, an event ID and a way to replay (PAY-V2-04) |
| 49 | Idempotency | Headers exist for refunds and transfers; none found for Orders (via search) [R25] | x-idempotency-key on Create Order (via search) [C21] | | | V2-MON-03, V2-REF-02.2 |
| 50 | Late success, pending, final status | Not read | "PAYMENT_SUCCESS_WEBHOOK" is "the only final confirmation of payment" [C15] | | | V2-WAL-01.2, V2-WAL-01.9 |
| 51 | Test mode | Test mode with its own keys, no real money, no time limit (blog) [R19] | Sandbox with its own keys, open before activation [C13] | | | |
| 52 | Rate limits, versions, SDKs | About 100 a minute for each key on Orders and Payments (via search) [R25] | Production, each minute: Create Order 200, Get Order 400, Initiate Refund 100, Get Settlements 30 [C16] | | | Far above our need |
| 53 | Uptime and status page | A status page exists; no commitment found [R27] | "Reasonable efforts", no figure; a status page exists [C5, C19] | | | |
| 54 | Support | Tickets; chat for selected accounts, 10 a.m. to 10 p.m. on working days; a call within 2 hours of an escalation [R22] | Support form and chat; hours not found [C13] | | | |
| 55 | Minimum fee, lock-in | Blog: none [R21] | None found in the terms [C5] | | | |
| 56 | Notice of a price change | Not found | "Charges can change without prior notice" [C2]; terms may change at any time [C5] | | | |
| 57 | Leaving | Blog: no exit fee; holds may apply for pending chargebacks or refunds [R21] | Cashfree may end on 30 days' notice; an account inactive for 3 months may be closed; liability capped at one month's fees [C5] | | | An idle standby account (MF-06) may be closed |
| 58 | New-merchant offer | 0 % for 90 days from activation or on the first ₹5,00,000; activated on or after 1 July 2026; GST still charged; one per PAN or bank account [R16] | 0 % on the first ₹20,00,000; sign-up on or after 21 July 2026; campaign to 31 March 2027; GST on 1.95 % still charged; subscriptions and others left out; not with custom pricing or a partner referral [C1, C2] | | | Worth about ₹5,000 (Razorpay) or ₹19,700 (Cashfree) in the middle case (estimate, §3.2). Both offers may have ended or changed by the first sale |
| 59 | Startup programmes | Rize; an older waiver with MeitY Startup Hub, not dated 2026 (via search) [R28] | DPIIT and TIDES pages: up to ₹20 lakh in credits, terms not shown [C18] | | | |
| 60 | Anything else | | | | | Last in each email |
| 61 | Automatic refund runs: smallest amount, daily limit, batch, fee, risk signal | Not read | Refund API limit 100 a minute [C16]; otherwise not read | | | The 5-month return makes many small part refunds. A hold caused by them would stop the returns themselves |
| 62 | A refund that cannot reach its source | Not read | Not read | | | We must still pay within 7 days; after 15 days an unpaid refund may count as a deposit (`entity-decision.md` 3.10). The refund policy names the fall-back |
| 63 | Platform fee on UPI and RuPay debit against the zero-charge rule | Charges 2 % on both [R1] | Charges 1.95 % on both [C1] | | | The rule (zero merchant discount rate from 1 January 2020) is stated from memory: **[To confirm]** |
| 64 | Complaints about the gateway; the ombudsman | Not read | Not read | | | RBI asks an aggregator to show an officer and an escalation path [G1 ¶8]. Whether the ombudsman scheme takes a merchant's complaint: **[To confirm]** |
| 65 | What the payer is told on a failed payment or a slow refund | Not read | Not read | | | Feeds the Refund and cancellation page |
| 66 | Validity of the quote; in the signed schedule | Not found | "Charges can change without prior notice" [C2] | | | With row 56 |

### 3.2 Scoring guide

**First, five gates.** A "no" removes that gateway for the stage named, whatever its score.

| Gate | Questions | For |
|---|---|---|
| It will open an account for a newly formed One Person Company, without GST, with the website as it will be at launch | 30, 34 to 37 | Stage B (the Growth plan) |
| It confirms **in writing** that the prepaid advertising balance is allowed | 38 to 40 | Stage C (pay per contact). If only one gateway says yes, that one carries stage C |
| A part refund to the source is possible 5 months after the payment, for every method we accept, by API | 20, 61 | Stage C. If a method fails this gate, that method is switched off for top-ups, not the gateway |
| Payment data stays in India, and its hosted checkout keeps card details off our systems | 45, 46 | Every stage |
| Webhooks are signed and carry an event ID, missed events can be fetched again, refunds run by API, and a settlement report comes every day | 29, 48 to 50 | Every stage: the design in 04 §5 and §6 rests on these |

**Then score what is left.** Give each line 0 (bad or no answer), 1, 2 or 3 (clear and good), multiply by the
weight and add up. The most is 300. The weights are a proposal for the owner to change.

| Order | What matters | Questions | Weight | Why |
|---|---|---|---|---|
| 1 | Money does not get stuck: when settlements are held, how they are released, whom to call, what is kept back after closing | 26, 28, 54, 57 | 25 | Merchants' complaints are mostly about held settlements (MF-06). One founder with running costs of ₹16,000 to ₹41,000 a month cannot wait weeks for a month's income. A clear rule and a named contact are worth more than any fee |
| 2 | Refunds fit our promises | 18 to 21, 61, 62 | 15 | We promise a full refund of a first purchase cancelled within 7 days, a return of unused balance at 5 months and on request, and every refund sent within 7 days. Both gateways' pages stop refunds at six months. Whether either keeps its fee on a refunded payment is not confirmed |
| 3 | A new company is taken as it is, and its later conversion is an update | 30 to 33 | 12 | The merchant is a One Person Company a few weeks old, with no GST number and no history. A cap, a reserve or a forced new account on conversion costs more than any fee |
| 4 | Integration and daily matching | 29, 48 to 53 | 12 | The build assumes signed webhooks, idempotent calls, a replay after an outage and a settlement report to match (04 §4 to §6) |
| 5 | Speed and effort of approval | 34 to 37 | 8 | A gateway account is on the list of things that must be true before the first rupee (`monetization.md` §10, item 7) |
| 6 | Cost of one-time payments in the first year, offers and extra charges included | 1 to 6, 58, 59 | 8 | The sums are small: see the table below |
| 7 | Disputes: days to answer, fees, who bears the loss | 22 to 25 | 6 | Rare for us, but a 3-day window can be missed by a one-person team |
| 8 | Automatic debits: price, rules, success rate | 7 to 15 | 6 | Not used at the start. Raise this weight if monthly renewal is to be built in the first year |
| 9 | Contract: notice of changes, leaving, lock-in, a quote that is written into the schedule | 55 to 57, 64, 66 | 5 | We plan to hold two gateways, so leaving one is cheap; notice of a price change still matters |
| 10 | How they answered: speed, completeness, a named person | this exchange | 3 | The best sign of the support we will get later |

**Why cost ranks sixth.** Estimates, from the three cases in §1. Method: yearly value × the list rate × 1.18 for
GST; an offer saves the fee but not the GST on it. Assumed: every payment is by a method the offer covers; value is
even across the year; Razorpay's 90 days begin at our first sale and Cashfree's offer lasts our whole first year.
Questions 58(b) and 58(c) test the last two assumptions.

| | Low (₹14,000 a month) | Middle (₹84,000 a month) | High (₹1,40,000 a month) |
|---|---|---|---|
| Value in a year | ₹1,68,000 | ₹10,08,000 | ₹16,80,000 |
| Razorpay at list price (2 % + GST = 2.36 %) | about ₹3,965 | about ₹23,789 | about ₹39,648 |
| Cashfree at list price (1.95 % + GST = 2.301 %) | about ₹3,866 | about ₹23,194 | about ₹38,657 |
| Saved by Razorpay's welcome offer (3 months of fee) | about ₹840 | about ₹5,040 | about ₹8,400 |
| Saved by Cashfree's zero-fee offer (a year of fee, under the ₹20 lakh cap) | about ₹3,276 | about ₹19,656 | about ₹32,760 |

Even in the high case the two gateways differ by about ₹25,000 in the year, offers included. One held settlement
of a month's income in that case is ₹1,40,000. Each gateway may also take a one-time ₹199 KYC fee. The table
leaves out refunds: if a gateway keeps its fee on refunded money, the 5-month returns add a cost that grows with the
share of balance left unused (question 18).

**Reading the result.** The plan is to open both accounts, Razorpay first and Cashfree second (DEC-114). The score
decides whether that order stands. A suggested rule: keep the order unless Cashfree leads by 30 points or more, or
Razorpay fails a gate. A gateway that does not answer the questions in rows 20, 28, 30 to 33, 38 and 61 in writing
scores 0 on those lines. Questions 63 and 65 are not scored: they feed our own pages.

---

## 4. Before sending

### 4.1 What must exist first

To **ask** for a quote, items 1, 2 and 3 are enough. To **apply** for an account, all of them are needed.

| # | Item | Why | State on 2027-01-01 |
|---|---|---|---|
| 1 | The owner's check of §1 and both emails, and every placeholder filled in the email (not in this file) | The summary is what the gateway's risk team will hold us to | Not done |
| 2 | A business email address on the website's own domain, and a phone number that is answered | Both check a Contact page; Cashfree asks for an email and a valid phone number on it [R15, C3] | [OWNER TO FILL] |
| 3 | The owner's figures: the brand name, the likely month of the first sale, the share of payments expected to be refunded | The gateway will ask; question 58 depends on the date | Not in the fact sheet |
| 4 | The company (launch blocker C7): a One Person Company, incorporated, with its declaration of commencement of business filed | The owner decided the form on 2027-01-01. Nothing is sold, and no account is applied for, before the company may lawfully trade | Being formed |
| 5 | The company's PAN; the director's PAN and address proof | Asked of every company [R2, C3] | Comes with incorporation |
| 6 | A current account in the company's name | Settlements go only to it, and the company's money must stay apart from the owner's | No current account |
| 7 | The sole director's signed resolution naming the signatory and approving the gateway agreement | Razorpay asks a board resolution or a power of attorney [R2]; question 34 asks both what they accept from an OPC | Not written |
| 8 | **Public pages on the live website:** Pricing (the real prices on sale); Refund and cancellation (the 7-day refund, the return of unused balance at 5 months and on request, every refund sent within 7 days); Terms; Privacy; Contact (email, phone, postal address); About us; the company's registered name and office on the site; and a line that nothing is shipped and the service is delivered online | Each gateway checks these before it gives live keys [R15, C3]. They must say the same as §1 | The site has Terms, Privacy and Grievance Officer pages and a "For businesses" page. It has no Pricing, Refund and cancellation, Contact or About page (routes under `web/src/app/[locale]` on this branch). Nothing is on sale yet, so these pages are a stage B task |
| 9 | The lawyer's view of the prepaid balance and its refund conditions (`monetization.md` §10, item 5) | Questions 38 to 40 put our reading to the gateway; it should be the lawyer's reading too | Open |
| 10 | The accountant's view on when to register for GST | It changes the KYC fee, Cashfree's T+1 settlement and the fee invoices (questions 5, 26, 43) | Open (MF-17) |

### 4.2 Who signs

- **The request:** the sole director, from the business email address. A request may go out before the company is
  formed, signed as "founder, company being formed"; it then says so, and no application follows until item 4 is met.
- **The application and the gateway's agreement:** the company, by its sole director, on a written resolution
  (Razorpay asks for a board resolution or a power of attorney [R2]). Cashfree asks for a signed service agreement
  and a declaration of beneficial ownership [C3]. Nothing is signed in the owner's own name.
- **Before signing:** the lawyer reads the merchant agreement, above all the clauses on holding money, liability,
  changes to terms and ending the agreement. Add it to `Docs/legal/lawyer-review-pack.md` as a new item.

### 4.3 Traps to avoid before clicking "sign up"

- **Do not activate Razorpay months before the first sale.** Its 90 free days run from activation [R16], unless the
  answer to question 58(b) says otherwise.
- **Sign up with Cashfree directly, not through a partner or reseller,** and take no custom rate until question
  58(f) is answered. Its zero-fee offer leaves out partner-referred merchants and merchants on custom pricing [C1].
- **Both offers are one per PAN or bank account** [R16, C2]. Open no account in the owner's own name, and none for
  the company before it is ready to sell.
- **Both offers may be gone by the first sale.** Cashfree's campaign is shown to 31 March 2027 and the pilot has
  moved. Score the gateways at list price and treat an offer as a bonus.
- **Apply only when the pages in item 8 are ready.** Cashfree does not return the ₹199 fee if the account is
  declined [C4].
- **Do not open the standby account long before it is needed.** Cashfree may close an account that is inactive for
  3 months [C5]; question 57 asks what keeps it open.
- **Describe the prepaid balance in the words of §1, in every form.** To a gateway's risk team "wallet" means a
  regulated instrument. Ours is an advance payment for our own service, and questions 38 to 40 ask each gateway to
  confirm that reading in writing. Do not go live with top-ups on a spoken yes.
- **Expect a short first reply.** A small merchant is often pointed back to the public pages. If so, ask once more
  for written answers to the fourteen questions named in §2, and record "no written answer" in the sheet.
  That is a result too.

### 4.4 What to do with the answers

| Decision the answers settle | Questions | Who decides | Then |
|---|---|---|---|
| Which gateway is first and which is second (DEC-114, decision 6) | All; §3.2 | Owner | Record in the decision log; update the table in `monetization.md` §9 |
| Whether a newly formed One Person Company is taken as it is, and what its conversion later costs (C7) | 30 to 34, 58 | Owner, with the company secretary | `entity-decision.md` 3.7 and 3.12 |
| Whether to build monthly automatic renewal, or stay with plans paid for 3 or 12 months (MI-1, V2-SUB-04) | 7 to 15 | Owner, product owner | The Growth plan design at stage B |
| Whether the prepaid balance can go live, and on which gateway (stage C; the `wallet.live_payments` switch in 04 §2) | 38 to 40 | Owner, lawyer | `monetization.md` §10, item 5 |
| The refund wording: whether the 5-month return reaches every method, which methods may top up, and how a refund is paid when it cannot reach its source | 18 to 21, 61, 62, 65 | Product owner, lawyer | Refund policy page; V2-OI-05 |
| Whether a standby account is worth keeping open (MF-06) | 55 to 57 | Owner | Runbook for a held settlement |
| When to register for GST | 5, 26, 43, 44 | Owner, accountant | `monetization.md` §10, item 2 |
| What the website must show before applying | 35 | Product owner | A stage B task list |
| Whether the gateway fits the design without changes | 29, 48 to 53 | Architect | 04 §5 and §6; the `IPaymentGateway` adapter |
| What is possible later for lead fees, notifications and commission | 41, 42 | Product owner | The proposals for those streams |

Keep the gateways' replies outside the repository if they name people. Put only the answers, with the date and the
sender's role, into the sheet. When both have replied, add a finding to `monetization-research.md` with the next
free number.

---

## 5. What the public pages already answer

All pages were read on **2026-12-31**. Letters in brackets are the sources in §5.4.

### 5.1 Settled by the public pages (ask only for confirmation)

| Topic | Razorpay | Cashfree Payments |
|---|---|---|
| Fee on one-time domestic payments | 2 % on every domestic method, UPI included; corporate cards 2.15 %; plus 18 % GST on the fee [R1] | 1.95 %; UPI with a RuPay credit card 2.15 %; corporate cards 2.25 %; Amex and Diners 2.95 %; plus GST [C1, C2] |
| Set-up and annual fee | ₹0 and ₹0 [R1] | None [C2] |
| One-time KYC fee | ₹199 plus taxes "may" apply [R16] | ₹199 for each account of a merchant without GST; returned after ₹25,000 of payments within 180 days of activation; not returned if declined [C4] |
| New-merchant offer | No platform fee for 90 days from activation or on the first ₹5,00,000, whichever ends first; accounts activated on or after 1 July 2026; domestic only; prepaid cards, corporate cards, Amex, Diners and EMI left out; GST still charged; one per PAN or bank account; may be withdrawn if credit cards pass 90 % of volume [R16, R17] | No platform fee on the first ₹20,00,000; sign-up on or after 21 July 2026, 12:00; campaign to 31 March 2027; GST charged as if the fee were 1.95 %; Amex, Diners, corporate cards, EMI, prepaid cards, pay later, subscriptions, international and any method at 3 % or more left out; withdrawn if credit cards are 60 % or more; one per PAN or bank account; not with custom pricing or a partner referral; T+1 by 8 p.m. for GST-registered businesses [C1, C2] |
| Payment links | Included at no extra cost; usable from the dashboard before the website is approved [R1, R15] | Free with the gateway [C1] |
| Normal refund | No fee; 5 to 7 working days; to the source only; part refunds allowed; not after 6 months [R1, R6]. That the fee and GST on the original payment are kept comes from a search summary, not a page opened in full: not settled | Up to 5 working days by UPI, 7 by card, 7 to 10 by net banking or wallet; part refunds allowed; only within six months [C11] |
| Instant refund | ₹7.99 up to ₹1,000; ₹11.99 up to ₹25,000; ₹14.99 above [R1] | Offered, for a fee the pages do not state [C11] |
| Settlement | T+2 working days; bank holidays excluded [R3] | T+2 by default; RBI's Mumbai holiday list [C5, C9] |
| Instant settlement | On request; price not published [R4] | 0.30 % plus GST, "may vary"; ₹50,000 limit by default [C1, C10] |
| Days to answer a dispute | Not on the pages read | 3 days (1 for fraud), 2 for pre-arbitration, 1 for arbitration [C12] |
| UPI AutoPay limits | ₹15,000 a debit for subscriptions [R8] | ₹15,000 a debit without PIN; registration up to ₹25,000 (on-demand) or ₹1,00,000 (periodic) for ordinary categories [C6] |
| UPI AutoPay notice and retries | Not stated for UPI | Cashfree sends the notice at least 24 hours ahead; 3 retries on the same day [C6] |
| Split settlement | Route: 0.25 % plus platform fees; turnover above ₹40 lakh by GST returns, or exports above ₹5 lakh [R1, R12] | Easy Split: 0.2 % a split, on request [C14] |
| Sign-up without a company or GST (not our route since 2027-01-01; kept as read) | Yes, as "Individual / Unregistered" [R2] | Yes, as "Individual"; a new account is needed once registered [C3] |
| Website or app needed | Yes [R15] | Yes, live [C3] |
| Webhooks | Signed; event ID; retried for 24 hours [R13] | Signed with a timestamp; at least once; 3 retries by default [C15] |
| API rate limits | About 100 a minute for each key (via search) [R25] | Published by API, 30 to 400 a minute [C16] |

**Documents by account type.** We apply as a company. Neither page names a One Person Company; question 30 asks.
The rows for an individual, a sole proprietor, an LLP and a partnership are kept only as a record of what was read.

| Account type | Razorpay [R2] | Cashfree Payments [C3] |
|---|---|---|
| Individual, unregistered | Identity and address fetched from CKYC; if that fails, PAN and mobile number, then DigiLocker or a copy of Aadhaar, a photo ID or a passport. Bank account number and IFSC; a video of a cancelled cheque if the bank check fails. No business proof and no GST listed | PAN, Aadhaar (linked to a mobile number) and bank account. GSTIN not mandatory |
| Sole proprietor | Any two of Udyam, GST certificate, Shops and Establishments certificate, IEC, postpaid mobile bill. Owner's PAN and address proof. Bank account | Any one of a Shops and Establishments licence, a Registrar of Companies certificate, a sales or income tax return |
| Private limited company | From CKYC, or certificate of incorporation, CIN, MOA and AOA. Company PAN. Signatory's PAN and address proof, with a board resolution or power of attorney. A declaration of owners above 10 %, with PAN and Aadhaar | Certificate of incorporation. Business PAN, owner's PAN, declaration of beneficial ownership, signed service agreement |
| LLP or partnership | LLP: certificate of incorporation, LLPIN or deed, LLP PAN, power of attorney, owners' declaration. Partnership: deed, firm PAN, power of attorney, owners' declaration | Partnership: deed or Registrar of Firms certificate. LLP: LLP document and certificate of incorporation |
| Extra papers by line of business | "Pre-paid/E-wallet, Cash/Smart Card": a bank or non-bank PPI certificate. "Paper/Gift Voucher": RBI | SaaS: "AOC for PCI-DSS compliance". Others (food, education, finance, gaming, pharmacy, travel) do not touch us |
| Time | No fixed time; website checked within 3 working days (blogs) [R18, R19] | A call within 24 working hours of sign-up; activation 24 to 48 working hours after documents are verified |

**What the regulators' pages say**

| Rule | Source |
|---|---|
| A payment aggregator checks each merchant under RBI's KYC rules. For a merchant with yearly turnover up to ₹40 lakh (or exports up to ₹5 lakh) it may instead verify the PAN, do a "contact point verification" and check one official document of the proprietor. Contact point verification is "Physical verification of the address or place of business of the merchant" | G1 ¶13(a), ¶13(b), ¶4(b) |
| "All refunds shall be made to the original method of payment", unless the payer asks for another method that belongs to the same payer | G1 ¶10(f) |
| No fixed settlement period. The agreement with the merchant "should be fair, equitable and must transparently mention the settlement timelines" | G1 Table 1 |
| An aggregator "shall not carry out marketplace business", and must see that a marketplace it serves "does not accept payments for a seller not onboarded on to the marketplace's platform" | G1 ¶10(b), ¶13(f) |
| Card details "shall not be stored within the database or the server accessed by the merchant". The aggregator follows RBI's payment-data storage circular of 6 April 2018 | G1 Annexure 1 ¶2.1, ¶9(c) |
| An aggregator must have a dispute process and show an officer and an escalation path on its website | G1 ¶8 |
| The reader found no reserve percentage and no cap on an aggregator's fee anywhere in the Directions | G1 |
| Recurring debits on cards, prepaid instruments and UPI: a second factor at registration and on the first debit; none for later debits up to ₹15,000 (₹1,00,000 for insurance, mutual funds and credit card bills); the issuer sends a notice at least 24 hours before each debit; the payer can opt out of one debit or the whole mandate; no charge to the payer for the mandate; the acquirer must make its merchants comply | G2 ¶4 to ¶10 |
| A closed system instrument is issued "for facilitating the purchase of goods and services from that entity only", allows no cash withdrawal, cannot pay third parties, and "is not classified as a payment system requiring approval / authorisation by RBI" | G3 ¶2.1 |
| UPI AutoPay: one attempt and three retries for each debit, outside peak hours; a notice at least 24 hours ahead; the merchant must offer revocation on its own site or app and send it to the AutoPay channel | G4 (via search; details in MF-08) |
| The 0.4 % merchant charge on UPI payments above ₹2,000 is deferred, with no new date | G5 (news; MF-05) |

### 5.2 New since the research of the same day (MF-01 to MF-08)

These were found on this reading and are not in `monetization-research.md` or `monetization.md` §9.

1. **Razorpay also has a new-merchant offer:** 90 days or ₹5,00,000 with no platform fee [R16]. `monetization.md` §9
   lists an offer only for Cashfree.
2. **Both may charge a one-time ₹199 KYC fee** [R16, C4].
3. **Cashfree's ordinary settlement is T+2**, not T+1; T+1 is tied to the offer and to GST registration [C2, C5, C9].
4. **Cashfree limits a partly activated account to ₹50,000 a month** [C13].
5. **Cashfree's terms** bar "wallet services", list gift cards as risky, allow price changes without notice, allow
   closing an account that is inactive for 3 months, and allow holding money for at least 180 days after
   termination in some cases [C2, C5].
6. **Razorpay's KYC page** asks a PPI certificate of "Pre-paid/E-wallet" businesses [R2]. With item 5, this makes
   the prepaid balance the main approval risk at both.
7. **Cashfree's offer leaves out merchants on custom pricing or referred by a partner**, and prepaid cards and pay
   later as well as the methods MF-01 lists [C1].
8. **Razorpay's Route needs turnover above ₹40 lakh** shown by GST returns [R12]. It is out of reach in the first
   year.
9. **Cashfree gives 3 days, 2 days and 1 day** to answer the stages of a dispute [C12].
10. **Cashfree's UPI AutoPay figures** are read by its own blog as ₹7.5 for a mandate plus ₹5 or ₹15 for a debit
    (via search) [C20]. This narrows the two readings in MF-02 but is not a quote.

### 5.3 What we could not find

**Razorpay**

- The merchant agreement for payments. `razorpay.com/terms/` served only the website's terms of use and
  `razorpay.com/tnc/` only an index [R24]. So the prohibited list, the days to answer a chargeback, the hold after
  termination and the notice of changes are unconfirmed. Search summaries of an older copy mention 3 calendar days
  for chargeback papers and a hold of part of settlements for 120 days after termination; treat both as unverified.
- The price of UPI AutoPay, e-mandate and instant settlement.
- Any chargeback fee, and the days to send evidence.
- The number of retries on a failed subscription debit.
- Limits and missing features for a new company.
- Any reserve or hold policy for domestic payments beyond "if Razorpay detects risk".
- An uptime commitment; a data-location statement outside blogs; an idempotency key for the Orders API.
- Current terms of any startup programme that touches gateway fees.

**Cashfree Payments**

- Which figure is which in the subscriptions table, whether the percentage fee is added to an AutoPay debit, and
  whether a failed debit is charged.
- The instant refund fee; whether the platform fee comes back on a refund; any chargeback fee.
- Any reserve policy, and the cases in which the 180-day hold applies.
- Limits on a new company's account after full activation.
- Support hours and response times; an uptime figure.
- Whether 31 March 2027 is the last day to sign up or the last day of the zero fee.
- The terms behind the DPIIT and TIDES credit pages.
- The end of the terms page (the reader stopped at 100,000 characters), so the governing law clause was not read.

**Both**

- Whether a prepaid advertising balance is accepted, and on what conditions. Only a written answer settles it.
- How a One Person Company is onboarded, and what happens to the account when it converts to a private limited
  company.
- Whether the six-month refund window is the same for every method and runs from the payment or the settlement;
  any limit on the number of part refunds; what happens to a refund that cannot reach its source.
- The name a payer sees: the company's name or the brand.
- Whether a UPI merchant charge, if it comes, would be passed on.
- An official success rate for mandates or debits.
- The content of the two status pages: the reader returned only a title [R27, C19].
- The privacy policies and any data processing terms: not read in this pass.

### 5.4 Sources

All accessed 2026-12-31. "Via search" means the line came from a search summary of the page.

**Razorpay**

| ID | Page | URL |
|---|---|---|
| R1 | Pricing (page says last updated December 2026) | https://razorpay.com/pricing/ |
| R2 | KYC documents by business type | https://razorpay.com/docs/payments/business-types-kyc-documents |
| R3 | Settlements | https://razorpay.com/docs/payments/settlements/ |
| R4 | Instant settlements | https://razorpay.com/docs/payments/settlements/instant/ |
| R5 | Reserves | https://razorpay.com/docs/payments/settlements/reserves/ |
| R6 | Refunds; normal refunds and refund FAQs (the last two via search) | https://razorpay.com/docs/payments/refunds/ · https://razorpay.com/docs/payments/refunds/normal · https://razorpay.com/docs/payments/refunds/faqs |
| R7 | Subscriptions | https://razorpay.com/docs/payments/subscriptions/ |
| R8 | Subscriptions FAQs | https://razorpay.com/docs/payments/subscriptions/faqs |
| R9 | Subscriptions, supported payment methods | https://razorpay.com/docs/payments/subscriptions/supported-payment-methods |
| R10 | Subscription states | https://razorpay.com/docs/payments/subscriptions/states |
| R11 | Disputes; dispute FAQs | https://razorpay.com/docs/payments/disputes/ · https://razorpay.com/docs/payments/disputes/faqs |
| R12 | Route | https://razorpay.com/docs/payments/route/ |
| R13 | Webhooks | https://razorpay.com/docs/webhooks/ |
| R14 | Payment links | https://razorpay.com/docs/payments/payment-links/ |
| R15 | Business website details | https://razorpay.com/docs/payments/dashboard/account-settings/business-website-details |
| R16 | 90-day 0 % platform fee offer, terms | https://razorpay.com/terms/90-day-free-pg-offer/ |
| R17 | Blog on the offer (24 August 2026) | https://razorpay.com/blog/razorpay-0-percent-platform-fee-offer-90-days-new-merchants-2026/ |
| R18 | Blog, merchant activation checklist (12 November 2026) | https://razorpay.com/blog/razorpay-merchant-activation-checklist/ |
| R19 | Blog, test mode and live approval (15 October 2026) | https://razorpay.com/blog/instant-payment-gateway-activation-india/ |
| R20 | Blog, recurring billing (8 June 2026) | https://razorpay.com/blog/cheapest-payment-gateway-for-recurring-billing-e-nach-upi-autopay-and-subscription/ |
| R21 | Blog, pricing with no hidden charges (9 June 2026) | https://razorpay.com/blog/payment-gateway-transparent-pricing-explained/ |
| R22 | Support | https://razorpay.com/docs/payments/dashboard/support |
| R23 | Transaction limits | https://razorpay.com/docs/payments/dashboard/account-settings/transaction-limits |
| R24 | Terms pages (website terms and an index only) | https://razorpay.com/terms/ · https://razorpay.com/tnc/ |
| R25 | Standard checkout guide; idempotent refunds; error handling (all via search) | https://razorpay.com/docs/developer-tools/integrations/standard-checkout · https://razorpay.com/docs/api/refunds/normal-refunds-idempotent · https://razorpay.com/docs/api/error-handling |
| R26 | Security page; compliance blog (via search) | https://razorpay.com/docs/security · https://razorpay.com/blog/payment-gateway-compliance/ |
| R27 | Status page (title only) | https://status.razorpay.com/ |
| R28 | Rize; blog on the MeitY Startup Hub partnership (via search) | https://rize-dashboard.razorpay.com/ · https://razorpay.com/blog/razorpay-partners-with-meity-startup-hub/ |
| R29 | Account set-up; international payments (via search) | https://razorpay.com/docs/payments/set-up · https://next.razorpay.com/docs/payments/payments/international-payments/ |
| R30 | GST details; payments FAQs (via search) | https://razorpay.com/docs/payments/dashboard/account-settings/gst-details · https://razorpay.com/docs/payments/payments/faqs |

**Cashfree Payments**

| ID | Page | URL |
|---|---|---|
| C1 | Payment gateway charges, with the offer terms | https://www.cashfree.com/payment-gateway-charges/ |
| C2 | Pricing FAQs | https://www.cashfree.com/docs/help/account/pricing |
| C3 | Onboarding FAQs | https://www.cashfree.com/docs/help/onboarding-related/onboarding-faqs |
| C4 | KYC verification fee terms | https://www.cashfree.com/fee-tnc/ |
| C5 | Terms and conditions (first 100,000 characters) | https://www.cashfree.com/tnc/ |
| C6 | UPI AutoPay rules and limits | https://www.cashfree.com/docs/payments/subscription/upi-autopay |
| C7 | Charge a subscription | https://www.cashfree.com/docs/payments/subscription/charge |
| C8 | Subscription lifecycle management | https://www.cashfree.com/docs/payments/subscription/manage |
| C9 | Settlements FAQs | https://www.cashfree.com/docs/help/payments/settlements/settlements |
| C10 | Instant settlement FAQs | https://www.cashfree.com/docs/help/payments/settlements/instant-settlements |
| C11 | Refunds quick guide; refunds overview and instant refunds (the last two via search) | https://www.cashfree.com/docs/payments/quick-guide/refunds · https://www.cashfree.com/docs/payments/manage/refunds/overview · https://www.cashfree.com/docs/payments/manage/refunds/instant-refunds |
| C12 | Disputes overview | https://www.cashfree.com/docs/payments/manage/disputes/overview |
| C13 | Payments FAQs | https://www.cashfree.com/docs/payments/general-faqs |
| C14 | Easy Split FAQs | https://www.cashfree.com/docs/help/easy-split/faqs/faqs |
| C15 | Payment webhooks; signature verification (the second via search) | https://www.cashfree.com/docs/payments/webhooks · https://www.cashfree.com/docs/payments/online/webhooks/signature-verification |
| C16 | API rate limits | https://www.cashfree.com/docs/api-reference/payments/rate-limits |
| C17 | Security overview; hosted web checkout (via search) | https://www.cashfree.com/docs/security · https://www.cashfree.com/docs/payments/online/web/redirect |
| C18 | DPIIT Startup India page; TIDES IIT Roorkee page (the second via search) | https://www.cashfree.com/dpiit-startupindia/ · https://www.cashfree.com/tides-iitr/ |
| C19 | Status page (title only) | https://status.cashfree.com/ |
| C20 | Recurring payments page; blog on recurring payment providers (via search) | https://www.cashfree.com/recurring-payment/ · https://www.cashfree.com/blog/recurring-payments-provider-india/ |
| C21 | Create Order reference (via search) | https://www.cashfree.com/docs/api-reference/payments/latest/orders/create-order |

**Regulators**

| ID | Document | URL |
|---|---|---|
| G1 | RBI, Reserve Bank of India (Regulation of Payment Aggregators) Directions, 2025 (RBI/DPSS/2025-26/141, 15 September 2025; the page says updated 11 November 2026) | https://www.rbi.org.in/Scripts/BS_ViewMasDirections.aspx?id=12896 |
| G2 | RBI, Digital Payments – E-mandate Framework, 2026 (RBI/DPSS/2026-27/396, 21 April 2026) | https://www.rbi.org.in/Scripts/BS_ViewMasDirections.aspx?id=13374 |
| G3 | RBI, Master Directions on Prepaid Payment Instruments (27 August 2021; the page says updated 30 September 2026) | https://www.rbi.org.in/Scripts/BS_ViewMasDirections.aspx?id=12156 |
| G4 | NPCI, UPI Consolidated Circular NPCI/UPI/CC/01 (18 September 2026; via search, and as read for MF-08) | https://www.npci.org.in/uploads/UPI_Consolidated_Circular_f9c023a0ef.pdf |
| G5 | News on the deferred UPI merchant charge (via search; see MF-05 for the official papers) | https://calcguru.in/tax-updates/upi-mdr-above-2000-deferred-no-new-date/ · https://thefederal.com/category/business/upi-mdr-charges-deferred-until-after-diwali-259449 |

**Project documents:** `Docs/legal/business-facts.md`; `Docs/delivery/proposals/monetization.md`;
`Docs/delivery/proposals/monetization-research.md`; `ReqSec/04_V2_Monetization_and_Lifecycle.md`.

---

## Review (strict, 2027-01-01)

A second reader went through this file as a payments lead would, with a senior Indian technology lawyer beside
them, before anything is sent. It was made with AI assistance, like the file; it is **not** a professional's review
and the notice at the top still holds. No page was read again and no search was made in this pass: every figure
from a gateway's page stands as read on 2026-12-31, and every new statement of law is marked **[To confirm]**.

**Verdict.** The questions were thorough but were written for a business that no longer exists on paper: an
undecided legal form, a possible account in the owner's name and a balance that never expires. All three are gone.
The requests now describe one merchant, a newly formed One Person Company, and one balance rule, and the refund
questions test the thing the new rule depends on: a part refund to the source at 5 months, by API, in numbers. The
requests are safe to send once the owner has filled the placeholders outside this file. Nothing may be applied for
until the company may trade.

### Findings and what was changed

| # | Grade | Finding | What was changed |
|---|---|---|---|
| 1 | BLOCKER | The summary and both emails told the gateway "Paid balance never expires", and question 20 was built on it. The owner's rule of 2027-01-01 is the opposite: oldest money first, unused paid balance returned at 5 months. A risk team holds a merchant to its summary, and the website would have said something else | §1 "The prepaid advertising balance, exactly", "Refunds expected", the owner's notes; questions 20, 38 and 40 in both emails; rows 18, 20, 38 and 40; §3.2; §4.1 item 8; §4.4 |
| 2 | BLOCKER | Every account-type question asked about an individual, a sole proprietor and a private limited company, and the file treated an account in the owner's own name as a stopgap. The merchant is a One Person Company, which neither email ever named; nothing is sold before it may trade; the owner's name is not to be shown to payers | §1 table; the opening of both emails; questions 14, 26, 30, 32, 33, 34, 37, 58 and 59; rows 14, 30, 32, 33 and 34; gate 1 and weights 2 and 3 of §3.2; §4.1 items 4 to 7; §4.2; §4.3; §4.4; §5.1 and §5.3 labels |
| 3 | BLOCKER | Nothing asked whether the new rule can be carried out: many small part refunds each month by API, any limit or fee on them, whether they trip a risk review, and what happens when a refund cannot reach its source. Without these the 5-month promise could fail on the first run | New questions 61 and 62, a fifth gate in §3.2, rows 61 and 62 |
| 4 | MAJOR | The set-up service was offered "in the pilot or at the public launch", and the pilot was dated 15 January 2027. Nothing is sold in the pilot, and the pilot has no date | §1 table and the sentence above it |
| 5 | MAJOR | "Razorpay keeps its fee on a refunded payment" was stated as fact in question 18, §3.2 and §5.1. It rests on a search summary; Cashfree's pages do not say. With returns at 5 months the answer now decides a running cost | Question 18 (Razorpay) asks without asserting; row 18; weight 2 of §3.2; the cost note under the table; §5.1 |
| 6 | MAJOR | Sixty questions in one email will be answered with a link to the pricing page by a sales desk serving an account of ₹14,000 a month | §2 now says to send in two steps and names the fourteen questions that go in the body of the first email; §4.3 points to the same list |
| 7 | MAJOR | The ticket size said GST might be added on top (₹11,799). The owner decided that prices include GST | §1 "Ticket size" and "What we sell" |
| 8 | MAJOR | The cost table and the scoring leaned on two offers that may have ended by the first sale, now that the pilot has moved; Cashfree's campaign is shown to 31 March 2027 | §4.3 trap added; row 58 note. The table itself is unchanged and is still an estimate |
| 9 | MAJOR | Missing questions: the gateway's own complaint route and the ombudsman; what a payer is told when a payment fails or a refund is slow; how the platform fee on UPI and RuPay debit stands with the zero-charge rule; how long the quote is valid and whether it is written into the signed schedule | New questions 63 to 66 and their rows |
| 10 | MINOR | "Customer contact" was used for the billed tap. The papers now keep that word for any tap and use "chargeable contact" for the billed one | §1 table |
| 11 | MINOR | Deal notifications went to "nearby customers". They go by an area the customer chose, never by live location | §1 table |
| 12 | MINOR | The settlement account offered "savings or current". A company settles to a current account in its own name | §1 table; question 26; §4.1 item 6 |
| 13 | MINOR | The header did not say the file is for a professional's review, and cited the fact sheet of 2026-12-31 | Header |
| 14 | MINOR | The signatory line invited the owner's name and role. The placeholders stay, and are filled only in the email | §1 table; §4.2 |

**Checked and left as written.** The arithmetic of §3.2 (2.36 % and 2.301 %; the three yearly values; the fees and
the savings) was recomputed and is right. The questions on automatic debits (7 to 15), chargebacks (22 to 25),
holds and reserves (28), tax (43, 44), data and card details (45 to 47), integration (48 to 53), support (54) and
the contract (55 to 57) already cover what a payments lead would ask, and were not changed.

### What a gateway would still have to be asked

These are in no email yet, because each depends on an earlier answer or on a design that does not exist.

1. Once the lawyer has settled the wording of the balance: the gateway's written approval of the final Terms and
   Refund Policy text, not of the summary (question 39 asks only what it needs to see).
2. If a method fails the 5-month gate (question 20): whether top-ups can be limited to the methods that pass, at the
   level of one product and not the whole account.
3. For the per-lead fee and the paid notifications: whether a charge taken from the prepaid balance, with no new
   payment, needs anything from the gateway at all; and, if a provider pays per lead by mandate, the on-demand
   debit limits (question 9 covers the limits, not this use).
4. For the set-up service sold at a shop: whether a payment link opened on the shop owner's phone in the agent's
   presence counts as a face-to-face sale with different dispute rules (question 16(g) asks only whether it is
   allowed).
5. After the merchant agreement arrives: the clauses on set-off, indemnity, audit rights, governing law and the
   seat of any arbitration. These are for the lawyer to read, then to raise.
6. If monthly renewal is built: the gateway's part in the pre-debit notice and in the cancel route, tested against
   the rule that cancelling must be no harder than buying.
7. The GST treatment of the gateway's fee on a refunded payment, and whether a credit note is issued for it.

### What could not be settled here

- **The share of balance that will come back at 5 months.** A gateway will ask for it, and the cost of the rule
  turns on it. Only the owner can estimate it.
- **How often the return runs** (daily or weekly). The placeholder in §1 and question 61 waits for the design.
- **Net banking.** §1 asks for it; the fact sheet says "UPI or card". The owner's note in §1 stands.
- **Whether free credit is spent before paid money.** "Oldest first" is the rule; the summary does not say where
  free credit sits in that order, and the Terms must.
- **The requirements** (`ReqSec/04` §8, D035, INV-04) still say the balance never expires and is refundable in
  narrow cases only. They were not in scope and are now behind the decision.

### Still unverified after this review

- Every figure from the two gateways' pages: read once, on 2026-12-31, by an automated reader, some through search
  summaries. None was opened again.
- Razorpay's merchant agreement, which could not be opened at all; the end of Cashfree's terms.
- That a One Person Company is onboarded as a private limited company at either gateway: assumed, not read.
- That the company, its PAN and its GST number carry on through a conversion to a private limited company:
  **[Likely]**, from `entity-decision.md`; no official statement was found there either.
- The zero merchant-discount rule for UPI and RuPay debit cards (question 63), and whether the Reserve Bank's
  ombudsman takes a merchant's complaint against a payment aggregator (question 64): stated from memory,
  **[To confirm]**.
- The six-month refund window for each method, and whether it runs from the payment or the settlement.
- Paragraph 10(f) of RBI's Directions was quoted by the first drafter from the page; it was not read again.
