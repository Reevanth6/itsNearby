# itsNearby future backlog

Ideas from [product discovery](../discovery/README.md) that the **owner approved** and are not yet stories. The [product owner](../../Skill/product-owner/SKILL.md) keeps this file. When a release is expanded into stories, its rows become `ST-` stories in [backlog.md](backlog.md) and are marked `SCHEDULED (ST-xxx)`.

- **Not a way into R0.** R0 scope is fixed by ADR-01.
- **Full analysis:** the idea card in `Docs/discovery/ideas.md` (problem, evidence, impact, cost, risks, owner's decision).

Last updated: 2027-01-01

| Idea | Title | Release | Priority | Requirement areas | Approved | Status | Notes |
|---|---|---|---|---|---|---|---|
| — (the owner's own, DEC-027) | "Most searched near you" where a search starts | R1 | P1 (proposed) | SRCH, ENG, ANA; SCR-MC-03, SCR-MC-04, SCR-WC-01, SCR-WC-02 | 2026-12-11 | WAITING | Needs ST-037's counts (R0). It didn't come through discovery, so it has no idea card: the analysis is DEC-027. The owner gave the release ("right after launch"), not a priority. |
| — (the owner's own, DEC-114) | Monetization: staff switches, the Growth plan and promoted listings; then Get quotes, deals broadcast, customer ads and a customer plan | From the public launch, in stages (proposal §7) | P1 (proposed) | ENT, V2-MON, V2-SUB, V2-WAL, SRCH (ad spots), NOT, LEG; SCR-AD-16 | 2026-12-31 | SCHEDULED in part (ST-403 to ST-406, ST-409 to ST-414) | `Docs/delivery/proposals/monetization.md`. Each stream needs its own design and reviews; the public launch's stories are in [monetization-stage-b.md](stories/monetization-stage-b.md) (DEC-129); the later streams still wait |

Status: `WAITING` → `SCHEDULED (ST-xxx)`, or `WITHDRAWN` (with the owner's reason).

## Draft stories

Copied from the proposal when approved. The PO completes them when the release starts.

<!-- One "### IDEA-nnn <title>" section per approved idea, newest first. Replace the "None yet" line with the first one; replace the placeholder table row with the first real row. -->

### DEC-027 "Most searched near you" (the owner's own idea, 2026-12-11)

```
Title: Show what people nearby search for most, where a search starts     [IDs: DEC-027 items 3-7]   Release: R1
As a guest or a customer
I want to see what people near me search for most so that I can start with one tap.
Acceptance criteria:
  AC1 Given an area with names at or above the minimum count in the period, When a visitor whose origin is in that
      area opens the home page or the search page with nothing typed, or focuses the empty search box, Then "Most
      searched near you" lists up to 8 of them, most searched first, and choosing one opens its results from the
      visitor's origin.
  AC2 (too little data) Given an area with too few such names, Then the city's list shows; Given the city has too
      few as well, as on launch day, Then the admin's shortcuts show as today, with no empty section and no "no
      data" text.
  AC3 (privacy) Given words searched often that are not a catalog name (a person's name, a phone number, a shop's
      name), Then they never appear; Given a name searched 4 times in an area, Then it is not shown for that area
      (AC-ANA-01).
  AC4 (no origin) Given a visitor with no chosen area and no approximate area, Then the city's list shows.
  AC5 (error) Given the list can't be loaded, Then the section is left out and the rest of the page works.
  AC6 (kn) Given a Kannada page, Then the heading and the names are in Kannada, the names from the taxonomy.
  AC7 (D010) The list uses no plan, payment or entitlement input; an admin can hide a name, and nobody can be
      placed in it.
Out of scope: suggestions for one person; "rising" searches; demand figures for providers (ST-205).
Open items touched: the minimum count, the period and the list's length are provisional (DEC-027 item 7).
Screens: SCR-MC-03, SCR-MC-04, SCR-WC-01, SCR-WC-02   APIs: new, named by the architect   Events: none
Definition of done: code + automated tests + API contract + observability + a11y/i18n + docs, and the tester
coverage map is updated
```
