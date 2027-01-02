# itsNearby decision log

Decisions made after the requirement set (`ReqSec/`). Newest first. Format: `Skill/product-owner/SKILL.md`.

## DEC-134 Closing the account is how a person withdraws consent, until there is a consent they can do without   (2027-01-02)
Status: APPROVED (by owner, 2027-01-02: "Agree to all", to the recommendation)
Question: BUG-105: the Privacy Notice says that a person can "withdraw a consent", and no screen does that. A control of its own, or the
closing of the account?
Decision:
1. **The notice says what is true:** closing the account, under "Your data", withdraws the consents to the Terms and the Privacy Notice.
2. **A control of its own comes with the first consent that a person can do without,** such as marketing messages, and not before.
3. **Closing the account from the app without a second sign-in (BUG-113) is built later,** before the Android app goes public.
Rationale / citations: an account can't exist without today's three consents (ID-02.0, LEG-02, DEC-006). LEG-04;
`Docs/legal/dark-pattern-self-check.md`. The pilot is on the web only.
Affects: the Privacy Notice and its draft §5; ST-080, ST-115; a story for marketing consent when one is written.
Revisit when: the lawyer answers L-06 or L-49.

## DEC-130 A business sees its customer count once a day, and can question a month for 60 days   (2027-01-02)
Status: APPROVED (by owner, 2027-01-02: "Okay", to both recommendations)
Question: the design for counting customers privately (ST-411) left two choices to the owner.
Decision:
1. **The count from 10 on is updated once a day,** not at once. If it rose as the phone rang, the owner could tell which caller uses the app.
2. **A month's count can be questioned for 60 days** after the month is settled. Afterwards only the number is left, and it can't be counted again.
Rationale / citations: ANA-01.1, ANA-01.2, ANA-02.1; DEC-129 Q8; `Docs/design/ST-411-counting-customers.md` §5 to §7 and its security review.
Affects: ST-411 (411-AC4, AC21), which carries it out; the draft Terms 11.3, 11.4 and 11.10 and the Privacy Notice, after the lawyer's answer.
Revisit when: the lawyer answers L-31 (1A).

## DEC-129 Coupon codes come with the public launch, in a small form, and the selling stories are written in full   (2027-01-01)
Status: APPROVED (by owner, 2027-01-01: "Agree to this", to items 1 and 2; "Yes to all", to item 3)
Question: the monetization plan doesn't say when coupon codes come, and the R4 stories were one line in the backlog.
Decision:
1. **Coupon codes are ready for the public launch, with the Growth plan,** for two things only: a free trial, and a discount. Codes that
   give credit wait for the prepaid balance.
2. **The R4 stories are written in full now, and no code is started:** `Docs/delivery/stories/monetization-stage-b.md`.
3. **Twelve rules are settled** (its §3 has them in full). Among them: a 12-month plan is exactly 365 days; a coupon and vouchers aren't used
   on one purchase; a discount is 50 % at most; free months are given once; one plan covers all branches, whose customers count together;
   promoted spots take turns at first, and the monthly credit and the opening offer's ₹300 start with the prepaid balance.
Rationale / citations: V2-CPN-01 to 10 and D040 had coupons, the plan of DEC-114 didn't. Counted in calendar months, a 12-month plan that
starts from 1 March 2027 to 28 February 2028 runs 366 days, past the limit of 365 of DEC-121.
Affects: ST-403 to ST-406, ST-409 to ST-414 (new); `ReqSec/04` §18 and §19 change with each design; `Docs/legal/business-facts.md` §5
(changed here); the draft Terms need a section on codes and changes to 9.13(d), 13.10 and 16.6, after the lawyer's answer.
Revisit when: the lawyer, the accountant or security-privacy answers (Q5: buying a 12-month plan early; Q8: counts under 10).

## DEC-128 Staff may delete one uploaded file of a claim, only because it shows an Aadhaar number   (2027-01-01)
Status: APPROVED (by owner, 2027-01-01: "Option 1", to "any staff member checking claims, one file, for that one reason")
Question: BUG-106. We may not keep an Aadhaar number, a person can't take back a file that staff have opened, and staff could not delete it.
Decision:
1. **Who:** any staff member who reviews claims (moderator or platform admin), not on a case they are part of.
2. **What:** one file, for good, for the one reason that it shows an Aadhaar number. Otherwise a file that staff have opened stays (DEC-066).
3. **The record** says who, when and why, never what the file showed.
4. **The shop's owner is told** on their claim's page, and staff ask them for another paper.
5. **No approval on a deleted file:** a claim can't be approved while a kind of paper it needs has only deleted files.
How it is built, within that: staff must have opened the file first; a file on several claims of one person goes from all of them; it also
works on a claim that is already decided, as its papers are kept for 1 to 3 years.
How long ago it was opened doesn't matter (owner, 2027-01-02: "yes", to keeping the record of each file that staff opened). The record went
after about a day until BUG-108. It now stays as long as the file, so an owner can't take back a file staff opened days ago either.
Rationale / citations: Aadhaar Act, 2016, s.8A(4)(b), as read in lawyer pack 2, L-48; OPS-01, OPS-01.3, OD-11.
Affects: BUG-106; ST-050, ST-052; API-90.2b; ST-084 (old versions of a file in storage must go too).
Revisit when: the lawyer answers L-48 (masked copies), or another kind of paper must go the same way.

## DEC-127 An intimate or impersonating picture is hidden first and checked after, and the Grievance Officer has a backup   (2027-01-01)
Status: APPROVED (by owner, 2027-01-01: "Yes to hide first, and yes to a backup")
Question: BUG-097 part 2. The pack reads the rules as 2 hours for such a picture, at any time of day (L-26). One person can't promise that.
Decision:
1. **Hide first, check after.** When a complaint says that a picture shows the person in an intimate way, or impersonates them, that one
   picture is hidden at once, and staff are alerted. They decide whether it comes back. Only the picture is hidden, never the listing.
2. **A second person stands in for the Grievance Officer.** Their name stays out of this repository. A court order or an official
   notice (3 hours) always needs a person, so this is what covers it.
Fact (2027-01-01): customers see no uploaded picture yet; the only uploads are claim papers, which only staff open. So item 1 has nothing to
hide today. It is a condition for the first story that shows pictures to customers, whether of a shop, an item or a review.
Before the pilot, then: the form asks whether the complaint is urgent, each kind gets its own due time, both people are alerted, and the
backup has staff access of their own.
Not decided: a listing whose words impersonate a person (nothing hides it by itself); how the alert reaches a phone.
Rationale / citations: IT Rules 2021, rules 3(1)(d) and 3(2)(a), (b), as read in lawyer pack 2, L-26; the lawyer confirms which bind us. A
false complaint then costs one picture for a while, not a shop.
Affects: BUG-097; LEG-01, OPS-01.7; IMG-01, IMG-03; ST-080; DEC-079 (one officer), DEC-049 Q3 (the alert isn't paged).
Revisit when: the lawyer answers L-26, or false complaints hide pictures often.

## DEC-125 The app's remaining screens follow the PeekNear drawings, with "Open now" among the quick choices   (2027-01-01)
Status: APPROVED (by owner, 2027-01-01: "Approve all", to sixteen drawings, their new words and four recommendations)
Question: the app has the new colours and letters (DEC-095), but the home, results, sign-in and the owner's screens keep their old
layout. What do they look like?
Decision:
1. **The customer's screens first, then the owner's**, as drawn: the home, the search before typing, the results, sign-in and the account
   menu; then Today, live status, opening hours, holidays and the claim's reply.
2. **The area stands under the search box** ("Near Jayanagar", "Change area"), no longer in the top bar. This replaces that part of DEC-095
   item 3.
3. **The results have the website's four quick choices:** Open now, Nearest, Lowest price, Verified. "Open now" and "Closed now" stand on
   the card. This replaces DEC-026 item 8 for "Open now" in the app. The distances move into the Filters sheet.
4. **Sign-in slides up over the page** the person is on.
5. **"Your data" in the account menu opens the website**, where people may have to sign in again.
6. **The home's big title shows only to people who aren't signed in.**
7. **The length picked in "For how long?" is kept for the next status too** (owner, 2027-01-01, "Okay"). The sheet's one amber button sets
   the status that holds now for the new length, or Available when none does.
Rationale / citations: owner, 2027-01-01. UX-54 to UX-58 in `Docs/testing/workflows/ux-review.md`; the API has answered `openNow` and
today's hours since ST-097's web slice 2, measured under load then (`perf/history/search-availability/`).
Affects: ST-097 (its Android slices), DEC-026 item 8, DEC-095 item 3, `Docs/design/ST-097-ux-revision.md` §4.
Revisit when: people on a small phone don't find the distances inside Filters.

## DEC-124 ST-083: about 8,000 starter listings, Directions without Call, built behind a switch   (2027-01-01)
Status: APPROVED (by owner, 2027-01-01: "Agree all", on the three recommendations of the plan)
Question: `Docs/design/ST-083-starter-listings.md` §7: how many listings, Call or not before a claim, and build now or wait for the lawyer?
Decision:
1. **The places edited on OpenStreetMap since 2024,** about 8,000 by the plan's count, not every place that fits (about 15,700).
2. **No Call button until a listing is claimed:** Directions only, and the map's number isn't imported.
3. **Built now, behind a switch that is off.** It is switched on only after the walk past 50 places (design §6) and the lawyer's answers on
   L-67 and on OpenStreetMap's licence.
Rationale / citations: of the older places, more than half were last edited before 2022; 9 in 10 places have no number on the map; only
showing the listings needs the lawyer. Lawyer pack 2 L-67, option (c).
Note (2027-01-01, from the design's reviews): PGs, homes and the trades often run from home stay out at first, which leaves 7,202 places by the
plan's count. The home trades (452) come in once a walk of their own finds no home among them. The built rules give 8,024 on the map of
that day: 7,111 shops and 913 banks and ATMs.
Affects: ST-083, BUG-102, DEC-051, DEC-113 item 2 (still all of Bengaluru); lawyers and notaries are left out, as in the whole product (DEC-122).
Revisit when: the lawyer answers, the walk finds fewer than 40 of 50 right, or claims show that owners want Call sooner.

## DEC-123 Lawyers and notaries can't join for the pilot, and a grievance is resolved within 7 days   (2027-01-01)
Status: APPROVED (by owner, 2027-01-01: "Yes" to starting BUG-097, 103, 104 and 106 with the parts that need no lawyer)
Question: lawyer pack 2 (L-26, L-42) found two rules of ours out of date. What changes before the lawyer answers?
Decision:
1. **`lawyers-advocates` and `notary` are closed to businesses,** as DEC-078's seventeen are (migration 0091). By DEC-078 item 3 the
   starter listings leave them out too.
2. **A new grievance is resolved within 7 days,** not 15; still acknowledged within 24 hours. The pages take both figures from the API.
Decided since: customers don't see the two categories either (DEC-122). Not decided: the 36, 3 and 2 hours for removals, and who covers them;
whether accountants stay open.
Rationale / citations: both are safe whatever the lawyer says. 08 §5 Q4 had lawyers as a plain directory entry; Bar Council Rule 36
bars advertising "directly or indirectly" (L-42). IT Rules 2021, rule 3(2)(a)(i), as read in the pack (L-26).
Affects: ST-064, ST-080, ST-083; LEG-01, LEG-05 c, OPS-01.7; 08 §5 Q4; BUG-097, BUG-103.
Revisit when: the lawyer answers L-26, L-42 or L-44.

## DEC-122 Lawyers and notaries are hidden from customers and businesses for now   (2027-01-01)
Status: APPROVED (by owner, 2027-01-01: "remove lawyer category for now completely")
Question: BUG-103, ask 2: closing the category to new businesses leaves it visible. Is it hidden from customers as well?
Decision:
1. **Lawyers & advocates and Notary are switched off:** in no list, page, search, suggestion or sitemap, and not in the starter listings
   (ST-083). Their rows stay, so showing them again is one change.
2. **Notary goes with lawyers** (our reading of "the lawyer category", told to the owner): lawyer pack 2 L-42 treats the two as one.
3. **"Rent agreement" now points to Documentation agents,** which had been Notary's. Otherwise "house rent agreement" would show PGs and
   hostels. That category is closed to businesses too (DEC-078), so the search finds nobody yet.
Rationale / citations: BUG-103; lawyer pack 2 L-42 (Bar Council of India Rules, Rule 36; the Madras High Court's 2024 decision). It costs
nothing in a pilot of invited shops.
Affects: 08 §5 Q4 and §3.16; ST-064, ST-083; migration 0092. Accountants stay as they are until the lawyer answers L-44.
Revisit when: the lawyer says how advocates may be shown, or the Supreme Court decides.

## DEC-121 The results promise never pays money: free months on the 3-month plan, a voucher towards the next plan on the 12-month plan   (2027-01-01)
Status: APPROVED (by owner, 2027-01-01). Asked what happens when the 365-day limit blocks a free month that was earned, the owner first
answered "No refund, it gets lapsed", then chose a voucher towards the next year's plan in place of a plain lapse. This amends DEC-120 point 4 and,
by item 7, DEC-119 item 3.
Question: DEC-120 point 4 refunded one month's share of the price where the 365-day cap stopped an earned free month. A 12-month plan
already fills the year, so every such month on it became a cash refund. What does the promise give instead?
Decision:
1. **Never a cash refund.** The rule "one month's share is refunded" of DEC-120 point 4 is removed everywhere.
2. **3-month plan: unchanged.** One free month for each paid month under 10 customer contacts, at most 3, at the end of the term.
3. **12-month plan:** each paid month under 10 customer contacts gives a voucher worth one month's price (the plan's price divided by 12:
   rounded up to the next whole rupee, so ₹417 for shops and ₹834 for services) off the next 12-month Growth plan. At most 3 for one
   plan, so at most ₹1,251 or ₹2,502. It
   must be used within 60 days of the plan ending, or it lapses. No cash value, not transferable, not usable as prepaid balance.
4. **Both plans carry the promise, differently, and the buyer is told before purchase:** the difference, the limit of 3, the 60 days and "no
   cash" stand where the plans are compared and in the order summary, as well as in the terms (section 11) and the refund policy. The
   12-month plan is never said to give "free months".
5. **The 60 days stay.** Every voucher ends 60 days after its 12-month plan ends; no wording may say or suggest a voucher without an end
   date.
6. **The voucher is an offer we may withdraw later.** Withdrawal affects only plans bought after it: a plan bought while the offer ran
   keeps it to its end, and vouchers already earned stay usable until their own expiry. Staff withdraw it with a switch, and plan pages
   and the order summary stop showing it from that moment (proposal §8).
7. **Counting for the promise: each customer counts once per plan month for a listing,** however many taps on Call or Directions. This
   amends DEC-119 item 3 ("every customer tap counts"). Chargeable contacts stay as they are: one charge per customer per business in 7
   days. The two rules are stated apart in every paper (terms 5.2 and 11.3).
Unchanged: the 7-day refund of a first purchase, refunds of the prepaid balance and its return at 5 months, the opening offer, and the rest
of DEC-120 (the ₹299 check, the 12-month badge, the monthly credit, no plan past 365 days from its start).
Rationale / citations: owner decision. Moot from DEC-120: a twelfth of the price refunded for each quiet month, up to the whole price;
refunds falling due after the six months in which a gateway refunds to the source; a 366-day term as far as it touched the promise.
Affects: DEC-120 (point 4), DEC-119 (item 3); `Docs/legal/business-facts.md`, `draft-paid-services-terms.md` (9.3, 11.1, 11.6, 11.9, new
11.13, Schedule 1), `draft-refund-and-cancellation-policy.md` (6.2 to 6.4), `draft-consent-texts.md` (C-2, N-8),
`draft-advertising-policy.md` (13.4), `lawyer-review-pack-2-paid-services.md` (L-30, L-31), `accountant-brief.md` (row 6a, 9.4, question 46),
`entity-decision.md`, `Docs/ops/gateway-quote-requests.md`, `Docs/delivery/proposals/monetization.md` (13.4). The lawyer is asked whether
the 60 days, the limit and "no cash" are fair if disclosed, whether a promise paid as a discount on a further purchase could be attacked as
misleading or as forcing a renewal, and whether "withdrawn for new plans only" is clear enough. The accountant is asked to confirm the
voucher as a discount known before the supply, whether GST's voucher rules apply, and whether a provision is needed.
For the product: the record of taps holds no user id today (BUG-104; migration 0036), so distinct customers cannot be counted yet. A
privacy-safe way to count them is to be designed, with security-privacy, before the Growth plan is sold; the lawyer is asked what may be
kept (lawyer pack 2, L-31).
The owner's preference, NOT settled: a plan bought during the opening offer's 3 free months starts when the free months end. On a 12-month
plan this holds paid money for longer than 365 days, so the lawyer must confirm it first (L-30, L-31). Until then the terms keep the paid
term starting on the day of payment, with the alternative in brackets (terms 9.3).
Still open: what happens to a voucher if the plan it was used on is refunded (proposed: it comes back with its original expiry; the 7-day
refund itself is for a first purchase only, so this arises only where we refund a plan for a reason on our side); a reminder before a
voucher lapses, and days added when the plan cannot be bought during the 60 days (both proposed in brackets, terms 11.13).
Revisit when: the lawyer or the accountant answers, or the first 12-month plans near their end.

## DEC-120 Growth plan details: a ₹299 Verified Plus check, a 12-month badge, ₹150 and ₹300 of credit, and a 365-day cap on free months   (2027-01-01)
Status: APPROVED (by owner, 2027-01-01, each answered as a question). The adviser papers it rests on are drafts; an answer from the lawyer or
the accountant can reopen any item.
Question: four points that DEC-119 and the drafts left open in brackets or as "owner to decide".
Decision:
1. **Verified Plus for a business not on the Growth plan costs a one-time fee of about ₹299.** It is provisional, a setting staff can
   change, and includes GST once the company is registered. The Growth plan still includes the check at no extra cost.
2. **The badge stays until the check is 12 months old,** whether or not a plan is still running. It lapses then unless the check is done
   again. It shows what was checked and when.
3. **Promotion credit in the Growth plan is ₹150 a month for shops and ₹300 a month for services.** It is spent on the promoted spots,
   lapses if unused as the terms already say, and is never refunded.
4. **The results promise is capped:** at most one free month for each paid month, and a plan never runs past 365 days in total from its
   start. Where the cap stops a free month that was earned, the business is refunded one month's share of the price instead.
Rationale / citations: owner decision. The fee and the credit replace "a fee, if any" and "about a third of the price" (proposal §4.2); the
cap keeps every plan inside the 365 days of the company-law rule on advances, as read in the drafts (lawyer pack 2, L-30, L-31).
Affects: DEC-119 (items 2 and 3) and DEC-114 (items 2 and 6); `Docs/legal/business-facts.md`, `draft-paid-services-terms.md`,
`draft-refund-and-cancellation-policy.md`, `draft-consent-texts.md`, `draft-advertising-policy.md`, `lawyer-review-pack-2-paid-services.md`,
`accountant-brief.md`, `entity-decision.md`, `Docs/ops/gateway-quote-requests.md` and `Docs/delivery/proposals/monetization.md` (all
updated). It answers the lawyer's open question on free months past day 365 (L-30, L-31), which now asks only for the cap to be confirmed.
It gives the accountant two new treatments to confirm: the ₹299 fee, and the refund of a month's share (accountant's brief, questions 41 and
46). Consequences written into the papers: a 12-month plan is never made longer, so each of its months under 10 is refunded a twelfth of the
price; and such a refund can fall due after the six months in which a gateway refunds to the source.
Revisit when: the lawyer or the accountant answers.

## DEC-119 Monetization, after the adviser drafts: a 5-month advance, an open Verified Plus check, a One Person Company, and the pilot waits for it   (2027-01-01)
Status: APPROVED (by owner, 2027-01-01, each answered as a question). The adviser papers it rests on are drafts for a company secretary, an
accountant and a lawyer to confirm; an answer of theirs can reopen any item.
Question: seven points raised by the drafts and their strict reviews (`Docs/legal/`, `Docs/ops/gateway-quote-requests.md`).
Decision:
1. **The prepaid balance is an advertising advance:** oldest money is used first, and paid money unused 5 months after its top-up is returned
   automatically to the original payment method. This replaces "does not expire" (DEC-114, INV-04 for this balance).
2. **Verified Plus** is a check any business may ask for; the Growth plan includes it. The badge says what was checked. Not a paid-only badge.
3. **The results promise** counts every customer tap on Call or Directions on the listing; a paid month under 10 adds one free month at the end
   of the term; a free month cannot earn another.
4. **Prices include GST** once the firm is registered.
5. **A One Person Company is formed now, and the pilot starts only once it may lawfully trade:** about 2 to 4 weeks after 15 January 2027, no
   new date yet. The owner's own name is not published. This moves DEC-102's date.
6. **Nothing is sold in the pilot;** the set-up service starts with the public launch (replaces DEC-114 item 6 on this point).
7. The ten launch items in `lawyer-review-pack-2-paid-services.md` are checked against the product before anyone acts on them.
Rationale / citations: company-law treatment of advances held over 365 days and the gateways' 6-month refund window; the consumer authority's
order of 28 October 2026 on overstated "verified" marks; Companies Act section 10A on commencing business (all as read in the drafts, to be
confirmed by the professionals).
Affects: DEC-102 (pilot date), DEC-114, `ReqSec/04` INV-04 and §18, `Docs/launch-readiness.md` (C7), `Docs/delivery/proposals/monetization.md`
(updated); the other sessions working to 15 January.
Revisit when: the company secretary, accountant or lawyer answers; or the company's commencement filing is accepted (set the pilot date then).

## DEC-118 ST-088: the Android app's errors go to our own API, and its crashes are read on Google Play   (2026-12-31)
Status: APPROVED (by owner, 2026-12-31: "Yes")
Question: DEC-080 item 2 left the service for Android's errors and crashes until just before its launch. Which one?
Decision:
1. **Errors in our own code go to our own API**, as the web's do, and on to Grafana. Never the raw message, an address, a phone
   number, what someone typed, or who it was.
2. **Crashes and freezes are read on Google Play's own page** (Android vitals).
3. **At its next start the app tells our API that Android closed it** for a crash or a freeze, and in which version, on Android 11
   and later. Not where in the code.
4. No new company gets users' data. Crashlytics can still be added later, if grouping errors by hand becomes too much work.
Rationale / citations: CS-17, ARC-09.1, NFR-09, DEC-080. The options compared: ADR-19. Design: `Docs/design/ST-088-error-reporting.md` §9.
Affects: ST-088 slice c; ST-087 (Play's Data safety form, its alerts, the native symbols); the lawyer's list (C5).
Revisit when: a crash that people meet can't be found from Play's page, or grouping by hand becomes work.

## DEC-117 A search lists what names the thing asked for first, then the businesses of that kind, then related results   (2026-12-31)
Status: APPROVED (by owner, 2026-12-31: "Agree with other 2", to the new order and the heading "Related results")
Question: "Plumber" lists a grocer's "Tap and pipe fitting" first and the plumber next door fourth, and "tap repair" lists a grocer's
rice for a line in its description: every offer that matches in any way stands above every business (D002). What comes first?
Decision:
1. **Each result has one place, and scores count only inside it:**
   1. an offer that names what was asked for: every word is in its title, brand or model. A word that names the category the offer is
      in counts too, beside another word ("havells fan" and a "Havells Festiva" filed under fans);
   2. a business or service in a category the words name, or one searched for by its name;
   3. an offer in such a category that doesn't name it, or, when the words name no category, one with the words anywhere in its text;
   4. what is left of the offers and businesses;
   5. a business that may sell it, unconfirmed.
2. **Places 3 and 4 stand under a new heading, "Related results".** The other headings, and every card, stay as they are.
3. **A search that asks for shops keeps its shops first** (DEC-110), and in a browse every offer is what was asked for. Sorted by the
   lowest price, offers aren't divided, so that a price request never stands before a price.
4. This is the second exception to D002's order. A business that may sell something still comes after everything else (SRCH-01.1).
Rationale / citations: 01 §3.3 gives the first place to an offer "matching requested item attributes", and the build had no such
threshold; D002, D010 (nothing new goes into the score), SRCH-01, SRCH-05. Measured before and after on the judged queries
(NFR-05): `perf/relevance/history`. Design and its review: `Docs/design/ST-060-offers.md` §23.18.
Affects: 01 §3.3; 02 SCR-MC-05; 03 §4.7 (`group` on the card, ranking); 07 §4.4, §4.5; DEC-110; the results page and the app; ST-060.
Number: on its branch this was DEC-114, which `main` gave to another decision the same day; the relevance and speed records of
2026-12-31 made before that name it DEC-114.
Revisit when: one shop's offers still fill a list like "toothbrush" or "personal care" (a limit for each business, §23.7), or three offers
that only mention the words keep a search from looking further away (01 §3.4).

## DEC-116 A category's changed rules pause its published offers, built with the screen that edits those rules   (2026-12-31)
Status: APPROVED (by owner, 2026-12-31: "Yes")
Question: ST-060's design pauses offers already published in a category when its rules change and no longer allow them (§23.4.3).
Nothing can change a category's rules yet except a migration. When is the pause built?
Decision:
1. **Together with the screen that edits category rules** (ST-081's taxonomy edit, after the launch), in the same story and before
   that screen is switched on.
2. Until then a category's rules change only by migration, and such a migration says what happens to the published offers it makes
   refusable.
Rationale / citations: the pause starts from `TaxonomyChanged`, which nothing sends before that screen exists, so until then only tests
could run it. Design: `Docs/design/ST-060-offers.md` §23.4.3.
Affects: ST-060 (nothing of it is open for the owner), ST-081; every migration that changes a category's rules.
Revisit when: a category's rules must change after the launch and before that screen exists.

## DEC-115 The repository goes private just before the first public announcement or store listing   (2026-12-31)
Status: APPROVED (by owner, 2026-12-31: "Agree with other 2")
Question: DEC-002 keeps the repository public until development is done and names several moments to look at it again; launch work
has begun. When does it go private?
Decision:
1. **Just before the first public announcement or the first store listing,** whichever comes first.
2. Until then, what is confidential stays out of it, as before: contracts, prices agreed with vendors, the lawyer's comments, the
   Grievance Officer's details, and any weakness that isn't fixed yet.
3. On that day the checks start to use GitHub's monthly allowance for private repositories. The runs that `main` repeats after a green
   pull request are cut first, and reports are kept for a shorter time.
Rationale / citations: owner decision. Forks and clones keep what was public, so going private protects only what comes after.
Affects: DEC-002 (its "Revisit when"); the launch list (ST-085); the CI workflows on that day (devops).
Revisit when: something confidential has to be in the repository earlier.

## DEC-114 Monetization: businesses pay to reach customers; marked ads above the normal results; listing stays free   (2026-12-31)
Status: APPROVED in direction (by owner, 2026-12-31: asked for the best plan "don't consider my old decision", then "Agree"). Prices, slot counts
and dates are provisional; each stream needs its own design, its architect and security-privacy reviews, and the owner's go before it is built.
Question: How should the product earn money, with no earlier decision taken as given?
Decision (`Docs/delivery/proposals/monetization.md`):
1. **A free listing stays permanent, and the normal order of results is never for sale** (INV-01, INV-02 and D010 stand: ads are chosen by a
   separate step, and ranking still reads no billing data).
2. **Businesses pay to reach customers.** Promoted listings: up to 2 spots above the normal results, marked "Ad", charged per customer contact
   from a prepaid balance. A Growth plan: a fixed prepaid bundle with promotion credit and a "Verified Plus" badge given after a real check.
3. **Later streams:** Get quotes for service jobs (a customer picks up to 3 providers, each pays for the lead); paid deal notifications to
   customers who opted in; a paid set-up service; an ad network on web pages for visitors who are not signed in, and an optional customer plan;
   at scale, commission on bookings, brand campaigns and referral fees.
4. **Never:** charging to be listed; an unmarked paid spot; giving a customer's number to a business the customer did not pick; selling users'
   data; money for removing or changing a review; ads chosen by who the customer is.
5. **Staff switches** (one master, one per stream) are built before anything is sold; switching off never takes away what was paid for.
6. **Answers of the same day** (proposal §13): the public wording changes before the 15 January launch; starting prices per customer contact are
   ₹5 for shops, ₹35 for services and ₹150 for high-value services, and the Growth plan ₹499 a month for shops and ₹999 for services; a paid
   Growth month with fewer than 10 customer contacts is added again free; businesses verified before sales start get 3 months of the Growth plan
   and ₹300 of promotion balance; the set-up service starts in the pilot only if the legal entity is settled in time; Razorpay first, Cashfree
   second.
Rationale / citations: local search earns from paid visibility and leads, not tools (monetization-research.md MF-14, MF-15, MF-20); per-contact
pricing fits ADR-12, under which every contact comes from a signed-in, phone-verified customer.
Affects: this **closes OD-08** (sponsored policy) and replaces the public promise "Nobody can pay to appear above you" with "The order of results
can't be bought; ads are always marked" (the wording in the proposal §11 was applied on 2026-12-31, as that section says). It replaces the
seed plan of 04 §18.3 and V2-OI-10, and V2-SUB-07's "no customer-visible badge" for Verified Plus only. INV-11 and D001 (customers never pay) stand
until a customer stream is designed, and are replaced then. Requirement edits (ReqSec 01, 02, 03, 04), the R4 stories (ST-401 to ST-408) and the
Terms, FAQ and Privacy Notice follow stream by stream (proposal §10 to §12). DEC-027 item 6, 08 §5 Q14, DEC-078 and DEC-080 stand.
Revisit when: the lawyer or the accountant objects to a stream; the first paid stream has run for a quarter; or customers' trust measures fall
after ads appear.

## DEC-113 Shops are signed up in Jayanagar, Bellandur and Koramangala first; starter listings cover all of Bengaluru   (2026-12-30)
Status: APPROVED (by owner, 2026-12-30: "Okay make it 2 jayanagar and Bellandur", then "Even kormangla")
Question: Can the whole of Bengaluru be the pilot area?
Decision:
1. **Shops are visited, signed up and verified in three areas first: Jayanagar, Bellandur and Koramangala.** Other areas follow one at a time.
2. **The starter listings (ST-083) are imported for all of Bengaluru,** so a search anywhere in the city isn't empty. They are shown as
   unverified, with OpenStreetMap's attribution, until an owner claims them (DEC-051). This was the recommendation the owner's "Okay" answered.
3. Search and the service boundary stay as they are: all of Bengaluru.
Rationale / citations: signing up shops takes visits and paper checks, so three areas done well help more than a whole city done thinly;
an import by script costs little more for the city than for one area.
Affects: OD-02 and launch row A8 (which areas count; its thresholds are still to be agreed); ST-083; the closed pilot, which said "one area"
(DEC-071); `Docs/marketing/strategy.md`, which is still written for Jayanagar alone and isn't changed by this. DEC-074's 300 sign-in codes
a day stay, and are shared by the three areas.
Revisit when: one of the areas can't be covered with the people there are, or ST-083's check of the data finds it too poor for the city.

## DEC-112 The owner's pages speak in each business's own words   (2026-12-30)
Status: APPROVED (by owner, 2026-12-30: "Yes to all")
Question: The owner's pages speak of shops, products and stock to a plumber, a scooter rental and a PG (BUG-054). Which words does each get?
Decision:
1. **The list of what a business sells, and the Today page, go by everything the business does,** as the QR standee does (DEC-083 item 7):
   "Services" when all of it is services, "Items for rent" when all of it is rentals, "Rooms" when all of it is places to stay. Rooms and
   bikes together are items for rent. Any other business keeps "Products and services".
2. **The add and edit forms go by the category chosen in them.**
3. **The branch page says one thing that is true of every business** ("I'm at this branch now", "Shop or door number"). A branch that shows
   only its area is told when customers call, not when they come. A PG's branch says what customers see of its address.
4. **The service form has no Brand and Model boxes.** One saved before can still be corrected.
5. **A PG's QR page prints "Scan for rooms and rent"** in place of "Scan for rental prices" (DEC-085).
6. A PG that keeps its address back isn't told to put the page at its gate: that would tie the listing to the address.
Rationale / citations: DEC-077 and DEC-091 (a PG is a listing of its own kind), LOC-05. Every word: `Docs/design/BUG-054-owner-words.md`.
Affects: SCR-WP-01, 05, 06, 09, 10; SCR-MP-01; ADR-13's labels; ST-098's page; the Kannada words (ST-106).
Revisit when: owners in the pilot don't know a word, or a new kind of category opens (ST-064).

## DEC-111 Who can join is said with the reason, on the "For businesses" page and in the form   (2026-12-30)
Status: APPROVED (by owner, 2026-12-30: "I agree with 2nd point", then "Words are right")
Question: The page said that clinics can't join, while eye clinics and vets can (BUG-081). What does it say, and what does the form say to
someone who picks a kind that can't?
Decision:
1. The page says "doctors' clinics".
2. **"Who can join" on the page:** most shops and services; each kind that can't yet, with the check it waits for and who close to it can;
   and what is never allowed (08 §5 Q1).
3. **In the form, a search that finds a closed kind says the same for that kind,** once for the kinds that wait for one check, and leads to
   the page. So does a search that finds nothing.
4. Eye clinics, physiotherapists, labs, home nursing and counselling aren't named as able to join: they are open by invitation (DEC-078).
Rationale / citations: owner, 2026-12-30: "I agree with 2nd point, also give more disclaimer what is allowed and what not if that is
choosed". The reasons are 08 §5's rules and DEC-078's list; nothing opens or closes with this.
Affects: SCR-WC-13, SCR-WP-03; ST-064 (a kind that opens leaves `closed-kinds.ts`, and a test asks for it); the Kannada words (ST-106).
Revisit when: ST-064 opens a kind, or people still pick a wrong one.

## DEC-110 A search that asks for a shop lists shops first, and one that finds nothing tries other words   (2026-12-30)
Status: ACCEPTED (owner: "Go with 1, 2 and 3 in order. START", 2026-12-29, to the four search faults BUG-012, 009, 007 and 011; item 2,
which departs from D002, was told to the owner the same day)
Question: "Electrical shop" misses a shop that says "shop" nowhere. "Grocery store" lists packets of atta 20 km away above the store
0.4 km away, as a confirmed offer always comes first (D002); BUG-011 asked for a ruling on that. And one misspelt or unknown word
empties the answer.
Decision:
1. **"Shop", "store", "showroom" and "dealer" say what kind of result is wanted.** They needn't be in a shop's listing, unless they may be
   part of its name ("Lakshmi store").
2. **A search with such a word lists shops first, then offers.** A shop is a place to go to within the distance searched. A business that
   only comes to you is listed after the shops and before the offers. Each is listed once, without its offers, and none is marked "may
   sell". This is an exception to D002's order (DEC-117 is the other). Not when the search names a brand ("Havells dealer"), and not when
   the lowest price is asked for.
3. **Three shops are enough** to stop looking further away, as three offers are for a thing. Ten of both kinds are too.
4. **A search that finds nothing at all tries other words:** first with misspelt words corrected and the shop word left out of a name, then
   without the words the catalog doesn't know ("best", "cheapest"). A word it knows is never left out: "dog food" never becomes "food".
   Added for BUG-084 (2026-12-30, developer; the owner to confirm with the PR): when it knows none of the words, those that no offer
   within reach is named with are left out instead, so "toor dal urgent" finds toor dal.
5. **The page says so:** *Nothing found for “carpentar”. Showing results for “carpenter”.* So nothing is applied silently (SRCH-03.2).
6. **The report of searches that found nothing still counts the typed words.**
Rationale / citations: SRCH-01, SRCH-02, SRCH-03.2, SRCH-05; 01 §3.2 to 3.4; NFR-05; D002, RENT-10. The relevance corpus graded the shop first
for these searches before this change. Design and its review: `Docs/design/BUG-007-second-look.md`.
Affects: 01 §3.2 (5d, 7), §3.3, §3.4; 03 §3.3 (kind SHOP), §4.7 (`query.searchedFor`, ranking); 07 §4.2, §4.5; migration 0088.
Revisit when: people judge the corpus (DEC-022), or the counts of second looks (`search_second_looks_total`) show misses.

## DEC-109 A stolen account is unlocked on two proofs of its owner; two more limits on staff wait   (2026-12-29)
Status: APPROVED (by owner): items 1 and 3. PROVISIONAL (developer; the owner to confirm with the PR): item 2.
Question: ST-081 was designed twice on 2026-12-23. The design that wasn't built had three safeguards that the owner had agreed to, and the
built one (DEC-076) doesn't have them. Which are built, and when?
Decision:
1. **Before the launch (ST-122): an account locked because someone else was using it opens only on two of three proofs:** the phone
   company's written confirmation that the number is back with its owner; an answer on a contact we had before the lock, other than
   that number; the papers its claim was approved on. Never on a code or a call to the number: after a SIM swap a thief passes both.
2. "It was a mistake" still opens it without proofs, for a wrong lock. The proofs are recorded as codes, never a document or a copy.
3. **Later, with the rest of ST-081:** an appeal decided by a different admin than the one who acted, and at most 10 suspensions and
   locks a day for each admin, with alerts. The pilot has one or two admins.
Rationale / citations: owner, 2026-12-23: "Agree to all", on the first design; and 2026-12-29: "Agree to all", on building the proofs before
the launch and leaving the other two. OPS-01.3, API-90.15, DEC-076.
Affects: ST-122, ST-081; API-90.15 (`proofs`, `OWNER_CONFIRMED`, 409 `proofs_required`) for ST-086; the runbook `account-unlock.md`.
Revisit when: a third admin joins, a stolen account's owner can't bring two proofs, or an account locked for this opens as a mistake.

## DEC-108 Who may send a photo of their tools in place of the shop front   (2026-12-29)
Status: APPROVED (by owner, 2026-12-30): item 1, "Sure" to the question whether anyone without a shop may, and not only who works from
home; item 5, "Yes to both", asked by itself the same day. Items 2 to 4 are how it is kept to them (developer, with the security
review).
Question: DEC-106 lets someone who works from home send a photo of their tools, or of them at work. Who exactly may, and how do we know?
Most new businesses have no address yet when they are claimed.
Decision:
1. **Anyone who has no shop may.** That is wider than DEC-106's words: a plumber who only goes to customers has no shop front either.
   Choosing that photo is how they say so, and no other question is asked. Staff read beside the file "Work photo (the claimant said they
   have no shop)".
2. **It isn't taken where a shop is on record:** a branch that customers can visit, a draft of one included, an archived one not. There
   the photo of the shop front is needed as before. Nor for a business that is verified already.
3. The document is needed in every case.
4. **Staff are told when a shop came later.** A shop can be added while they decide, or the claim linked to a listing that has one. The
   case then says "Customers can visit this business, but no photo of its front was sent", and they can ask for it.
5. **After the approval, a first shop can be added without a photo of it.** Accepted for the launch: a verified owner can add another
   branch without a photo today as well, and customers can report a wrong address.
Rationale / citations: DEC-106 item 2. Without item 2 a photo of any toolbox would do to claim someone else's shop, where today a photo
of that shop is needed (PROV-02, D016). Items 4 and 5: security review of ST-120, S-1. LOC-05: the form asks to leave out what shows a
home, and the photo's location isn't kept.
Affects: PROV-02.2; API-40.19, API-40.20, API-40.21, API-90.2; `claim_evidence.evidence_type` (03 §3.2); SCR-MP-03, SCR-WC-13. Built by
ST-120.
Revisit when: OD-09 settles the list of evidence, or businesses approved with a work photo turn out to have shops nobody has seen.

## DEC-107 Customers see a business's website, once our staff have approved the link   (2026-12-29)
Status: APPROVED (by owner, 2026-12-29): items 1 and 2 as asked for; items 3 and 4 with the drawings ("Yes to all"); items 5 to 7, which
came from the design's review, with the drawing of "Stop showing it" ("Yes to all 3").
Question: A business's website is asked for and kept, but no customer sees it (left open by DEC-105). Show it, or stop asking?
Decision:
1. **A "Website" button stands beside Call and Directions.** A guest is asked to sign in first, as for Call (ADR-12).
2. **Staff approve the link before anyone sees it** (owner: "Needs staff approval before publishing this link").
3. **A changed link waits again,** and the approved one stays until then, as a new name does (DEC-055). The owner can take a waiting link
   back.
4. **A link saved before this is built waits for staff too.**
5. **Staff can stop showing an approved link** without hiding the shop: a site can be sold, or turn bad, after it was approved.
6. **Staff see the last link that customers no longer get,** as they see a shop's last name (DEC-056), to answer a complaint about it.
7. **When a shop's last owner deletes their account, its link goes too,** as its phone numbers do (DEC-089): it may be the person's own
   page, and nobody could remove it afterwards.
Rationale / citations: owner, 2026-12-29 (option 1 of three, then item 2); API-21.1, DEC-055, DEC-056, ADR-12.
Affects: API-21.1, API-40.4, the staff console, the web and the Android profile. Built by ST-121. DEC-055 said that a new website is
public at once; it waits now, and the description and the categories are as they were.
Revisit when: staff can't keep up with the links, or owners ask for more than one.

## DEC-106 The "For businesses" page, and the photo of someone who works from home   (2026-12-29)
Status: APPROVED (by owner)
Question: "For businesses" led a visitor to one line (BUG-051). What does the page say? And every claim needs a photo of a shop front
(API-40.20): what does a tradesperson send who works from home and has none?
Decision:
1. **The page is approved as drawn, with its words** (`Docs/design/BUG-051-for-business.md`): free, direct, fair, private; four steps to
   start; the documents we take. The UX and copy review then corrected some sentences (its §6), which the owner sees before the merge.
2. **Someone who works from home may send, in place of the shop front, a photo of their tools or of them at work.** The document is
   still needed.
3. **It is built as a change of its own** (ST-120), not with the page. Until then the page says what is asked today. Who may send one,
   and it is more people than those who work from home: DEC-108.
Rationale / citations: owner, 2026-12-29: "1 yes, 2 agree". SCR-WC-13, ENT-01, D010; PROV-02.2 (the list of evidence is provisional,
OD-09, A-02), DEC-032, LOC-05 (a home address stays private).
Affects: 02 §4 (`/for-business`); API-40.20 and `claim_evidence.evidence_type` (03 §3.2) with ST-120.
Revisit when: the first claims from people who work at home show whether staff can decide on such a photo.

## DEC-105 What a claimant may prepare for an existing listing, and how long it is kept   (2026-12-29)
Status: APPROVED (by owner, 2026-12-29): item 2 and the 90 days of item 5 with "Merge 281", after being told that it confirms both; the
rest with the two drawings of ST-119 slice 7 ("Yes to all").
Question: PROV-02.1 lets a claimant write a private draft of a listing that already exists, while staff check their claim. What is in it,
who sees it, what publishes it, and when does it go?
Decision:
1. **Three fields: the name, the description and the website.** Categories, photos, phones, hours and branches wait for the approval.
2. **Only the claimant sees it.** Staff aren't shown it, so nobody expects it to be judged with the claim, and neither another owner nor
   the search has it.
3. **The approval publishes nothing.** The owner finds the words in the business profile's form, checks them and saves. That Save is the
   usual one: a new name waits for staff (DEC-055), the rest is public at once.
4. **A claim that staff link to an existing listing takes the claimant's words along,** as the link archives the business draft they wrote
   them in.
5. **It is kept for a short time, as it decides nothing:** until it is used or thrown away; at most 90 days after an approval
   (`Provider:Claims:UnusedListingDraftDays`); after a rejection until the time to appeal is over; after a withdrawal, an expiry or a
   revocation until the next daily run; and with the account, at once.
Rationale / citations: PROV-02.1, INV-04, AC-PROV-02, DEC-102 (built before the launch), DEC-055, 05 §4 (keep no longer than needed), OD-11.
Affects: API-40.4, API-40.21, API-40.21b; 05 §4; the privacy notice and the lawyer's pack (L-07).
Revisit when: owners ask for more fields, or the lawyer answers on L-07.
Whether customers see a business's website, left open here, is answered by DEC-107.

## DEC-104 The six screens of the leftovers, and what fraud reports do to a shop's place in the results   (2026-12-28)
Status: APPROVED (by owner): items 1 and 2 on 2026-12-28, item 4 on 2026-12-29 ("yes"), and item 3 on 2026-12-29 for now ("agree for
now").
Question: ST-119 (DEC-102) needs new screens, and 01 §3.6 lets "open high-severity reports" lower a listing. How do they look, and how is
a false report kept from sinking a rival?
Decision:
1. **The drawings are approved** (`Docs/design/ST-119-before-launch.md` §3): "Nearby" on the home; an × on each recent search; "In {place} ·
   Use my location instead" while typing; the nearest area we serve, for a place outside Bengaluru; pages and four questions on a category
   page; "Confirm your shop location" in the owner's list. "Nearby" stands above the categories, not below them as 02 SCR-MC-03 lists it, so
   that it is seen without scrolling.
2. **Fraud reports lower a listing a little, for a short time.** Only "suspicious or fraud", from 3 different people (RPT-02.1's number),
   while the case is open. The listing is never hidden, and nobody outside is told. It ends when staff decide, or when their time to decide
   has passed (24 hours for a possible fraud, RPT-02.4): staff being late must not punish a shop.
3. **How complete a listing is, in f_quality (01 §3.6):** a third each for a shop's description, weekly hours and exact place, and for an
   item's description, details and price. At the present weights it moves a listing by at most 0.05 of the score.
4. **What "Nearby" is made of.** Up to 10 verified businesses within 10 km, which never widens, in the search's own order. The answer is
   the same for everyone and never holds a phone number, signed in or not: a list of shops around any point must not be a list of numbers.
   `GET /v1/discovery/home` answers `nearby` alone: the category shortcuts keep their own endpoint, which is cached, and
   `recentlyUpdated` isn't built, as no approved screen shows it.
Rationale / citations: owner, 2026-12-28: "Yes to both", to the drawings and to the rule on reports. ENG-01, SRCH-03.1, LOC-01.6, 02 §7,
ADR-13, 01 §3.6, RPT-02.1, DEC-093.
Affects: ST-119; 02 SCR-MC-03 (the order on the home); 01 §3.6.
Revisit when: listings have photos (item 3), or false reports become a burden (item 2).

## DEC-103 The product is called PeekNear for now, in place of StepNear   (2026-12-28)
Status: APPROVED (by owner), the name provisionally
Question: StepNear (DEC-081) was never confirmed, and `stepnear.com` is someone else's live site, a map of events around Paris. Is
there a better name?
Decision:
1. The name people see is **PeekNear**, until the owner confirms or changes it. It replaces StepNear in DEC-081 item 1; the look
   (item 2) and what keeps `itsnearby` (item 3) stand.
2. The logo keeps its pin and colours. The wordmark is drawn again in the same Poppins Bold, "Peek" in ink and "Near" in amber, as
   wide as before, so its letters are a little lower. The app's logo files and a shared link's picture are drawn from it by
   `Docs/marketing/brand/render-icons.cjs`.
3. The file of a person's data is now `peeknear-your-data.json`.
4. Checked on 2026-12-28: `peeknear.com`, `.in` and `.app` were unregistered; no app of this name on Apple's Indian store or on
   Google Play; a web search found no company of this name. **Not checked: trademarks.** A search of the Indian register comes
   before the name is confirmed, printed or registered anywhere.
Rationale / citations: owner, 2026-12-28: "I like peek near", then "Yes, record PeekNear as the provisional name". The owner's rule for
a name: not tied to a region, its letters adding to 15, 24, 33, 42 or 51 with a pyramid value of 3 (PeekNear: 33 and 3, by the
Chaldean values, as StepNear was). DEC-081.
Affects: DEC-081 item 1; every text with the name (web, Android, iOS, the data file, the legal drafts, the test journeys); the
wordmark, the app's logo files, the share picture and the standee; the domain, the WhatsApp sender's name and the lawyer's drafts,
which need the final name.
Revisit when: the owner confirms the name, after a trademark search and before the domain, Meta's verification and any printing.

## DEC-102 The launch is on 15 January 2027, and what the tested stories still miss is built before it   (2026-12-28)
Status: APPROVED (by owner): items 1 and 2. PROVISIONAL (developer; owner to confirm with the PR): items 3 to 5.
Question: The tester's sign-off of 2026-12-28 left seven stories in test for small pieces that no decision places
(`Skill/tester/references/test-cases/story-sign-off-2026-12-28.md`), and three small faults. Before the launch, or after it? And when is it?
Decision:
1. **The launch is on 15 January 2027.** DEC-082 item 4 had left the date open. The owner named the date only: what must be true first
   hasn't changed (`Docs/launch-readiness.md`; for a closed pilot, `r0-launch-list.md` §1).
2. **Built before it (ST-119):** ranking by open serious reports and by how complete a listing is, and a plain search when reading the
   words fails (ST-032); "Nearby" on the home, removing one recent search, the place shown while typing (ST-033); a category page's further
   shops and its FAQ text (ST-042); finding a double by its address, and a claimant's private draft of an existing listing (ST-050); the
   nearest area we serve, in the notice for a place outside Bengaluru (ST-024); "Confirm your shop location" in the owner's list of things to
   do (ST-051). A new screen is drawn first and built after the owner's yes. What DEC-101 placed after the launch or with the hosting stays.
3. **The words when codes are paused (DEC-005, BUG-064):** "We can't send codes right now. Try again in {time}." DEC-005 said "SMS isn't
   working right now", but codes go by WhatsApp now (DEC-061). The button waits with it, and typing another number ends the wait: the pause
   belongs to the number.
4. **A shop's earlier phone numbers are kept 90 days (BUG-065),** as the security review asked (ST-051 S-19): the 30 days staff look back,
   and 60 for the check. They stay longer only while staff have that shop's phone changes to check. The period is provisional (OD-11, L-07).
5. **"View public listing" (02 §8)** stands on a branch's page and only while customers can open the listing; it opens in a new tab.
Rationale / citations: owner, 2026-12-28: "Yes to 3, try 1 to completion as launch date moved to 15th Jan", to the tester's list: (1) the
leftovers after the launch, (3) the three small faults now. 01 §3.6, 02 §7 and §8, 05 §4, 07 SR-7, DEC-005, DEC-061.
Affects: ST-013, ST-014, ST-024, ST-032, ST-033, ST-042, ST-050, ST-051, ST-053, ST-119; DEC-082 item 4; `Docs/launch-readiness.md`,
`Docs/delivery/r0-launch-list.md`; migration 0082; 05 §4, the privacy page and its draft, L-07.
Revisit when: an item of the readiness tracker can't be met by the date, or the lawyer sets another period (L-07).

## DEC-101 What eight tested stories still miss: the area goes at sign-out now, the rest after the launch or with the hosting   (2026-12-27)
Status: APPROVED (by owner)
Question: The tester's sign-off of 2026-12-27 left eight stories in test because they cite requirements that nobody built and no decision
defers (`Skill/tester/references/test-cases/story-sign-off-2026-12-27.md`, "For the owner to decide"). Which are built before the
launch? Recommended: only the clearing of the remembered area at sign-out, as others may use the same computer (LOC-01.8).
Decision:
1. **Now (ST-024, LOC-01.8, web):** when a signed-in session ends in a browser, by a sign-out there, in another tab or from another
   device, the area last chosen is forgotten, and a search in that tab's history no longer starts from the saved place or the fix it kept.
   Saved places stay until the person removes them (05 §4). The app keeps the area: a phone is one person's (01 names the web).
2. **After the launch (ST-118):** the filters by live status and by emergency service, the sort by rating and the counts beside the filters
   (ST-032, ST-035); the switch for "don't remember my searches" (ENG-02, ST-033; the API has it); other companies' listings (OD-04,
   ST-021); choosing the branches in a claim and checking a business again after a year (PROV-01.4, PROV-03.4, ST-050); the button "Clear
   location data" (LOC-01.8, ST-024).
3. **With the hosting (ST-084):** the hourly check of the search index and the endpoint that repeats a failed job (ARC-04.8, ARC-04.9,
   ST-030); the plan gate SR-3 (ST-032); the load run at 150 searches a second and the one of 2 hours (ST-034).
Rationale / citations: owner, 2026-12-27: "Merge and agree to 2 & 3", to "I suggest building one thing now: clearing the remembered area
when someone signs out […]. The rest can wait until after the launch, or come with the hosting." The button of LOC-01.8 wasn't named in
the question, so it waits with the rest. 05 §4 (last-used location: until sign-out on the web), NFR-08.
Affects: ST-021, ST-024, ST-030, ST-032 to ST-035, ST-050, ST-084, ST-118; `forgetArea`, `forgetKeptPoints` (web).
Confirmed 2026-12-28 (owner, "yes" to "should 'Home' and 'Work' also be cleared at sign-out? I suggest keeping them"): saved places stay.
Revisit when: the launch is done (ST-118), or people ask why their saved places are still there after a sign-out.

## DEC-100 A claim withdrawn before it was sent in loses its words and papers at once   (2026-12-27)
Status: APPROVED (by owner)
Question: DEC-035 keeps the papers of a withdrawn claim for 1 year, and DEC-099 deletes those of a claim never sent in after 90 days.
So whoever withdraws a claim before sending it in would have its papers kept for a year, and whoever forgets about it, for 90
days. Should a claim withdrawn before it was sent in lose both within about a day? Recommended: yes, also when it is withdrawn
because the person deletes their account.
Decision: **Yes.** Its note goes as it is withdrawn, its papers with the next daily run. A claim withdrawn after it was sent in keeps its
year (DEC-035). The sheet that asks before the withdrawal says that its files and note are deleted and that it can't be undone.
Rationale / citations: owner, 2026-12-27: "Go with your recommendation". Nobody of ours can open such a claim's files
(`EvidenceViewer` needs a case), and nothing was decided on it. Security review of ST-116, S-7; DPDP minimisation.
Affects: ST-116 (design §3, §4, §9); DEC-035, for claims never sent in; 05 §4, 01 PROV-02.3, the privacy page, the draft notice, L-07.
Revisit when: a lawyer reads OD-11 or the DPDP Rules' one-year minimum otherwise (L-07).

## DEC-099 The words of a claim go with its papers, and a claim never sent in is closed after 90 days   (2026-12-27)
Status: APPROVED (by owner)
Question: ST-116. (1) A claim's papers are deleted 1 year after a refusal, a withdrawal or an expiry and 3 years after an
approval (OD-11, DEC-035), but its words had no end: the claimant's note, replies and appeal reasons, staff's messages to the
claimant, and staff's notes on the case. A. as the papers (recommended); B. 90 days after the claim closes; C. 1 year for all.
(2) A claim that is started and never sent in never closes, so its words and papers stayed as long as the account.
Recommended: close it after 90 days and delete both then, with the date shown on the claim's page before.
Decision:
1. **A.** The words are deleted when the claim's papers are: 1 year after a refusal, a withdrawal or an expiry, 3 years after
   an approval (or its revocation). Deleting the account doesn't change that, as for the papers (DEC-032 item 3). What
   stays is that the claim was made, its dates, its result and the reason's code.
2. **90 days** after it was started, a claim that was never sent in is closed, and its words and papers are deleted. Its page
   says the date from the start, and the person can start again.
3. **`identity.data_exports.content`, the clear files of the release before 0077, is dropped in one release** (migration 0080).
   ARC-08.4 asks for two; nothing is deployed anywhere, so no earlier release can run on this schema. The exception ends with
   the first deployment (ST-084). Architect review of ST-116, A-7.
4. What follows from 1 and 2 for the audit, which is kept 3 years: the row of an escalation or a link names the case's note by its
   id and no longer holds a copy (in place of the note of OPS-01.1 and the free text of ARC-05.3, for these two), and the note of a
   claim never sent in goes with the `CLAIM_EXPIRED` row, reason `NOT_SENT`, and no row of its own. Security review of ST-116,
   S-4 and C-11.
Rationale / citations: owner, 2026-12-27: "Agree". One rule for a claim's papers and words, which explain together why
someone was given a shop; for a claim nobody ever decided there is nothing to look back on. AC-ID-05.a, OD-11, 05 §4, DPDP
minimisation, security review BUG-032 S-6.
Affects: ST-116; 05 §4, 01 PROV-02.3, 03 SM-02; the "Your data" page; the draft Privacy Notice (LEG-04, C5) and L-07 of the
lawyer's pack.
Revisit when: a lawyer reads OD-11 otherwise (L-07).

## DEC-098 The security scan's last three questions: no grace for a reused refresh token, the data file's download goes to ST-115, private screens on Android   (2026-12-27)
Status: APPROVED (by owner)
Question: The security scan of 2026-12-26 left three findings that were the owner's to decide. (1) Two refreshes with one
token at the same moment (two tabs, a phone's retry) end the whole session family and write a "token reused" audit row:
should a reuse within a few seconds be let through? (2) A finished data file can be downloaded for 7 days by any live session
of the person, without a fresh code: should the download ask for one? (3) On Android, the sign-in code and a claim's
documents can be caught in a screenshot, a recording or the recent apps thumbnail: should the app prevent that?
Decision:
1. No grace. A refresh token used a second time ends the family, however soon (DEC-038 stands). If the audit's false alarms
   become a nuisance, a reuse within seconds from the same device is marked as a likely duplicate in the audit row, and the
   sign-out stays.
2. It is decided and built with ST-115, which owns the data file's flow: a fresh code for the download, or the download kept
   to the session that asked.
3. Yes. On Android the screen with the sign-in code and the claim screen (its documents and the form that adds one) are
   kept out of screenshots, recordings, casting and the recent apps thumbnail while they are open.
Rationale / citations: owner, 2026-12-27: "Agree" (1), "YES" (2), "Yes" (3). For 1: a thief who used a stolen token first
would, with a grace, stay signed in unnoticed whenever the owner's own refresh came within the window; the web's tabs already
take turns under a lock, and a phone whose answer was lost has to sign in again either way. For 3: a person can no longer
take a screenshot of those two screens, which is the point. 05 T-02, NFR-08, ID-05.2.
Affects: `ScreenPrivacy`, `PrivateScreen`, `MainActivity` (Android), `CodeStep`, `ClaimScreen`; ST-115 (the download). iOS has
no such switch; its app comes later (ADR-01).
Revisit when: iOS is built (an overlay when the app leaves the foreground); another screen shows a code, a document or a
whole phone number.

## DEC-097 A sign-out the server didn't hear is asked for again, and a search reads its first 20 words   (2026-12-27)
Status: APPROVED (by owner; the 20 and the message's words are provisional)
Question: two small findings of the 2026-12-10 security reviews were left. What does the web do when a sign-out can't reach the
API, whose cookie page script can't remove? And how many words may one search have?
Decision:
1. The web notes a sign-out, signs every tab out at once, and then asks the API. It keeps the note until the API confirms it:
   while it is there no page takes the session up again, and the API is asked by any open tab, at the next page load before
   anything else, before a new sign-in, when the connection returns, and on "Try again".
2. The person is told under the header that the server hasn't confirmed it: on a shared device, or for the other devices. "Sign
   out of all devices" counts as done only when the API confirmed it for all; when this browser's session is over but the
   others can't be confirmed, that is told until someone presses OK or signs out again. Its words hold for whoever reads
   them on a shared device, and name nobody.
3. A search reads its first 20 words (`Search:Query:MaxWords`), and so do the suggestions. Nothing is said of the words left
   out: the text stays in the box as typed.
4. Android stays as accepted: its token goes from the phone, so only the server's copy is left.
Rationale / citations: owner, 2026-12-27: "Then proceed with other 2 fix". DEC-009, DB-01.2, API-10.5, DEC-060 item 6; NFR-01,
DEC-025. The review proposed 12 keywords for the database. Measured on 2026-12-27 on a busy laptop, the database hardly
noticed the words (40,000 documents: 154 ms with 12 title words, 177 ms with 25), while understanding them took the
processor about 2 ms each (100 words: 219 to 229 ms), which no time limit ends. With 20 words read it is 11 to 24 ms. The
longest query of the relevance corpus has 8 words.
Affects: ST-013 (web sign-in), ST-032 (search).
Revisit when: search-relevance sees real searches of more than 20 words in the interpretation sample (it keeps the text as
typed).

## DEC-096 A phone's sign-in codes are counted in three lanes, so a stranger can't use up its owner's   (2026-12-27)
Status: APPROVED (by owner)
Question: Anyone may ask for a sign-in code for any number, and a phone's limits (5 sends an hour, 10 a day, a 1 h block
after 3 locked challenges) counted every request for it, whoever asked. Someone who knew a shop owner's or a staff member's
number could use up the allowance, or lock it with wrong codes, and keep them from signing in and from confirming an account
deletion, a data file or a staff enrolment (security scan 2026-12-26, SR-01). How is the owner kept in, without loosening the
limits against guessing and message flooding?
Decision:
1. A phone's sends and locked challenges are counted in three lanes, each with the whole allowance as it is today:
   a. codes asked from a signed-in session (step-up);
   b. sign-in codes asked from a device that has signed in for this phone before, for as long as a session of it is kept;
   c. every other sign-in code.
2. The numbers don't change (01 §1.2: 5 an hour, 10 in 24 h, 3 locked challenges, a 1 h block). No new setting.
3. The limits per IP and per device, the pause after failed sends (DEC-005) and the day's cap for all phones (ADR-07) stay
   as they are, across the lanes.
Rationale / citations: owner, 2026-12-27: "Go with your recommendation for SR 1". Lane a needs a live session and lane b a
device id only the owner's device holds, so a stranger is only ever in lane c, where everything is as before. Both clients
already send the same device id when asking for a code and when signing in. A phone can now be sent up to 30 codes a day
instead of 10, but 20 of them only by its owner's session or device. 01 §1.2, DB-01.1, T-01.
Affects: `OtpLimits` (Identity); 01 §1.2 and 03 DB-01.1 (text); `OtpLaneTests`.
Revisit when: an alert on a phone whose lane c is full day after day is wanted (ST-084's alert rules), and with the open
question on the day's cap for all phones (security review ST-094 S-2).

## DEC-095 Android gets the StepNear look first, then a shop's products and services, before the pilot   (2026-12-26)
Status: APPROVED (by owner)
Question: DEC-073 item 5 put products and services on Android after the web-only pilot. The owner picked them as the next
work. The app still had the old name and the green look, so in which look are the new screens built?
Decision:
1. The products and services slice of ST-066 on Android is built now. This replaces DEC-073 item 5's order; the pilot stays
   web only (DEC-071).
2. The look comes first, for the whole app at once: the colours, Inter, the logo, the launcher icon and the name, as on the
   web (DEC-081). Redrawing the home, sign-in and the owner's screens stays a later slice of ST-097.
3. The screens are approved as drawn, with one change: the search page has the logo and the name on top, as every other
   customer page, with the area beside them, then the search box, the distances and Filters.
4. A search card names the shop, and a tap on it opens the item (DEC-073 item 1, now on Android too).
Rationale / citations: owner, 2026-12-26: "C", from three offered pieces of work, and "Agree to all, merge and fix UI issue I
don't see app name and logo header in search page", to the drawings and three questions.
Affects: ST-066 (s3), ST-097 (its Android slices), ST-071 ("Report wrong info" on an item in the app).
Revisit when: the name is final (DEC-081): `appName` in the app's strings, the drawn logo, the manifest's and iOS's label.

## DEC-094 Every customer page carries a one-time key on its scripts, so none is stored ready-made   (2026-12-26)
Status: APPROVED (by owner)
Question: ST-092: customer pages let any script written into them run, as DEC-059 put speed and stored pages first. How is
that closed before the launch, and what may it cost?
Decision:
1. Each response gets a key of its own, and the browser runs only the scripts that carry it, as in the consoles.
2. The home page and the complaint form, which were stored for five minutes, are made for each request. The API's answers stay
   stored. Measured: about 10 ms more for the home page, about 1 ms for most others.
3. The consoles don't get an address of their own for this: an injected script could still use the refresh cookie.
Rationale / citations: owner, 2026-12-26: "Agree", to the measurements in `Docs/design/ST-092-script-policy.md` §2 and §3.
Security S-47; launch item B6.
Affects: ST-092; ARC-07.1 (no page is stored, the API's answers are); DEC-059 item 4 (the customer policy); ST-084 (Cloudflare
stores no HTML and adds no script).
Revisit when: the home page becomes the busiest page, or Next.js can add a key to a stored page.

## DEC-093 "Report wrong info": the shop is asked first, fraud goes to staff alone   (2026-12-26)
Status: APPROVED (by owner)
Question: ST-071, trimmed (DEC-071): who hears of a report, who corrects the information, and what is left out?
Decision:
1. The six screens are approved as drawn.
2. An ordinary mistake goes to the shop first. A possible fraud goes to staff alone, and the shop is never told.
3. Staff don't correct a shop's facts for now: the shop does, and staff can suspend it. Correcting (RPT-02.2) comes with
   listings that have no owner yet (ST-083).
4. A shop has 3 days to answer; then staff look at it.
5. No sign-in; 3 reports a day for each device. No photo and no captcha for now.
6. Two taps, not one: choose what is wrong, then "Send report". "The opening hours" is added to the reasons of RPT-01.
Rationale / citations: owner, 2026-12-26: "I approve the screens and your recommendations".
Affects: ST-071, ST-083; RPT-01, RPT-01.1, RPT-02.2, AC-RPT-02 (waits with RPT-02.2); 02 SCR-MC-11, SCR-WP-16, AD-06/07; 03 §3.6,
API-70.7, 70.9, 70.10, API-90.8.
Revisit when: listings without an owner are added, or false reports become a burden.

## DEC-092 The downloaded file holds everything we have about the person; a deletion has no waiting time   (2026-12-25)
Status: APPROVED (by owner, 2026-12-25: "Go with recommendation", then "Yes to both" to items 2 and 3)
Question: ST-115: "Download my data" gives the account, the consents, the sign-ins and the requests (ST-015). We also hold a
person's recent searches, claims, businesses and grievances. What should the file hold?
Decision:
1. Everything we hold about the person, each module adding its own part.
2. Our staff's private notes about a claim and the risk marks stay out of the file, and the file says so. The lawyer confirms it
   before the public launch.
3. A deletion keeps having no waiting time and no undo (DEC-008), though someone who holds the person's unlocked phone could do it
   (security review of BUG-032, S-10): the page names the shops first and asks twice.
4. (2026-12-26, "Yes") The page as drawn: "Your data" from the Account menu with a box to download and a box to delete that names
   each shop; a code that says what it does; the file with its last day; "Keep my account" as the main button of the question.
Rationale / citations: ID-05.3 "Data export of own data"; 05 §4 "Rights handling (ID-05)"; launch-readiness B4.
Affects: ST-115 (`Docs/design/ST-115-account-and-data.md` §3), ST-072 (saved locations join the file), the Privacy Notice (C5).
Revisit when: the lawyer reads the notice (C1), or a new module holds personal data.

## DEC-091 PG and co-living listings: room types, one category, and no address for a women-only PG   (2026-12-26)
Status: APPROVED (by owner)
Question: ST-114: what does a PG list, under which category, and what do customers see of a women-only PG's address?
Decision:
1. The four screens are approved as drawn: "Add a room type", the search card, the room type's page and the PG's page. A PG
   lists each kind of room once ("Double sharing room"), with the rent for one person, never one room (08 §5 Q5).
2. Co-living goes under the PG category, renamed "PG, hostels & co-living".
3. Service apartments and guest houses get the same form without the sharing and "who can stay" questions.
4. A women-only PG shows only its area, never its exact address or Directions. The PG gives the address by phone.
5. A PG's registration waits for the lawyer (C1) and is ST-064's; until then no page says that one was checked, or is missing.
Rationale / citations: owner, 2026-12-26: "I agree with all your recommendations and approve the screens". LOC-05, RENT-05,
RENT-07, DEC-077.
Affects: ST-114, ST-064; 08 §3.22 and §5 Q5; 03 §4.7 and §4.8.
Revisit when: the lawyer says whether a PG may be listed before it shows a registration.

## DEC-090 Rental words in search; no single houses; no house agents or Kannada rental words yet   (2026-12-25)
Status: APPROVED (by owner)
Question: ST-113: what does search say to "house on rent" and "bike on rent", and whom does it show?
Decision:
1. The screens are approved as drawn: "No PG or rental business nearby yet" with a note that StepNear lists businesses, not
   single houses or rooms; the same note above PGs that are found; and "No business in “{category}” nearby yet" for the rental
   categories.
2. "House on rent" doesn't show house agents for now: they can't join in the pilot (DEC-078).
3. Kannada rental words are left out while Kannada is on hold (DEC-071).
Rationale / citations: owner, 2026-12-25: "Agree with all 3 points". 08 §5 Q5, DEC-077: no individual property listings.
Affects: ST-113; RENT-09, RENT-10.
Revisit when: real-estate agents can join, or Kannada comes back.

## DEC-089 A deleted owner's shop stays listed as unmanaged; the web gets account deletion and data download   (2026-12-25)
Status: APPROVED (by owner, 2026-12-25: "Yes to all")
Question: a deleted owner's shop stayed "Verified business" with their phone number, and nobody could take it over (BUG-032); and
no page deletes an account or downloads its data, though the API does both.
Decision:
1. When a verified shop's only owner deletes their account, the shop stays listed, without the person's phone number and the
   "Verified" badge, marked as not managed by its owner, and the real owner can claim it.
2. A story for "delete my account" and "download my data", the web first: ST-115.
3. (2026-12-25, "2", keep it listed) A business run from home, with no public shop, stays listed in the same way, though both design
   reviews advised removing it: the name and area that stay may be the person's own. The Privacy Notice and ST-115's page say so,
   and a grievance is the way to have them removed.
Rationale / citations: ID-05.1, ID-05.2, ID-05.3, D036, V2-LIF-03.1; launch-readiness B4;
`Skill/tester/references/test-cases/pilot-journeys-2026-12-25.md`.
Affects: ST-050 (BUG-032), ST-115, the Privacy Notice (C5).
Revisit when: the lawyer reads the notice (C1, C5).

## DEC-088 Rentals in search: one more line on the card; the order and the filters stay   (2026-12-25)
Status: APPROVED (by owner)
Question: ST-112: how do rentals look in results and in a shop's list, and does availability change the order or add a
filter?
Decision:
1. The screens are approved as drawn: the search card with the rent, the availability, and one line with the shortest rental
   and the papers to bring; the availability of each rental in the shop's list. The deposit stays on the item's page.
2. A rental that isn't available now keeps its place in the results: someone may be planning ahead, and an owner who forgot
   to confirm shouldn't disappear. Its label says it (INV-02, INV-06).
3. No "Available now" filter for now: with few rental shops it would often answer with nothing.
Rationale / citations: owner, 2026-12-25: "Agree with all your decisions".
Affects: ST-112; SRCH-04, SRCH-08.
Revisit when: enough rental shops are listed that a filter would find something in most areas.

## DEC-087 Signed-in people have a request limit of their own; visitors keep theirs   (2026-12-25)
Status: APPROVED (by owner, 2026-12-25: "Yes, Merge & proceed", to "Signed-in people would get their own, more generous limit,
and visitors would stay protected against misuse"); the numbers are provisional
Question: an owner was refused after half a minute of ordinary use, as everybody shared the guests' 60 requests a minute for each
address (BUG-030).
Decision: a person's own pages are counted by the person, 300 a minute; search and shops' pages, which show shops' phones, stay
at 60 a minute for each address, signed in or not. The lists that forms need and keeping a session have counts of their own.
Rationale / citations: `Docs/design/BUG-030-request-limits.md`; 03 §4.3 meant the 60 for guests' searches; 05 T-06; ST-041 S-3.
Affects: 03 §1.4 (authentication runs before the limit) and §4.3; DEC-067, whose cycling is now bounded by the person's 120
changes a minute and no longer by the address.
Revisit when: `requests_refused_total{limit="guest"}` shows visitors behind one address being refused, or ADR-08's shared store.

## DEC-086 A rental's availability: three states, current for 5 days, and never "available" by itself   (2026-12-25)
Status: APPROVED (by owner)
Question: ST-111 left open how long an availability is current (RENT-04), what happens when an "available from" date comes,
and whether owners block out dates (RENT-03).
Decision:
1. "Available now" is current for 5 days after the owner last confirmed it. Then customers read that it isn't recently
   confirmed, never that it is available (INV-06), and one tap confirms it again.
2. When the "available from" date comes, the item doesn't become available by itself: customers read "Was due back on
   {date}. Call to check." until the owner says it is.
3. "Not available for now" stays until the owner changes it.
4. No blocked dates for now: they need a calendar, and "from a date" covers the common case.
5. The screens are approved as drawn: the buttons in the owner's list, the check in "Needs your attention", and the line under
   the rent on the item's page.
Rationale / citations: owner, 2026-12-25: "Keep 5 Days availability"; "Approve the screens. Agree with 2nd point & 3rd". A
bike often comes back late, and an old "available" sends a customer on a wasted trip.
Affects: ST-111, ST-112; RENT-03's optional blocked dates.
Revisit when: the pilot shows customers calling about items already rented out, or owners ask for a calendar.

## DEC-085 The rental screens are approved, one rent an item; the standee says "Scan for rental prices"   (2026-12-25)
Status: APPROVED (by owner)
Question: DEC-083 item 2 left open what a rental business prints.
Decision: A business prints "Scan for rental prices" when everything it does is rental. With other kinds of business, the
rule of DEC-083 item 7 holds. ST-110 builds it.
The rental screens are approved as drawn, with one rent per item (per hour, day, week or month) and four categories:
self-drive vehicles, furniture and appliances, costumes, and event equipment.
Their look, cards with "Save and publish" as the one amber button, is every product form's, not only a rental's.
Rationale / citations: owner, 2026-12-25: "Yes" to the proposed words and to drawing first; "Approve and proceed" to the
screens, one rent and the four categories.
Affects: ST-098, ST-110.
Revisit when: rental availability (ST-111) is in use and the standee could promise it.

## DEC-084 A shop's page is titled by the shop, then its branch; areas served are set by distance for now   (2026-12-24)
Status: APPROVED (by owner, 2026-12-24: "yes to all", to the questions after the pilot-journeys test)
Question: "Jayanagar" was the title of Sri Balaji Electricals' page, as owners name a branch by its area; and "Localities you
serve" refused every locality (BUG-025).
Decision:
1. A shop's page, its tab, its search-engine data and the owner's preview say the business first, then the branch. When one
   name holds the other, that one says both, by the rule search cards have (`BranchNames`).
2. The form for areas served offers a distance only. Localities come back once they have boundaries (DEC-014); a branch that
   lists some already keeps them.
Rationale / citations: test-cases/pilot-journeys-2026-12-24.md; 02 SCR-MC-07; ST-042 design §3, which this changes; SQ-8.
Affects: ST-042, ST-053, ST-066 s3 and ST-043 (Android's profile still says the branch first; before its launch).
Revisit when: localities have boundaries, or the Android launch is planned.

## DEC-083 What a business's QR standee says, and who can make one   (2026-12-24)
Status: APPROVED (by owner)
Question: DEC-082 left open what the standee of ST-098 says for each kind of business, who can make one and how.
Decision:
1. Food places (restaurants, cafés, bakeries, sweet shops and the like) print "Scan for menu". Other shops print "Scan for
   prices and hours". Services (plumbers, salons) print "Scan for services and prices".
2. What a rental business prints is decided in the rental stories (ST-110 to ST-114): ask the owner then.
3. Only a verified business can make one, and only for a branch that customers can already see.
4. It is a print-ready page in two sizes, A5 (counter) and A4 (wall), printed or saved as a PDF.
5. It is built now and stays switched off until the name and the web address are final: a printed code can't be changed.
6. The code opens the branch by its id, so it keeps working when the business changes its name.
7. A business that does more than one thing prints "Scan for menu" only if everything it does is food, "Scan for services
   and prices" only if everything is a service, and "Scan for prices and hours" otherwise.
8. The drawing is approved: "Verified business" in dark letters, as white on amber is hard to read, and no pointing hand.
Rationale / citations: owner, 2026-12-24: "Yes to all. Remember what to print during rentals during rental story"; and
"Agree to all" to the drawing and item 7.
Affects: ST-098; ST-110 to ST-114; DEC-081 (the name before any printing).
Revisit when: the rental stories start, or the name and the domain are final (switch it on).

## DEC-082 The StepNear screens are approved; each owner can make a QR standee; no launch date for now   (2026-12-24)
Status: APPROVED (by owner)
Question: Five questions on the redrawn screens of ST-097.
Decision:
1. The redrawn home, search results, shop page and sign-in sheet are approved, and are built as drawn.
2. The star rating and price type filters stay, in the Filters sheet.
3. Every business owner can make their own QR standee, before the pilot and after ST-097: story ST-098. A business with a
   menu prints "Scan for menu"; the words for services and other shops are decided in that story.
4. The name is confirmed when the owner is confident of the launch. Until then nothing that costs money is bought: the
   domain, the WhatsApp provider, hosting, the lawyer. The 1 January date no longer holds and has no replacement.
5. The logo is the owner's SVG: `web/public/brand/pin.svg` and `web/src/app/icon.svg` are drawn from it.
Rationale / citations: owner, 2026-12-24: "I approve these pages", "No, I need them", "QR option to be available for each
businessowner to generate", "I doubt on launch itself so not wasting money. Once I get confidence I will do soon".
Affects: ST-097, ST-098; `r0-launch-list.md`'s dates; ST-094 slice 2, ST-084 and ST-095, which need the accounts.
Revisit when: the owner sets a launch date or confirms the name.

## DEC-081 The product is called StepNear for now, with an amber and ink look   (2026-12-24)
Status: APPROVED (by owner), the name provisionally. Item 1's name is replaced by PeekNear (DEC-103)
Question: What is the product called, and what should it look like (ST-097)?
Decision:
1. The name people see is **StepNear**, until the owner confirms or changes it. itsNearby is no longer the brand name.
2. The look follows the owner's screens: amber, ink and white, Inter, rounded white cards. The tokens, the rules and
   where the screens can't be followed as drawn: `Docs/design/ST-097-ux-revision.md`.
3. The repository, the code's namespaces, the database and the settings keep `itsnearby`: nobody sees them, and the name
   isn't final. The entry in staff members' authenticator apps keeps it too, until the final name.
Rationale / citations: owner, 2026-12-24: "For now I have decided StepNear as brand name, not confirmed yet. But keep this
for now. ItsNearBy Will not be brand name anymore", and "Refer this for the tone and UX". Item 3 is the developer's.
Affects: ST-097; every text with the name (web, Android, sign-in messages, legal pages, marketing); the domain, the
WhatsApp sender's name and the lawyer's drafts, which need the final name.
Revisit when: the owner confirms the name, which should come before the domain, Meta's verification and any printing.

## DEC-080 ST-088: the web's errors go to our own API and Grafana, with as much detail as holds nothing personal   (2026-12-23)
Status: APPROVED (by owner)
Question: `Docs/design/ST-088-error-reporting.md` §8, two questions.
Decision:
1. For the pilot, the web reports its errors to our own API, which passes them to Grafana; no new company gets users'
   data. Faro is the next step if grouping by hand becomes work. The report holds more than the first draft's: the kind of
   failure and the name in our code, the last ten steps, the failed call's correlation id, and the browser, system,
   screen size, language and connection. Never the raw message, an address, or who it was.
2. Android's service is chosen just before the Android launch. Until then its native crashes stay unseen.
Rationale / citations: owner, 2026-12-23: "I'm okay with option A for 1 but we should try to get more error details also. B
for 2nd", where the second option was "just before the Android launch". CS-17, ARC-09.1, NFR-09, DEC-071.
Affects: ST-088; ST-084 (source maps); the Privacy Notice and the lawyer's list (C5: guests without consent, the words).
Revisit when: a fault can't be found from its report, or the Android launch is planned.

## DEC-079 The product owner is the Grievance Officer   (2026-12-23)
Status: APPROVED (by owner)
Question: Who is the Grievance Officer (LEG-01), and who answers a locked person's request for their data or for deletion?
Decision: The product owner, for both, until they name someone else.
Rationale / citations: owner, 2026-12-23: "Yes me, as grevience officer". Replaces DEC-047 Q2's placeholders once the details
to publish are given. The repository is public, so the name, email and address go in the deploy settings
(`Support:Grievances:OfficerName`, `OfficerEmail`), not here. There is no setting for the postal
address that LEG-01 asks for: it is to be added before the pilot.
Affects: launch row C2; `Docs/ops/runbooks/locked-account-data-rights.md`; the legal pages, the Terms and Android's Legal screen.
Revisit when: the lawyer objects, or someone else joins to answer grievances.

## DEC-078 ST-064: seventeen categories are closed to businesses for the pilot   (2026-12-23)
Status: APPROVED (by owner, 2026-12-23: "Agree to all", then "Go with your recommendation" on item 4)
Question: `Docs/design/ST-064-category-rules.md` §8, three questions; and banks, from the code review (C-4).
Decision:
1. No business can enter a category whose 08 §5 rule isn't built: clinics & doctors (with its six kinds), hospitals, AYUSH
   (Q2); real-estate agents (Q5); home tutors, nannies, elder care, maids, cooks, personal drivers (Q6); spa & massage
   (Q8); home-made food (Q9); money exchange, gold loan (Q11); RTO and other documentation agents (Q13). The credential
   check is built after the pilot starts. Until then no real business of these kinds can join.
2. Eye clinics, physiotherapy, diagnostic labs, home nursing and counselling stay open in the pilot, by invitation; the
   lawyer is asked which need a registration.
3. Seeded listings (ST-083) don't include closed categories until they can be claimed.
4. Banks & ATMs are closed to businesses too, so no false bank is verified. 08 §5 Q11 has them as our own unclaimed
   listings, so they are item 3's exception: seeded, and not claimable.
Rationale / citations: 08 §5; DEC-071's launch list, item 5 ("invite no one from those categories instead"). A verified
business could add any category, so a check at verification alone was no protection.
Affects: ST-064, ST-083, ST-114 (PGs stay as they are); the lawyer's list (C1).
Revisit when: a category's rule is built (one row opens it), or the pilot turns away businesses worth having.

## DEC-077 PG and co-living are business listings; the UX design is guided by the owner during ST-097   (2026-12-23)
Status: APPROVED (by owner, 2026-12-23: "PG and co living can be business listing. UX PART i will guide during the story")
Question: 08 §5 Q5 (no individual property listings; PGs and hostels listed as businesses only) was open for ST-114. And ST-097 was waiting for the owner's design approval before code.
Decision: (1) PG, hostel, co-living and service-apartment listings are business listings, as 08 §5 Q5 already says. ST-114 is unblocked for the listing itself. The registration credential rules still need the lawyer (launch item C1). (2) The UX revision (ST-097) is not gated on a separate design approval. The owner guides the design while the story is built.
Rationale / citations: owner, 2026-12-23. Settles DEC-075's open questions 1 and 2 in part.
Affects: ST-114 (BLOCKED → TODO); ST-097 (design approval moved into the story); ST-064 credential rules for PG and co-living.
Revisit when: the lawyer's review (C1) changes the registration rules for PG or co-living businesses.

## DEC-076 ST-081: suspending a shop and locking a person   (2026-12-23)
Status: APPROVED (by owner)
Question: `Docs/design/ST-081-find-and-suspend.md` §9, and one change to DEC-051.
Decision:
1. A suspended owner sees one message, whatever the reason: "itsNearby has suspended this business. Customers can't see
   it. Contact support."
2. Locking a person leaves their shops visible; staff suspend a shop separately.
3. Staff confirm a suspension or a lock with their authenticator app's code, not a code by message.
4. An owner can no longer archive a branch that staff suspended. This replaces DEC-051 item 4.
Rationale / citations: owner, 2026-12-23: "Yes to all", on the recommendations. (1) Leaving the reason out only for fraud
would itself say "fraud". (3) With the day's messages used up (DEC-074) or the provider down, nobody could suspend.
(4) Archiving deletes the private address and clears the review flags, which staff may need.
Affects: ST-081; 01 §1.3, API-90.14 and API-90.15 (the step-up), SM-04's "any → ARCHIVED", for ST-086.
Revisit when: the pilot's first suspension, or an owner asks why and support can't answer.

## DEC-075 Keep the R0 UX revision (ST-097) and the rental providers (ST-110 to ST-114) in R0   (2026-12-23)
Status: APPROVED (by owner, "Keep all in R0", 2026-12-23)
Question: The UX revision and the rental providers were proposed for R1 (or R2 for house and PG listings). Which release do they go in?
Decision: All of them go in R0: ST-097 (UX revision, sub-stories a to d), ST-110 to ST-113 (rental offers, availability, result card and provider detail, search aliases and honest empty state), and ST-114 (PG and co-living business listings). The proposal's other defaults stand unless the owner changes them: availability is manual only; freshness window 1 day; no individual property listings; no booking or payment (INV-01); no private addresses (INV-03).
Rationale / citations: owner, 2026-12-23. Proposal: Docs/delivery/proposals/rentals-and-ux.md (PR #191). Backlog rows added in Docs/delivery/backlog.md.
Affects: DEC-071 (the pilot's scope and the 30 December go or no-go); the R0 story count; ST-114 conflicts with 08 §5 Q5 (no individual property listings, PGs as businesses only), so it is blocked until that question is decided and the lawyer confirms the registration rules (C1); DEC-072 (freshness 1 day is reused for availability).
Revisit when: the 30 December go or no-go, if the R0 scope can't be met by then; or a lawyer or registration rule rules out ST-114 or a rental category.

## DEC-074 Sign-in codes: 300 a day in the pilot; WhatsApp may process phone numbers outside India   (2026-12-23)
Status: APPROVED (by owner)
Question: (1) ADR-07's daily cap stops everyone's sign-in once it is used up, also when someone does it on purpose
(security ST-094 D-1, S-2). What is it in the pilot, and is the trade accepted? (2) Codes on WhatsApp give the phone
number to the messaging provider and to Meta, who may process it outside India (S-1). Is that accepted?
Decision: (1) 300 codes a day, all phones together, with someone reachable to raise it; the trade, bounded spend against
sign-in being off until midnight or a raise, is accepted. (2) Yes. The Privacy Notice says so, and its wording goes to
the lawyer (C5) before a real code goes to a person.
Rationale / citations: owner, 2026-12-23: "Yes to 1 and 2".
Affects: `Identity:Otp:SendsPerDay`; the edge limit before the pilot (ST-084); the provider's data processing agreement,
storage region and retention, asked for before the choice (ST-094 slice 2); 05 §4 and LEG-04's "data location (India)".
Revisit when: the pilot nears 240 codes a day (the 80 % alert), before the public launch, or the lawyer objects.

## DEC-073 ST-066: what a customer sees of a business's products and services   (2026-12-23)
Status: APPROVED (by owner)
Question: `Docs/design/ST-066-customer-offers.md` §9, five questions.
Decision:
1. A search card for a product or service opens its own page, with the business one tap further. 02 §4.1, SCR-MC-07's
   entry and J01 step 7 say the business: this replaces them, on the web and Android.
2. No search inside one shop's list in R0; again once a shop passes about 100 offers.
3. A permanently closed business shows no list; an offer's page keeps the closed banner, with no price or stock.
4. An unmanaged listing reads "Last confirmed price ({date})" and shows no stock line (01 §5.4's words over 02's).
5. Android's slice (s3) comes after the web-only pilot, for the public launch (owner, 2026-12-23: "android after the
   website-only pilot", after DEC-071 made the pilot web only; it was first "must be ready by Jan").
Rationale / citations: owner, 2026-12-23: "I agree with your recommendation. And android most be ready by Jan".
Affects: ST-066; ST-035, ST-036 (the cards); 02 §4.1, SCR-MC-07, V2-LIF-03.1's stock words and J01, for ST-086.
Revisit when: a real shop passes 100 offers.
## DEC-072 ST-086: the eight value conflicts are settled   (2026-12-23)
Status: APPROVED (by owner, one answer per conflict, 2026-12-23)
Question: The requirement documents disagree on eight values (ST-086). Which value does the product use?
Decision: (1) Live status durations: 1, 2, 4, 8, 12 or 24 hours; default 4 hours; maximum 24 hours (was 12 h in 01 §4.7; 2 h default in 01 and OD-07). (2) Free branches per account: 5 (neither 01 ENT-01's 50 nor 03 OD-12's 10). (3) Review photos: 3 per review (no change). (4) Import file: 10 MB and 5,000 rows (A-13 was 5 MB). (5) Search interpretation threshold: 0.7; below it, "Did you mean" is shown, never a silent reading (02 SRCH-03.2 was 0.6). (6) Freshness windows: stock 1 day, price 7 days, for every category group; service details (90 days) and reminders unchanged (01 §5.4 was stock 2–7 days, price 14–60 days). (7) Guest reports: 3 per day per device and 10 per day per IP (02 was 5 per device). (8) Free catalogue: 1,000 offers per branch (no change).
Rationale / citations: owner answers in the 2026-12-23 session, one question per conflict, with examples. Backlog ST-086 row (8 value conflicts).
Affects: ReqSec 00 (OD-07, A-13), ReqSec 01 (§4.7 expiry, §5.4 freshness table, ENT-01, OD-07, A-13), ReqSec 02 (SRCH-03.2, live-status duration, guest report limit), ReqSec 03 (OD-12 branch limit). Freshness at 1 day means stock is "stale" after 2 days; this hides more items from the in-stock filter. Live status 24 h is longer than the 12 h that 01 had. ST-086 stays open for its other items (the "list and map" wording, the other doc fixes).
Revisit when: a pilot shows that 1-day stock freshness is too strict for providers, or that 5 free branches blocks a real chain.

## DEC-071 R0 goes in two steps, pilot then public; what waits; two missing stories; English only   (2026-12-23)
Status: APPROVED (by owner)
Question: the four decisions of `Docs/delivery/r0-launch-list.md` §5.
Decision:
1. The public launch is no longer dated 2027-01-01. A closed pilot with invited shops comes first, on the three
   conditions of the marketing strategy (§12, no. 3): listing built and tested; the lawyer's sign-off on the Privacy
   Notice and Terms (C5); the security review of evidence handling. It is the written exception that lets the pilot run
   in production before the tracker reads READY (ADR-04). 1 January is still tried for as the pilot's start: invited
   shops, web only, decided on 30 December against the launch list's §6.
2. After the public launch: ST-061, ST-062, ST-063, ST-065, ST-070, ST-072 and ST-086. ST-070, ST-072 and the CAT-07
   parts in ST-061 and ST-062 are P0: this is their written exception (launch row A1).
3. Added to R0: ST-094 (real sign-in codes on WhatsApp, and a push setting that is off), ST-095 (backups and a restore
   drill) and ST-096 (Kannada hidden).
4. R0 launches in English only. Kannada is hidden (ST-096), and A3, A6, C4 and C5 ask for English only.
Rationale / citations: owner, 2026-12-23: "Agree to all 4, but try to see if 1st Jan launch possible too".
Affects: the backlog's order; `Docs/launch-readiness.md`; DEC-061 (its "launch in days" isn't confirmed: Meta raises a
new business's limit only after a verification it gives no time for); NFR-05 and NFR-11 until Kannada returns.
Revisit when: 30 December (the pilot's go or no-go), or WhatsApp refuses or delays the verification.

## DEC-070 Promotions are a shop's own deals; the design's ten recommendations are taken   (2026-12-23)
Status: APPROVED (by owner)
Question: ST-061's design (`Docs/design/ST-061-offer-promotions.md` §13) asked ten questions. The owner also asked who
promotions are for.
Decision: promotions are for providers only: a shop puts its own time-bound deal on its own offer, and itsNearby gives
and funds nothing. With that, the ten recommendations of §13 stand: the price sort and filter keep the regular price
(Q1); words only allowed (Q2); one open promotion an offer (Q3); hidden while the price isn't recently confirmed (Q4);
a deal must be below the lowest price of the last 30 days (Q5); no price or percent in a title (Q6); the regular price
reads "Without this offer" (Q7) and can't rise while a promotion runs (Q8); in R0, on search cards, with ST-066 for the
rest (Q9); no waiting period between two (Q10). A promotion's status is derived from the clock, not stored (architect).
Rationale / citations: owner, 2026-12-23: "I don't promote by giving product offers. If this options is for shop owner
then yes else don't pick this for now." The owner answered with one yes, not one by one, so the ten answers are shown
to them again when ST-061 starts.
Affects: ST-061; 03 §3.7 (`catalog.promotions`) and ARC-04.8 on ST-086's list.
Revisit when: the lawyer has reviewed deceptive pricing, endless sales and how long the evidence is kept (launch C1).

## DEC-069 Customers get a business's products and services (ST-066), before promotions   (2026-12-23)
Status: APPROVED (by owner)
Question: customers see offers on search cards only. The profile and the offer's own page (SCR-MC-07, SCR-MC-08,
SCR-WC-07) have an API and no screen, and no story owned them. Add one, and build it before ST-061?
Decision: yes. ST-066 is added to R0 in three slices (the web profile, the web page, Android) and comes before ST-061.
Rationale / citations: owner, 2026-12-23, to "Shall I add this story and build it before promotions?". Found in
ST-061's design (§1): ST-042 and ST-043 left it to ST-060, which built the API only.
Affects: the backlog's order; ST-061, whose promotions would otherwise vanish when a card is tapped.
Revisit when: the R0 date (2027-01-01, 06 ADR-01) is replanned.

## DEC-068 A claim turned down for suspected fraud never shows which file wasn't believed   (2026-12-22)
Status: APPROVED (by owner)
Question: security review ST-093 S-5: a rejected claim's page shows each file's review status. After a
`SUSPECTED_FRAUD` rejection that tells the claimant which document wasn't believed. Hide it, or accept it?
Decision: hide it. Once a claim has been rejected for `SUSPECTED_FRAUD`, API-40.21 gives the claimant every file's
status as `SUBMITTED` ("Added"), accepted ones too, in every later state of the claim. Other rejections show each
file's status, and staff always read the real one (API-90.2).
Rationale / citations: owner, 2026-12-22 ("Go with your recommendation"). 01 PROV-03.1 (no internal fraud signals
disclosed). Read from the claim's history, as an appeal's decision replaces the claim's own reason code.
Affects: API-40.21 (`EvidenceRules.ClaimantStatusSql`); the web and Android need no change.
Revisit when: claimants wrongly turned down for fraud can't tell what to send with an appeal.

## DEC-067 ST-093 security S-3: attach and remove cycling is accepted for R0   (2026-12-22)
Status: APPROVED (by owner)
Question: security review ST-093 S-3 (LOW): a claimant can attach and remove the same file again and again on an
open round, now also for 30 days after a rejection; each cycle writes two audit rows, and only the global per-IP
limiter applies. Accept the risk, or add a per-user limit to the backlog?
Decision: accepted for R0. No per-user limit on API-40.19 and API-40.19b is built or put in the backlog now.
Rationale / citations: owner, 2026-12-22 ("Yes", to accepting it). No new storage is used (one asset, 20 uploads a
day); the audit rows are bounded by the per-IP limiter; `Docs/security/reviews/ST-093.md` S-3.
Affects: ST-093; `Docs/security/reviews/ST-093.md` (Resolution).
Note (2026-12-25, DEC-087): the per-IP limiter no longer counts these; the person's 120 changes a minute do.
Revisit when: the audit shows one claimant writing more than a few hundred evidence rows a day, or before R1.

## DEC-066 Files in an appeal: added before it is sent, five new per appeal, optional   (2026-12-22)
Status: APPROVED (by owner)
Question: ST-093's design needs three product answers: when the files are added, how many, and whether one is needed.
Decision: (1) The files are added to the REJECTED claim while it is appealable, before the appeal is sent, and the
appeal names them (as a reply does, API-40.22); files added but not sent stay with the claim and are deleted on its
schedule. (2) An appeal is its own submission: up to 5 new files, whatever the claim already holds. (3) Files are
optional. (4) A reply to an information request is its own submission too: up to 5 new files since that request
(asked after the architect's design review: an upheld appeal returns a claim with up to 10 files, and the old
whole-claim cap would block every reply file). A new claim's first submission keeps 5 in all.
Rationale / citations: owner, 2026-12-22 (all four recommended options). 01 PROV-02.3 ("max 5 files per
submission"), PROV-03.2; 03 API-40.19, API-40.22, API-40.23; API-90.4 codes `DECISION_ERROR`, `NO_NEW_EVIDENCE`.
Affects: ST-093 (design `Docs/design/ST-093-appeal-files.md`); ReqSec 03 in its backend slice.
Revisit when: providers or moderators report appeals arriving without the files they needed.

## DEC-065 OD-07: "On order" means more stock is on the way; nothing is ordered through itsNearby   (2026-12-22)
Status: APPROVED (by owner)
Question: 01 §3.3's `ON_ORDER` stock status was PROVISIONAL (OD-07). Does "On order" mean the customer can order
it, or that the shop has ordered more?
Decision: No order can be made from the application for now, so `ON_ORDER` means the shop has more stock coming.
Its words never suggest ordering here: "More stock on the way" / "ಹೊಸ ಸ್ಟಾಕ್ ಬರುತ್ತಿದೆ" (Kannada a DEC-031
draft until ST-106), the same on the customer card (web and Android) and in the provider's catalog.
Rationale / citations: owner, 2026-12-22 ("No order can be made from this application for now"). 01 §3.3
`stock_status`; 03 `catalog.offers.stock_status`; the e1 UX review's MAJOR 3 (the Kannada read as "ordered" for
the provider and "on order" for customers).
Affects: `card.stock.ON_ORDER`, `wp.catalog.stock.ON_ORDER`, the Android `cardStockOnOrder`; 01 §3.3's OD-07 note
when ReqSec is next revised.
Revisit when: ordering or reservations through the app are planned (they would need a new status, not this one).

## DEC-064 Files in an appeal are R0, as their own story (ST-093); Android's file removal goes first   (2026-12-22)
Status: APPROVED (by owner)
Question: ST-054's design left "evidence in an appeal" off the phone (§9.8). Is it R0, and is it built with Android's
file removal?
Decision: Files in an appeal are R0. They are a new story, ST-093, across the backend, the web, the moderator console
and Android, designed first: today an appeal is `{ reason }` only (API-40.23) and the backend refuses new evidence
on a REJECTED claim (`ClaimEvidenceService.EditableStatuses`), while AD-08 shows the appeal's "new evidence" and
the `NO_NEW_EVIDENCE` decision exists. The API change is decided in ST-093's design. Removing a file on Android
(API-40.19b, already built and on the web) is ST-054 slice m3c and goes first.
Rationale / citations: owner, 2026-12-22 ("R0"; "Split it"). 02 AD-08, SCR-MP-03 ("Appeal"); 01 PROV-03.2;
03 API-40.19, API-40.19b, API-40.23; ST-053 design U30 (`NO_NEW_EVIDENCE`).
Affects: ST-054 (m3c), new ST-093; API-40.23 and the evidence rules (in ST-093's design); ReqSec 03 when decided.
Revisit when: ST-093's design is reviewed.

## DEC-063 Claim evidence PDFs keep their embedded images and metadata in R0   (2026-12-22)
Status: APPROVED (by owner)
Question: A PDF uploaded as claim evidence can hold a camera photo with its EXIF GPS, or XMP with a place; neither
the phone nor the server's `MetadataStripper` cleans PDFs (security review ST-054 m3b, S-21). Clean them, or send
them as they are?
Decision: For R0, claim evidence PDFs go to the verification team with their embedded images and metadata as they
are, from Android and the web. Photos keep the rules of DEC-060 item 5 (a DOCUMENT photo's location removed on the
phone; a storefront photo's geotag kept).
Rationale / citations: owner, 2026-12-22. Security S-21: the document's own text already shows the address; only
the verification team sees evidence (OPS-01, access logged); a PDF parser on the phone or in the scan would widen the
malware path's attack surface. ST-054 design §9.8 ("Not on the phone").
Affects: ST-054 m3b (mobile upload), ST-050 / ST-053 (web upload), Media's `MetadataStripper`; no code change.
Revisit when: a moderator tool shows PDF metadata, providers often upload photo-PDFs, or a privacy review asks.

## DEC-062 ST-053 slice e: a backend slice first for the catalog list's filters, enum labels and bidi controls   (2026-12-21)
Status: APPROVED (by owner)
Question: SCR-WP-09 (02) names category and stock filters and column sort that API-50.3 doesn't have; enum attribute values have no labels (`GET /v1/categories/{id}` returns codes only); and Catalog's text rules let bidi and control characters through (ST-053 security plan review S-76). Build around the gaps in the web, or close them in the backend first? And does the editor plus "Price still correct" meet 02's "inline edit price"; what does a CATALOG_EDITOR see?
Decision:
1. **A small backend slice, e0, before the web.** API-50.3 gains `categoryId` (one category, by its id) and `stockStatus` (one of 01 §5.3's values; `UNKNOWN` also lists a product whose stock is shown but not set), and `freshness` gains `STALE_DETAILS` (a service whose details are not FRESH). All additive. Sort stays newest first only.
2. **Enum labels.** `taxonomy.attribute_definitions` gains `enum_labels_en` and `enum_labels_kn` (one label per code, in the codes' order); `GET /v1/categories/{id}` returns each attribute's `enumOptions` (`value`, `label` in the asked language, null when none is recorded) beside `enumValues`. The seeded codes get EN and KN labels; the KN labels are drafts for the ux-localization review.
3. **Catalog's text rules refuse control and bidi characters**: C0 and C1 controls (a line break only in a description), U+202A–U+202E, U+2066–U+2069, U+200E, U+200F, and (security code review S-83) every other format, line or paragraph separator and blank-looking character, by the rule display names already follow (`VisibleText`), with the code `invalid`. U+200C and U+200D (Kannada's joiners) stay allowed, and the link checks read across them. Stored rows are not rewritten: the web shows every provider text in `<bdi>`.
4. **Q2:** 02's "inline edit price" is met by the editor plus each card's "Price still correct" and a "Change price" link to the editor at the price.
5. **Q3:** a person who holds only CATALOG_EDITOR on a branch sees its catalog; the branch page's other sections stay theirs to refuse.
Rationale / citations: owner's answers of 2026-12-21; ST-053 design §38.7, §38.8 (D-E16), §38.9 (E-UX6); security review ST-053 S-76; 02 SCR-WP-09/10; 01 §5.3.
Affects: ST-060's API-50.3 and Catalog's text rules (ST-053 slice e0), Taxonomy's category detail, migration 0065; ST-053 slices e1 and e2.
Revisit when: a branch holds enough offers that newest first stops being enough (sort), or ST-086 aligns 02 and 03 with this.

## DEC-061 Messaging channel for OTP, alerts and marketing: WhatsApp Business API at launch; SMS with DLT deferred   (2026-12-20)
Status: APPROVED (by owner)
Question: Which channel carries OTP, transactional alerts and marketing messages at launch, given that SMS in India needs DLT registration (weeks, about ₹5,000) and that WhatsApp needs no DLT or GST? This is the vendor and DLT choice that launch item C6 and OD-05 left open.
Decision: Use the **WhatsApp Business API** as the single outbound channel for OTP (authentication templates), alerts (utility templates) and marketing (marketing templates with opt-in), from launch. Provider: Interakt or Gupshup, to be chosen by the owner after a live price check. SMS with DLT is **deferred**, not dropped: add it only when one of these is true: a meaningful share of users lacks WhatsApp or reports non-delivery; high-volume promotional sends where SMS's lower cost wins; or a need for an SMS fallback on critical OTP. When triggered, register DLT as an individual or proprietor with PAN (no GST), register a transactional and a promotional header, get the templates approved, and route OTP and critical alerts to SMS when WhatsApp delivery fails. Gupshup is the preferred provider if one vendor for both is wanted then.
Rationale / citations: owner decision note of 2026-12-20 ("Messaging Channel for OTP, Alerts & Marketing"). Drivers: India-only users who are online, so WhatsApp reaches them; ₹0 upfront and launch in days; no DLT or GST to start; one dashboard for all three needs; higher engagement (buttons, "Copy code" on OTP). Trade-offs accepted: users without WhatsApp can't receive OTP; marketing costs about ₹0.70–0.80 a message against about ₹0.15–0.25 for SMS; marketing needs opt-in and template approval. Prices are approximate and must be checked live before committing. Related: OD-05, 01 §1.2, launch item C6, ST-080 (consent).
Affects: **Conflicts for the product owner to resolve before build:** (1) ReqSec 01 §1.2 says OTP is "SMS primary; WhatsApp OTP fallback", and this decision reverses that order. (2) 01 §1.2 and the notifications section allow customers only OTP over SMS or WhatsApp, with no marketing; this decision adds marketing to customers, which needs its own requirement, consent under DPDP (LEG-04) and quiet-hours rules. (3) Launch item C6 (DLT SMS templates) is replaced for launch by WhatsApp templates; DLT moves to the deferred extension. (4) The provider's channel order (push, then WhatsApp, then SMS; OD-05) still holds. Not changed by this entry: the requirement documents, the launch tracker and the backlog.
Revisit when: the first SMS trigger above is hit, or WhatsApp template approval or delivery is refused or fails for the launch.

## DEC-060 ST-054: Android provider mode's R0 scope, entry rule and safety choices   (2026-12-20)
Status: APPROVED (by owner, "All recommended except 6 keep Option B for 6")
Question: the ST-054 design's Q1–Q4 and the security review's S-1, S-9 and S-10 (design §8 and §9; reviews in
`Docs/design/ST-054-review-*.md` and `Docs/security/reviews/ST-054.md`).
Decision:
1. The claim-or-create wizard (SCR-MP-02) is "Open on web" in R0; an Android wizard is ST-108 (R1), with its own
   security design.
2. The catalog list and offer editor (SCR-MP-05/06) are "Open on web" in R0; an Android catalog is ST-109 (R1).
3. Provider mode opens for a business role holder, the creator of a draft business and the holder of an open claim
   (SUBMITTED, IN_REVIEW, INFO_REQUESTED, or REJECTED within the appeal window): ARC-07.7.1, refining ARC-07.7's
   "any provider role". `/me` says so with one boolean computed through `Provider.Contracts`; every call is still
   decided by the API (ID-03). Any other signed-in user sees "List your business" in the account menu, opening the
   web. Branch profile edits and operational status are "Open on web" too (Q3).
4. A live-status change queued offline and older than `Provider:LiveStatusQueue:AskAfterMinutes` (15) when it could
   be sent asks "Send now?" instead of sending by itself; the age is checked against the server's `Date` too.
5. A DOCUMENT photo's location data (EXIF GPS) is removed on the phone before upload.
6. "Sign out of all devices" (API-10.5 `allDevices`, already built) is built in ST-054, in the account menu of the
   Android app and of the web.
Rationale / citations: 02 §6 ("frequent, quick upkeep tasks"; heavy tasks "Open on web"); DEC-054's R0 cut; 02
UX-NAV-01 and SCR-MC-15; 05 T-02; security S-1, S-9, S-10; architect Q4; product owner Q1–Q4.
Affects: mobile (provider mode, the account menu, the upload), web (the account menu), Identity (MeDto), Provider
(the claim query, API-40.12), backlog ST-054, ST-108, ST-109, ST-086.
Revisit when: ST-108 or ST-109 starts, or providers ask for the wizard or the catalog on the phone.

## DEC-059 ST-053 slice f: the web claim flow's scope, a rival claim's line, and the CSP   (2026-12-20)
Status: APPROVED (by owner, 2026-12-20: each the recommendation, except the CSP, which the owner put in slice f)
Question: The slice f plan (design ST-053 §27) and its reviews (§28) asked: ship the onboarding wizard without
SCR-MP-02's location, contacts and hours steps? Keep AC-f5's "Another claim is under review for this business. Our team
will contact you."? Offer creating a new business before branches can be added? Where does the full Content Security
Policy go (security S-33)?
Decision:
1. Slice f ships without the location, contacts and hours steps; they join the wizard with slices c and d.
2. **AC-f5 changes.** No claimant is told of another claim while claims are open (no API signal). A claim closed
   because another was approved (REJECTED `CONFLICT_RESOLVED`) reads "This business has been verified for someone
   else, so this claim was closed. If you run it, contact support.", with the grievance-page link. SCR-MP-02's
   conflicting-claim state is replaced by this line.
3. Creating a new business is offered in f. Until slice c, its approved claim and the overview say plainly
   "Customers can't find it yet – it has no shop location". Slices b and f stay unshown to providers until the owner
   shows them (UX §26 U7). *(New words by the owner, 2026-12-30, BUG-079, as many who read it have no shop: "Customers
   can't find it until you publish your shop's address or the areas you serve.")*
4. **The full CSP is built in slice f**, with the storage origin in `connect-src` (exactly, never a wildcard), with
   `frame-ancestors 'none'`, `X-Frame-Options: DENY` and `nosniff` (security S-33).
Rationale / citations: design ST-053 §9 Q1 (order a → b → f → c → d → e); §28.1–§28.3 (architect, security S-30–S-38
and Q3: telling a claimant of a rival claim is an oracle; UX U31, Q2, Q3: nobody contacts them); ReqSec/05's web
hardening line (CSP, nosniff).
Affects: ST-053 slice f (web pages, `next.config.ts` or the middleware's headers), ReqSec/02 SCR-MP-02's states and
the design's AC-f5, ST-054 (the Android twin uses the same line).
Revisit when: slice c adds branches to the wizard; a later story adds an owner-only evidence viewer or analytics.
Departures accepted (by owner, 2026-12-20, "Accept both"; security review of slice f as built):
- **S-46, item 4.** The admin case page, `/admin/verification/{id}` and no other path, has `frame-ancestors 'self'`
  and `object-src blob:`, because the evidence panel shows a PDF in a blob frame; browsers then ignore its
  `X-Frame-Options: DENY`. Every other page keeps `frame-ancestors 'none'` (`middleware.test.ts`, S-46 tests).
- **S-47, residual.** Customer pages keep `'unsafe-inline'` scripts (ISR) on the consoles' origin, so a script
  injected there could open a console page. The nonce for customer pages, or the consoles on their own origin, is
  backlog ST-092 and launch item B6, and must be done before launch.
## DEC-058 ST-060: a provider's own spelling of a brand is fixed later, in its own story   (2026-12-20)
Status: APPROVED (by owner, "Fix later", the recommendation)
Question: ST-060 design §23.14 item 11. A provider who types its brand another way ("Havells India") gets an
identity key of that spelling, so the exact-model path misses its offer for "havells hs1200" (the text search still
finds it). Fix it now, or later?
Decision: Later, as ST-065. Until then such an offer is found by its words only. The fix keys a provider's brand by
the BRAND synonym's canonical name when the brand is one, which changes stored identity keys and duplicate checks, so
it needs its own design, a key migration and the corpus run.
Rationale / citations: design §23.14 item 11; 07 SR-4; ST-060 slice 6 (PR #153); search-relevance accepted the limit
in its review of the slice 6 design (SR-6).
Affects: Catalog (identity keys, duplicate checks), Search (the exact-model path), backlog ST-065.
Revisit when: the corpus or the zero-result report shows brand queries missing offers, or ST-065 starts.

## DEC-057 ST-060: the BRAND vocabulary of migration 0064 is approved, "anchor" included   (2026-12-20)
Status: APPROVED (by owner, "Keep Anchor", the recommendation)
Question: ST-060 design §23.14 item 3. Migration 0064 seeds 61 BRAND synonyms (the relevance corpus's brands, the
four priority clusters' common brands and their common misspellings). May it reach shared databases, and does
"anchor", also an alias of the category "Magicians & anchors", stay a brand?
Decision: The list is approved as merged in PR #153, and 0064 may reach any database. "anchor" stays a brand; event
anchors are still found through their category. Later changes go through a new migration or the admin taxonomy
editor (ST-081), as migrations are forward-only.
Rationale / citations: design §23.14 item 3; `BrandVocabularySeedTests` (the collision list); SRCH-01.2 (brand
suggestions); search-relevance's review of the slice 6 design (SR-1).
Affects: Search (query understanding, suggestions, ST-037's searched-brand counts), the deploy runbook.
Revisit when: the corpus run or the zero-result report shows "anchor" queries for event hosts going wrong.

## DEC-056 ST-053 b0b: the name a business had before its last approved rename is kept, for staff   (2026-12-19)
Status: APPROVED (by owner, "Keep the last one", the recommendation)
Question: Security review ST-053 S-24. The audit rows of a rename hold field codes only (design §22.4), so once
staff approve a rename the old public name is kept nowhere. Keep the replaced name, accept the risk for R0, or keep a
full history?
Decision: On APPROVE, the replaced public names and the time they were replaced are kept on the business row, in
staff-only columns (migration 0061). A later approved rename overwrites them: only the last one is kept. They never
appear in a provider or public answer.
Rationale / citations: security review ST-053 S-24 (an impersonation follow-up needs the earlier name); architect
§22.1 (pending columns rather than a history table, DEC-053's pattern); ARC-09.1 (no names in the audit diff).
Affects: Provider (the rename decision, migration 0061), the staff rename item's read, design ST-053 §24, tests.
Revisit when: Business 360 (ST-081) shows a business's history, or re-verification (PROV-03.4) is built.

## DEC-055 ST-053: renaming a verified business waits for staff review   (2026-12-19)
Status: APPROVED (by owner, "Wait for staff review", against the recommendation)
Question: Security review ST-053 S-13. 03 §4 API-40.4 makes a verified, published business's edits public at once.
A rename would keep the Verified provider badge, so a shop verified under one name could take another, better-known
name. Should a rename go public at once, or wait for staff review?
Decision: A change of `displayName` or `displayNameKn` on a VERIFIED business is held for staff review and is not
public until approved. The business's other fields (description, website, categories) still publish at once, as 03
§4 says. An unverified business's rename is part of its draft, as today.
Rationale / citations: 03 §4 API-40.4 ("subject to moderation filters"); 01 PROV-03 (verification covers the
business as named); security review ST-053 S-13; D004/D016 (no listing hijack).
Affects: Provider (API-40.4 PATCH and GET, a pending rename, migration), Admin (a review list and decision, audit),
web (the profile shows a pending rename; an admin page), design ST-053 §21, tests.
Revisit when: staff review time for renames is measured after launch, or re-verification (PROV-03.4) is built.

## DEC-054 ST-053: the provider dashboard's scope, live status, closing a business, audit, limits   (2026-12-18)
Status: APPROVED (by owner, "Agree to all")
Question: The open questions of the ST-053 design reviews (design §10–§13, security review ST-053).
Decision:
1. **Onboarding and claim status on the web (SCR-WP-02/03) are ST-053's**, as slice f after slice b. A rejected
   claim shows "Appeal" (the API exists; DEC-045 routes appeals through the verification decision), although ADR-01
   lists appeals under R3.
2. **Live status lasts 1 h, 2 h (default), 4 h or "until closing", at most 12 h** (01 §4.7 over 02 and 03; OD-07
   stays provisional, values in config). 24 h is never offered; the schema's 24 h check stays as the outer bound.
   "Until closing" ends at the close of the open period (special hours first, overnight allowed), capped at 12 h,
   and is refused when the branch isn't open now.
3. **Permanently closed is the owner's at once, and one-way for the owner** (03 SM-03): a confirm step says it
   affects every branch and needs support to undo; no step-up OTP in R0; the reason is a code from a list.
4. **Audit rows** for operational status, special hours and weekly hours; none for live status, whose history table
   is the record.
5. **A special-hours note with contact details is refused** (`422 contact_details_not_allowed`, DEC-032's
   `ContactText`), line breaks too. The live-status note isn't public and stays off the R0 screen.
6. **Limits, provisional, in config:** 63 hour intervals and 60 future special-hours rows a branch; 30 live-status
   changes a branch an hour; 10 operational-status changes a business a day.
7. **A caller without the permission on a branch gets 404**, as on every branch route (API-04.2), not AC-ID-03.a's
   403 with an `AUTHZ_DENIED` row; ST-086 rewords AC-ID-03.a.
8. **No branch-phone OTP in R0** (DEC-050 left it to ST-053): branch phones stay unverified, and SMS spend low.
9. The branch list is **API-40.6b** `GET /v1/provider/businesses/{id}/branches` (for ST-086). The catalog's
   "Export CSV" (SCR-WP-09) is not in R0; it goes with ST-201's imports (R2). The business description limit is
   **2000** characters (02 SCR-WP-04, API-40.3), over 01's 1000; ST-086 aligns 01.
Rationale / citations: owner, 2026-12-18, on the recommendations in design §10–§13 and security review ST-053 (S-5 to
S-9). 01 §4.6, §4.7, INV-06, OD-07; 02 §8; 03 SM-03, SM-11, API-40.x; ADR-01; DEC-032; DEC-045; DEC-050.
Affects: ST-053 (all slices; slice f added), ST-054 (the same rules on Android), ST-086 (03 and 01 text), ST-201.
Revisit when: OD-07 is closed, or after launch from how providers use live status and closures.

## DEC-053 ST-051 slice 5: what staff do with a flagged branch, telling the owner, where history lives   (2026-12-18)
Status: APPROVED (by owner)
Question: (1) Beyond "mark as checked", what can staff do about a branch flagged for a 4th phone change in 30 days?
(2) Is the owner told when staff accept or reject a new shop location? (3) Where do staff see a branch's full
history, archived and suspended branches included? (4) Which story owns the in-app notification inbox?
Decision:
1. **Mark as checked only** in slice 5. Suspending a branch or locking an account (API-90.14, API-90.15) is ST-081's;
   putting back a correct phone is ST-071's moderation correction (RPT-02.2, API-90.7). D038's support exception
   doesn't apply (ownership transfer only, R4). The phone page tells staff to escalate a suspected takeover.
2. **Yes, delivered later:** slice 5 writes `BranchLocationReviewDecided` to the outbox on every location decision
   (ids, decision, reason codes; no point, address, phone or note). ST-070 delivers the in-app message (EN + KN). No
   message for a phone flag cleared.
3. **ST-081's Business 360** (SCR-AD-13) lists every branch of a business, archived ones included, with its status,
   suspension, archive, location and phone change history and slice 5's decisions. Slice 5 lists flagged branches only.
4. **ST-070** owns the in-app notification inbox, as ST-052 and DEC-047 said; its backlog row now says so.
5. **Security S-15: every OWNER is told of each phone change and each flagged location** (owner, 2026-12-18), so a
   real owner notices a takeover. Slice 5 writes `BranchPhonesChanged` (every phone change of a branch) and
   `BranchLocationFlagged` (a location newly flagged) to the outbox: ids, counts and the reason code only, no phone,
   point or address. ST-070 delivers them in-app (EN + KN) to the business's OWNERs. The remedies stay as item 1.
Rationale / citations: owner, 2026-12-18, on the product owner's recommendations (design §30). 01 §4.5, §4.9, §10,
§12 (OPS-01); 02 §4.4 SCR-AD-13; API-90.7, API-90.14, API-90.15; DEC-047 Q8; DEC-050.
Affects: ST-051 slice 5 (design §26–§31), ST-070 (the inbox and this message), ST-071, ST-081 (Business 360, the
takeover remedies), ST-086 (the new event in 03).
Revisit when: ST-070 is designed (recipients, wording), or a takeover path is asked for after launch.

## DEC-052 ST-060: offers design, every recommendation in §21 accepted   (2026-12-18)
Status: APPROVED (by owner)
Question: the 20 questions of the ST-060 design (`Docs/design/ST-060-offers.md` §21), after two architect reviews
and the security review (`Docs/security/reviews/ST-060.md`).
Decision: the owner accepted every recommendation in §21 as written, including:
1. Public answers show FRESH, AGING and STALE (UNKNOWN as STALE, expired offers never listed); providers see all five.
2. A fact turns stale at twice its window; stock keeps the seeded 72-hour window.
3. HOURLY prices are always per hour, enforced by the API (a change to 08 G-1; the table CHECK still allows a unit).
4. Restricted categories refuse offers until ST-064; when a category later becomes directory-only, restricted or
   hidden, its published offers are paused (`TaxonomyChanged`).
5. Removed offers are purged after 180 days with their histories, through a guarded trigger; offers ever suspended
   are kept; confirmation history is kept 365 days.
6. No audit rows for a business's own offer edits; offers record who created, changed and removed them.
7. Staff roles are revoked when the last owner leaves or verification is revoked, built with revocation; until then
   staff write offers only to a verified, managed business.
8. R0 scope: slices 1-4 before 2027-01-01; slices 5-6 (copy to branches, exact-model search) after.
Consequences: Q6 (offers in any visible category) is checked with search-relevance before slice 1 closes; the
requirements text changes (G-1 unit, money as numbers, new error codes) go to ST-086.
Q6 checked (2026-12-18, ST-060 slice 1): search-relevance AGREES WITH CONDITIONS. Nothing changes in slice 1; slice 3
keeps BRANCH documents' categories the business's own and adds corpus queries for an out-of-category service offer
ranking above real providers ("plumber"), many offers of one branch in one category, and "toothbrush" (design §23.7).
Contact text accepted (owner, 2026-12-18, the slice 1 rule of design §23.7): in the public-text phone check, digits
separated by any punctuation join into one number, so "1,500, 2,000, 3,500" and "10:00-13:00, 16:00-20:00" are
refused in public text while "1,500 to 2,000" passes; no allowlist of separators, which reopened the bypass. ST-053's
editor shows a hint with the refusal ("write numbers with words between them"), and before launch the rule is checked
against real provider text (a one-off query over stored public texts, developer notes ST-060).

## DEC-051 ST-051 slice 4: publishing needs a verified business; reason codes; the phone flag doesn't block   (2026-12-17)
Status: APPROVED (by owner)
Question: (1) API-40.13 refuses to publish for an unverified business, while SM-04 parks the branch as
PENDING_VERIFICATION and publishes it once verified: which? (2) Is API-40.14's `reason` free text or a code? (3) Does a
branch flagged `PHONE_CHANGE_LIMIT` stay unpublishable until staff clear it?
Decision:
1. **Refuse with 422** (`business_not_verified` in the publish check); `PENDING_VERIFICATION` stays unused. The
   owner added: for the first days the platform loads listings from its own data and publishes them unverified,
   and their owners verify later. That is ST-083 (pilot-locality seed data, unclaimed listings with attribution);
   those listings are published by the import, not through API-40.13, and are claimed through the claim flow.
2. **Fixed reason codes:** unpublish `TEMPORARILY_CLOSED`, `UPDATING_DETAILS`, `OTHER`; archive
   `CLOSED_PERMANENTLY`, `MOVED`, `DUPLICATE`, `OTHER`. Audited; no free text.
3. **The phone flag doesn't block publishing;** a location under review still does (design §5).
4. *(Replaced by DEC-076 item 4.)* **An owner may archive a branch staff SUSPENDED** (owner, 2026-12-17, after the architect's follow-up on PR #134):
   SM-04's "any → ARCHIVED" stands as built. The archived rows stay as history for staff (PROV-04.3).
Rationale / citations: owner, 2026-12-17, on the recommendations. API-40.13, API-40.14, SM-04, 01 §4.5, ST-083.
Affects: ST-051 slice 4 (design §16), ST-083 (publishes unclaimed listings unverified), ST-053 and ST-054 (the
reason choices on the provider screens, EN + KN), ST-086 (SM-04 and API-40.14 in 03).
Revisit when: ST-083's import is designed.

## DEC-050 ST-051: the 01 §4.5 phone-change rule built with branch contacts   (2026-12-16)
Status: APPROVED (by owner)
Question: 01 §4.5 says a VERIFIED branch's phone change takes effect at once, is audited, and more than 3 changes in
30 days flag the branch for moderator review. ST-051's design (§7) set contacts without it. Build it with ST-051
slice 3, or later with ST-053's branch-phone OTP?
Decision: **Now, in ST-051 slice 3** (design §15.3): an append-only phone-change history, an audit row per change
(counts only, no numbers), and `contact_review_reason = PHONE_CHANGE_LIMIT` on the 4th change in 30 days; slice 5's
staff list shows it beside the location reasons. The branch-phone OTP stays with ST-053.
Rationale / citations: owner decision. 01 §4.5 (PROV-05), API-40.9, OPS-01.1, ARC-05.
Affects: ST-051 slices 3 and 5 (migration 0052, the staff list), ST-053 (the OTP only), ST-086 (the new table,
column and reason in 03 §2).
Revisit when: moderators have measured how often the flag fires on real branches.
Numbering: written as DEC-048 on the slice 3 branch (commits 185310c, 05acda8), then DEC-049; renumbered DEC-050
on merging main, where DEC-048 is ST-080's holder rule and DEC-049 is ST-082's observability decision.

## DEC-049 ST-082: observability on the built-in logging, Grafana Cloud with staging, no collector   (2026-12-17)
Status: APPROVED (by owner)
Question: the six questions of the ST-082 design (`Docs/design/ST-082-observability.md` §9, after the architect and
security reviews).
Decision:
1. Logging stays on `Microsoft.Extensions.Logging` with the OpenTelemetry exporter, not Serilog (ARC-09.1 amended).
2. Slices 1–3 are built against the local `otel-lgtm` container; Grafana Cloud is connected in slice 4 with ST-084.
   Before then the owner settles the region (India, or processing abroad accepted and named in the Privacy Notice),
   accepts Grafana's data processing agreement and chooses how logs are kept 30 days hot and 90 days archived.
3. P1 alerts page the owner's phone until there is an on-call rota; P2 goes to a team channel. The grievance SLA
   alert stays P2. The phone and channel are given in slice 4.
4. The uptime probe is Grafana Synthetic Monitoring.
5. No collector: production keeps a flat 20 % of traces; errors are still logged and counted.
6. Logs identify a user by a keyed hash of the user id (05 §5.1 wins over ARC-09.1's UUID).
Consequences: no full trace for most failing requests until a collector is added; slice 4 is blocked on the owner's
vendor choices.

## DEC-048 ST-080: only the ticket's holder reveals contacts; moderation case links unchecked for now   (2026-12-17)
Status: APPROVED (by owner)
Question: two points left open by ST-080 slice 3b: (1) who may unmask a complainant's email and phone, and (2)
whether a grievance decision's linked moderation case id must exist.
Decision:
1. **Holder only.** Only the staff member who holds the ticket may reveal its contacts; anyone else gets
   `409 grievance_not_held` ("take the grievance first"). The reason, the audit, the conflict-of-interest rule and
   the hourly limit stay. The console offers the reveal only on a ticket the viewer holds.
2. **Unchecked for now.** `linkedModerationCaseId` stays free text; the check that it names a real case comes with
   the moderation queue's story, which must add it.
Rationale / citations: owner, 2026-12-17, on the recommendation: (1) fewer people see personal data (DPDP data
minimisation, security S-7/S-8) for one extra click; (2) the moderation queue doesn't exist yet, so a check would
refuse every id. LEG-01, OPS-01.7, API-90.21.

## DEC-047 ST-080: legal pages in English, grievance limits, a Support module, outbox notifications   (2026-12-16)
Status: APPROVED (by owner)
Question: ST-080's design (`Docs/design/ST-080-legal-and-grievances.md` §8) asked nine questions: how `/kn/legal/…`
works while Kannada is deferred, the Grievance Officer details, the grievance rate limits and status lookup, where
grievances live, assignment, an acknowledge action API-90.21 doesn't list, complainant notification, and Android.
Decision:
1. **Q1:** the legal pages are English only for now; **`/kn/legal/…` redirects to `/en/legal/…`** (Kannada deferred,
   owner 2026-12-13).
2. **Q2:** the Grievance Officer's name, email and address stay config placeholders until legal names them; every
   legal page is marked "Draft: legal review pending".
3. **Q3:** guests may raise 3 grievances a day per device **and** per IP; signed-in users 10 a day.
4. **Q4:** a ticket's status needs its number and the contact given (email or phone); otherwise 404, and 5 wrong
   contacts per ticket per hour.
5. **Q5:** grievances live in a new **Support** module and `support` schema; the admin console reads them through
   API-90.21.
6. **Q6:** assignment follows the verification queue's rules (moderator or platform admin, `reassign`).
7. **Q7:** an explicit **acknowledge** action, `POST /v1/admin/grievances/{id}/acknowledge`, records the 24 h
   acknowledgement (an addition to API-90.21).
8. **Q8:** every status change writes an outbox event; delivery to the complainant comes with ST-070. The ticket
   status page covers the gap.
9. **Q9:** Android's Settings → Legal opens the web grievance form and ticket page in the browser for R0.
Rationale / citations: owner answers, 2026-12-16. LEG-01..05, API-70.12, API-90.21, OPS-01.7, 03 §4.3.
DEC-046 is used by the ST-051 branch, which is not merged yet; this record takes the next number.
Affects: ST-080 (design §2–§5), 03 §4 API-90.21 (acknowledge added), ST-070 (grievance notifications).
Revisit when: legal reviews the texts and timelines (launch C1–C6), or Kannada work resumes.
## DEC-046 ST-051: Photon from deployment, GeoJSON polygons, flagged-location list, web refresh   (2026-12-16)
Status: APPROVED (by owner)
Question: ST-051 (branch creation, design `Docs/design/ST-051-branch-creation.md` §10). (1) Address geocoding: A. the
Photon adapter now with the fake locally and in CI, Photon itself running from ST-084's deployment; B. also Photon in
the local stack now; C. no address geocoding in R0. (2) POLYGON service areas (API-40.8): A. refused in R0, since
drawing one needs a map (ADR-13); B. accepted as GeoJSON with no drawing screen. (3) Locations flagged for review (a
GPS point over 300 m from the geocoded address, a 4th change in 30 days): A. the moderator list with the reports
queue (ST-071); B. a list in the admin console in ST-051. (4) Web profile refresh on `BranchUpdated` (DEC-041):
A. the revalidate hook in ST-051; B. the 300 s cache alone until ST-053.
Decision: (1) **A.** (2) **B:** a POLYGON area is accepted as GeoJSON (≤ 500 vertices, API-40.8), checked, clipped to
Bengaluru and generalised like the others; no screen draws one. (3) **B:** ST-051 adds the staff list and its
clear/reject actions. (4) **A.**
Rationale / citations: owner decision. 01 §4.4, ADR-06, ADR-13.1, ADR-13.3, API-40.6a, API-40.8, DB-02.2, DB-02.3,
LOC-05.1, DEC-041.
Affects: ST-051 (a fifth slice for the flagged-location list), ST-084 (run Photon with the India extract), ST-053
(no polygon drawing).
Revisit when: Photon's results in Bengaluru are measured after deployment; or providers ask to draw an area.

## DEC-045 ST-052: requirement IDs, appeals through the decision endpoint, Escalate and Link built next   (2026-12-16)
Status: APPROVED (by owner)
Question: ST-052's backlog row named OPS-01 as a whole, which also covers the taxonomy console and other admin work.
03 §4 lists a separate appeal endpoint (API-90.5, `POST /v1/admin/claim-appeals/{id}/decision`), but ST-052 decides
appeals through API-90.4. AD-03's Escalate and Link to existing listing were not built.
Decision:
1. ST-052 names exactly what it delivers: API-90.1–90.4, OPS-01.2, OPS-01.3, PROV-03.2, AD-01, AD-02 and AD-03.
2. **An appeal is decided through API-90.4** (`UPHOLD|DENY` on an APPEAL case, PLATFORM_ADMIN only, not by the
   staff member who decided the rejection). API-90.5 is not built; one decision endpoint carries every case's
   If-Match, Idempotency-Key and audit.
3. AD-03's **Escalate** and **Link to existing listing** are built in ST-052, on their own branch; the story stays
   IN_TEST until they pass.
   They are API-90.4a `POST /v1/admin/verification/{caseId}/escalate` and API-90.4b `POST …/{caseId}/link`
   (design §27–§29, error codes in §29).
Rationale / citations: owner decisions, 2026-12-16. API-90.4, API-90.5, PROV-03.2, AD-03; design
`Docs/design/ST-052-verification-queue.md` §6.
Affects: ST-052 (backlog row, coverage map), 03 §4 API-90.5 (superseded by API-90.4 for appeals).
Revisit when: appeals need a workflow that a case decision can't carry.

## DEC-044 ST-043: Share on Android uses `share_plus`; offline profiles are a later story   (2026-12-15)
Status: APPROVED (by owner)
Question: SCR-MC-07's Share needs Android's share sheet, and the app has no package for it: (1) add `share_plus`
(Flutter Community, works on iOS for R1), (2) a platform channel in MainActivity, or (3) no Share in ST-043. And
should ST-043 also keep the last 20 profiles for offline use (OD-13 build default, SCR-MC-07 offline state)?
Decision: (1) **Add `share_plus`** to the mobile app. **Offline profiles go in a later story**, proposed in the
backlog for the owner's approval; ST-043 shows the unavailable state offline.
Rationale / citations: owner decisions, 2026-12-15. SCR-MC-07, OD-13, ADR-03 (a small, well-maintained library
before own platform code).
Affects: ST-043 (`mobile/pubspec.yaml`, the profile's Share), the proposed offline-profiles story.
Revisit when: the offline-profiles story is approved or iOS (R1) starts.

## DEC-043 ST-042: a category's city page lists its counted areas   (2026-12-14)
Status: APPROVED (by the owner, 2026-12-14)
Question: run against the local API, "Plumbing in Bengaluru" showed 2 places and was `noindex`, while one of its
area pages showed 4: the city page searches from the city centre, and a service-area provider matches only where it
serves (LOC-05). Accept it, list the category's counted areas on the city page, or add a city-wide search mode?
Decision: the city page also lists "{Category} by area": the category's counted category × locality pages, most
places first, each a link. The city page is indexed when it shows at least 3 places or lists at least one area.
Search and ranking don't change. The API adds `GET /v1/sitemap/category-localities/{categorySlug}?lang=`, one
category's counted areas with their names; pair pages read their count from it.
Rationale / citations: SCR-WC-03/04, 02 §4.2, UX-WEB-01, LOC-05; design ST-042 §15. Cheaper than a city-wide search
mode (no change to search, owner rule "search speed first"), and the sitemap's city pages stop pointing at
`noindex` pages.
Affects: ST-042 (API sitemap endpoints, web category pages).
Revisit when: search gains a city-wide mode for service categories, or the area list needs paging.

## DEC-042 ST-042: when a permanently closed branch's page stops being indexed   (2026-12-13)
Status: PROVISIONAL
Question: UX-WEB-03 says a permanently closed branch's page is `noindex` "after 90 days" (build default,
provisional), but the API has no closure date.
Decision: use the profile's `lastUpdatedAt` as a stand-in: the page is `noindex` once the branch is
`PERMANENTLY_CLOSED` and `lastUpdatedAt` is more than 90 days old. The 90 days is a web setting.
Rationale / citations: UX-WEB-03, API-21.1 (`lastUpdatedAt`). A later edit to a closed branch restarts the 90 days,
which keeps it indexed longer, never shorter.
Affects: ST-042 (profile metadata).
Revisit when: the provider tables record when a branch closed (ST-053), or the owner sets another rule.

## DEC-041 ST-042: one PR, the URLs as built, profile pages up to 5 minutes old   (2026-12-13)
Status: APPROVED (by owner)
Question: ST-042 (web profile pages, SEO category and locality pages, JSON-LD, sitemap; Call and Directions with
sign-in on tap and click events, DEC-033). (1) Slicing: A. profile first, SEO pages second (recommended); B. all
in one PR; C. buttons on results first. (2) URLs: ARC-07.1 and the site as built use `/en` and `/kn`, profiles at
`/b/{slug}-{branchId}` and categories under `/c/`; 02 §4.2 has English without a prefix, a branch short id and
`/bengaluru/{category}` pages. A. keep as built (recommended); B. follow 02 §4.2. (3) Freshness: A. profile pages
cached up to 300 s (ARC-07.1), the on-demand refresh on `BranchUpdated` once something publishes it, live status
and open now worked out in the browser (recommended); B. build the refresh hook now.
Decision: (1) **B**, one PR. (2) **A**: 02 §4.2's prefix-free English, short ids and `/bengaluru/...` paths are
superseded by ARC-07.1 for R0; the profile URL is `/{locale}/b/{business-slug}-{branch uuid}`; a changed slug
answers 301 to the current one (UX-WEB-02). (3) **A.**
Rationale / citations: owner decision. ARC-07.1, 02 §4.2 (UX-WEB-01..04), SCR-WC-03..05, ADR-12, DEC-033,
security review ST-041 S-4.
Affects: ST-042 (routes, caching, metadata), ST-051 and ST-053 (publish `BranchUpdated` and add the refresh hook).
Revisit when: SEO measurements after launch favour the 02 §4.2 paths; or providers complain a change takes 5 minutes.
## DEC-040 Staff second factor: limits, reset, enrolment code, WebAuthn later   (2026-12-14)
Status: APPROVED (by owner)
Question: ST-091 design §8 and security review ST-091 S-1: how long staff access lasts, how a lost authenticator is
recovered, whether enrolment needs an out-of-band code, and whether WebAuthn comes now.
Decision:
- **Limits:** staff access ends after **30 minutes idle** (UX-AD-01) and **12 hours** after the authenticator code
  (01 §1.3). Only staff access ends; the customer session goes on.
- **Lost authenticator:** **no recovery codes.** A second Platform Admin resets the factor and hands over a new
  enrolment code.
- **Enrolment code:** enrolling an authenticator needs a **one-time code**, valid for 24 hours. It is made by the
  role grant, a reset or the first-admin bootstrap, and handed over in person or on a separate channel, never by SMS
  to the same phone.
- **WebAuthn:** later, with the admin web console.
Rationale / citations: owner decision on the recommendations. 01 §1.3–1.4, 02 UX-AD-01, 05 §3, security review
ST-091 S-1.
Affects: ST-091, ST-052, API-90.15.
Revisit when: the admin web console exists (WebAuthn), or staff report the idle timeout as a burden.

## DEC-039 Audit months may be dropped by the DB owner until ST-084's roles exist   (2026-12-14)
Status: APPROVED (by owner)
Question: Security review ST-090 S-4: the append-only triggers stop updates, deletes and truncates of audit rows, but
until ST-084 creates the ADR-08 roles anyone with the database owner credential can drop or detach a month without a
trace. Accept that until ST-084?
Decision: **Accepted** until ST-084. It is launch-readiness item D6, a launch blocker; the owner credential stays out
of developer environments except the ops step.
Rationale / citations: owner decision. 05 §3 (insider misuse), OPS-01.1, ADR-08.
Affects: ST-090, ST-084, `Docs/launch-readiness.md` D6.
Revisit when: ST-084 is built.

## DEC-038 Sign-ins audited: staff and security events only   (2026-12-14)
Status: APPROVED (by owner)
Question: 03 §3.11 lists `AUTH_LOGIN`. Write it for every sign-in, or only for staff (ST-091) and security events?
Decision: **Staff sign-ins and security events only** (refresh-token reuse that revokes a family, step-up, session
revocation). A customer's ordinary sign-in is not audited; its session row records it for the session's life.
Rationale / citations: owner decision. DPDP minimisation; design ST-090 §6 Q2; security review ST-090.
Affects: ST-090 slice 2, ST-091.
Revisit when: an incident needs customer sign-in history beyond the session rows.

## DEC-037 Build the audit log and staff TOTP before the verification queue (ST-052)   (2026-12-14)
Status: APPROVED (by owner)
Question: ST-052 lets moderators decide claims and view evidence. Every such action must write `admin.audit_events`
in the same transaction (ARC-05.1, OPS-01.1/01.2), which no story has built yet (ST-082), and 01 §1.3 asks staff to
sign in with OTP plus a TOTP authenticator, while staff today sign in with OTP only. Build these first, inside
ST-052, or after it?
Decision: **Both first.** The audit log (pulled forward from ST-082 as ST-090), then staff TOTP (ST-091), then
ST-052, so the queue is safe for real moderators when it lands.
Rationale / citations: owner decision. ARC-05.1, OPS-01.1, OPS-01.2, 01 §1.3, 05 §3 (insider misuse).
Affects: ST-052 (starts after ST-090 and ST-091), ST-082 (keeps observability and alerts), backlog order.
Revisit when: ST-091 is merged.

## DEC-036 ST-050: a claim evidence file no claim holds is deleted after 30 days   (2026-12-13)
Status: APPROVED (by owner)
Question: Security review ST-050 S-11: an evidence file uploaded but never attached to a claim was never deleted,
even after its owner's account was deleted. At what age should such a file be deleted? Recommended: 30 days.
Decision: **30 days** (`Media:UnheldEvidenceDays`), and at once when the owner's account is closed.
Rationale / citations: owner decision. DPDP minimisation, OD-11, security review ST-050 S-11.
Affects: ST-050 (Media's daily sweep and its AccountClosed consumer), LEG-04 (the privacy notice states it).
Revisit when: the privacy notice is drafted (LEG-04).

## DEC-035 ST-050: evidence of a claim withdrawn or expired without a decision is kept 1 year   (2026-12-13)
Status: APPROVED (by owner)
Question: OD-11 keeps claim evidence 1 year after a rejection and 3 years after an approval, but names no time for a
claim withdrawn or expired with no decision. ST-050 slice 3b (PR #88) used 1 year (`Provider:Claims:
ClosedRetentionDays`, PROVISIONAL) pending the owner. Is 1 year right?
Decision: **Yes, 1 year**, as for a rejection.
Rationale / citations: owner decision. OD-11, PROV-02.3 ("1 year after decision"), security review ST-050 S-7.
Affects: ST-050 (`ClosedRetentionDays` = 365), LEG-04 (the privacy notice states it).
Revisit when: the privacy notice is drafted (LEG-04), or a lawyer reads OD-11 otherwise.

## DEC-034 ST-041: a closed business keeps its contacts; phones shown are counted, not capped, at launch   (2026-12-13)
Status: APPROVED (by owner)
Question: Two questions of `Docs/design/ST-041-contact-gating.md` §9. (1) A `PERMANENTLY_CLOSED` business stays
public (UX-WEB-03). Do signed-in users see its phones and Directions? A. hide both for a permanently closed one
(recommended by the architect); B. always show. (2) Security review ST-041 S-3: a signed-in account sees up to 20
phones a search page. A. for R0, the per-IP limit, Cloudflare's bot rules and OTP's limits, with a count of phones
shown per user in the logs (no numbers) and a cap once the counts show abuse (recommended); B. a per-user daily cap
now.
Decision: (1) **B.** Phones and Directions follow the caller and the location type only, whatever the operational
status. (2) **A.**
Rationale / citations: owner decision. ADR-12, API-21.0, 05 T-06, UX-WEB-03.
Affects: ST-041 (no status rule on contacts; a log line per signed-in answer with phones), ST-034 hardening (a cap
if the counts show abuse).
Revisit when: the counts show one account seeing far more phones than a person would.

## DEC-033 ST-041 builds the API side of contact gating; the buttons come with the profile pages   (2026-12-13)
Status: APPROVED (by owner)
Question: ST-041 (ADR-12, API-21.0, API-21.6). Search cards on the web and Android have no Call or Directions
buttons yet. Options: A. ST-041 builds the API side only (phones, `contactAccess` and `directionsAvailable` for
signed-in callers on profiles and search cards; `POST /v1/events/contact-click` and `analytics.analytics_events`),
and the buttons, the guest's sign-in on tap and the click events come with the profile pages (recommended);
B. ST-041 also adds Call and Directions to the result cards on the web and Android.
Decision: **A.** The web's buttons come with ST-042 and Android's with ST-043, on profiles and result cards.
Rationale / citations: owner decision. ADR-12, API-21.0, API-21.6, ID-01.1, ENG-04.
Affects: ST-041, ST-042, ST-043; the Android open items "before ST-041's first signed-in endpoint" (consent gap,
clock skew) move with the buttons to ST-043.
Revisit when: ST-042 or ST-043 starts.

## DEC-032 ST-050: contact text refused in business text, real storage and virus scan, evidence kept with the claim   (2026-12-13)
Status: APPROVED (by owner)
Question: The three questions of `Docs/design/ST-050-business-claims.md` §9 and `Docs/security/reviews/ST-050.md` (S-4, S-7) that needed the owner.
Decision:
1. **A business name, Kannada name, legal name or description that holds phone- or email-shaped text is refused on save** (`422 contact_details_not_allowed`), in any digit script or spacing; the website refuses `tel:`, `mailto:` and WhatsApp links. Guests otherwise see contacts only after signing in (ADR-12).
2. **Evidence goes to real S3-compatible storage** (AWSSDK.S3: SeaweedFS locally, DigitalOcean Spaces later, ADR-04/15) **and is scanned by ClamAV** (a container in compose profile `scan` and in CI for the EICAR test). The fakes stay the local default and are refused in Production (ARC-06.3). Cost: about $6–12 a month for the scanner in production.
3. **When a claimant deletes their account, open claims are withdrawn, and decided claims keep their evidence for the claim retention** (OD-11: 1 year after rejection, 3 years after approval), not the 30 days of the account. The privacy notice says so (LEG-04).
Rationale / citations: ST-040 security S-3, ST-050 security S-4/S-7, PROV-02.3, 05 §2 (malicious uploads), NFR-08, OD-11.
Affects: ST-050, ST-015 (deletion consumer), ST-052, LEG-04, infra (compose, CI).
Revisit when: the privacy notice is drafted (LEG-04), or the scanner's cost or load is measured in staging.

## DEC-031 Kannada support is put aside; it is to be removed once the app has a few users   (2026-12-13)
Status: APPROVED (by owner)
Question: BUG-010 (Kannada word forms) and BUG-008 (Kannada typed in Latin letters) were next in line. Should Kannada search quality be worked on now?
Decision: No. Kannada work is ignored for now. The owner plans to remove Kannada support once the app has spread one level and a few people use it. BUG-010 and BUG-008 are DEFERRED; PR #80 (BUG-010's fix) was closed unmerged and its branch `fix/bug-010-kannada-word-forms` kept. Existing Kannada code stays until the removal is decided and planned.
Rationale / citations: owner decision. This departs from the bilingual requirements (NFR-05 bilingual corpus, SRCH-02, ux-localization EN + KN copy), which need updating when the removal is planned.
Affects: BUG-010, BUG-008, any new Kannada relevance or copy work.
Revisit when: the removal is planned (a story for it, and ReqSec updated), or the owner brings Kannada back.

## DEC-030 ST-040 builds the provider read tables and the public profile; search gets the branch details next   (2026-12-12)
Status: APPROVED (by owner)
Question: ST-040 (the public business and branch profile, API-21.1 and API-21.4) is next in the backlog, but the
tables it reads (businesses, branches, service areas, contacts, hours, special hours, live status) were to come
with ST-050, ST-051 and ST-053, which follow it. What does ST-040 build?
Options: A. the read tables from 03 §3.2 and the profile API, tested with seeded rows; then a slice that gives
search cards their branch details and turns on `openNow` and `liveStatus` (recommended); B. move ST-050, ST-051 and
ST-060 before ST-040; C. as A, with no change to search.
Decision: **A.**
1. ST-040 creates the `provider` tables the public profile reads, exactly as 03 §3.2 defines them, and builds
   `GET /v1/branches/{branchId}` and `GET /v1/businesses/{businessId}`: hours, holidays and special hours, open now
   and the next change (01 §4.6, Asia/Kolkata), live status with its expiry (01 §4.7, INV-06), and the public
   location rules (LOC-05). Nothing writes the tables yet but seeds and tests; ST-050, ST-051 and ST-053 add the
   writes, the events and the search documents they feed (DEC-018).
2. A second slice hydrates search cards with their branch details (07 SR-2 step 4, DEC-019) and turns on the
   `openNow` and `liveStatus` filters, with a perf run before and after (search speed first, owner 2026-12-10).
3. Offers (`catalog.offers`, API-21.2, API-21.3, `offersPreview` and the offer freshness labels of 01 §5.4) come
   with ST-060; the profile shows an empty `offersPreview` until then. Reviews (API-21.5) come with ST-070, and
   phones with ST-041 (API-21.0): until then the profile returns no phone to anyone.
Rationale / citations: owner decision, 2026-12-12. DEC-018, DEC-019, 03 §3.2, API-21.1, API-21.4, 01 §4.6-4.7.
Affects: ST-040's scope and slices; backlog notes on ST-041, ST-051, ST-053 and ST-060.
Revisit when: ST-051 builds the branch writes (it takes these tables as they are).

## DEC-029 The logo is the steps, in saffron and forest green   (2026-12-12)
Status: APPROVED (by owner)
Question: DEC-028 made logo concept 1 (the teal pin with a shopping bag) the logo. The owner then compared the
"steps" logo in three colourings (saffron with maroon, with forest green, with coffee) and gave the SVG of the
second. Which logo and colours does the brand use?
Decision: the steps logo in saffron and forest green (`Docs/marketing/brand/logo-steps.svg`): a dotted path of
steps to a ring with a filled centre. App icon: white steps and a forest-green ring on saffron `#F97316`. Wordmark:
"its" in `#EA580C`, "NearBy" in forest green `#166534`; tagline grey `#57534E`. It replaces concept 1 and
DEC-028's colours (teal, royal blue); DEC-028's spelling of the name and the tagline stand.
- Given the app on a phone, then its launcher icon is the steps icon (Android adaptive and legacy, iOS).
- Given any new logo use (web header, favicon, store listing, print), then it is made from the masters in
  `Docs/marketing/brand/`.
Rationale / citations: owner decision, 2026-12-12 ("Saffron, white and green echo the tricolour: proudly Indian,
local and positive"). Brand rules in `Docs/marketing/brand/README.md`.
Affects: the Android and iOS app icons, the brand README, ST-087 (store listing icon), the web's future favicon and
header. Still open: clear space and the dark-background version; the trademark search (now for this mark).
Revisit when: the trademark search reports.

## DEC-028 The brand is spelled as the logo: "itsNearBy", "Your Neighborhood, Connected."   (2026-12-12)
Status: APPROVED (by owner); its logo and colours SUPERSEDED by DEC-029, the spelling stands
Question: logo concept 1 (`Docs/marketing/brand/`) writes the name "itsNearBy" with a capital B and the tagline in US
spelling, "Your Neighborhood, Connected."; the requirements, the repository and the app write "itsNearby", and most
docs write "neighbourhood". Which spelling does the brand use?
Options: A. the logo's spelling (the owner's choice); B. the requirements' spelling, and the logo redrawn.
Decision: A. The brand name is **itsNearBy**: "its" in teal, "NearBy" in royal blue, never "Its Nearby" or
"ITSNEARBY". The tagline is **"Your Neighborhood, Connected."** as the logo writes it. Logo concept 1 is the logo;
its brand rules are in `Docs/marketing/brand/README.md`.
- Given any customer-facing name (app name, store listing, page titles, emails, print), then it reads "itsNearBy".
- Given the tagline in English, then it reads "Your Neighborhood, Connected." Other copy keeps Indian English
  ("neighbourhood") unless it quotes the tagline.
Rationale / citations: owner decision, 2026-12-12. Marketing strategy §12 decision 5 (the name final, 2026-12-11).
Affects: the app's display name (Android `android:label`, iOS `CFBundleDisplayName`), the web's titles and metadata,
the EN/KN strings that name the product, ST-087 (store listing), `README.md §13`, `ReqSec/00 §7`. Code identifiers,
the repository, package names and URLs keep "itsnearby": only what a person reads changes. The Kannada name and a
Kannada tagline are still to write (ux-localization, NFR-11.4).

## DEC-027 Suggestions where a search starts: the home's shortcuts on the empty search page, then "Most searched near you"   (2026-12-11)
Status: APPROVED (by owner); the values of item 7 PROVISIONAL
Question: the owner asked for more than an empty start: "Show some suggestions on service or product which attracts
user to dive in. Show most searched things in their area." Today the home page shows 8 shortcuts the admin chose
(08 G-4, DEC-011) and the visitor's own recent searches (ENG-02); the search page with nothing typed shows one line,
"Type what you are looking for." ReqSec has no popular searches for customers: 03 §3.9's `analytics.demand_daily` and
ANA-01 are aggregates for providers (ST-205, R2). (1) When is it built? (2) What may it show?
Options: (1) A. all of it before launch; B. the empty search page now, the counting before launch, the section right
after launch (recommended: on launch day there are no searches to show, and counting from that day means there are
some when the section is built); C. all of it after launch. (2) A. only names from our own catalog (recommended);
B. the words people typed (they can hold names and phone numbers, and a shop could search its own name to be listed).
Decision: (1) B and (2) A. Steps 1 and 2a move into R0, which is the owner's to do (ADR-01).
1. **Step 1, R0, with ST-035's follow-up.** The search page with nothing typed and no category shows what the home
   page shows: the admin's category shortcuts and the visitor's recent searches, with Clear.
   - Given `/en/search` with nothing typed, then the shortcuts and, if there are any, "Your recent searches" show
     under the search box. Choosing a recent search runs it; a shortcut opens its categories, as on the home page.
   - Given the shortcuts can't be loaded, then the page says so as the home page does, and the search box, the
     location chip and the recent searches still work.
   - Given `/kn/search`, then the headings and the category names are in Kannada (UX-I18N-03).
   - The page stays `noindex,follow` (DEC-026 item 6), and the shortcuts are links a crawler can follow.
2. **Step 2a, R0, new story ST-037.** Searches are counted by area and catalog name from launch day.
   - Given a typed first page that the API answered and understood as a catalog name, then one is added to that
     name's count for the Indian day and the search's locality, picked as the zero-result count picks it (DEC-020).
   - Nothing else is kept: no user, session, device, address, coordinates or typed text (ANA-01.1). A search
     understood as no catalog name adds nothing.
   - A later page, a list restored on Back, a category opened without typing, and a refused or failed search add
     nothing.
   - Given the count can't be written in time, then the search is answered as if it had been (best effort, as
     DEC-025 item 2: search comes first).
   - Rows older than the retention period are deleted (ARC-04.8).
3. **Step 2b, R1, future backlog.** The section "Most searched near you" on the home page, on the empty search page
   and under the empty search box, on the web and Android. Its draft story is in `Docs/delivery/future-backlog.md`.
4. **What may appear, on every surface:** only names from our own catalog (categories, brands, items), in the page's
   language. Never typed words, a provider's name or a locality.
5. **A minimum count.** A name shows for an area only once it has been searched there the minimum number of times
   in the period (AC-ANA-01). An area with too few names shows the city's list, and a city with too few shows the
   admin's shortcuts, so nothing looks empty on launch day.
6. **Never for sale.** The list comes from the counts alone: no plan, payment or entitlement decides it, and nobody
   is placed in it (D010, D023). An admin may hide a name.
7. PROVISIONAL, configurable, to be set in the design: the minimum count (10, ANA-01.2's k), the period (14 days),
   the list's length (8), the retention (90 days, as the zero-result count), and whether one address counts once a
   day for a name.
Rationale / citations: the owner, 2026-12-11. ANA-01.1, ANA-01.2, AC-ANA-01, 03 §3.9, ENG-02, SRCH-01.2, 08 G-4,
DEC-011, DEC-020 parts 3 and 4, DEC-025 item 2, DEC-026 items 6 and 11, LOC-01.4, LOC-01.7, D010, D023, ADR-01.
Affects: ST-035 (step 1), ST-037 (new, R0), the future backlog (step 2b, R1), SCR-MC-03, SCR-MC-04, SCR-WC-01,
SCR-WC-02. A design note and a security-privacy review come before ST-037 is built: the counted area can come from
an IP's approximate area. The architect names the table and the API (03 has none; `analytics.demand_daily` is the
nearest), listed for ST-086.
Revisit when: the first month of counts is in (are the minimum count and the period right?), or the owner wants
typed words shown.

## DEC-026 Web results: the browser calls the search, the tab keeps the cursor, the approximate area goes as a point   (2026-12-10)
Status: items 1-4 APPROVED (architect, design review of ST-035); items 5-12 APPROVED (by owner, 2026-12-11)
Question: how does the web results page (SCR-WC-02) call the search and keep its state? 02 §4.2 and ARC-07.1 say
`/search` is server-rendered, and 01 §3.7 puts the cursor and the scroll position in the URL. But the access token
lives only in the browser (DEC-009), the API limits guests by address, a cursor dies after 30 minutes, and a search
with no chosen origin has to start from the IP's approximate area without keeping it (LOC-01.7, DEC-016).
Options: (1) who searches: A. the browser, inside a server-rendered frame (recommended); B. the Next.js server for the
first page (needs a trusted forwarded address, can't search as the signed-in user, so no history entry and 200
results at most); C. a server proxy holding the user's token (against DEC-009). (2) the cursor and scroll: A. kept in
the tab (recommended); B. in the URL as 01 §3.7 says (a reloaded or shared link answers `invalid_cursor`, and the
cards before a cursor can't be loaded). (3) the approximate area: A. the browser sends the area's centre as `lat` and
`lon` in the API request only (recommended); B. as `localityId` (the API would write it into a signed-in user's
history); C. the API resolves the address itself (a second lookup that can fail differently from the chip's).
Decision:
1. **(1) A.** The server renders the frame (`noindex,follow`); the browser calls `GET /v1/search`. On the results page
   the URL changes with the History API, so a filter costs no round trip to the Next.js server.
2. **(2) A.** The URL holds the query, origin, radius, filters and sort, under the API's own names (`r` for the
   radius, as 02 §4.2). The loaded pages are kept in the tab's memory and the progress (cards loaded, scroll) in
   `sessionStorage`. A search is restored on back, forward, reload and the return from sign-in; anything else starts
   afresh. `searchStateId` stays unused on the web.
3. **(3) A.** No address lookup inside search, and no API change. Nothing derived from the area goes into the URL,
   the browser's history or its storage. This replaces the plan noted at ST-024.
4. **A second slice** adds one API parameter, `queryPlace` (`OFF`, or an offered `localityId`), so a place taken from
   the query can be removed (SRCH-03.1) and a place's "Did you mean" applied (SRCH-03.2). Its own PR, with a
   search-relevance review. Built on 2026-12-12 (PR #56; design note, section 4c): "Use my location instead" on the
   place line sends `OFF` from the visitor's own place, and a place's "Did you mean" is a link that takes it.

Approved by the owner on 2026-12-11 (items 5, 6, 8 and 9 were built so before that):
5. In stock only and Verified only stay off the page until they are measured under load (DEC-024 item 6).
   Measured on 2026-12-12 (design note, section 4d; developer notes, "The filters under load"): with fresh stock both
   hold 50 req/s, as search does; with every offer's stock 8 days old, In stock only fails at 10 req/s (p95 512 ms,
   5.8 % of searches fall back) and Verified only stays under 500 ms. The turn-on rule is not met: both stay off until
   the owner decides between tuning In stock only and leaving it off for R0, and whether Verified only goes on alone.
   **Owner, 2026-12-12:** In stock only stays off for R0, to be tuned after launch; Verified only goes on alone (web:
   design note, section 4e; Android with ST-036, on the same terms).
6. Crawlers get the frame of `/search` only, as 02 §4.2's `noindex,follow` says.
7. A link to results doesn't carry a personal point: option (b) of the security review's S-1. The point of a saved
   place or of a GPS fix stays out of the URL and is kept with the history entry; an area chosen by name stays in the
   URL, as its centre isn't personal. Built on 2026-12-11 (branch `st-035-personal-point`; design note, section 4a).
   It departs from 02 §4.2's `lat` and `lon` for those two origins.
   - Given a search from a saved place or a fix, started on any page, then the address holds no `lat` or `lon`.
   - Given Back, forward or a reload on that entry, then the same results from the same place.
   - Given that address opened in another browser, then the search starts from that visitor's own origin, or asks
     for an area (DEC-016).
8. No Result type filter for now: 01 §3.5's Products, Services and Businesses don't map to the API's result kinds, and
   the groups already show the kinds.
9. The price range follows 01 §3.5 and the API (fixed and "starting from" prices), not 02 SRCH-08.1's "fixed only".
10. The "Revisit when" below is met for a cold load on a slow phone: with the CPU slowed 4x the first card comes
   after 4.0 s (2.1 s at 2x, 2.0 s for a search from the home page; design note, section 8). UX-WEB-10's own measure,
   the largest contentful paint, is 1.1-1.2 s. Approved: keep item 1, measure on a real mid-range phone before
   launch, and render a guest's first page on the server (option 1B) only if that also misses.
11. The zero-result count (DEC-020 part 4) can hold the locality of an approximate area, which comes from an IP
   (security review S-2). Accepted: a row holds no point, user, session or address. LOC-01.7's "for that request only"
   is reworded with ST-086. The report gets a minimum count, which answers the question left open on ST-033's row,
   and it is built with ST-037. A row under the minimum is shown without its area rather than hidden, as a single
   search is the signal (DEC-020), and the minimum is 10 (ANA-01.2's k): the owner agreed to this the same day.
12. A category offered by "Did you mean" (SRCH-03.2) is another search from the place of the results it was offered
   on, as new words typed there are: the origin and the radius stay; the words, filters and sort go. Its link holds a
   named area, and a saved place's or a fix's point goes with its history entry (item 7). Before, it opened the
   category alone, from the visitor's own place. A place the API took from the words (SRCH-03.1) goes with the words,
   as it would with new words, until `queryPlace` (item 4) can carry it. Built on 2026-12-11 (branch
   `st-035-did-you-mean-place`).
   - Given results from a saved place, and the visitor's own place changed since, when the offered category is
     clicked, then its results start from the saved place, are headed with the category's name, and its address
     holds no `lat` or `lon`.
   - Given results from an area chosen by name, then the offered category's link holds that area and the radius.
   - Given that link opened in a new tab, then it starts from the link's area, or else from the reader's own origin.
Rationale / citations: architect's design review, 2026-12-10 (the note is Docs/design/ST-035-web-results.md).
DEC-009, DEC-016, DEC-019, DEC-020, DEC-024 item 6, DEC-025 item 2, LOC-01.7, LOC-01.8, LOC-01.9, SRCH-03, SRCH-06,
SRCH-X3, SRCH-X4, ENG-02, UX-WEB-10, the per-address limit of 03 §4.3.
Affects: ST-035, ST-036 (the approximate area as a point, a query's place with no origin, sign-in at 200 results,
repeated cards); wording of 02 §4.2, ARC-07.1, 01 §3.7, SCR-WC-02, 03 SRCH-06.1 and LOC-01.7 (ST-086); the ST-024
items in the developer notes; ST-035's follow-up (item 7) and ST-037 (item 11's minimum count).
Revisit when: a cold load's first result misses UX-WEB-10's 2.5 s in ST-035's measurement, or the API gains a way to
search for a signed-in user from the server.

## DEC-025 5-lakh search: one more tuning round, a limit on the API's connections, the page-one cache later   (2026-12-10)
Status: APPROVED (by owner)
Question: DEC-023 item 1 revisits the OpenSearch shadow if tuned search still misses NFR-01 on 5 lakh documents, and it
does: p95 9.3 s at the baseline's 50 req/s. On a 4-core laptop that also runs the API and k6, p95 stays under 300 ms up
to 20 req/s and search gives out at about 30, because Postgres runs out of CPU (DEC-024, "Under load"). (1) What comes
next? (2) Each API process may open 100 connections (Npgsql's default), as many as Postgres accepts in all
(`max_connections`), and ADR-14 starts with 2-3 API servers; past that, searches fail with 53300. Limit them? (3)
DEC-019 item 2 has ST-034 build the page-one cache (07 SQ-6). An estimate says it would rarely have an answer ready at
our traffic. Build it now or later?

Already planned, whatever is chosen: ADR-14 (Proposed) adds read replicas at about 150 searches/s or 20 lakh offers
(stage 2), before OpenSearch (stage 4). 150 req/s is also 05 §8's peak test.

Options for (1):
- **A (recommended).** One more round on the Postgres search in ST-034, every step measured at DEC-024's rates
  (`bash perf/run.sh search --rates 10,20,30,40,50`). The first three steps would cut the mix's database time from 58 to
  32 ms a search: an estimate, from timing each of its queries from all its origins on 5 lakh documents with nothing
  else running. Whether that is enough for 50 req/s, only the measured steps can tell:
  1. don't compare a title with the query's words when its category already scores as much: 58 to 52 ms, and 182 to 97
     for "ಸೀರೆ ಅಂಗಡಿ", the query behind the fallbacks at 30 req/s (DEC-024). Every search returned the same results;
  2. keep fewer statistics on the titles, each of which the planner compares with the query's words: 52 to 47 ms, with
     the same plans;
  3. one read instead of two: for a keyword query or a category browse, the probe and the candidates read the same
     matches up to 10 km, so read the candidates at once and count them: 47 to 32 ms. Changes 07 SR-2;
  4. less planning, which takes 17 of the 78 ms a search spends in the database at 10 req/s. How much can go beyond
     steps 2 and 3 isn't known: a prepared statement can get a slow generic plan (139-336 ms for ST-030's reindex
     batch).

  Then a baseline on production-like hardware with k6 on another machine (staging, ST-084), and a read replica before
  the shadow.
- **B.** The OpenSearch shadow now (ADR-05). A shadow still answers from Postgres, so it takes no load off until the
  cutover. It is one more service to run (ADR-10: none at launch, $300-700 a month at growth), and nothing is measured
  on our data yet.
- **C.** A larger database and no more tuning. At about 90 ms of CPU a search, 50 req/s needs 4 to 5 free cores like
  this laptop's and 150 req/s about 14, more once they are busy: paid every month, partly for reading the same matches
  twice.

Options for (2):
- **A (recommended).** A limit on the API's pool. Its size is measured, and checked against the managed plan's
  connections, the number of API servers, the worker and the readiness check (which uses the same pool). With it, a
  short timeout on search statements, and the probe's 200 ms and the history write's 100 ms starting once each has its
  connection. Both count the wait today: in DEC-024's steps a pool of 10 ended the errors, but almost every probe fell
  back. Sizing the pool therefore measures the searches not kept in the history as well as the fallbacks: signed in at
  40 req/s, 72 % weren't kept.
- **B.** The defaults.

Options for (3). The cache keeps a first page for 60 s, for the same query from the same geohash-7 cell (about 150 m) or
chosen locality. The share of first pages it would answer, estimated, as there is no real traffic yet:

| Searching from | 8 searches/s | 50/s | 150/s |
|---|---|---|---|
| their own location (GPS), 32,700 cells in 740 km² | 0-2 % | 0-7 % | 0-12 % |
| a chosen locality, 1,632 of them | 3-8 % | 9-20 % | 15-31 % |

8 a second is the peak of NFR-13's 50,000 daily users, at ADR-14's 4 searches a day and its peak of 3.3 times the
average. A key searched r times a second is answered from the cache in 60r of every 1 + 60r searches. The low figures
assume 2,000 different queries (Zipf 0.9) and GPS searches spread evenly; the high ones 200 queries (Zipf 1.0) and a
third of the GPS searches from the busiest 1 % of cells. In both, the busiest 1 % of localities have a quarter of their
searches (Zipf 0.8). Both lean towards more: one language, and no filter or sort to split the keys. To pass at 50 req/s
here the cache would have to answer about 60 %. People reloading their own results aren't counted: the app or browser
can keep the page.
- **A (recommended).** Later: at ADR-14's stage 2, or once production shows enough repeats (ST-084 counts the first
  pages searched again within 60 s from the same cell). Until then it adds a client library and a way to fail for
  little.
- **B.** Now, as DEC-019 says.

Decision:
1. **(1) A, in ST-034,** which stays IN_PROGRESS: the four steps above, in that order, in a fourth ST-034 PR. Each is
   measured at DEC-024's rates, with the mix's ordered results compared and the relevance corpus run before and after
   it (no drop of more than 2 points; SRCH-04.1's invariants unchanged). The OpenSearch shadow waits for that round, a
   baseline on production-like hardware (ST-084) and a read replica.
2. **(2) A.** A limit on the API's pool and a short timeout on search statements, their sizes measured in the same
   round. The time limits of the probe and the history write start once each has its connection.
3. **(3) A.** The page-one cache leaves ST-034 (DEC-019 item 2). It comes at ADR-14's stage 2, or sooner if production
   shows enough repeats, which ST-084 counts.
4. Implementation note (architect, ST-034 review, 2026-12-10): item 2's timeout covers every statement of the API, not
   only search's: `Database:CommandTimeoutSeconds`, 5 s, provisional. Npgsql ignores a cancel until a reused connection
   has answered its reset, so over a connection that has stopped answering, search's own 2 s limit ended nothing and
   the search took Npgsql's 30 s. Any other request whose statement passes the 5 s answers 500. Migrations have no
   time limit, and wait at most 30 s for a lock. Confirmed by the owner, 2026-12-10: search has to be fast, and other
   requests may be compromised for it.

`perf/gate.json` stays as it is (DEC-023 item 2), so the weekly baseline keeps failing until search passes it.

**Measured (2026-12-12, 01:09-03:42; records in 048eb21).** On the 4-core laptop, quiet (about 8 % for the five
minutes before the first run), `perf/run.sh search --rates 10,20,30,40,50` over 5 lakh documents, each step in turn:

| Step | Commit | Postgres CPU a search, 10 / 20 req/s | Postgres + API, 50 req/s | Holds |
|---|---|---|---|---|
| Base | d1d3c7c | 69.5 / 71.1 ms | 144 ms | 30 req/s; at 40, 1.8 % of probes fall back |
| 1. no title comparison | 0e854a0 | 61.3 / 62.1 ms | 101 ms | 40 req/s; at 50, 2.8 % fall back |
| 2. fewer statistics | 2751ca3 | 59.0 / 62.0 ms | 97 ms | 40 req/s; at 50, `place` p95 899 ms |
| 3. a ring read once | 3f9df1b | 40.6 / 39.3 ms | 59 ms | every rate measured, up to 50 |
| 4. cells as values | 5569aa8 | 40.5 / 39.2 ms | 56 ms | up to 50 |
| Item 2, the limits | 5241301 | 39.4 / 37.0 ms | 56 ms | up to 50 (p95 78-166 ms) |

- 43 % less Postgres time a search at 10 req/s and 48 % at 20, about as estimated (58 to 32 ms, 45 %); step 3
  brought most of it. Step 4 saved
  little more CPU; it also fixed BUG-013. Signed in, the base held 30 req/s and 5241301 every rate up to 50 (p95
  90-197 ms). 5241301 run again at the end used about 5 % more CPU (the night's drift); its p95 at one rate moved up to
  47 % at the same CPU, so a step's p95 is noise and the steps compare by CPU.
- The same answers: the mix's 817 searches (1,516 pages, 58,528 results) gave the same results in the same order on
  5241301's build as on `main`'s, and the relevance corpus gave 89.4 %, nDCG@10 0.702 before and after.
- Item 2's sizes, measured by hand on 5241301 (not recorded): pools of 10, 16, 20 and 30 at 40, 50 and 75 req/s,
  guest and signed in. Every size answered every rate in full, with no search refused, no statement past 5 s and
  `/health/ready` always 200 (0.30 s at most). With a reload every 5 s, no taxonomy reload failed its 2 s. Up to 50
  req/s at most one best-effort write a step went unkept; signed in at 75, 187 of about 3,375 at 10 connections
  (5.5 %), 23 at 16, 1 at 20, 4 at 30. Search's p95 at 75 req/s: 198 ms at 10, 248 at 16, 253 at 20, 383 at 30.
  **`Database:MaxPoolSize` is 10** (was 20): the smallest pool that answers as many searches as the larger ones, with
  the best p95 past the limit, and one that leaves a managed plan room (a 4 GiB plan has 97 connections: three API
  servers and one more during a deploy take 40, each worker 12). Past the limit, signed-in searches keep fewer of their
  history and count writes: search comes first (item 4). The other limits stay.
- Not measured here: the weekly baseline's own profile, and production-like hardware with k6 on another machine
  (ST-084). `place` queries are now the slowest kind at every rate (p95 about 190-250 ms, the others 30-110).

Rationale / citations: owner decision, 2026-12-10. NFR-01, NFR-13, 05 §8, 07 SR-2, SR-6, SR-7, SQ-6, ADR-02 (scale on
measured load), ADR-05, ADR-10, ADR-14, DEC-019 (to be revisited with ST-034's runs), DEC-023, DEC-024, the architect
skill's scaling table (tune, then a read replica, then the shadow).
Affects: ST-034 (a fourth PR); 07 SR-2 and SR-7 wording (ST-086); DEC-019 item 2; ST-084 (the production-like baseline,
the pool's size on the managed plan, counting repeated first pages).
Revisit when: search is measured on production-like hardware (ST-084); the tuning round was measured on 2026-12-12.

## DEC-024 Search SQL for 5 lakh documents: location cells, ring-by-ring probe, nearest-first place reads   (2026-12-09)
Status: APPROVED (architect, under DEC-023 item 1: the owner chose this approach)
Question: how should the search SQL read 5 lakh documents within NFR-01 (search p95 ≤ 500 ms, the probe within its
200 ms, 07 SR-7)? On dd818a3 a keyword candidate read its matches city-wide with distance only as a filter, the
planner never ANDed the GiST location index with a text index (07 SR-3), and a query of only a place read every
document near it.
Options: A. location cells: each document lists the geohash5 cells of its storefront and service area, the text,
trigram and category GIN indexes include them, and a ring reads only its cells' matches; a query of only a place
reads nearest first (KNN) from the point index (recommended); B. a BitmapAnd forced on the GiST indexes (the planner
can't be made to choose it, and a ring's location bitmap holds up to 86,000 documents in the dense synthetic city);
C. the OpenSearch shadow now (ADR-05; DEC-023 keeps it for a tuned search that still misses).
Decision: **A** (migrations 0025 and 0026, `SearchSql`, `PlaceSearchSql`):
1. **Location cells.** `search_documents.location_cells`, generated from the document's kind, point and coverage:
   'p' and its storefront's geohash5 cell; 'co' or 'cb' (offer or branch) and each cell its service area touches.
   The GIN indexes on `tsv`, `trigram_text` and `category_ids` become two-column indexes with `location_cells`; the
   unused geography coverage index is dropped; a partial price index serves a price filter on a place query.
2. **Rings up to `Search:Expansion:CellBoundMaxKm` (10 km) read through their cells**, one ring at a time, the probe
   stopping at the first ring that is enough; wider rings, whose cells reach most of the city, are counted together
   city-wide as before. Candidates at such a radius read through its cells too. 07 SR-2 counts each ring with a
   `LIMIT`; this counts each cell-bound ring once, then the wider rings in one pass (as ST-032 did for all of them).
3. **A query of only a place** probes the `MinCount` nearest storefronts (KNN, item 6) and as many service areas
   covering the origin (from its cell), and takes candidates nearest first; each nearest-first read ends at the
   box around its radius (`search.reach_box`, the bound PostGIS's `ST_DWithin` gives the point index, migration
   0026) and the radius is checked after it (`ST_DWithin` itself there made the planner read the whole radius and
   sort: 320 ms for 1,000 branches, where the box takes 25 ms); branches only fill what offers leave of the cut.
   The cut is unchanged (offers first, distance with a covering area as 0 km, id), except that storefronts at
   exactly the last one's distance are cut in the point index's order: Postgres 16 can't read the index nearest
   first with a second sort key. (Since BUG-089, 2027-01-02, those come too and are cut by id, as everything is.)
4. **Cheaper per row:** distance as `ST_Distance` (2 µs a row) instead of an `ST_DWithin` filter (16 µs), a service
   area checked with planar `ST_Covers` (1 µs) instead of geography (31 µs), which differs by metres along the edges
   of a generalised polygon; one word similarity per keyword, and a text match that skips the similar-title and
   category scores when they can't beat it. No score changes.
5. **07 SR-3 is met by the two-column GIN scans** (text and cells in one index scan), not by a BitmapAnd; the plan
   gate SR-3 asks for is still to decide, now on these plans.
6. **Filters on a query of only a place** (architect reviews of c35a587, a243499 and 232b350): a nearest-first read
   stops once it holds enough documents the filters pass, so a filter that passes almost none walked the whole city:
   on 5 lakh documents `minRating=5` took 5.4 s, `priceType=HOURLY` 5.0 s, `minRating=5&verifiedOnly=true` 5.5 s. Now:
   - each nearest-first read ends at its radius (item 3);
   - a partial index for each filter that can pass few documents and that stock updates leave alone (rating,
     verified, price type; the price range has one from 0025; since BUG-089 the verified ones are by cell);
   - a partial point index for each kind, so a read for one kind doesn't walk past the other;
   - a filter only an offer passes (a price type or range, in stock: 01 §3.5) leaves branches unread, and filters
     that leave no kind read nothing;
   - the probe looks through at most `Search:Expansion:NearestLookLimit` (2,000) of the nearest documents with a
     storefront (each offer of a shop is one) for `MinCount` the filters pass. Only when that isn't enough does it
     read everything they pass within the largest ring, unordered. It stops at the same ring as a full count.

   The filter indexes alone (a243499) weren't enough, and its figure of 62-352 ms was wrong: the probe of
   `minRating=5&verifiedOnly=true` had been cancelled at its 200 ms limit and the search had fallen back to 10 km.
   The planner expects ten documents soon and prices the walk just under the index. a243499 measured with a 60 s
   limit, and the final SQL at 200 ms (four rounds on a warm API, no fallback):

   | Query of only a place with | Probe at a243499 | Probe now | Candidates now |
   |---|---|---|---|
   | `resultKinds=PROVIDER` | 4,408 ms | 8-11 ms | 199-224 ms |
   | `resultKinds=PROVIDER&priceType=FIXED` (no kind) | 9,223 ms | under 1 ms | under 1 ms |
   | `resultKinds=PROVIDER&minRating=5` | 4,744 ms | 22-27 ms | 7-8 ms |
   | `minRating=5&verifiedOnly=true` | 619 ms | 26-45 ms | 9-13 ms |
   | `minRating=5` | 134 ms | 22-30 ms | 12-14 ms |
   | `verifiedOnly=true` | 46 ms | 31-37 ms | 84-92 ms |
   | `priceType=HOURLY` | 20 ms | 4-9 ms | 79-120 ms |
   | `inStockOnly=true` | 22 ms | 3-5 ms | 134-138 ms |
   | `resultKinds=EXACT_OFFER` | not measured | 2-3 ms | 42-72 ms |
   | no filter | 12 ms | 11-15 ms | 39-56 ms |

   **Against 07 §2** (60 ms to probe, 150 ms to rank), besides the two probes below that fall back (`verifiedOnly`
   beside large shops, `inStockOnly` without fresh stock), two are over in these rounds, in the candidates:
   `resultKinds=PROVIDER` (199-224 ms) and, in a city of many branches and few offers (below), a query with no filter
   (158-186 ms); the baselines' plan passes were slower ("Measured" below). Most of both is checking the 12,900
   providers' service areas that touch Whitefield's cell in the synthetic city. Accepted until the baseline under load,
   which failed ("Under load" below): they are open again with it. `inStockOnly` is close to the limit.

   **The perf data hides two shapes**, so they were measured apart. Beside 400 shops of 1,000 offers each (ENT-01's
   ceiling; a shop's offers share its point) `resultKinds=PROVIDER` took 442 ms to probe and 1.9 s of candidates at
   232b350, now under 10 ms together. With 2,000 offers among 3.6 lakh branches, as a city may launch,
   `resultKinds=EXACT_OFFER` took 87 and 163 ms, now 12 and 4 ms, and no filter 317 ms of candidates, now 158-186 ms.
   One case stays: the 2,000 nearest documents hold too few that pass the filter (fewer than `MinCount`, and fewer
   than `MinExact` offers), covering service areas don't make up the difference, and the filter passes many documents
   elsewhere in the city. By `NearestLookLimit`, two shops of 1,000 offers side by side are enough. Measured for
   `verifiedOnly` where the 20 nearest shops hold 1,000 offers each and aren't verified: reading the 1.2 lakh verified
   documents within 50 km takes 2.0 s, so the probe is cancelled at 200 ms and the search runs at 10 km, 0.4 s in all.
   Accepted as 07 SR-7's fallback, with its cost: 10 km may be wider than the ladder would choose, or narrower, and
   then the search misses results that expansion would have found until the user widens the radius (LOC-03). Before
   raising `NearestLookLimit`, measure `minRating=5&verifiedOnly=true` with it: every filter that passes few documents
   pays for a longer look.

   **In stock has no index, on purpose.** a243499 had one with `stock_status` in its predicate, which Postgres counts
   as an indexed column: changing the stock of 20,000 offers then made no HOT update (3.5 s, 53 MB of WAL), where
   without it all were HOT (0.3 s, 2 MB), as 07 SD-7 asks. When no stock in the city is fresh, the probe of a query of
   only a place passes its limit and the search runs at 10 km (0.7 s in all). Measure it under load before ST-035 and
   ST-036 offer the filter.

   The mix gains `minRating=5&verifiedOnly=true` and `resultKinds=PROVIDER` (dataset version 3).

Measured on 5 lakh documents, one request at a time, execution only (planning adds 4-9 ms a statement): "plumber"
17 ms probe and 18 ms candidates (was 190-330 ms), "whitefield" 15 ms probe and 61 ms candidates (was 2.2 s), the
largest category tree 17 and 50 ms. The baselines' plan passes, each query of the mix once, were slower and varied from
one to the next. The slowest statement of each kind in the three (two on 458dae1, one on 62d4963), against 07 §2's 60 ms
to probe and 150 ms to rank:

| Statement | Slowest in each pass | 07 §2 |
|---|---|---|
| keyword probe | 89, 139, 88 ms | over |
| keyword candidates | 77, 150, 82 ms | just over in one pass |
| category browse, probe and candidates | 46, 82, 56 ms | a probe over in one pass |
| only a place, candidates without a filter | 69, 192, 87 ms | over in one pass |
| only a place, `resultKinds=PROVIDER` candidates | 188, 516, 253 ms | over |
| only a place, probe (slowest with `minRating=5&verifiedOnly=true`) | 34, 92, 45 ms | over in one pass |

The relevance corpus is unchanged (89.4 %, nDCG@10 0.702, the same failing queries). Migration 0025 takes 128 s on 5
lakh documents (83 s rewriting the table for the generated column, 42 s building its GIN indexes), all under an
exclusive lock; 0026 takes 11 s. Freshness updates stay HOT for storefronts and for service areas of up to 10 km radius
(every one of 4,500 sampled); from about 70 cells Postgres stores the cells compressed, and a rewrite of such a row is
not HOT (136 of 500 areas of 20 km radius stayed HOT, none of 30 km), as a large coverage polygon wasn't while
`gx_sd_coverage` indexed it.

**Under load (2026-12-09, 458dae1): tuned search still misses NFR-01 on 5 lakh documents.** The baseline gave p95 9.3 s
at 22.3 of its 50 req/s, with 1.5 % errors and 72.5 % probe fallbacks (before the tuning 30.9 s at 13.8 req/s, 28.7 %
errors, on dataset version 2). Signed in (62d4963) it gave p95 7.5 s with 46 % of the searches never sent, and 12,925 of
the 17,952 sent were not kept in their user's history, whose write has 100 ms (`Search:RecordTimeoutMs`). Suggestions
pass for guests and signed in (p95 2.6 and 8.9 ms).

Steady 45 s steps of the guests' mix, not recorded, show why. Everything shares a laptop with 4 cores (8 threads,
1.7 GHz). CPU per search is the Postgres container's CPU time over the step, divided by the searches k6 sent (not by the
target rate, which the last steps missed); the gate allows 1 % fallbacks:

| Rate | Shared buffers | p95 | Probe fallbacks | Postgres CPU per search | Postgres threads in use |
|---|---|---|---|---|---|
| 10 req/s | 128 MB | 237-246 ms | 0-0.2 % | 89-91 ms | 0.9 |
| 20 req/s | 128 MB | 285-297 ms | 1.0-1.1 % | 108-112 ms | 2.2 |
| 30 req/s, three steps | 128 MB | 365 ms, 472 ms, 3.1 s | 1.6 %, 3.8 %, 38 % | 130, 141, 181 ms | 3.9, 4.2, 5.4 |
| 10 req/s | 1 GB | 168 ms | 0 % | 84 ms | 0.8 |
| 30 req/s | 1 GB | 2.4 s | 29 % | 160 ms | 4.8 |
| 40 req/s (29 sent) | 1 GB | 6.8 s | 59 % | 216 ms | 6.3 |
| 50 req/s (23 sent) | 1 GB | 9.0 s | 65 % | 283 ms | 6.5 |
| 30 req/s | 1 GB, API pool of 10 | 1.3 s | 73 % | 198 ms | 5.8 |
| 40 req/s (34 sent) | 1 GB, API pool of 10 | 3.4 s | 98 % | 183 ms | 6.3 |
| 50 req/s (33 sent) | 1 GB, API pool of 10 | 3.8 s | 99 % | 189 ms | 6.2 |

- The limit is CPU in Postgres: about 30 req/s here, where a step passed or collapsed by chance. Disk reads are a few ms
  a search. At 10 req/s a search spends 17 ms planning and 61 ms executing in the database; at 30, with the cores
  shared, 30 and 110 ms. The container's idle work (its health check, the worker's polling) is another 6 ms a search
  at 10 req/s and 2 at 30. The API adds about 20 ms of CPU.
- Past the limit it collapses instead of levelling off: probes pass 200 ms and searches fall back, a search costs three
  times the CPU it does at 10 req/s, and in the baseline connections piled up to `max_connections`.
- 1 GB of shared buffers (default 128 MB; the table and its indexes take 796 MB) helped at 10 req/s and didn't move the
  limit.
- An API pool of 10 connections ended the errors and kept 33-34 req/s going out. Almost every probe then fell back, as
  its 200 ms include the wait for a connection.

**Recorded steps (night of 2026-12-09, 9e33eca, the same SQL; `perf/run.sh search search-signed-in --rates
10,20,30,40,50`): guests and signed-in users both hold 20 req/s and fail at 30.** The laptop was faster than in the
steps above. At 30 req/s the p95 of all searches still passes; Kannada queries and the fallbacks fail the step:

| Rate | Guests: p95 | Slowest kind, p95 | Fallbacks | Postgres CPU per search | Signed in: p95 | Slowest kind, p95 | Fallbacks |
|---|---|---|---|---|---|---|---|
| 10 req/s | 206 ms | Kannada, 253 ms | 0 % | 79 ms | 223 ms | only a place, 247 ms | 0 % |
| 20 req/s | 231 ms | Kannada, 286 ms | 0.2 % | 88 ms | 242 ms | Kannada, 308 ms | 0 % |
| 30 req/s | 309 ms | Kannada, 576 ms | 1.5 % | 105 ms | 309 ms | Kannada, 610 ms | 1.04 % |
| 40 req/s (signed in, 35.6 sent) | 328 ms | Kannada, 591 ms | 1.2 % | 114 ms | 4.8 s | Kannada, 6.0 s | 53 % |
| 50 req/s (35.4 and 37 sent) | 6.3 s | only a place, 8.6 s | 71 % | 199 ms | 4.9 s | only a place, 5.7 s | 53 % |

**The fallbacks at 30 req/s come from one query** (timed by hand on 5 lakh documents the same night, not recorded):
- "ಸೀರೆ ಅಂಗಡಿ" (saree shop) takes 206 ms with nothing else running; the mix's other two Kannada queries take 39 and 41
  ms. No document in the ring has both words, so every match comes from its category, and for each of the 883 it scores
  Postgres compares the title with the words three times, once to match and twice to score. The trigram index takes
  another 24 ms to find nothing.
- At 30 req/s, two steps each, the whole mix had 15 and 3 fallbacks in 1,350 searches, and the mix without that query,
  one of its 24, none. The Kannada p95 was 413 and 333 ms with it and 86 ms without.
- At 40 req/s it isn't the only cause. Of five steps each, search held three without it (p95 267-312 ms) and none with
  it (p95 0.7-7.5 s); the other two without it collapsed as well (p95 1.7 and 2.1 s). So 40 req/s is close to the limit
  either way. At 50, one step each, both collapsed.
- A fallback adds load instead of shedding it: reading candidates at 10 km (07 SR-7) takes 60 ms on average over the mix
  from one origin, and 33 ms at the radius the probe would have chosen. So once probes start to pass 200 ms, more of
  them do.

DEC-023 item 1 revisits the OpenSearch shadow in this case. DEC-025: one more tuning round comes first.

**The filters under load (2026-12-12, DEC-026 item 5).** After the tuning round, search holds 50 req/s (p95 73-148
ms, 6b34537). With every offer's stock 8 days old, item 6's `inStockOnly` without fresh stock is the expensive path
it was in the single-request rounds: p95 512 ms at 10 req/s and 984 ms at 50, every answer empty, 5.8-17.6 % of
searches falling back (fd6a6ee). With fresh stock it holds 50 req/s (p95 183-266 ms). Verified only stays under 500
ms in both. Developer notes ("The filters under load") have the tables.
Rationale / citations: NFR-01, 01 §3.5, 07 SR-2, SR-3, SR-7, SD-2, SD-3, SD-7, SQ-2, DEC-023, ADR-05 (the shadow
stays the next step if tuned search misses NFR-01), ADR-14 (cells are per city's documents; nothing reads across
regions; a read that ends at its radius stays in its city).
Affects: ST-034 (second PR), 03 §3.13 (the column, functions and indexes; ST-086 note), 07 SR-2/SR-3 wording,
ST-051 and ST-060 (writers need nothing new: the column is generated).
Revisit when: search p95 passes 400 ms again (ADR-05), a city's cells hold so many documents that a ring's read
grows past the probe budget (smaller cells, or OpenSearch), Postgres can read GiST nearest first with a second key,
or large service areas make the indexer's GIN writes matter (write coarser cells for them, or keep the cells
uncompressed).

## DEC-023 Search fails NFR-01 on 5 lakh: tune its SQL in ST-034, merge the harness first, weekly baseline   (2026-12-09)
Status: APPROVED (by owner)
Question: the first 5-lakh baseline (dd818a3) fails search: p95 30.9 s, 28.7 % errors, 86.8 % probe fallbacks, 13.8
of 50 req/s sent (suggestions pass, p95 2.6 ms). The cost is in the query design: a query of only a place reads
every document near it (2.2 s), keyword candidates read their matches city-wide with distance only as a filter
(190-330 ms), and no ring probe finishes within 200 ms; under load the API's pool passes Postgres's
`max_connections`. ADR-05's trigger (search p95 > 400 ms) fired. (1) Tune the search SQL or start the OpenSearch
shadow, and in which story? (2) Merge ST-034's harness (PR #32) with a nightly that fails until then, or fix first?
(3) The corpus's 23 failing queries (89.4 %, under NFR-05's 90 %): fix in ST-034, or bugs against the stories that
own the behaviour? (4) The nightly takes about 2,700 runner minutes a month, over a private repository's 2,000 free:
move the 5-lakh baseline to staging (ST-084) or run it weekly?
Options: (1) A. tune the SQL first, as the architect's scaling table says: a nearest-first read for a query of only
a place, a keyword candidate bounded by location (recommended); B. start the OpenSearch shadow (ADR-05); either in
ST-034 or a new story. (2) A. merge now, the failure visible, the gate unchanged (recommended); B. fix first. (3) A.
bugs (recommended); B. fix in ST-034. (4) A. staging (ST-084); B. weekly.
Decision:
1. **(1) A, in ST-034.** PR #32 merges the harness and ST-034 stays IN_PROGRESS; the tuning comes in a second ST-034
   PR, measured on 5 lakh documents with its plans in each record, and the relevance corpus run before and after it
   (no drop of more than 2 points; SRCH-04.1's invariants unchanged). ADR-05's trigger fired on a local run, not a
   week of production: the shadow is revisited only if tuned search still misses NFR-01 on 5 lakh documents.
2. **(2) A.** PR #32 merges with a perf baseline that fails until the tuning lands; `perf/gate.json` stays as it is.
3. **(3) A.** The 23 failing queries are filed as BUG-007..012 against the stories whose behaviour they are: ST-031
   (query understanding: Kannada in Latin letters, Kannada suffixes) and ST-032 (matching and ranking: typos outside
   titles, every keyword required, a category query's tiers, a word form in a name); ST-033's "Did you mean" is the
   fallback for some typos.
4. **(4) B.** The 5-lakh baseline runs weekly (`.github/workflows/weekly-perf.yml`); the relevance corpus stays
   nightly (NFR-05.3).
Not decided yet (notes on the ST-034 row): a short timeout on search statements, the API pool against
`max_connections` (devops), and `--accept-drop` for a deliberate relevance drop.
Rationale / citations: owner decision, 2026-12-09. NFR-01, NFR-05, ADR-05, 07 SR-3, SR-7, DEC-022, the architect
skill's scaling table, `perf/history/search/2026-12-09T111855Z_dd818a3.json`, developer notes (ST-034).
Affects: ST-034 (a second PR; stays IN_PROGRESS), ST-031 and ST-032 (bugs), the nightly and weekly workflows,
ST-084 (the baseline can still move to staging).
Revisit when: the tuned search is measured on 5 lakh documents (shadow or not), or the repository's runner minutes
change (public again, or a paid plan).

## DEC-022 ST-034 scope: a 5 lakh perf baseline, a draft relevance corpus, gate fixes and a control run   (2026-12-09)
Status: APPROVED (by owner)
Question: ST-034 (the perf dataset, baseline and gates, and the relevance corpus) is next. (1) Offers and branches
aren't built yet (DEC-018), so the dataset is synthetic search documents: what size? The story says 5 lakh offers;
05 §9 also asks for a generator up to 20k branches and 20 lakh offers. (2) The corpus needs ≥ 500 queries judged by
two Kannada-fluent people (05 §9), which the developer can't replace: how far now? (3) The row carries about 25
review follow-ups: which belong here? (4) Local smoke runs drift about 30 % between days, and the baseline (passing
runs only) drifts down toward the fastest; CI keeps no history between runs: how should the gate judge a change?
Options: (1) A. a generator with a size setting, 5 lakh for the `baseline` profile and 40,000 for smoke
(recommended); B. 5 lakh for every run; C. 20 lakh for the baseline. (2) A. the harness, a fixed seed and about 200
queries with draft judgments, nightly in CI (recommended); B. all 500 with draft judgments; C. the harness and seed
only. (3) A. gate and harness fixes, measurements on the new dataset and the mix rework, with ranking questions
answered against the corpus where it can (recommended); B. all of them; C. the dataset and corpus only. (4) A. a
control run of the parent sha locally, CI nightly on absolute targets and the corpus (recommended); B. keep the
median, a relative fail needs 3 runs; C. a relative gate on CI with history pushed by the workflow.
Decision:
1. **(1) A.** One generator, sized by a setting: 5 lakh synthetic search documents for the `baseline` profile, the
   40,000 kept for smoke; 20 lakh by the setting, not run routinely. The mix of branch and offer documents follows
   05 §9's shape (storefront, service-area and hybrid branches; all price types; fresh, stale and expired offers).
2. **(2) A.** `perf/relevance/`: a fixed seed dataset, a runner that reports the NFR-05 metric and nDCG@10 per
   segment, and about 200 queries across 05 §9's languages and kinds, their judgments marked DRAFT. It runs nightly
   in CI and fails on a drop of more than 2 points (NFR-05.3). Launch item A6 stays open until the corpus has ≥ 500
   queries judged by two Kannada-fluent people, disagreements adjudicated (05 §9).
3. **(3) A.** In ST-034: the gate and harness fixes from the row (time in the record name, the baseline's median and
   shas in each record, a traceable way to accept a deliberate slowdown, the control run), measurements on the 5
   lakh dataset (EXPLAIN plans kept with each run, the probe timeout, the page-one cache question of DEC-019) and the
   mix rework (a counted zero-result query, with and without a filter). Ranking and matching questions are answered
   against the corpus where it can; the others stay as notes on the row.
4. **(4) A.** Locally, `run.sh --control <sha>` runs the parent, the change, then the parent again on one stack and
   judges the change against the parent's runs; history is still kept. CI runs nightly on the absolute targets (p95
   500 ms for search, 300 ms otherwise) and the relevance corpus; its relative perf change is reported, not gated.
Rationale / citations: owner decision, 2026-12-09. NFR-01, NFR-05, 05 §8 (k6), 05 §9 (seed and corpus), 07 SR-1,
SR-3, SR-7, DEC-018, DEC-019, DEC-021, `perf/README.md`.
Affects: ST-034's scope and its backlog row; launch item A6 (the human judging); ST-084 (staging, where the baseline
can move once it exists).
Revisit when: staging exists (ST-084: move the nightly baseline there), or real branches and offers replace the
synthetic documents.

## DEC-021 ST-033's search smoke-gate fail is accepted as host noise   (2026-12-09)
Status: APPROVED (by owner)
Question: on ST-033's final code (8d6430d) the `search` smoke run failed the perf gate: p95 271.7 ms, +10.9 % against
the median of passing runs (244.9 ms), where the gate fails at +10 % (target 500 ms). `search-signed-in` passed
(251.9 ms). Is it a regression to fix, or the host's noise to accept (`perf/README.md`, accepting a slowdown)?
Options: A. accept it as host noise and merge (recommended); B. more runs before merging.
Decision: **A.** The owner accepted the fail as the host's noise. The evidence, in `perf/history/TRENDS.md`
(2026-12-09):
1. No request in the perf mix reaches the changed code. The only narrowed entry, `whitefield&minPrice=6000`,
   normalises to "" once the place is taken out and returns before counting; the runs skipped nothing and left no
   zero-result rows.
2. The parent ca28793, run just before and just after the change on the same stack, gave 270.6 and 244.1 ms: it moved
   10.9 % within minutes, and its first run is +10.5 % against the same median. The change was 0.4 % slower than the
   first control.
3. The same parent code was about 30 % slower than its own passing run on 2026-12-08.
The failed records stay as they are (`fail`, joining no baseline); no history file is edited.
Rationale / citations: owner decision, 2026-12-09. NFR-01 (p95 ≤ 500 ms, met by every run), the ST-003 perf gate
(`perf/gate.json`, provisional), `perf/README.md` (accepting a slowdown), the architect review of 29c6d23.
Affects: ST-033's merge (PR #31). ST-034 keeps the follow-ups: a counted zero-result query in the mix, a `run.sh`
control option or merges gated on CI, and a traceable way to accept a slowdown.
Revisit when: a later smoke run on unchanged search code fails the same way (then the gate, not the code, needs
ST-034's fix first).

## DEC-020 ST-033 scope: vocabulary suggestions, web and Android, search history, zero-result report   (2026-12-08)
Status: APPROVED (by owner)
Question: ST-033 (suggestions as you type, recent searches, "Did you mean", the zero-result log with an admin report;
owner idea 5) is next. (1) The specs disagree on suggestions: SRCH-01.2 and 07 say up to 8 items from 2 characters
(1 Kannada grapheme cluster), from the vocabulary and localities, with kinds CATEGORY, ITEM, BRAND, PROVIDER,
LOCALITY, RECENT; API-20.2 says up to 10 items from 1 character, with `lat`/`lon` and kinds CATEGORY, BRAND, MODEL,
PROVIDER, LOCALITY, RECENT. (2) Which clients: ST-035 and ST-036 build the results pages, and no story builds the
search input screen (SCR-MC-04). (3) How much of signed-in recent-search sync (ENG-02, API-30.7). (4) How admins see
the zero-result log.
Options: (1) A. the vocabulary and recents (recommended); B. also business and product names near `lat`/`lon`.
(2) A. the API plus web and Android (recommended); B. the backend only. (3) A. the history API now, the
guest-to-account merge with ST-072 (recommended); B. the device only for now. (4) A. an admin API and a page in the
web admin shell (recommended); B. the API only, the page with ST-081.
Decision:
1. **(1) A.** `GET /v1/search/suggestions` follows SRCH-01.2 and 07: up to 8 items, from 2 characters or 1 Kannada
   grapheme cluster, from categories, brands, localities and the user's recent searches, cached for 5 minutes by
   prefix and language and invalidated by `TaxonomyChanged` (see 6), p95 ≤ 150 ms. Business and product names come later,
   once real listings exist. The conflict with API-20.2 is noted on ST-086.
2. **(2) A.** ST-033 builds the APIs and the search input on web and Android: the suggestion list grouped as on
   SCR-MC-04, the "Did you mean" row, and recent searches on the home and the input.
3. **(3) A.** Signed-in searches are recorded in `engagement.search_history` (the last 50 per user, purged after 90
   days, no coordinates), with `GET/DELETE /v1/me/search-history` (API-30.7) and a setting to stop recording.
   Guests keep recent searches on the device. The merge on first sign-in (ENG-02.1) comes with ST-072.
4. **(4) A.** Searches that find nothing are counted anonymously (the normalised query, the locality and the day; no
   user id), and admins see the top zero-result queries by locality and date range through an admin-only API and a
   simple page in the web admin shell.
5. **Follow-up the same day: staff roles.** No staff roles existed (`identity.role_assignments` had no migration and
   no endpoint checked a staff role), so the owner chose (A, recommended) minimal staff roles in ST-033 over (B)
   moving the admin API and page to ST-052: the `identity.role_assignments` table as 03 §3 defines it, a
   MODERATOR or PLATFORM_ADMIN check on admin endpoints, the roles in `GET /v1/me`, and a security-privacy review.
   Staff are granted by an ops SQL step until invitations arrive (ST-102); ST-052 reuses the check.
6. **Follow-up the same day: cache delay.** The build keeps one suggestion index per taxonomy snapshot and lets
   browsers and the CDN keep a guest's answer 5 minutes (07 §6) instead of clearing a cache on `TaxonomyChanged`
   (07 SR-6), so a taxonomy change reaches suggestions within `Taxonomy:CacheSeconds` + 300 s (about 10 minutes);
   signed-in answers are never cached. The owner accepted this (A, recommended) over versioned suggestion URLs that
   a change busts (B) or no HTTP cache (C). The 07 SR-6 wording is noted on ST-086.
7. **Follow-up 2026-12-09: narrowed searches.** The first build skipped a search narrowed by a filter, a manual
   radius or `autoExpand=false` (search-relevance: its empty answer says more about the filter than about supply).
   The owner chose to keep them, so the report can also show gaps such as "verified plumbers" or "something cheaper"
   in a locality, which guide which providers to recruit or verify. A yes/no `has_filters` column, the alternative
   first offered, can't tell those two apart, so each row keeps the **names** of the filters that narrowed it
   (RADIUS, NO_AUTO_EXPAND, CATEGORY, RESULT_KINDS, PRICE_TYPES, MIN_PRICE, MAX_PRICE, MIN_RATING, IN_STOCK,
   VERIFIED; migration 0024), never their values, so rows stay anonymous. The report lists them per row and can show
   only searches with filters or only those without (`filtered=true|false`). Security-privacy re-check
   (2026-12-09): rows are finer (query, locality, filter names, day), so a row counted once is likelier to be one
   person's search, but the names are a fixed set the CHECK enforces, carry no values, and add little to what the
   query text already says; staff-only access, 90-day retention and the masking are unchanged. Still LOW; the
   2026-12-08 review's "no k-anonymity floor" stands unless the owner asks for one (open on the ST-033 row).
Rationale / citations: owner decision, 2026-12-08. SRCH-01.2, SRCH-02, API-20.2, API-30.7, ENG-01, ENG-02, ENG-02.1,
SCR-MC-03, SCR-MC-04, 07 §2 and the suggestions cache, 03 §3 `engagement.search_history`, owner idea 5 (backlog
created 2026-11-28).
Affects: ST-033's scope; backlog notes on ST-052 (reuses the staff-role check), ST-072 (the merge), ST-081 (the
admin console takes over the page), ST-086 (the suggestion spec conflict) and ST-102 (invitations replace the SQL
grant).
Revisit when: real listings exist (business and product suggestions), or ST-072 and ST-081 are built.

## DEC-019 ST-032 searches the documents as they are; branch details and the page-one cache come later   (2026-12-08)
Status: APPROVED (by owner)
Question: ST-032 builds `GET /v1/search` (API-20.1). (1) `search.search_documents` holds what filtering and ranking
need (07 SD-1), but a card's display data (the branch name on an offer card, the locality name, hours and open now,
live status, phone, photo) comes from branches (ST-051) and the public profile (ST-040), which don't exist yet.
(2) 07 SQ-6 caches the first page of results in Valkey; the backend has no Valkey client yet, and with no real
documents or load there is nothing to measure the gain on.
Options: (1) A. search now on the documents, details later (recommended); B. build ST-050, ST-051, ST-060 and ST-040
first. (2) A. build the page-one cache with the perf story, ST-034 (recommended); B. build it in ST-032.
Decision:
1. **(1) A.** ST-032 builds the whole search: probe-then-rank, the radius ladder, ranking with tiers, the filters
   the documents support, the signed cursor and `searchStateId`, and the guest depth cap. A card carries what its
   document holds. ST-040 and ST-051 add the branch details through hydration (07 SR-2 step 4). Until then the
   `openNow` and `liveStatus` filters answer `400 validation_failed` rather than being ignored.
2. **(2) A.** ST-032 serves without a cache (07 SR-7 already requires search to work with Valkey down). ST-034 adds
   the Valkey page-one cache with the 5-lakh dataset and measures its effect on p95. 07 SR-1's interpretation cache
   isn't needed, since interpretation runs in memory (ST-031), so `Search:Cache` leaves the API settings. (DEC-025,
   2026-12-10: the page-one cache comes later, not in ST-034.)
Rationale / citations: owner decision, 2026-12-08. DEC-018 §3, 07 SD-1, SR-1, SR-2, SR-6, SR-7, SQ-6, ADR-02 (scale
on measured load).
Affects: ST-032's scope; backlog notes on ST-034 (page-one cache), ST-040 and ST-051 (hydration, the `openNow` and
`liveStatus` filters).
Revisit when: ST-040 and ST-051 are built (hydration), or ST-034's perf runs (the cache).

## DEC-018 ST-030 builds the search table and its indexing pipeline; branch and offer documents come with their stories   (2026-12-07)
Status: APPROVED (by owner)
Question: ST-030 (the `search_documents` projection kept current from outbox events) is next in the backlog, but
nothing writes businesses, branches or offers yet: ST-050/051 and ST-060 come later. What does ST-030 build?
Options: A. the table and the pipeline now, branch and offer documents with ST-051 and ST-060 (recommended);
B. move ST-050, ST-051 and ST-060 before the search epic; C. minimal branch and offer tables inside ST-030.
Decision: **A.**
1. ST-030 builds `search.search_documents` and `search.search_index_state` (03 §3.13 with the 07 §3.8 delta;
   `region_code` kept, not partitioned until a second region, DEC-017), the per-consumer job fan-out ARC-04.5 asks
   for, the `search-index` queue (ARC-04.7), and the search indexer: ordered, idempotent upserts (07 SD-7), the
   reindex of documents whose categories changed (`TaxonomyChanged`), and a rebuild job. It is tested with a
   test-only document source.
2. ST-051 (branches) and ST-060 (offers) each publish their events (`BranchUpdated`, `OfferingChanged`) and add the
   document source the indexer reads for them.
3. Search (ST-031, ST-032) and the perf dataset (ST-034) work against seeded documents until then.
4. Implementation note (architect, ST-030 review): a failing consumer's state lives in its delivery job
   (`platform.jobs`, `job_attempts`, `dead_letters` with source `JOB`), not in `inbox_consumptions.status = 'FAILED'`
   and the outbox row's `attempts`/`available_at` as ARC-04.5 words it. The inbox row rolls back with a failed
   attempt: a FAILED row would make the retry's `ON CONFLICT DO NOTHING` skip the consumer (the ST-001 bug). Don't
   change it back; ReqSec/03 ARC-04.5 to be reworded (ST-086).
Rationale / citations: owner decision, 2026-12-07. 07 SD-1..7, ARC-04, ADR-05, DEC-017.
Affects: backlog notes on ST-030, ST-051, ST-060 and ST-086.

## DEC-017 Data placement as the product grows: one database partitioned by search region, never a database per district or state   (2026-12-07)
Status: APPROVED (architect; the owner delegated the call on 2026-12-07)
Question: Owner: store data district-wise so the database doesn't grow big, possibly with several databases by
region, district or state.
Options:
| | A. A database per district (or state) | B. One database; big tables partitioned by search region (ADR-14) |
|---|---|---|
| Searches near a border | A 50 km radius (LOC-03) from Whitefield reaches Hoskote, which is in another district (Bengaluru Rural): query two databases and merge the ranking | One region (`BLR`) covers the metro; a search reads one partition |
| Accounts, businesses | National: copied to every database or looked up across them; a business with branches in two districts spans databases | One row each; branches tagged with `region_code` |
| Atomicity | A change, its outbox event and its audit row in one transaction (ARC-04, ARC-05, CS-47) breaks when a write touches two districts | Unchanged |
| Operations and cost | Karnataka alone has 31 districts: each database to migrate, back up, restore-drill, monitor and pay for (ADR-10) | One |
| Growth | Small databases, but the costs above at every step | List partitions per region keep each search index small (07 SD-7); monthly partitions with retention keep events bounded (ADR-02); replicas, then OpenSearch per city (ADR-05, ADR-14 stage 4) |
Decision:
1. **One Postgres primary** (ADR-04), with read replicas at ADR-14's stage-2 triggers. No database per district,
   state or city, and never a second write primary (ADR-14 §14.4).
2. **The unit of data placement is the search region** (`region_code`, e.g. `BLR`): an area drawn for search, which
   may cover several districts (`BLR` takes in Bengaluru Urban and the edge of Bengaluru Rural, e.g. Hoskote).
   States and districts are for people choosing where they are (the later picker, ST-501). Each district maps to
   exactly one search region, and choosing a district sets the region.
3. **What grows, and how it stays small:**
   - `search.search_documents`: list-partitioned by `region_code` when a second region launches (07 SD-7, ADR-14
     stage 3). A search reads only its region.
   - `search_events`, `analytics_events`, `outbox_events`, `notification_deliveries`, `audit_events`: monthly
     partitions from day one (ADR-02); old months are dropped by retention (raw events 90 days), not deleted row by
     row.
   - Users, businesses, branches and offers: national tables (ADR-14 §14.1), small next to search and events.
   - Localities and boundaries: rows per region (08 §1); adding a region needs no code.
4. **Separate databases only on a measured trigger:** ADR-14 stage 5 (a second cloud region). Even then they split
   by groups of search regions, and accounts stay on one primary.
Rationale / citations: ADR-02 (scale without a rewrite; partition-ready tables), ADR-04, ADR-05, ADR-14 §14.1–14.4,
07 SD-7, LOC-03, ARC-04, ARC-05, CS-47.
Consequences: + one schema to migrate and back up; joins and transactions stay local; a search's cost grows with
its region, not with India. − all writes go to one primary (writes are a small share of traffic; replicas take the
reads); every branch and search document must carry `region_code` from now on (07 SD-7 defaults it to `BLR`).
Affects: nothing to change now. ST-030 keeps `region_code`; ST-501 maps districts to regions.
Revisit when: an ADR-14 stage-2 or stage-4 trigger is reached, or one region's `search_documents` passes about
2 crore rows (ADR-05).

## DEC-016 No default location; the IP area is one automatic way to set it, on the web and the phone   (2026-12-07)
Status: APPROVED (by owner)
Question: The owner reviewed how the search origin is set after ST-024: the Bengaluru-centre default (LOC-01.3), the
IP approximate area on the web only (LOC-01.7), and the precedence (LOC-01.9).
Decision:
1. **No default origin.** "Use Bengaluru centre", the centre default and the banner "Showing results around
   Bengaluru — set your area" go (this supersedes DEC-015 §1, LOC-01.3's default, SCR-MC-02's "Skip – use Bengaluru
   centre" and 01's "default city centre banner"). With no origin the chip says "Choose your area", and a search
   asks for an area (the picker) before it shows results. Discovery is still never blocked by a refused permission:
   the area search and saved places need none (LOC-01.3).
2. **The IP approximate area is one way the origin is set, on the web and on the phone** (LOC-01.7 amended: the
   phone uses it too). It applies only while the user has chosen nothing (no choice this visit, no last used, no
   default saved place); any choice overrides it (LOC-01.9's order is unchanged). As before, the server looks the
   IP up per request in an offline database; it is never stored or linked to a user; the chip says "Approximate
   area: {locality} · Change" with the DB-IP credit. Outside Bengaluru or unknown: no origin (1).
3. **A state → district region picker** is approved as a later backlog item (ST-501), built when a second region is
   planned (ADR-14 §14.6); data placement per DEC-017.
Rationale / citations: owner decision, 2026-12-07. LOC-01.3, LOC-01.7, LOC-01.9, SCR-MC-02, ADR-14.
Affects: ST-024 (PR #27): web and Android drop the centre; the chip's "Choose your area"; Android's approximate area.
ST-035 and ST-036: with no origin, results ask for an area first; what crawlers see on the server-rendered search
and category pages (they have no location) is for the product owner at ST-035. ReqSec/01 LOC-01.3, LOC-01.7 and the
"No permission" row, ReqSec/02 SCR-MC-02, ReqSec/00 and 01's OD-02 rows, ReqSec/03 `IIpGeolocator` ("web" hint).
security-privacy: the phone's IP is now resolved the same way as the web's.
Revisit when: the region picker (ST-501) is built.

## DEC-015 "Use Bengaluru centre" is for this visit only; a saved place's name is 1–40 characters   (2026-12-07)
Status: APPROVED (by owner). §1 SUPERSEDED by DEC-016 (no centre at all), 2026-12-07
Question: (1) ST-024 kept a chosen "Use Bengaluru centre" as the last-used origin (LOC-01.8 keeps "the last origin
the user explicitly chose"), so a web visitor who picked it never saw the approximate area (LOC-01.7) again on that
browser, and with ST-035 would search from the centre rather than their IP area. Should it be remembered?
(2) SCR-MC-02 says a saved place's name is 1–30 characters; LOC-02.1, API-30.2 and the `custom_name` CHECK say 1–40.
Decision:
1. **The chosen centre is not remembered.** It is the origin for this visit only (web: the tab's session; Android:
   until the app is closed) and never becomes the last-used origin. Developer default, owner to confirm: a last-used
   origin kept from before stays as it was, so the next visit starts from it. With nothing kept, the next visit
   starts from the approximate area (web) or the centre with its banner (LOC-01.3).
2. **A saved place's name is 1–40 characters** (LOC-02.1, API-30.2, the DDL). SCR-MC-02's "1–30" is superseded. The
   number of places stays LOC-02.1's 10 per user.
Rationale / citations: owner decision, 2026-12-07. LOC-01.3, LOC-01.7, LOC-01.8, LOC-01.9, LOC-02.1, API-30.2,
SCR-MC-02.
Affects: ST-024 (PR #27): web `location.ts` and the picker; Android `location_store.dart` and `saved_places.dart`;
the tests and the coverage map. ReqSec/02 SCR-MC-02's validation line.
Revisit when: the region model changes (a city or district selector, ADR-14 §14.6).

## DEC-014 Bengaluru gazetteer from OSM, the service region, and how the location APIs answer   (2026-12-05)
Status: PROVISIONAL (developer, ST-021; for product-owner review)
Question: LOC-01.5 asks for a Bengaluru locality gazetteer with EN/KN names, aliases and centroids; LOC-01.6 for a
service boundary (OD-02: "BBMP + metro buffer"); LOC-01.7 for an IP approximate area. 03 fixes the endpoints'
shapes but not where the data comes from, how it is cleaned, how search ranks, or what the API answers outside
Bengaluru.
Decision:
1. **Service region `BLR`** = OSM's Bengaluru city boundary (relation 7902476) buffered by 10 km, simplified to 102
   points (≤ 54 m off the buffer): 2,169 km². Electronic City is inside; Nelamangala, the airport and Mysuru are
   not. Migration 0016 holds it as WKT, so tests and deploys need no OSM access.
2. **Gazetteer** = OSM `place=suburb|town|quarter|neighbourhood|locality|village|hamlet` nodes and areas inside
   `BLR` (Overpass, 2026-12-05; ODbL, attribution "© OpenStreetMap contributors" wherever localities are shown,
   ST-024). Cleaning: generic names ("Sector 2", "3rd Block", "1st Main") dropped; same-name places within 1 km
   merged (DBSCAN on UTM 43N), keeping the node, then the one with a Kannada name; other names and spellings kept
   as aliases, postcodes as `pincodes`. Result: **1,632 localities, 1,207 (74 %) with a Kannada name**. A Kannada
   name whose digits differ from the English name's is dropped (OSM's "Jayanagar 1st Block" is
   "ಜಯನಗರ ೩ನೇ ಬ್ಲಾಕ್", the 3rd). OSM's Kannada names are unreviewed: some are wrong (Richmond Town's is
   "ಮಿರ್ಜಾ ಇಸ್ಮೈಲ್ ನಗರ"); native review follows with the catalog's (DEC-012).
3. The six seeded localities from 0004 keep their ids, priorities and aliases and are matched to their OSM place;
   Majestic stays curated (OSM has no such place). Ids for new rows are fixed (`…-8001-…`) so re-runs and
   environments agree.
4. **New columns** on `taxonomy.localities`: `kind` (the OSM place type), `area_id` (the suburb or town a smaller
   place sits in, for telling same-named places apart: 5 "Vinayaka Layout"s) and `source_ref` (`osm:node/…`,
   unique). The area is the nearest suburb or town within 8 km, unless one within 8 km has a name the locality
   starts or ends with as a whole word ("12th Block Nagarbhavi" → Nagarabhavi). Suburbs and towns have no area.
5. **API-20.7 additions** (additive): each item also has `area` (name in `lang`, or null); `lang=kn` names in
   Kannada, falling back to English. Ranking: exact name/alias, then prefix, then trigram similarity (prefix
   matches tie on similarity), then OD-02 priority, then broader kind (suburb before village), then name. `%` and
   `_` match only themselves. Since ST-024 the search runs in memory: names compare after the category search's
   normalisation (NFKC, lower case, accents and zero-width joiners dropped), and the last ties go to the lower-case
   English name, ordinal, then the id in Postgres uuid order.
6. **API-20.8**: the locality whose polygon covers the point, else the nearest centroid, only when the point is
   inside `BLR`. Additive field `isInServiceRegion`; outside, `localityId` and `localityName` are null and the
   client shows LOC-01.6's notice. `lang` as above. A point off the globe → 400 `validation_failed`.
7. **New endpoint `GET /v1/geocode/approximate-area`** (guest, LOC-01.7): `{ locality: {id, name, centroid, area}
   | null, attribution: string | null }`. The suburb or town nearest the IP location, when that is inside `BLR`;
   else `locality` is null and the client uses LOC-01.3. `attribution` is the IP database's credit, which the chip
   shows (DEC-013). The web client calls it from the browser, never from SSR (the server would see its own IP).
   Mobile never calls it.
8. Both geocode endpoints send `Cache-Control: no-store`; neither stores or logs the point or the IP address
   (LOC-01.4, LOC-01.7). IPv4 clients seen as `::ffff:a.b.c.d` are looked up as `a.b.c.d`.
9. **DB-IP adapter**: the API memory-maps the newest `dbip-city-lite-YYYY-MM.mmdb` in
   `Adapters:IpGeolocator:DatabaseDirectory` and checks for a newer one hourly (one lookup checks; the others keep
   answering from the current file, so instances may differ by a month for up to an hour). The worker's daily job
   `adapters.ip-database-refresh` downloads the month's file when missing (404 until DB-IP publishes it: logged,
   retried next day), checks it is a DB-IP City database, and keeps the newest 2. The whole download has one
   deadline, 240 s, which must fit inside the job lease less a minute (the worker refuses to start otherwise,
   ARC-04.6). Each attempt writes its own partial file and asks not to overwrite, so the month's file is always one
   whole, checked file, even with two attempts at once; partial files over a day old are deleted. Both are on only when
   `Adapters:IpGeolocator:Provider` is `DbIp`; otherwise the fake (03 §1.7).
Rationale / citations: LOC-01.3–01.7, AC-LOC-01.7, API-20.7, API-20.8, ADR-13, 03 §1.7 `IIpGeolocator`, OD-02,
DEC-011, DEC-013.
Affects: migration 0016, `LocalityDirectory`, `LocationEndpoints`, `ItsNearby.Adapters` (DbIp), `Host.Worker`.
Follow-ups: 03 §3.3, §1.7 and §4 to fold in the columns, the adapter, the API additions and the new endpoint
(architect); ST-084 gives the API and the worker a shared volume for the IP database; `external_calls_total` and a
circuit breaker for the monthly download (with the OTP adapter's); polygons for localities (OSM areas are few;
centroids answer meanwhile); Kannada review.
Amended 2026-12-06 (**owner**): DB-IP Lite is city-level, so nearly every Bengaluru IP resolves to the same city
point and most visitors' chip reads "Approximate area: Richmond Town". Keep it: the city-level IP answer is used
as it is (not the LOC-01.3 banner instead), and the visitor can always change it from the chip ("· Change",
AC-LOC-01.7). ST-024 builds it that way.
Revisit when: product or a native reviewer rejects the cleaning or the region, OD-02 is settled, or admin locality
management (LOC-01.5 "admin-managed") lands.

## DEC-013 ST-021 split into backend and clients; DB-IP Lite for the web approximate-area hint   (2026-12-05)
Status: APPROVED (by owner: the split and the IP database)
Question: ST-021 holds the OSM gazetteer and the Bengaluru boundary, the IP approximate-area hint (LOC-01.7), and the
location picker on web and on Android: too much for one reviewable PR. And 03 §2 leaves the offline IP database
open (OD-04, "vendor/licence TBD").
Decision:
1. **Split** (owner). **ST-021** is the backend: the OSM locality gazetteer and the `BLR` service region (OD-02),
   locality search on it (API-20.7), reverse geocode with the outside-Bengaluru check (API-20.8, LOC-01.6), the
   approximate-area lookup (LOC-01.7, `IIpGeolocator`), and the perf warm-up the ST-023 review asked for before
   ST-021's first perf run. New **ST-024** is the clients: the location chip and picker on web and Android
   (SCR-MC-02, LOC-01.1–01.9, saved places stored locally for guests), using ST-021's APIs. Synced saved locations
   stay in ST-072.
2. **IP database: DB-IP "IP to City Lite"** (owner), CC BY 4.0: free, no account or key, a new file each month.
   Attribution "IP Geolocation by DB-IP" (linking db-ip.com) wherever the hint is shown (ST-024). The file is in
   MMDB format, read with the `MaxMind.Db` NuGet package (Apache-2.0), a new backend dependency. Lookups stay
   offline: never an external call per request (LOC-01.7).
Rationale / citations: LOC-01..01.9, LOC-02, SCR-MC-02, 03 §2 `IIpGeolocator`, OD-02, OD-04, DEC-011.
Affects: backlog ST-021 and ST-024, `Directory.Packages.props`, `ItsNearby.Adapters`, 05 §1 (third-party data
licences: ODbL for OSM, CC BY 4.0 for DB-IP).
Revisit when: DB-IP's licence or accuracy for Bengaluru proves unsuitable, or legal review (launch tracker) objects
to an attribution requirement.

## DEC-012 How the 08 §3 launch catalog is seeded: hierarchy, merged items and provisional profiles   (2026-12-05)
Status: PROVISIONAL (developer, ST-023: build defaults, admin-changeable later through OPS-01 / API-90.10; the
product owner confirms the mapping of the 08 §5 rules; a native speaker reviews the Kannada before launch, NFR-11)
Question: 08 §3 lists the catalog as prose. To seed it (DEC-011 §5): what is a category and what a sub-category,
which items merge, what happens to the four seeded roots, and which profile, attributes and freshness windows does
each 08 §2/§5 rule become?
Decision (migration 0015):
1. **Hierarchy (08 §1.3).** Each 08 §3 cluster's items are its root categories (depth 0). The items of a bold group
   in 3.5, of "Sarees" in 3.6, and the specialities listed under "Clinics & doctors" are sub-categories (depth 1).
   Examples in parentheses ("Fans (ceiling, table, …)", "High school (State, CBSE, …)") are aliases, not
   categories. Result: 375 categories, 263 roots in the 25 clusters and 112 sub-categories; OTHER stays empty.
2. **Merged items (DEC-011 §5).** One category in its first cluster, with the other name as an alias: driving school
   (3.5; also 3.10), gym (3.8; 3.19 "gyms & fitness centres"), bridal makeup (3.8; 3.14 "makeup artists"),
   catering (3.7; 3.14 "caterers"), pooja items (3.4; 3.15 "temple & pooja items"), eye clinics & opticians (3.9;
   3.13 "eyewear"), packers & movers (3.1; 3.20), courier & parcel services (3.16; 3.20), self-drive rentals (3.10;
   3.20 "bike & car rental"), and the 3.7 bakeries, cake shops and sweet shops (3.4 bakery, sweets & snacks). No
   category for the 3.26 items, loan agents (Q11) or pet sale and breeders (Q12).
3. **The four seeded roots** (home services, electrical & hardware, appliance repair, everyday retail) were
   clusters. They are deactivated, not deleted, so their ids never point at something else. Their five children
   keep their ids and become roots of their cluster; groceries becomes "Kirana & general store"
   (`kirana-general-store`) with "groceries" as an alias. Their icon keys are not carried over: the catalog has no
   icons yet. Their 0013 build-default profiles are deleted, so reactivating one would not bring an outdated
   profile back.
4. **Order.** `sort_order` is the catalog position: a root's is its cluster's sort order × 1000 + its position, a
   sub-category's is its parent's × 100 + its position. API-20.6 lists every cluster's roots at once and search
   breaks ties by sort order, so both follow the catalog (cluster, category, sub-category). The migration stops if
   a cluster has over 999 roots, a parent over 99 sub-categories, or the tree a third level: the encoding is built
   for 08 §1.3's two levels (a fourth would overflow `int`). It suits a seed only: before the admin console moves
   or adds categories (API-90.10) or a third level is needed, the snapshot orders by cluster sort order, then by
   position at each level, and `sort_order` goes back to a position within the parent.
5. **Profiles (08 §2, §5).**
   - Location type from the 08 §3 legend (SA → `SERVICE_AREA_ONLY`, HY → `HYBRID`, SF → `STOREFRONT`); products
     track stock, services and mixed categories don't.
   - Review dimensions: punctuality and price fairness for service-area and hybrid services (08 §2 plumber);
     teaching quality and punctuality for classes (08 §2).
   - Q2 doctors, hospitals, AYUSH: `MEDICAL_REGISTRATION`, prices only `STARTING_AT`, reviews on waiting time, staff
     behaviour and cleanliness; inherited by every speciality.
   - Q3 pharmacy: no stock tracking. Q5 real-estate agents: `RERA_REGISTRATION`; PGs and hostels restricted.
   - Q4 lawyers and notaries, Q11 banks and ATMs: directory only, no price types, reviews off, no promotions. Gold
     loan and money exchange the same, plus `RBI_REGISTRATION`.
   - Q6 home tutors: restricted (individuals from R1); tuition centres are not. The care and domestic-help
     categories take their cluster's restriction.
   - Q7 pre-schools, day care and crèches: allowed, a licence optional ("Licence verified" when given), so not
     restricted and no required credential, also in the restricted care cluster. Q6 covers individual carers,
     not centres.
   - Q8 spa and massage: storefront only, `TRADE_LICENCE`. Q9 home-made food: `FSSAI_REGISTRATION`.
   - Q10 astrology and vastu, Q13 RTO and documentation agents: restricted. Their moderation rule and the "Not a
     government office" label have no profile field; they are enforced where those features are built.
   - Q14 funeral services: no promotions, not restricted.
   - 3.16 is "restricted in part": its unmarked items (CA, accountants, architects, interior designers,
     translation, digital marketing, IT support, courier, security, manpower) are not restricted. Insurance agents
     are marked but have no 08 §5 rule, so they take the cluster's restriction. Vets (3.18) are allowed by Q12 and
     not restricted.
   - The credential codes are new (`MEDICAL_REGISTRATION`, `RERA_REGISTRATION`, `RBI_REGISTRATION`,
     `TRADE_LICENCE`, `FSSAI_REGISTRATION`); API-90.10 takes them from a fixed list (DEC-010 follow-up).
6. **Attributes (08 §2).** Silk, cotton and designer sarees: fabric (enum), weave (text), origin (enum: Mysore,
   Kanjeevaram, Ilkal, Molakalmuru, Banarasi, other), colour (text), occasion (enum); the draping service gets
   none. Every class group: age group, level and mode (group or one-to-one), all enums, which its sub-categories
   inherit. Batch timings are offer data (08 §4 G-3), not an attribute. Enum values are codes with no EN/KN labels
   yet; the provider forms (Epic 5/6) label them.
7. **Freshness (08 §2, 01 §5.4).** Stock on the 16 product categories of 3.4: fresh 2 days, reminder at 36 hours
   (expiry −12 h), hidden after 4 days. Price on the 13 class groups: fresh 90 days, reminder at 89 days (the
   default −1 day), hidden after 180 days. Hidden after twice the window (01 §5.4 STALE). Sub-categories have no row
   of their own: the freshness code (not built yet) must inherit from the parent (01 §5.4), else they fall back to
   the global rows (OD-07).
Rationale / citations: ReqSec/08 §1–§5, 01 §5.4, OD-03, OD-07, D025, DEC-010, DEC-011.
Affects: migration 0015, Taxonomy module tests, the perf series (the dataset band now covers every counted table),
08 §2/§3 wording (ST-086).
Revisit when: the native-speaker review of the Kannada, the admin taxonomy console (API-90.10, which also ends the
§4 `sort_order` encoding), a third category level, or the freshness engine (CAT-06/07) is built. The product owner
confirms: Q7 (centres not restricted), eyewear in the restricted health cluster with no stock tracking, pharmacy
with no stock tracking although OTC sales are allowed, and insurance agents taking the 3.16 cluster's restriction.

## DEC-011 Story order after ST-020: home shortcuts, then the catalog, then location; OSM gazetteer   (2026-12-04)
Status: APPROVED (by owner: the order, the split, the seed depth and the locality source) · PROVISIONAL (developer:
which 8 clusters are the shortcuts, admin-changeable)
Question: DEC-010 put the 08 catalog seed (ST-023) right after ST-020, but moving the seed to clusters-on-top makes
the web and Android homes list about 250 root categories. ST-022 (location picker + 8 home shortcuts) needs ST-021's
location logic, which doesn't exist yet. What order, and what does each story deliver?
Decision:
1. **Order: ST-022 → ST-023 → ST-021** (owner). This overrides the "first TODO story" working-order rule for these
   three stories.
2. **ST-022 is split** (owner). It now delivers the home's cluster shortcuts and the All-categories screens on web and
   Android (SCR-MC-03 grid, SCR-MC-12). The location picker (SCR-MC-02) moves to **ST-021**, built together with the
   location logic it is the screen for.
3. **Home shortcuts are admin-managed data** (08 G-4): `taxonomy.clusters.home_shortcut_rank` (1–8, unique, NULL = not
   a shortcut). `GET /v1/category-clusters?shortcuts=true` lists them in rank order, only those with a visible
   category, so the home never shows an empty shortcut. 02 SCR-MC-03 says "8 priority clusters" but lists 4; 08 G-4
   (8 admin-chosen) wins. **Build default (provisional):** the six 08 §5 Q15 recruitment clusters (Home services,
   Appliance repair, Electrical & hardware, Groceries & daily needs, Classes & learning, Clothing & textiles), then
   Vehicles & automotive and Beauty & wellness, the most frequent everyday needs outside those six. Admins change
   them later (API-90.10). When API-20.5 (`/v1/discovery/home`) is built, its `categoryShortcuts[]` reuses this data.
4. **Choosing a category opens Results with `categoryId`** (API-20.1); a category with sub-categories opens their list
   first. The Results page itself is ST-035.
5. **ST-023 seed depth** (owner): every category gets kind, EN/KN names, aliases and its behaviour profile; attributes
   and freshness windows only for the 08 §2 examples (sarees, classes, groceries stock). The rest is admin-managed
   later. Defaults for ST-023: an item 08 lists in two clusters ("also 3.19") is one category in its first cluster
   with an alias; the §3.26 blocked items, loan agents (Q11) and animal breeders (Q12) get no category.
6. **Locality gazetteer source: OpenStreetMap** (owner), for ST-021. The import must respect the ODbL: attribution
   on the website and app, and the derived locality database shared under the same licence if it is published. A
   cleaning pass maps OSM places to the names people use; Kannada names come from OSM `name:kn` where present, else
   drafted, and are reviewed by a native speaker before launch (NFR-11).
Rationale / citations: 08 §1.3, §2, §4 G-4, §5 Q15; 02 SCR-MC-02, SCR-MC-03, SCR-MC-12, SCR-WC-01; 03 API-20.1,
API-20.5; LOC-01.5; D025; DEC-010.
Affects: backlog order (ST-021, ST-022, ST-023), migration 0014, Taxonomy module, web and Android home, coverage map.
Revisit when: the admin console edits shortcuts (API-90.10), or API-20.5 is built.

## DEC-010 Taxonomy APIs and behaviour profiles (ST-020); the 08 catalog is seeded in its own story   (2026-12-04)
Status: APPROVED (by owner: the seed split and who drafts Kannada) · PROPOSED (product owner: the API shapes and
the profile model; architect reviews on the PR)
Question: ST-020 says "categories (clusters, aliases, behaviour profiles) and localities APIs, cached". 08 makes
the taxonomy admin-managed data with a behaviour profile per category, but 03 has no profile storage, no clusters
endpoint and no category search. 08 §3 lists about 364 categories; 9 are seeded. What does ST-020 deliver?
Decision:
1. **The full 08 §3 catalog is a separate story (ST-023)**, right after ST-020 and before search (owner). Claude
   drafts the Kannada names and aliases; a native speaker reviews them before launch (owner; 02 §2.1, NFR-11).
   ST-023 also moves the seed to the 08 §1.3 hierarchy (cluster → category): today's four root "categories" (Home
   services, Electrical & hardware, Appliance repair, Everyday retail) are really clusters. Clients must show
   clusters on the home screen (ST-022) before or with that change, or the home lists every root category.
2. **Behaviour profiles (08 §2, §5)** live in `taxonomy.category_profiles`: one platform-default row
   (`category_id` null, every field set, like `freshness_policies`) and optional per-category rows whose null
   fields inherit. A category's effective value comes from itself, then its ancestors, then (for `is_restricted`
   only) its cluster, then the default (08 §1.6). Fields: typical and allowed location types, allowed price types
   (empty = no prices shown, 08 §5 Q4/Q11), required credential (`NONE` = explicitly none), stock tracked,
   restricted, directory only (Q4/Q11), reviews enabled, review dimensions, promotions allowed. Freshness windows
   and attribute definitions keep their 03 §3.3 tables; attributes inherit by key (a child's definition replaces
   its parent's).
3. **APIs** (03 additions for ST-086):
   - API-20.6 keeps its item shape and gains `cluster?` (that cluster's root categories) and `q?` (1–60
     UTF-16 code units: a search within categories over English and Kannada names and every alias, at any depth,
     misspellings included; at most 20 results; SCR-MC-12). `parentId` with `cluster` is `400 validation_failed`.
     Amended 2026-12-05 (developer, from the ST-022 architect review; owner to confirm): the limit was "1–60
     characters"; it is **UTF-16 code units**, as .NET and the browser count. A Kannada letter is often 2–4 of
     them, so the web and Android boxes limit the query the same way (D013).
   - New `GET /v1/category-clusters?lang` → `{ items: [{ code, name, isRestricted }] }`: active clusters that have
     at least one visible category, in admin order. The All-categories screen (SCR-MC-12) and, later, the home
     shortcuts (ST-022) need cluster names.
   - New `GET /v1/categories/{id}?lang` → the category, its ancestors (breadcrumb), its effective profile and its
     effective attribute definitions. Unknown or hidden ids are `404 not_found`. Provider forms (Epic 5/6) and
     filters will use it.
   - A category is visible only when it, every ancestor and its cluster are active.
4. **Caching (ARC-01.4: in-process and Postgres, no Redis):** the API holds the whole taxonomy as one in-memory
   snapshot, reloaded after `Taxonomy:CacheSeconds` (build default 300 s, provisional), one reload at a time.
   Taxonomy GETs send `Cache-Control: public, max-age=<same>` so browsers and the CDN cache them too. Only the
   first load makes requests wait; during a later reload, and after a failed one, the last good snapshot is
   served, retried every `Taxonomy:ReloadRetrySeconds` (30 s, provisional). In a database outage it can be older
   than the TTL for as long as the outage lasts. Admin edits (API-90.10, later) will drop the local snapshot or
   reload it under the lock (marking it expired would keep serving the old one); other replicas catch up within
   the TTL.
5. **Localities:** API-20.7 keeps its shape, gains the same cache header and rejects `q` over 60 UTF-16 code units. The
   Bengaluru gazetteer itself (LOC-01.5: names, aliases, boundaries) is data for ST-021, whose source (OSM, BBMP
   ward maps or hand-curated) needs an owner decision.
Rationale / citations: ReqSec/08 §1–§5 (approved 2026-11-27), 01 §4.8, 02 SCR-MC-03/SCR-MC-12, 03 §3.3 and
API-20.6/20.7, ARC-01.4, LOC-01.5, D025, OD-03.
Affects: Taxonomy module, migration 0013, Host.Api, coverage map; ST-022/ST-023 ordering; 03 (ST-086).
Revisit when: the admin taxonomy console (API-90.10) is built (instant invalidation), or the catalog outgrows an
in-memory snapshot.

## DEC-009 Web sessions: the API sets the refresh token as an HttpOnly cookie   (2026-12-01)
Status: PROVISIONAL (developer, ST-013; architect and security-privacy review on the PR)
Question: 01 §1.3 puts the web refresh token in an `HttpOnly; Secure; SameSite=Lax` cookie, and 05 §2 asks for CSRF
protection and a CORS allowlist. Who sets the cookie: the API, or a Next.js route handler on the web origin?
Decision: **The API.**
- For `clientType: WEB`, verify (API-10.3) and refresh (API-10.4) put the refresh token in `__Secure-refresh`
  (HttpOnly, Secure, SameSite=Lax, `Path=/v1/auth/token/refresh`) and leave it out of the JSON body.
- A refresh with no body token uses the cookie, and only when `Origin` is in `Web:AllowedOrigins`. **This Origin
  allowlist stands in for the "CSRF tokens" of 05 §2** (ST-086 to align the wording). It is enough because:
  - only refresh reads the cookie, and the cookie's path limits it to that endpoint;
  - the cookie is host-only on the API host and SameSite=Lax, so cross-site requests don't carry it;
  - the JSON body forces a CORS preflight, and browsers always send `Origin` on cross-origin requests;
  - a forged refresh could only rotate the victim's own cookie, and its response can't be read.
- A refresh the cookie can no longer pass (401) expires the cookie; a refused origin (403) never does.
- Logout expires the cookie.
- CORS allows those origins with credentials, with a 2-hour preflight cache.
- The access token stays in the page's memory only.
Consequence for the web client: page loads and tabs share one refresh cookie, and two overlapping refreshes would
present the same token twice, which reuse detection (DB-01.2) answers by signing the user out everywhere. So the
web client refreshes **one at a time across tabs** (a `navigator.locks` lock) and shares the new access token with
the other tabs (BroadcastChannel). Acceptance check: two tabs opened at once both stay signed in. Signing out with an
expired access token refreshes first, because page script can't remove an HttpOnly cookie.
Rationale / citations:
- 05 §2 lists a CORS allowlist, so the browser calls the API directly.
- The API sees the real client IP for the per-IP OTP limits (DB-01.1) without trusting a web server as a proxy.
- It is one hop fewer.
- Web and API are same-site (itsnearby.app / api.itsnearby.app; localhost in development), so Lax cookies flow.
Affects: API-10.3/10.4 response (`refreshToken` is null for web clients; ST-086); Host.Api CORS; the web client
(ST-013); deploy config `Web__AllowedOrigins` per environment (ST-084: an empty list starts cleanly but makes every
web refresh 403, so the deploy smoke test must cover it).
Revisit when: web and API end up on different sites (SameSite=None and stronger CSRF), or a backend-for-frontend
is introduced.

## DEC-008 Account deletion runs right away; the data export is downloaded in the app for 7 days   (2026-12-01)
Status: APPROVED (by owner)
Question: ST-015 carries out the requests of API-10.10. 01 ID-05.1 only says "within 30 days". The DDL has a
CANCELLED status, but there is no cancel endpoint. When should a confirmed deletion run? And how does the user get
their export (ID-05.3)?
Decision:
1. **Deletion runs right away**, on the worker's next pass (minutes), with no grace period and no cancel. The fresh
   step-up OTP already guards against mistakes and account takeover. The user is anonymised as DB-01.4 describes:
   phone replaced by an `anon:` marker, name removed, status ANONYMISED. Their sessions, stored idempotent answers
   and export files are deleted. Consent records and the request itself are kept as the documented retention records
   (AC-ID-05.a). Signing in again with the same phone creates a new account.
   Amended 2026-12-01 (developer, from the ST-015 architect review; owner to confirm): **sign-in codes sent to the
   phone are kept** for their 24-hour security retention (05 §4), then purged hourly (ARC-04.8, ST-017). The SMS
   abuse limits count them (DB-01.1, T-01), so deleting them would let delete-and-sign-up-again reset the limits.
2. **The export is a JSON file downloaded in the app**: `GET /v1/me/data-exports/{id}` (signed-in owner only) for
   **7 days**, then it is deleted. There is no shareable link that could leak.
Rationale / citations: owner decision. DPDP erasure "without delay" and access rights (05 §4); ID-05.1, ID-05.3,
DB-01.4, AC-ID-05.a; security review S-2.
Affects: Identity (`identity.data_exports`; the `users` phone CHECK allows the marker); the worker hosts the job
runner (ARC-04.6) and Identity's jobs; web and Android settings screens (download, "deletion done"). ST-086: 03 §3.1
DDL changes, the new endpoint, and 02 ID-05.1 copy (no "Deletion requested on {date}" period).
Revisit when: legal review (OD-11) asks for a grace period, or exports carry media (move the file to object
storage).

## DEC-007 Deletion and export processing (ST-015) is next; rights handling joins the launch gate   (2026-12-01)
Status: APPROVED (by owner)
Question: The security review of ST-011 (S-2) found that deletion and export requests are accepted with a 30-day
`dueBy` (ID-05.1, OD-11), but nothing carries them out yet. When should ST-015 be built, and should "rights requests
completed within the SLA" be a launch go/no-go item? 05 §11 doesn't list it today.
Decision: **ST-015 is the next story** (after the consent gate, DEC-006). Launch readiness gains item **B4: deletion
and export requests completed within the SLA, with evidence**.
Rationale / citations: DPDP rights handling (05 §4, ID-05.1, ID-05.3, AC-ID-05.a); security review
`Docs/security/reviews/ST-011-ST-012.md` S-2.
Affects: backlog order (ST-015 before Epic 2), `Docs/launch-readiness.md` (23 items). ReqSec/05 §11 must add the
same item in ST-086, so the tracker and its source stay in sync.
Revisit when: never for the gate item. Priority only changes if a legal review changes the SLA (OD-11).

## DEC-006 Required consents are enforced by the server, as a default authorization gate   (2026-12-01)
Status: APPROVED (by owner)
Question: The account is created when the OTP is verified, before 18+, Terms and Privacy are recorded
(`PUT /v1/me/consents`). A client that skips that call (a minor, a modified client, a crash) holds a signed-in account
without consent (ID-02.0, LEG-02). Should the verify call carry the consents, or should the server gate signed-in
features until they are recorded?
Decision: **A gate.** Every signed-in endpoint requires TERMS, PRIVACY and AGE_18_PLUS, each granted for its current
policy version. Otherwise it answers **403 `consent_required`** (a new 03 §4.2 code), and the app shows the consent
screen. The gate is part of the default (fallback) authorization policy, so a new endpoint can't forget it.
Account management is exempt, endpoint by endpoint, never by route group: giving consent, profile and language,
sessions, logout, step-up, and deletion/export requests, so users can always consent, sign out or exercise their
rights.
Rationale / citations: ID-02.0, LEG-02 (under-18s guest-only), LEG-04 (re-consent after a policy change: a new
version makes the consents missing again, so the gate asks again); security review S-1. Verify-time consents were
rejected because they don't cover re-consent.
Affects: every signed-in endpoint outside account management; web and Android sign-in screens (ST-013/ST-014) handle
`consent_required`; 03 §4.2 gains `consent_required` (ST-086). Built in ST-016.
Revisit when: a consent type becomes required for only some features (e.g. AI_PROCESSING for AI imports). That
would need per-feature requirements, not a change to this default.

## DEC-005 After 2 failed OTP sends in a row, pause sending to that phone   (2026-11-29)
Status: APPROVED (by owner)
Question: When the first SMS of a sign-in fails, should the 503 include the challenge id so the app can resend it, or should the user request a new code? And how many failures before stopping?
Decision (approved): The user just requests a new code (the 503 carries no challenge id; a challenge that later fails on resend can still be resent). When a phone's **2 most recent challenges both ended in SEND_FAILED**, sending to that number pauses for **15 minutes** from the latest attempt. The client shows "SMS isn't working right now, try again later". Both values are in config (`Identity:Otp:SendFailuresBeforePause`, `SendFailurePauseMinutes`).
Amended 2026-11-29 (developer, from the architect review; **confirmed by owner 2026-11-29**): the pause answers **503 `dependency_unavailable` with `Retry-After`**, not 429, because it is a provider problem and the app must be able to tell it apart from the other limits (which stay 429). During a pause, `Retry-After` is the longer of the pause and any full limit window. `Retry-After` on a 503 is the signal ST-013/ST-014 rely on: present = paused ("SMS isn't working right now"), absent = one failed send ("request a new code").
Rationale / citations: owner decision; 01 §1.2 (gateway outage → friendly message, guest features unaffected); SM-01 (client may request new).
Affects: Identity OTP limits; web and Android sign-in screens (ST-013/ST-014). ReqSec/03 API-10.2 must add `503 dependency_unavailable` to its error set (resend can be paused or fail to send) in ST-086.
Revisit when: the real SMS vendor and the WhatsApp fallback (OD-05) arrive; switching channel may replace the pause.
Edge (developer, 2026-12-01, ST-017; owner to confirm): the pause reads the phone's latest challenges with no time
window, and challenges are purged after 24 h (05 §4). So a failure more than 24 h old counts towards the pause only
until the hourly purge removes it. Proposed: count only failures within 24 h, which makes it deterministic.

## DEC-004 Dapper and SQL for writes and migrations, instead of EF Core   (2026-11-29)
Status: APPROVED (by owner, 2026-11-29)
Question: ADR-03 says "EF Core 10 for writes and migrations, Dapper for hot reads". Since ST-001 the code has used forward-only SQL migrations (`infra/db/migrations`, `SqlMigrator`) and Dapper for the outbox. ST-010 writes all Identity data with Dapper.
Decision (proposed): Keep SQL migrations and Dapper for writes where the SQL is the point. Identity needs `SELECT … FOR UPDATE` row locks, transaction-scoped advisory locks for the abuse limits, and `ON CONFLICT` against a partial unique index. These are clearer and easier to test as SQL than through EF Core. EF Core stays available for modules whose writes are plain entity saves (provider, catalog), with migrations still in SQL so there is one schema history.
Rationale / citations: ADR-03; ARC-08.4 (forward-only migrations); 03 §3 DDL is normative and copied verbatim into the SQL migrations; DB-01.1 (atomic verify).
Affects: every module's data access, and the ADR-03 wording.
Revisit when: a module's writes become plain entity saves at scale where EF Core would remove real boilerplate; that needs a new ADR. ADR-03 carries an amendment note pointing here.

## DEC-003 Sign-in token and limit values where the documents disagree   (2026-11-29)
Status: PROVISIONAL (developer, per the ReqSec/06 precedence rule; owner to confirm in ST-086). Point 3 (up to 5 SMS per number per hour) APPROVED by owner, 2026-11-29.
Question: ST-010 found three conflicts.
1. Access token format: ReqSec/03 §1.4 step 5, ARC-02.6 and the `identity.sessions` DDL describe opaque, DB-backed access tokens. ReqSec/06 ADR-08 and 01 §1.3 say a 15-minute JWT.
2. Lifetimes: ReqSec/03 DB-01.2 says a 30-minute access token and a 60-day sliding refresh. 01 §1.3, 05 T-02 and 06 ADR-08 say 15 minutes, and a refresh of 30 days sliding and 90 days absolute.
3. OTP limits: ReqSec/05 T-01 says 3 per number per 15 min. ReqSec/03 DB-01.1 says 5 per phone per hour, 10 per day, 20 per IP per hour and 10 per device per hour.
Decision:
1. **JWT access token, 15 min** (06 overrides 01–05, and changing ADR-08 needs a new owner-approved ADR). The session row still stores the token's SHA-256 (`access_token_hash`). Logout revokes the refresh token, so the access token lives out its 15 minutes, as 01 §1.3 accepts ("within access token lifetime").
2. **Refresh 30 days sliding, 90 days absolute.** 01, 05 and 06 agree.
3. **The DB-01.1 and 01 §1.2 numbers, applied to sends:** a challenge and each of its resends counts as one SMS. The limits are 5 per phone per hour, 10 per phone per day, 20 per IP per hour and 10 per device per hour. After 3 locked challenges in 24 h, the phone is blocked for 1 h. Verify is limited to 10 per IP per minute. At most 5 SMS go to one number in any hour, which is still more than T-01's 3 per 15 min. All values are in config (`Identity:Otp`, `Identity:Sessions`).
4. **A locked challenge returns 429** (01 §1.2 `OTP_LOCKED`). 03 ID-02.2 instead says 401 `otp_invalid`, with 429 only after the IP threshold.
Rationale / citations: ReqSec/06 header ("This file overrides files 01–05"), ADR-08, 01 §1.3, 03 DB-01.1/01.2, 05 T-01/T-02.
Affects: Identity module, `identity.sessions`, every authenticated endpoint, web/mobile token handling (ST-013/ST-014).
Revisit when: ST-086 aligns the documents. ReqSec/03 §1.4, ARC-02.6, DB-01.2 and ID-02.2 need updating to match, or a new ADR is needed to switch to opaque tokens. The owner confirmed 5 SMS per number per hour (T-01's 3 per 15 min to be updated).

## DEC-002 Repository public for now; still no branch protection   (2026-11-29)
Status: APPROVED (by owner)
Question: The owner made the repository public (no GitHub Pro for now). That makes branch protection free. Should it be turned on while public? Should commits use the GitHub no-reply email instead of a personal one?
Decision: The repository stays **public until development is done**, then goes private again. Branch protection stays **off** (DEC-001 still applies: never merge on red). The commit email stays unchanged.
Rationale / citations: owner decision. The history was checked for secrets before it went public: none found, only dev-only placeholder credentials. Anything pushed while public stays public, because forks and clones keep it.
Affects: everything pushed from now on, including ReqSec and the product docs. CI now uses `permissions: contents: read` (ST-006).
Revisit when (make the repository private, at the first of these): before ST-084 (staging infra); before committing anything business-confidential (lawyer feedback, vendor contracts or pricing, partner data); at the latest when launch-readiness work starts (ST-085) and before any public announcement or store listing.
Answered 2026-12-31: just before the first public announcement or store listing (DEC-115).

## DEC-001 No branch protection on `main` for now   (2026-11-29)
Status: APPROVED (by owner)
Question: GitHub returns 403 for branch protection on a free private repository ("Upgrade to GitHub Pro or make this repository public"). Should we pay for GitHub Pro, make the repository public, or go without protection?
Decision: Go without enforced branch protection for now. Working rule instead: **never merge a PR whose CI is red**, and never push directly to `main`; every change goes through a PR with architect review.
Rationale / citations: ARC-08.3 (CI gates), backlog Definition of Done §2 and §4. A public repository would expose the codebase; Pro is not yet needed with a single developer.
Affects: ST-006 (branch-protection part dropped from its scope), every PR merge.
Revisit when: a second person gets write access, or staging deploys run automatically from `main` (ST-084), whichever comes first.
