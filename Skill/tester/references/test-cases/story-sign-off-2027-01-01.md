# Sign-off of ST-060, offers (2027-01-01)

**ST-060 is DONE.** One cosmetic bug was found, in the console's list (BUG-096, ST-053). BUG-090 (speed at 40 requests a second, S3) stays open and
doesn't hold the story.

**The system:** the API, worker, database, file storage and a production web build of d7af9491, the code main has since #334, as a compose project of
its own. The shops were made by the walkthrough's journeys 01 to 06: their claims, staff decisions and first offers went through the pages.
The API was then used over HTTP (170 checks, all passed in one run), and the web in Chromium.

**Set in the database, because nothing else can do it in a test:** the age of a confirmation, a suspended offer, the roles of a branch's manager and
catalog editor (ST-102), and the second branch's publishing.

**Not covered:** the Android app, which has no page for an owner's offers; what customers see there is ST-066's. Screen readers. The limit of 1,000
offers a branch and two people writing at the same moment, which `OfferLimitTests`, `OfferRaceTests` and `OfferCopyRaceTests` prove.

## What was run

| Case | IDs | Result |
|---|---|---|
| TC-S-039 Each price type with its own fields, the smallest and largest amounts, and every field that doesn't belong | CAT-02, AC-CAT-02, 01 §5.2 | PASS: a price on enquiry has no number for its owner, a guest, or on the page |
| TC-S-040 The free-text unit: letters of two scripts, 20 and 21 characters, digits only, a link, a phone, an email | 08 G-1 | PASS |
| TC-S-041 The five stock states, quantities at both limits, stock on a service, publishing without stock | 01 §5.3 | PASS |
| TC-S-042 Ten and eleven class batches, wrong times, days and notes, and "seats" | 08 G-3, D001 | PASS: seats aren't kept or shown |
| TC-S-043 Texts with a phone, an email or a chat link; an SKU or item used twice; 17 categories that take no offers | DEC-032, 08 §2 | PASS |
| TC-S-044 Draft, published, paused, ended, removed and suspended, each as the owner and as a guest | SM-05, API-50.8 | PASS: the job ended an offer past its date, and a new end and a confirmed price were needed to publish it again |
| TC-S-045 Price and stock on each side of their limits: 7 and 14 days, 1 and 2 days | CAT-06, DEC-072 item 6 | PASS: each shows its own age, to the owner and to a guest |
| TC-S-046 Confirming one fact; a new title; a new price | CAT-06, API-50.6 | PASS: nothing else is confirmed with it |
| TC-S-047 An offer copied to a second branch, then changed, published and removed there | CAT-01, API-50.11 | PASS: the first branch's offer is the same in every field |
| TC-S-048 A branch's manager and its catalog editor in their branch; they, another owner and a moderator on someone else's | 03 §4.5, API-04.2 | PASS: 12 calls each, all the same 404 |
| TC-S-049 Versions, repeated keys, pages, filters and wrong parameters | API-01.3, API-01.4, API-03 | PASS |
| TC-S-050 What guests read: no SKU, quantity, phone or booking, and no place or distance of a home-visit business | API-21.1 to 21.3, LOC-05.1 | PASS |
| TC-S-051 A product found by brand and model, and gone from the search once paused | 07 SR-4, EVT-15 | PASS |
| TC-S-052 The console: each price type, refusals beside their field, "Price still correct", two windows, renew, pause, delete | SCR-WP-09, SCR-WP-10 | PASS |
| TC-S-053 The pages at 360 px | UX-WEB | PASS, but BUG-096 |

## Seen, not bugs

- A description may name a website ("See www.shop.in"): only chat and call links are refused. The security review left plain websites to
  moderation (ST-060 S-3).
- An item's page and a shop's list are kept for five minutes (DEC-041), so a new item or an older price shows that much later.
- `limit=51` on the owner's list gives 50, and on a guest's list it is refused.
