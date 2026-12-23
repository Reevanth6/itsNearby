# Proposal: rental providers and the R0 UX revision

**Status:** APPROVED by the owner for R0 (DEC-075, 2026-12-23): all of Parts A and B go in R0. Rows are in Docs/delivery/backlog.md. The draft IDs in ReqSec are still to be written.
**Date:** 2026-12-23
**Prepared as:** business analyst draft for the owner. The product owner review and the owner's decisions are still to come.

## 1. Part A: UX revision (new story ST-097)

The design proposal is in the private artifact "itsNearby R0 UX revision" (not in the repo). It covers four screens on web and mobile.

| Story | Screen | Today | Proposed | Stories changed |
|---|---|---|---|---|
| ST-097a | Provider dashboard | Five pages; four clicks to change hours | One Today screen per branch: live status, hours, attention list | ST-053, ST-054 |
| ST-097b | Search results | Nine filters in one row; long cards | Four quick chips, one Filters sheet; Call and Directions on the card | ST-035, ST-036 |
| ST-097c | Business profile | Phone below the fold; status spread over the page | Status line at the top; Call and Directions bar always visible | ST-040, ST-042, ST-043 |
| ST-097d | Sign-in sheet | Full page; consents and code unclear | Two-step bottom sheet over the page the person came from | ST-013, ST-014 |

**Requirement check.** Every proposal keeps: the trust labels (02 §1.1), the split between "Confirmed by providers" and "may sell" (SRCH-01, SRCH-05), phone numbers shown only after sign-in (ADR-12, ID-01.1), and the required 18+ checkbox and consent links (LEG-02, LEG-04).

**Acceptance (draft).**
- Each of the four screens is approved by the owner before any code changes.
- The two sign-in and profile changes keep the Call and Directions journey (A2) passing.
- Accessibility: each new control passes the WCAG 2.1 AA checks in A3 (English).

**Release.** Proposed R0 only if approved before the pilot go or no-go (30 December). Otherwise R1, after the pilot, because the pilot scope is fixed (DEC-071). Changing the profile and sign-in screens now adds risk to the 30 December date.

## 2. Part B: rental providers

### 2.1 What the owner asked for
Rental providers for houses, bikes, cars and other things, showing the provider's details, costs and availability.

### 2.2 What the existing documents already allow
- The catalogue already has rental categories: bike and car rental (3.20, merged with self-drive rentals in 3.10), furniture and appliance rental (3.12), costume and ethnic-wear rental (3.6), event equipment rental (3.22), and PG and stays (3.22). These are in ReqSec 08.
- Price types exist: FIXED, STARTING_AT, HOURLY and QUOTE (SRCH-08.1). A rental price can be a STARTING_AT price with a free-text unit such as "per day" or "per month", so no new price type is needed.
- Availability already has a freshness model (INV-06, CAT-06), so a rental's availability can follow the same stale rules.

### 2.3 The conflicts to decide first
1. **House rental as individual listings conflicts with the catalogue.** 08 §5 Q5 says PGs and hostels are listed as businesses only, with no individual room or property listings. Real-estate agents need a RERA registration number (Q5, 08 §5 credentials).
2. **Addresses of homes and vehicles.** INV-03 forbids private addresses or coordinates in any public response. A house listing would show only the locality, never the property address.
3. **Booking and payment are out of scope.** INV-01 bans booking, checkout and payments in V1. Rentals can show availability and price; the customer calls or visits the provider to rent.
4. **Legal.** Self-drive and vehicle rental, and property rental, may need registrations or agreements. This needs the lawyer's review (launch item C1). Do not set the credential rules until then.

### 2.4 Proposed requirements (draft IDs, RENT-nn)

| ID | Requirement | Notes |
|---|---|---|
| RENT-01 | A rental is an offer of a provider's business, in a rental category (bike and car, self-drive, furniture and appliance, costume, event equipment). | Uses ST-060 offers. |
| RENT-02 | Each rental offer shows a price per period (hour, day, week or month), a deposit note (text, not collected in the app), a minimum period, and the documents the customer must bring. | Uses the free-text unit. |
| RENT-03 | Availability is set by the provider as one of: Available now, Available from {date}, or Not available for now. Optionally, blocked dates. | Manual only. No calendar booking. |
| RENT-04 | Availability follows the freshness rules: after the window it shows "not recently confirmed", never "available". | INV-06, CAT-06. Default window to be decided. |
| RENT-05 | No reservation, booking or payment in the app. The customer sees availability and uses Call or Directions. | INV-01, ADR-12. |
| RENT-06 | The provider profile shows the business name, verified badge, public branch point, hours, and the registrations its category requires. | ST-064 credential rules. |
| RENT-07 | No address of a vehicle or home is shown. Only the branch or storefront point, or the locality for a service-area business. | INV-03, LOC-05. |
| RENT-08 | Rental offers rank by the organic rules. Price and paid plans never change rank. | INV-02, SRCH-04. |
| RENT-09 | A search for "house on rent" that finds no business answers honestly: "No PG or rental business nearby yet" with the category. It never shows individual property listings. | Matches 08 §5 Q5 until decided. |
| RENT-10 | Search maps everyday words to rental categories: "bike on rent", "car rent", "self drive", "costume on hire". | Search aliases (ST-031). |

### 2.5 Proposed stories

| Story | Title | Depends on | Proposed release |
|---|---|---|---|
| ST-110 | Rental offer fields: per-period price, deposit note, minimum period, documents needed | ST-060 | R1 (after pilot) |
| ST-111 | Rental availability: Available now, Available from, Not available; freshness | ST-060, ST-053 | R1 |
| ST-112 | Rental result card and provider detail: per-period price, availability label, documents | ST-110, ST-111, ST-035, ST-040 | R1 |
| ST-113 | Rental search aliases and honest empty state | ST-031, ST-032 | R1 |
| ST-114 | PG and co-living business listings with a registration credential | ST-064, lawyer review | R2 (needs decision in §2.6) |

### 2.6 Decisions needed from the owner

1. Are bike and car rental and the other item rentals in the R1 plan? (Proposed: yes, after the pilot.)
2. House rental: business listings only (PG, co-living, service apartments with a registration), or individual property listings? Individual listings conflict with 08 §5 Q5 and need the lawyer. (Proposed: business listings only, in R2.)
3. Is a manual availability state (no calendar booking) enough for launch? (Proposed: yes.)
4. What freshness window applies to availability? (Proposed: 1 day, matching the stock rule decided in DEC-072.)
5. Should the UX revision (Part A) go into R0 before the pilot, or after? (Proposed: after the pilot, unless approved in time for 30 December.)

## 3. Not done yet
- No requirement is changed in ReqSec. The IDs above are drafts.
- No stories are in the backlog until the owner approves.
- Product owner review and architect review come before the owner's decision, following the process in the product-owner and business-analyst roles.
