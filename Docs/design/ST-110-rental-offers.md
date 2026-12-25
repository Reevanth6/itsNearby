# ST-110: rental offers

RENT-01, RENT-02, DEC-075, DEC-085. The owner approved the screens on 2026-12-25: the owner's form, the customer's page
and the standee's words. One rent per item; four categories (self-drive, furniture and appliances, costumes, event
equipment). Availability is ST-111, the search card ST-112, PG and co-living ST-114.

## 1. Where it is kept

No new column and no new endpoint.

| What | Where | Why |
|---|---|---|
| The rent | `price_amount` with `price_unit` `hour`, `day`, `week` or `month`; `STARTING_AT` when it can be more | 08 G-1 already shows "₹400 / day", keeps its history and confirms it; the price filter compares amounts only, as for every unit |
| Shortest rental, deposit note, what to bring | seven offer attributes `rental_*` (migration 0070), none required | the attribute rules already check, store, copy, confirm and return them |

Rejected: columns on `catalog.offers` (four layers each, for four categories), and a rental table (a second write in every
offer's transaction).

**A category is a rental when it defines `rental_min_period`.** The API, the form, the page and the standee all read that
one fact, so another rental category is a migration row. The four take only `FIXED` and `STARTING_AT`: "per hour" is a
unit here, as the other periods are.

## 2. Rules (`RentalRules`)

- The rent's unit is one of the four periods (`required`, `invalid`).
- The shortest rental is a whole number from 1 to 999, with its period; one without the other is `required`.
- The texts take no phone number, email or link, as every attribute text.
- The terms aren't in the search text: "day" and "true" would match every rental.

## 3. Screens

- **Form:** in a rental category the price becomes "Rent" (period, amount, "This is the lowest rent"), with the shortest
  rental and the deposit; then "What the customer must bring". Editing keeps each part under the stamp that confirms it, so
  there the shortest rental and the deposit sit with the service details.
- **Page:** "Renting this" after the price, then "Rented by". "Paid to the shop, not through StepNear" follows a deposit
  (INV-01). A closed business shows no terms, as it shows no price.
- **Standee:** "Scan for rental prices" when every category is a rental.

## 4. Rolling deploy

The migration only adds rows and narrows the price types of four categories. Until the new web is up, the old form shows the
seven details as plain fields; a rent without a period is then refused by the new API with `priceUnit`, which that form draws.
Offers made earlier in these categories stay as they are, and are asked for a period at their next save.
