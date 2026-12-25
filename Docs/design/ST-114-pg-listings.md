# ST-114: PG, hostel, co-living and service-apartment listings

RENT-05, RENT-07, INV-01, INV-03, LOC-05, 08 §5 Q5, DEC-077, DEC-091. Builds on ST-110 to ST-113. The owner approved the
screens and the four answers on 2026-12-26.

## 1. What was missing

A PG could join and be verified, and list nothing: its category refuses every offer (`is_restricted`, ST-060 design §11).
Customers would have seen a name and opening hours, and no rent.

## 2. A room type is a rental

An offer in the PG category is a **kind of room**, listed once ("Double sharing room"), never one room (08 §5 Q5). It is a
rental (ST-110), so the rent, the shortest stay, the deposit, what to bring, the 5-day availability, the search card and
"room on rent" work as they do. Migration 0074, rows only:

| What | Where |
|---|---|
| PG takes offers | `category_profiles.is_restricted` false for `pg-hostels` |
| Rent by the day, week or month | `FIXED` and `STARTING_AT` only, and `rental_min_period` without `HOUR`: the rent's unit must be one of the category's own periods |
| Sharing: single, double, triple, four or more | `stay_sharing`, required, PG only |
| Who can stay: women, men, anyone | `stay_for`, required, PG only |
| Included: food, Wi-Fi, AC, attached bathroom, laundry, housekeeping | six `stay_*` flags, PG and service apartments |
| The name "PG, hostels & co-living", "co living", "coliving" | the category's name and aliases; its slug stays |

**A category is a stay when it defines `stay_food`.** The API, the form and the pages read that one fact, as they read
`rental_min_period` for a rental.

## 3. A women-only PG shows its area, never its address

The owner's decision (DEC-091 item 4). **It is the `SERVICE_AREA_ONLY` location type**, which plumbers and tutors who work
from home have: no point, address, distance or Directions leaves the API for it (LOC-05), in the views, the search
documents, a table constraint, the contract tests and the privacy canary.

- **The rule:** a room type for women is refused in a branch of another type, with `needs_area_only` on `stay_for`: at a
  create, an edit and a copy to another branch.
- **A branch's location type can't change** (ST-051 design §13), so a room can't be listed first and its address shown
  later, and a publish has nothing new to check.
- **Rejected:** a flag that hides the address of a storefront. Some twenty places read the location type; each would have to
  learn the flag, and one that didn't would show where women live.
- **Its service area** is where people who search will find it, not where it goes to work. The words say so for a stay, and
  its public profile names only the locality it is in.
- A mixed PG that takes women only in one kind of room is refused too: list those rooms in an area-only branch.

## 4. Screens

- **Owner's form:** "Add a room type", with the groups Room (sharing, who can stay), Name, Rent for one person, Included in
  the rent, What the person must bring. The name is filled from the sharing until the owner types one. Service apartments
  have no Room questions, and "Rent" without "for one person".
- **Two rooms of a kind differ by name.** An item is known by its name, brand, model and identity details, and a room has
  only the first: "Double sharing room" and "Double sharing room with AC". The form has no brand or model, its hint gives that
  example, and a second room of the same name is refused in those words.
- **Adding a branch** of a stay: "What do customers see of your address?", with "The address, with directions" or "Only the
  area. Choose this for a women's PG."
- **Search card and the PG's page:** "Women only", "Men only" or "Women and men" beside the availability, and what is
  included before the shortest stay.
- **The room type's page:** "Staying here", "Run by". It also says how many share the room, which the drawing said only in the
  room's name: an owner may name it "Corner room".
- **Area only:** "Call for the address" in place of "Serves your area", and "In Koramangala. Call for the address." on the
  PG's page.
- **Android** (customer mode): the search card and the PG's page say the same. A shop's list and an item's page aren't on
  Android yet (ST-066).

## 5. Left to other stories

- **The registration** a PG may need is ST-064's, after the lawyer (C1). Nothing on any page says that one was checked.
- A filter for who can stay, photos and house rules: not asked for.

## 6. Rolling deploy

Nothing is deployed yet, so no older API runs beside migration 0074. If one did, it would take a women-only room in a branch
that shows its address, as it knows the new attributes and not the rule: once there is a release, a change like this ships
its rule first and its rows in the next. The new answer fields are optional.
