# ST-112: rentals in search results and in a shop's list

RENT-06 to RENT-08, INV-02, INV-03, INV-06, DEC-088. Builds on ST-110 and ST-111. The owner approved the screens on
2026-12-25.

## 1. What a customer reads

- **Search card:** the rent, whether the rental can be had, and one line with the shortest rental and the papers to bring.
  The deposit stays on the item's page. A rental doesn't also say "Provider confirmed": that label is about stock.
- **Shop's list:** each rental's availability beside its rent.

Both use the words of the item's page (`lib/rental-text.ts`).

## 2. Read when the page is answered, not indexed

Search asks Catalog for the page's rentals (`IRentalCardSource`) after it has ranked them. A copy in the search index could
still say "available" after the 5 days ended (INV-06). Rejected: indexing `rental_confirmed_at` and working the state out in
Search, which would state ST-111's rule a third time.

- It is the third read of a page, after the branches and the prices. They run one after the other, so a search still holds
  one connection at a time (DEC-025).
- A page with no offer in a rental category sends no query.
- An offer that stopped being public, or left the rental categories, since it was indexed has no rental line.

## 3. Order and filters

Nothing about availability reaches the ranker, so the order is the same (INV-02, RENT-08). There is no "Available now"
filter (DEC-088).

## 4. Left to another story

RENT-06 also names the registrations a category requires. No rental category requires one yet: those rules, and showing them
on the profile, are ST-064's, after the lawyer's review (C1).

## 5. Android (added on 2026-12-25)

The first pull request (#218) built the web's cards only, while the backlog said `IN_TEST`. Android's search card now says
the same (`rental_text.dart`), with two things of its own:

- **The price has its unit** ("₹400 / day"), for every offer. Android showed "₹400", which for a rental reads as a price.
- **A page kept for offline** (up to 24 hours, OD-13) shows "Availability not recently confirmed" for every rental: what was
  true when it was kept may have ended (INV-06). What the shop asks for stays.

A shop's list of offers isn't on Android yet; that is ST-066's.

## 6. Rolling deploy

No migration. `rental` on a search card and `availability` on a shop's list are new optional fields: an older web ignores
them, and the new web reads their absence as "no rental line".
