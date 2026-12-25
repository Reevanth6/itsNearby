# ST-111: whether a rental can be had now

RENT-03, RENT-04, INV-06, DEC-086. Builds on ST-110. The owner approved the screens on 2026-12-25. The search card is
ST-112; blocked dates are left out (DEC-086 item 4).

## 1. What is stored, and what is read

`catalog.offers` gains what the owner last said and when (migration 0071): `rental_status` (`AVAILABLE`, `FROM_DATE`,
`UNAVAILABLE`), `rental_available_from` and `rental_confirmed_at`. What it means now is worked out at each read and never
stored (SM-05), by one rule (`RentalAvailability.StateOf`):

| Said | Reads as |
|---|---|
| `AVAILABLE`, up to 5 days ago | `AVAILABLE`, with when it ends |
| `AVAILABLE`, longer ago; or nothing | `NOT_CONFIRMED` |
| `FROM_DATE`, before the date in India | `FROM_DATE` |
| `FROM_DATE`, from the date on | `DUE_BACK`, never available by itself |
| `UNAVAILABLE` | `UNAVAILABLE`, however old |

- What was said before the business's current management, or of a business nobody manages, reads as `NOT_CONFIRMED` (S-9).
- There is no "may have changed" state in between, as prices and stock have: an old "available" sends a customer on a wasted
  trip.
- The 5 days are a row of `taxonomy.freshness_policies` (field `AVAILABILITY`), beside the price, stock and details windows,
  so a category can have its own without code.

## 2. How it is said

`POST /v1/provider/offers/{id}/confirm` (API-50.6) takes a fourth field, `AVAILABILITY`, with `availability` and, for
`FROM_DATE`, `availableFrom`: after today in India and at most `Catalog:MaxValidityDays` ahead. So it has the same
permission, If-Match, idempotency key, lock and `OfferingChanged` event as every confirmation. Outside a rental category it
is `not_a_rental`.

Rejected: an endpoint of its own (the same checks a second time), and an attribute (a value without a time of its own).
There is no history table: nothing reads one, and the price, stock and details keep theirs for reports that exist.

## 3. Who reads it

- **Guests:** `GET /v1/offers/{id}` has `availability`, only for a rental.
- **Owners:** every offer answer has it, null outside the rental categories. `freshness=STALE_AVAILABILITY` lists the ones
  that read as `NOT_CONFIRMED` or `DUE_BACK`; that rule is stated a second time in SQL, and a test pins that both agree.

## 4. Screens

- **Owner's list:** three buttons a rental, a date when "From a date" is chosen, what customers read now, and "Still
  available" once it has gone stale. Only the date needs a second tap.
- **Overview:** the shown branch's published rentals to check come first in "Needs your attention", five at most, with the
  answer beside each. They are one more read of the offer list, for those who may answer.
- **Item's page:** one line under the rent, in words and a colour. What can't be taken as current says to call.

## 5. Rolling deploy

The migration adds nullable columns, a policy row and three columns at the end of `v_public_offers`; the running API reads
none of them. The new API needs the policy row, so it starts after the migration, as always. The web takes a missing
`availability` as "no rental".
