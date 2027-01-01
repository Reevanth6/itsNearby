# About the business: the fact sheet for advisers

> **Status:** DRAFT prepared by the product team with AI assistance, for the professionals we ask for advice or
> quotes. It states facts and the owner's decisions; it is **not advice** and asks nothing (the questions are in the
> brief sent with it). It holds no personal data. Lines marked **[OWNER TO FILL]** are known only to the owner and
> are completed outside this public repository before the page is sent.

**For:** the company secretary, chartered accountant, lawyer and payment gateways.
**As of:** 2027-01-01, after the owner's decisions of that day. **Where another paper disagrees, this page is right.**
**Today and planned.** "Today" means what the product does on 2027-01-01. "Planned before the pilot" means work that
is not done yet; the number after it is its entry in our own list of faults (`Docs/delivery/bugs.md`).

## 1. What the product is

- **PeekNear** (a provisional brand; the working name was itsNearby): a website and an Android app for Bengaluru on
  which people search for products, shops and services near them.
- **Businesses list free.** A listing shows products and services with prices and stock, hours, whether the shop is
  open now, and contact details. The free **"verified"** mark means staff saw papers that show who runs the business.
  It does not mean the trade's licence was checked or the address was visited. **Today** the mark is the two words
  "Verified business" alone, with no link; only the foot of a category page says what was checked, and nowhere is
  it said that no licence was. **Planned before the pilot:** what was and was not checked is said beside the mark or
  one tap from it (BUG-101).
- **Customers** search without an account. To see a phone number or get directions they sign in with their mobile
  number and a one-time code sent on WhatsApp, and confirm they are 18 or older.
- **What it does not do:** it takes no orders, no payments from customers, no bookings, no delivery, and has no chat.
  A customer calls or visits the business; any deal is between the two of them.
- **Other people's content:** businesses write their own listings; customer reviews are planned.
- **Starter listings. Today** there are none: the import is not built and has no design. **Planned before the
  pilot:** listings for the city are imported from OpenStreetMap and shown as unverified until an owner claims them.
  Not settled yet (BUG-102; lawyer pack 2, L-67): which categories and words the import leaves out, the words of the
  "unverified" label, whether an unclaimed listing carries a Call button, and how a business asks for its entry to
  be removed.
- **Barred goods and closed categories. Today** seventeen categories are closed to businesses. Nothing reads a
  business's name, its description or a catalog item for barred goods (explosives, weapons, tobacco, liquor,
  prescription medicines and the like): such an entry is suspended only after someone reports it. The list of
  prohibited goods is a draft, and no seller is asked to accept it. **Planned before the pilot:** a barred-word check
  when a listing or an item is saved, over what is already stored and over the import, with each result kept
  (BUG-100).
- **Advocates. Today** lawyers and notaries can join, be verified, appear in the results and carry a Call button;
  chartered accountants are open without any rule. **Planned before the pilot:** the two categories are closed to
  businesses. Whether they are also hidden from customers, and whether accountants stay open, is not decided
  (BUG-103; lawyer pack 2, L-42, L-44).
- **Complaints. The law's periods,** in force since February 2026 as we read them: acknowledged in 24 hours and
  resolved in 7 days; a request to remove unlawful content acted on in 36 hours (2 hours for intimate or
  impersonating images; 3 hours after a court or government order). All are calendar time; no paper may promise a
  longer one. **Today** the product works to 24 hours and 15 days, with one clock for every kind of complaint, and
  its public pages say 15 days. **Planned before the pilot:** 7 days and the shorter clocks (BUG-097).
- **How results are ordered. Today** no page explains it, and the one answer on a category page names three of the
  five things the order depends on. **Planned before the pilot:** a page that names all five (BUG-099).

## 2. Where it stands

- **Before launch, and no legal entity yet.** The owner decided on 2027-01-01 to form a **One Person Company** now.
  The **closed pilot starts only once the company may lawfully trade** (certificate, bank account, commencement
  filing). That moves it from 15 January 2027 by about 2 to 4 weeks; no new date is set. There is no fallback in the
  owner's own name. The pilot is website only, English only, for invited shops in Jayanagar, Bellandur and
  Koramangala. The public launch has no date.
- **The company runs the pilot and everything after it. Today** no page says who runs the service: there is no
  legal name, office address or customer-care contact, the Grievance Officer's name and email are placeholders, and
  there is no place to set a postal address. **Planned before the pilot:** the site shows the company's name, its
  registered office, a customer-care contact and the Grievance Officer's contact (BUG-098). The owner's own name is
  not published as the operator; whether the Grievance Officer may be shown by role alone is a question for the
  lawyer.
- **Nothing is sold in the pilot**, the set-up service included. No GST registration, current account or gateway
  account exists yet.
- **People:** one founder, resident in Bengaluru, Karnataka. No employees. Field agents on commission may come later.
- **Money so far:** no revenue. Running cost about ₹16,000 to ₹41,000 a month, taken as before GST (hosting about
  ₹11,000 to ₹16,000; sign-in codes about ₹5,000 to ₹25,000).
- **[OWNER TO FILL]** (1) the founder's full legal name, for the adviser only; (2) Indian citizenship, and days spent
  in India in the last financial year; (3) whether the founder is a member of, or the nominee in, another One Person
  Company; (4) who the nominee would be, and that the person agrees; (5) who could act for the company if the founder
  cannot (a second director who holds no share is possible); (6) whether the founder is employed elsewhere, and
  whether that contract limits outside work or claims inventions; (7) any co-founder expected; (8) an address for the
  registered office that is not a home, if there is one; (9) whether a digital signature, PAN and an Aadhaar-linked
  mobile number are in hand; (10) who holds the domain, the code repository and the app-store account today; (11)
  whether a trade mark search or filing has been made for the brand; (12) outside money expected in the next year;
  (13) the founder's other income, with interest and rent; (14) the Grievance Officer's name and contact; (15)
  whether the running cost above is before or after GST, from the invoices.

## 3. Suppliers

| Supplier | For | Where it bills from |
|---|---|---|
| DigitalOcean (Bengaluru region) | Hosting and the database | Outside India. It adds 18 % GST unless given a GST number; with one, we pay the tax ourselves under reverse charge |
| Cloudflare | Domain, traffic protection | Outside India; the same |
| A WhatsApp Business provider (Interakt or Gupshup, not yet chosen) | Sign-in codes; later, alerts and marketing messages | India |
| Meta (WhatsApp) | Carries the messages; may process phone numbers outside India | Outside India |
| Grafana Cloud (planned) | Logs and alerts | Outside India |
| Google Play | The Android app | Outside India |
| A payment gateway (Razorpay first, Cashfree second) | Payments from businesses | India |

## 4. Personal data

- **Held today. Customers:** mobile number; the 18+ confirmation; search words (raw for 30 days, then only totals);
  location only while searching, never in the background; a record of each tap on Call, Directions or WhatsApp (the
  time, the button and the business, with a session number that changes and no user id; kept 90 days). The Privacy
  Notice and its draft do not name this record yet; a row for it is planned before the pilot (BUG-104).
  **Businesses:** the owner's name and mobile number; business details; papers that show who runs the business; for a
  business run from home, a private address that is never shown.
- **Added by the earning plan:** payment records (amounts, dates, the gateway's payment and refund numbers, invoices;
  a bank account only when a refund cannot go back the way it came); papers for Verified Plus (business registration,
  address proof, the trade's licence); for Get quotes, the job a customer describes and the customer's number, passed
  only to the providers the customer picks; for deal notifications, the customer's yes and the area saved or last
  searched.
- **Not held:** card or bank details of a payer (the gateway holds those); Aadhaar numbers, which are never asked
  for and are masked if a paper shows one; a customer's live or background location.

## 5. How it will earn (DEC-114 of 2026-12-31, as changed by the owner on 2027-01-01)

Nothing is on sale yet. Each stream is switched on by staff and can be switched off. Two words are used with one
meaning each in every paper:

- **Customer contact:** a signed-in customer's tap on Call or Directions anywhere on a business's listing, from a
  paid spot or not. The results promise counts the customers who made one: each customer once in a plan month for a
  listing, however many taps (owner, 2027-01-01). "Fewer than 10 customer contacts" below means fewer than 10 such
  customers. **Today** the record of taps holds no user id, so the product cannot yet count distinct customers; a
  privacy-safe way to do it is to be designed.
- **Chargeable contact:** a customer contact made from a promoted spot or the page opened from it. Only these are
  billed, once per customer per business in 7 days. A tap on WhatsApp is never charged. This 7-day rule is for
  charging only; the promise's rule above is for counting only.

| # | Stream | Who pays | How it is charged | Price | When |
|---|---|---|---|---|---|
| 1 | **Promoted listings:** up to 2 spots above the normal results, each marked "Ad" | Business | Per chargeable contact, from a prepaid balance (an "advertising advance") topped up from ₹200 | ₹5 for shops, ₹35 for services, ₹150 for high-value services | After the public launch, after the Growth plan |
| 2 | **Growth plan:** promotion credit each month, the Verified Plus check at no extra cost, a richer page, an alert when a customer taps to contact, a monthly view of local demand | Business | In advance for 3 or 12 months; no automatic renewal | Shops ₹1,499 or ₹4,999; services ₹2,999 or ₹9,999 | From the public launch |
| 3 | **Get quotes:** a customer describes a job and picks up to 3 providers | Each picked provider | Per lead | ₹30 to ₹150 | About 6 months after the public launch |
| 4 | **Deal notifications:** an offer sent to customers who opted in and chose that area | Business | Per notification delivered | About ₹1, minimum ₹199 | Once about 10,000 customers have opted in |
| 5 | **Set-up service:** staff or field agents build a shop's catalog, take photos, give a printed QR kit | Business | One-time fee | ₹499 to ₹1,499 | From the public launch, through the company and the gateway. Not in the pilot |
| 6 | **Customers:** an advertising network on web pages for visitors who are not signed in; an optional "Plus" plan | Advertiser; customer | Network pays us; subscription through Google's billing | Plus at ₹49 a month | From about 25,000 monthly users |
| 7 | **At scale:** commission on bookings and vouchers; brand campaigns; referral fees | Business, brand, partner | Commission and fees | 5 to 15 % | Not planned in detail |

**The rules that go with these:**

- **Free stays free.** A free listing is permanent and is never reduced for not paying. The normal order of results
  is never for sale. A contact from the normal listing is never charged.
- **Prices include GST** once the company is registered: the price shown is the price paid. Before registration no
  GST is charged and the prices are the same.
- **Prepaid balance.** The oldest money is used first. Paid balance still unused 5 months after its top-up is
  returned automatically to the original payment method, and a business may ask for its unused paid balance back at
  any time, with nothing deducted. Nothing "never expires", and paid money is never forfeited. Free credit and the
  plan's monthly credit lapse as the terms say and are never refunded or paid out.
- **Promotion credit in the Growth plan.** ₹150 a month for shops and ₹300 a month for services. It is spent on the
  promoted spots, lapses if unused as the terms say, and is never refunded.
- **Verified Plus.** A deeper check of business papers, the address and, where the trade needs one, its licence. Any
  business may ask for it. The Growth plan includes it at no extra cost; a business not on the plan pays a one-time
  fee of about ₹299 (provisional, a setting staff can change; it includes GST once the company is registered). The
  badge says what was checked and when. It stays until the check is 12 months old, whether or not a plan is still
  running, and lapses then unless the check is done again.
- **Results promise.** It never pays money, and it works differently on the two plans; a buyer is shown the
  difference before paying.
  - **3-month plan:** each paid month with fewer than 10 customer contacts adds one free month at the end of the
    term. A free month cannot earn another, so there are at most 3 and the plan runs 6 months at most.
  - **12-month plan:** it is never made longer. Each paid month with fewer than 10 customer contacts gives a voucher
    worth one month's price (the plan's price divided by 12, rounded up to the next rupee: ₹417 for shops, ₹834 for
    services) off the next 12-month Growth plan. At most 3 for one plan, so at most ₹1,251 or ₹2,502. A voucher must
    be used within 60 days of the plan ending or it lapses. It has no cash value, cannot be passed on and cannot be
    used as prepaid balance.
    It shows in the dashboard after the month closes and is taken off the price when the next 12-month plan is
    bought. The voucher is an offer the company may withdraw: that changes only plans bought afterwards; a plan
    bought while it ran keeps it to its end, and vouchers already earned stay usable until their own expiry.
  - No plan runs past 365 days in all from its start, so none runs past 365 days from payment (the company-deposit
    point of lawyer pack 2, L-30).
- **Refunds.** A first purchase of the Growth plan is refunded in full if cancelled within 7 days of paying;
  otherwise a plan runs to the end of its paid term. Every refund is sent within 7 days, to the original payment
  method where the gateway still allows it.
- **Opening offer.** A business verified before sales start gets 3 free months of the Growth plan and ₹300 of
  promotion balance (free credit). **Not settled:** the owner would like a plan bought during the 3 free months to
  start when they end. On a 12-month plan that holds paid money for more than 365 days, so the lawyer must confirm it
  first (lawyer pack 2, L-30). Until then a paid term starts on the day of payment.
- **Coupon codes** (owner, 2027-01-01). Single-use codes that the company gives to businesses, for a free trial of the
  Growth plan or a discount on one purchase, from the public launch. A code has no cash value. A trial
  is 90 days at most, a discount 50 % at most. A code and vouchers are not used on the same purchase: the business picks
  one. The draft Terms do not cover codes yet.
- **Settled with the stories** (owner, 2027-01-01, DEC-129; where a line above differs, this one is right):
  - A 12-month plan is exactly 365 days. Days lost through the company's fault are paid back in money on it, and added
    on a 3-month plan.
  - One plan covers all branches of a business. The customers of all branches count together, each once in a plan month.
  - At the public launch the plan gives turns in the promoted spots. The monthly credit, and the opening offer's ₹300,
    start only with the prepaid balance.
  - Free months are given once to a business: the opening offer or a trial code, not both.
  - The next 3-month plan can be bought in the last 14 days of the current one; a 12-month plan only after the current
    plan has ended, until the lawyer answers.
  - If a plan ends early without fraud or a payment taken back by the bank, its vouchers last 60 days from that end. A
    voucher comes back if the plan bought with it is refunded in full.
- **Deal notifications** go by an area the customer saved or last searched, never by live location.
- **Where it is sold:** on the website only, paid through the gateway by UPI or card, to the company. The Android app
  shows a business's plan and balance with no price and no way to buy.

**Size to expect in the first year of selling:** tens to a few hundred paying businesses; income well under ₹20 lakh.

## 6. Papers that exist

| Paper | What it is |
|---|---|
| `Docs/legal/entity-decision.md` | Which entity, and why a One Person Company; for the company secretary |
| `Docs/legal/accountant-brief.md` | GST, income tax and accounts; for the chartered accountant |
| `Docs/legal/lawyer-review-pack.md` | Items L-01 to L-21: the launch (grievance officer, seller terms, privacy, retention) |
| `Docs/legal/lawyer-review-pack-2-paid-services.md` | Items L-22 to L-67: the paid services |
| `Docs/legal/draft-seller-terms.md`, `draft-privacy-notice.md` | Drafts for the free service |
| `Docs/legal/draft-paid-services-terms.md`, `draft-advertising-policy.md`, `draft-refund-and-cancellation-policy.md`, `draft-consent-texts.md` | Drafts for the paid services (consent texts C-1 to C-13) |
| `Docs/ops/gateway-quote-requests.md` | The questions and quote requests for the two gateways |
| `Docs/delivery/proposals/monetization.md`, `monetization-research.md` | The earning plan in full, and what was read on 2026-12-31, with sources |
