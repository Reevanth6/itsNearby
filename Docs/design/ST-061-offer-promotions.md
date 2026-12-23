# ST-061: offer promotions with expiry

Status: **revised after the reviews of 2026-12-22 (§14); the owner took §13's recommendations on 2026-12-23
(DEC-070).** It comes after ST-066 (DEC-069). Before code, the architect confirms this revision. A rule that rests on
an answer is marked (Q*n*).

Sources: CAT-07, CAT-07.1, 01 §5.4; 02 SCR-MC-08, SCR-WP-09, SCR-WP-10 (the "Promotion" field); 03 §3.7
(`catalog.promotions`), API-21.1 to API-21.3, API-50.3, API-50.9, ARC-04.8; 08 §2, §5 Q4, Q11, Q14; V2-LIF-03.1.
Builds on `ST-060-offers.md` ("060" below) and `ST-053-provider-dashboard.md` §38 to §45.

A promotion is a provider's time-bound deal on one of its offers: "Diwali sale, ₹1,999 until 30 November". It is not a
coupon (V2-CPN-10) and not sponsored placement.

## 1. What exists today

- **Offers** (ST-060): writes lock business → branch → offer, bump the offer's `version` and write `OfferingChanged`
  in the same transaction. `v_public_offers` is the one public visibility rule and filters on `valid_until` when read.
- **Price history:** `catalog.offer_price_history` is append-only, holds every price an offer had, and is kept.
- **Nothing for promotions:** no table and no endpoint. ST-060 left them to this story (060 §11, §19).
- **Taxonomy** has `category_profiles.are_promotions_allowed` (0013, 0015: off for Q4, Q11 and Q14) and serves it in
  the category detail. `CategoryRules`, which the offer rules read, doesn't carry it.
- **Where customers see offers:** search result cards only. API-21.1 to API-21.3 answer with offer cards, but neither
  the web profile nor the apps draw them. ST-066 builds those screens first; p2 then adds the deal to them too.
- **Where providers edit offers:** the web list and editor (ST-053 slice e). Android provider mode has no catalog.

## 2. Where the documents disagree, and what this design follows

03's names are used throughout: `promoPriceAmount`, `promo_price_amount`, `discount_percent`.

| Topic | Documents | This design |
|---|---|---|
| Title length | 01 §5.4 and 02 SCR-WP-10: ≤ 80. 03 DDL: 3–120 | 3–80 |
| Is a price or percent required? | 01 and 02: optional. 03 DDL: exactly one | At most one (Q2) |
| Percent | 03: `numeric(5,2)` | Whole numbers, 1–99 |
| Stored status | 03: a `status` moved by a 5-minute job (ARC-04.8) | Derived from the clock; only the cancellation is stored |
| `branch_id` | 03 has it | Left out: the offer says it, and a copy could disagree |
| `startsAt` | 03: required | Optional; missing means now |
| `Idempotency-Key` | 03: all three verbs of API-50.9 | POST only; PATCH and DELETE take `If-Match`, as offers do |
| After the end | 01: hidden, or shown "Expired" | Hidden from customers; the provider sees "Ended" |

**Derived status: accepted by the architect.** A stored one is wrong for up to five minutes at each end, and CAT-07.1
says *never*. It is in DEC-070, with 03's DDL and ARC-04.8 for ST-086.

## 3. Data model

**p1's migration** (additive, `lock_timeout = '5s'`, as 0060):

```sql
CREATE TABLE catalog.promotions (
  id uuid PRIMARY KEY,
  offer_id uuid NOT NULL REFERENCES catalog.offers(id) ON DELETE RESTRICT,
  title text NOT NULL CHECK (char_length(title) BETWEEN 3 AND 80),
  title_kn text CHECK (char_length(title_kn) BETWEEN 3 AND 80),
  promo_price_amount numeric(12,2) CHECK (promo_price_amount > 0),
  discount_percent smallint CHECK (discount_percent BETWEEN 1 AND 99),
  starts_at timestamptz NOT NULL,
  ends_at timestamptz NOT NULL,
  cancelled_at timestamptz,
  -- [std] columns and the touch_row trigger
  CONSTRAINT ck_promotions_window CHECK (ends_at > starts_at),
  CONSTRAINT ck_promotions_one_deal CHECK (num_nonnulls(promo_price_amount, discount_percent) <= 1),
  CONSTRAINT ex_promotions_window EXCLUDE USING gist
    (offer_id WITH =, tstzrange(starts_at, ends_at) WITH &&) WHERE (cancelled_at IS NULL)
);
CREATE TABLE catalog.promotion_history (          -- append-only: what customers were shown, and by whom
  id uuid PRIMARY KEY,
  promotion_id uuid NOT NULL REFERENCES catalog.promotions(id) ON DELETE RESTRICT,
  change_kind text NOT NULL CHECK (change_kind IN ('CREATED','CHANGED','CANCELLED')),
  title text NOT NULL, title_kn text, promo_price_amount numeric(12,2), discount_percent smallint,
  starts_at timestamptz NOT NULL, ends_at timestamptz NOT NULL,
  actor_user_id uuid,                             -- nulled after the retention, as the price history's
  occurred_at timestamptz NOT NULL
);
```

- **State, from the row and one moment:** CANCELLED if `cancelled_at` is set, else UPCOMING before `starts_at`, ENDED
  from `ends_at` on, else CURRENT. The window is half open: `[starts_at, ends_at)`.
- **One open promotion per offer** (UPCOMING or CURRENT; Q3). An index can't test the clock, so the write checks it
  under the offer's row lock. The exclusion constraint is the backstop: never two CURRENT at once.
- **What a customer was shown** at any moment is the history's row plus the offer's price history. Neither alone is
  enough, as a percent deal depends on the regular price.
- **Guards, in triggers that read the data** (as 0056's): on `promotions`, an UPDATE after the start can change only
  `ends_at` and `cancelled_at`; a DELETE needs the offer itself to be purgeable, or the promotion to be over (90 days
  ago, or 30 if it was cancelled before it started) and the offer never suspended. `promotion_history` refuses every
  UPDATE but nulling an old actor. TRUNCATE is refused on both.

**p2's migration** adds the search columns (§9).

## 4. The rules of a promotion

| Rule | Refused with |
|---|---|
| The category allows promotions and offers | 422 `promotions_not_allowed` |
| Create and change: the business is VERIFIED and MANAGED, so not a draft's creator | 422, as publish |
| No other open promotion on the offer | 409 `conflict`, field `promotion` |
| At most `MaxPromotionsPerOffer` made in 30 days (10, provisional), counted under the lock | 422 `promotion_limit_reached` |
| At most one of `promoPriceAmount` and `discountPercent`; neither on a QUOTE offer | 400 `only_one`, `price_forbidden_for_quote` |
| `promoPriceAmount` only when the offer has one amount, not a range | 400 `not_allowed` |
| The deal, once computed (§5), is above zero and below the regular price, at both ends of a range | 400 `not_lower` |
| The deal is below the **lowest regular price in effect in the last 30 days** (provisional), from the price history (Q5) | 400 `not_below_recent_price`, with that amount |
| `startsAt` not before today in IST, stored as the later of it and now; at most 90 days ahead | 400 `out_of_range` |
| `endsAt` is a last day's end (23:59:59 IST, D-E14), after now, at most 90 days (provisional) from the **stored** start, and not after the offer's `validUntil` | 400 `out_of_range` |
| Both titles: the offer title's rules (`OfferTexts`), and **no price or percent in words** (Q6) | 400 `price_in_title` |

**No prices in titles.** "Only ₹499" or "90 % off" would skip every check above and put a number on a QUOTE offer. After
NFKC, a title is refused when it has ₹, Rs, INR or `/-` by a number, a number by `%`, "percent" or "off", or the Kannada
forms, in Latin or Kannada digits. "24-hour service" and "3 blades" pass.

**A started promotion is fixed.** Once CURRENT, only `endsAt` can change. For a title-only promotion the title *is* the
deal, so the titles are fixed too.

**The regular price while a priced promotion is CURRENT** (Q8): it can be confirmed or lowered, not raised, and its
type can't change (422 `promotion_running`). The provider ends the promotion first.

**A promotion never confirms a price** (CAT-06), and writes no price history: the offer's own price did not change.

**What each verb takes:**

| | DRAFT, PUBLISHED, PAUSED | EXPIRED | SUSPENDED | Orphaned listing's staff |
|---|---|---|---|---|
| POST, PATCH | Yes | 422 | 422 | 422 |
| DELETE | Yes | Yes, or a renewal would revive it | 422: evidence | Yes, as pause |

An ENDED or already cancelled promotion answers 422 to PATCH, and DELETE answers as it is and writes nothing.

## 5. When customers see it

**One pure function in `Catalog.Contracts`**, `OfferPromotions.ShownAt(promotion, offerFacts, moment)`, as
`OfferFreshness` is. The public cards, the search cards and the provider's `notShown` all call it, with one moment per
answer. `v_public_offers` does not change: a join there would run for a branch's 1,000 offers before the page's limit.

A new view, `catalog.v_public_offer_promotions`, gives the promotions not cancelled and not over, **with their windows**,
read by the page's or the batch's offer ids in one query. Search indexes from it, so an upcoming one is already in the
document when it starts.

It is shown when all hold; else the first that fails is the provider's `notShown`:

| Condition | `notShown` |
|---|---|
| The offer is public | `OFFER_NOT_PUBLIC` |
| The business is MANAGED, and the promotion was created after `management_changed_at` | `MANAGEMENT_CHANGED` |
| The category allows promotions **now** | `CATEGORY_NOT_ALLOWED` |
| CURRENT at the moment | (its state says so) |
| The offer's price isn't STALE (Q4); not asked of a title-only one on a QUOTE offer | `PRICE_NOT_CONFIRMED` |
| The computed deal is above zero and below the regular price | `PRICE_NOT_LOWER` |

A promotion from before a change of management counts as over: it is never shown, and doesn't block the new owner's.

**The deal is computed only there.** A percent: `amount × (100 − percent) / 100` to the paisa, half away from zero, at
both ends of a range. Rounding to the rupee was wrong: ₹9.60 at 1 % became ₹10.

## 6. API

**Provider** (permission `catalog.offer.edit`; `no-store`; the 64 KiB body and the provider write limits apply):

| Endpoint | Request | Answer |
|---|---|---|
| `POST /v1/provider/offers/{id}/promotions` | `If-Match`, `Idempotency-Key`; `{title, titleKn?, promoPriceAmount? \| discountPercent?, startsAt?, endsAt}` | 201 `ProviderOfferDto` |
| `PATCH …/promotions/{pid}` | `If-Match`; the fields to change | 200 `ProviderOfferDto` |
| `DELETE …/promotions/{pid}` | `If-Match` | 200 `ProviderOfferDto`; cancelled, the row kept |

- **Access first:** the offer's check runs before the `Idempotency-Key` is read, as a confirm's does, so someone who
  lost the role gets 404, never a stored body. `{pid}` is looked up with its offer; an unknown one and another offer's
  give the same 404.
- **`If-Match` is the offer's version**, checked before anything else: of two creates at once, the second gets 412. Each
  write touches the offer row, so its version grows, and every answer sends the `ETag`.
- **Events:** `OfferChanges.Between` compares offer rows and would find nothing, so the promotion is passed in: one
  `OfferingChanged` with `promotion` for each write on a published offer, none on a draft.
- `ProviderOfferDto` gains `promotion?`: the open one, else the last that ended or was ended while CURRENT:
  `{id, title, titleKn, promoPriceAmount?, discountPercent?, startsAt, endsAt, state, notShown?}`.
- API-50.3 gains `hasPromotion=true` (an open one).

**Public:** `OfferCard` **and** `OfferDetailDto` (its own record) gain `promotion?`: `{title, price?: {amount,
maxAmount?}, discountPercent?, endsAt}`, only while §5 holds. No id, no actor, no start, nothing upcoming.

## 7. The provider's screens (web)

- **Edit page only: a second form, below the main one** and its Save and Cancel, with its own heading, error summary and
  "Save promotion". Not inside "Price": a form can't hold another, and "Save changes" would seem to cover it. The Price
  group links to it. The create page says a promotion can be added after saving.
- **Nothing typed is lost.** The leave guard covers both forms. "Save changes" with an unsaved promotion saves, stays on
  the page, says "Changes saved. Your promotion isn't saved yet" and moves focus to the promotion.
- **One version, two drafts.** All writes share one sending flag. A promotion's answer is the new base and the main
  draft is kept, as after a confirm, so the next Save gets no 412. After a main 412, the promotion's draft is rebased
  too, with its own "Changed elsewhere" flag. A lost answer or a replay reads the offer again first. With an unsaved
  price edit, the section says it uses the saved price.
- **Days, not times:** the first day's start and the last day's end in IST.
- **Every state in words:** UPCOMING, CURRENT, ENDED, each `notShown` with what to do, an offer not published ("Starts
  on {date}, once this is published"), a category that no longer allows promotions, read-only rights, and ended while
  editing. UPCOMING offers "Cancel promotion", CURRENT "End it now", both in a `ConfirmSheet`.
- **After a write:** focus goes to the section's heading, and the page's status region says the result.
- **The list:** "Promotion until {date}", "Promotion from {date}" or "Promotion not shown to customers", and the filter.

## 8. The customer's card (search results, web and Android)

- **In this order, each on its own wrapping line:** the deal price, the regular price, the promotion's title, "Offer ends
  30 Nov". The deal has the regular price's type, unit and minimum hours ("Starting at ₹239 / month"). A title-only
  promotion leaves the price line as it is.
- **The regular price reads "Without this offer ₹2,499"** (Q7), in words, never by a strike-through alone. "Confirmed
  yesterday" stays beside it: the provider confirmed that price, not the deal.
- **The spoken label** (`aria-label`, Android `Semantics`) says the same facts in the same order.
- **It disappears on time.** The API is right to the second, but web guest reads are cached for 5 minutes, and Android
  keeps results for up to 24 hours. So each client hides the deal once `now >= endsAt`: when drawn, on a timer while
  open, on focus and on resume. It then draws the regular price it already has. Nothing cached or in JSON-LD carries a
  deal price.
- The end date is formatted in IST, not the phone's zone. With no Kannada title, the English one is marked `lang="en"`.
- Android's `CardPrice` has no maximum, unit or minimum hours yet; p2 adds them.

**The copy**, with the UX review's changes, English and Kannada, goes into p2's and p3's plans. The Kannada is a DEC-031
draft for ST-106's reader.

## 9. Search

- `search_documents` gains the open promotion's titles, price, percent, window and `created_at`, with no index. The card
  mapper alone reads them, never `CandidateColumns` (060 A-13), and calls §5's function.
- **One row for both prices:** the price type and amounts are read in the same query as the promotion, so a price change
  between two statements can't pair a deal with another price.
- `SearchCards.WithBranch`, which already corrects a stale document from the live profile, clears the promotion too.
- `OfferingChanged.changedFields` gains `promotion`.
- **Ranking, the price filter and the price sort keep the regular price** (Q1). Promotion titles are in
  no search text, suggestion or log: "Diwali sale" finds nothing.
- `perf/run.sh` with `--rates` on the 5-lakh baseline, before and after.

## 10. At the same moment, on failure, and in a deploy

- **Locks:** business → branch → offer → promotion. The architect traced it: no cycle, and touching the offer row
  changes no confirmation.
- **A promotion against a price change:** both take the offer's lock and version; one gets 412.
- **It ends while being edited:** the write reads one moment under the lock; ENDED answers 422.
- **A rolling deploy is not safe by itself.** The old indexer's upsert doesn't name the new columns, so it **keeps** old
  values: a deal cancelled during the deploy would stay in search. So `Catalog:Promotions:IsEnabled` is off by default,
  and refuses POST and PATCH until every p2 worker runs. The runbook rebuilds the OFFER documents before it is turned
  on, and after any rollback.
- **Offer paused, expired, suspended or removed:** the promotion leaves public view with it, and returns if the offer
  does and its window still runs.
- **Copy to branches (API-50.11):** not copied. A copy is a draft whose price is unconfirmed.
- **Purge:** its own `PurgePhases` step with a supporting index: histories, then promotions, before the offers. A
  promotion that ran is kept `HistoryRetentionDays` (365), one cancelled before its start 30 days, and every promotion
  of an offer that was ever suspended is left.

## 11. Security and privacy

- **Deceptive prices** (Consumer Protection Act 2019): the check against recent prices, no prices in titles, the fixed
  deal, no raise while it runs, a label that claims nothing unchecked, and a history of what was shown. **Not** checked:
  whether anyone paid the regular price. ST-071's reports are the remedy.
- **Not prevented:** ending a promotion and starting the next at once, so a sale can in effect always run. The recent
  price check keeps such a deal real; a waiting period would also punish correcting a mistake, as a started deal can't
  be edited (Q10).
- Actor ids are pseudonymous after account deletion, never in an answer, and nulled after the retention. Added to 05
  §4's inventory (ST-086). Logs hold ids and codes, never a title or an amount.

## 12. Slices and tests

Each slice has its security and architect reviews (UX for p2 and p3), 100 % coverage, seen-failing tests and its PR.

| Slice | Contents |
|---|---|
| p1, backend | The migration and triggers, §4, §5's function and view, API-50.9, the DTOs, the filter, the category flag in `CategoryRules`, the purge. The setting is off |
| p2, search and customers | The document columns, the search card, the web and Android cards, a perf run, the runbook |
| p3, provider web | The editor's section, the list's lines and filter; then the setting on |

Acceptance criteria (beyond a case per row of §4's tables):

- **AC-1 (CAT-07.1):** one second before and at `endsAt`, and at `startsAt`, the public and search cards are right with
  no job run in between.
- **AC-2:** each `notShown` reason, and that customers then don't get the promotion.
- **AC-3 (CAT-06):** a promotion write leaves every confirmation and the price history as they were.
- **AC-4:** the ranking, price-filter and price-sort fixtures give the same order with and without promotions.
- **AC-5:** a QUOTE offer's promotion has no number in the card or in JSON-LD, and a title with "₹499" or "50 %" is a 400.
- **AC-6:** when its category stops allowing promotions, or the offer moves to one that does, no public answer shows it.
- **AC-7:** with an unsaved promotion, saving the main form or leaving loses nothing without a question.
- **AC-8:** with an unsaved price edit, a saved promotion keeps the draft, and the next Save gets no 412 from it.
- **AC-9:** a kept or open page past `endsAt` shows the regular price when next drawn, focused or resumed.
- **AC-10:** after unmanage, reclaim and a price confirmation, the old promotion stays hidden and the new owner can add one.
- **AC-11:** a price raised and then "discounted" back is refused.
- **AC-12:** ₹9.60 at 1 %, ₹4 at 10 % and ₹0.40 at 99 % are right to the paisa or refused.
- **AC-13:** a screen reader hears both prices, named, and the end date.
- Races: two creates; a create against a price PATCH; an edit against the end. The 404 matrix, and a replay after the
  role is lost. Direct UPDATE and DELETE of evidence raise. axe on the section's states in both languages.

## 13. Questions for the owner (answered in DEC-070: each as recommended)

| # | Question | Recommendation |
|---|---|---|
| Q1 | Do "lowest price first" and the price filter use the promotional price? | **No, for R0.** Simpler and steady. The cost: a ₹1,999 deal on a ₹2,499 fan is missing under "up to ₹2,000" |
| Q2 | May a promotion have only words ("Free installation this week")? | **Yes.** 01 and 02 allow it, and services need it |
| Q3 | One open promotion per offer, or several planned ahead? | **One.** The next can't be set up until this one ends |
| Q4 | Hide a promotion while the price isn't recently confirmed? | **Yes.** A discount on an old price misleads |
| Q5 | Refuse a deal that isn't below the offer's lowest price of the last 30 days? | **Yes.** It stops raising a price to "discount" it back |
| Q6 | Refuse prices and percents written in the title? | **Yes.** They would skip every price check |
| Q7 | Label the regular price "Usual price" or "Without this offer"? | **"Without this offer".** It is true without a check |
| Q8 | May the regular price go up while a promotion runs? | **No.** End the promotion first |
| Q9 | Are promotions in R0, on search cards only, and which story draws offers on the profile and the offer's own page (SCR-MC-08)? No story owns that today | **Yes, R0, on search cards**, and a **new story** for the rest |
| Q10 | Require a gap between two promotions on an offer (the security review suggests 7 days)? | **No, for R0**: Q5 keeps deals real. Ask the lawyer with the launch review, with how long the evidence must be kept |

## 14. The reviews (2026-12-22)

Architect: APPROVE WITH CHANGES (A-1 to A-19). Security: APPROVE WITH CHANGES (S-1 to S-14). UX: changes needed (U-1 to
U-11). Product owner: changes needed (P-1 to P-8).

| Finding | Where it went |
|---|---|
| A-1: the view couldn't feed search, and cost a join per offer | §5: one function, one narrow view |
| A-2: a rolling deploy could keep a cancelled deal in search | §10: the setting, the rebuild |
| A-3, S-3, P-1: the category rule was checked only on write | §5, AC-6 |
| A-4, S-2: a former owner's deal could come back | §5, §9, AC-10 |
| A-5, S-10, P-6: rounding | §5, AC-12 |
| A-6, S-9: a back-dated start | §3, §4 |
| A-7: no event, and no promotion on the offer detail | §6 |
| A-8, A-11, S-6: the row was no evidence | §3, §4, §10 |
| A-9, A-10, A-12 to A-19 | §9, §6, §4, §2, §4, §3, §7, §6, §8, §1 |
| S-1, U-2, A-18: cached and kept pages past the end | §8, AC-9 |
| S-4, P-2: prices in titles | §4, Q6 |
| S-5, P-3: made-up regular prices and endless sales | §4, §11, Q5, Q7, Q8, Q10. **The gap is not taken**: the reason is in §11, and the owner decides |
| S-7: unbounded rows | §4, §10 |
| S-8, S-11 to S-14 | §4, §6, §9, §6, §5 |
| U-1, U-3, U-4: the second form | §7, AC-7, AC-8 |
| U-5, U-6, U-9, U-10: the card | §8, AC-13 |
| U-7, U-8, U-11: states, the list, focus | §7 |
| P-4, P-8: scope | §1, Q9 |
| P-5, P-7 | §2, §9 |
