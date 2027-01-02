# itsNearby bug tracker

The tester **reports** bugs here and **verifies** them once they are fixed. The developer fixes them and links the fix.

**Rule:** a bug is closed only after the tester has verified the fix **and** an automated regression test exists.

Last updated: 2027-01-02

## Summary

| Severity | Open | Fixed, awaiting verification | Closed |
|---|---|---|---|
| S1 blocker | 0 | 0 | 1 |
| S2 major | 5 | 2 | 9 |
| S3 minor | 4 | 5 | 51 |
| S4 cosmetic | 1 | 0 | 34 |

## Lifecycle

```
NEW → TRIAGED → IN_PROGRESS → FIXED → VERIFIED → CLOSED
                      ↑           │
                      └─REOPENED←─┘   (verification failed)
```

A bug in `IN_PROGRESS` that stops moving goes to `PAUSED` or `BLOCKED`, and back when work goes on (owner, 2026-12-29).

| Step | Who | What |
|---|---|---|
| NEW | tester | Files the bug using the template below, with severity and violated IDs |
| TRIAGED | developer + product owner | Confirms it, sets the story and priority. An invariant violation is always S1 |
| IN_PROGRESS | developer | Branch `fix/bug-<nnn>-<slug>`. **First** writes a failing test that reproduces the bug |
| PAUSED | developer | Started, and no session is on it now. The bug's details say what is left |
| BLOCKED | developer | Waits for something outside the code: an account, a provider, the lawyer or an owner's answer. The details say what |
| FIXED | developer | Merged; adds the PR/commit and the regression test path |
| VERIFIED / REOPENED | tester | Re-runs the original steps on the stated client and the regression test. VERIFIED → CLOSED |

**S1/S2** bugs block their story from `DONE` and block release go/no-go.

## Open bugs

| ID | Title | Sev | Status | Story | IDs violated | Found (date, client) | Fix (PR / commit) | Regression test | Verified (date, by) |
|---|---|---|---|---|---|---|---|---|---|
| BUG-113 | Closing an account from the app asks for a second sign-in on the website, with the Terms accepted again | S3 | NEW | ST-115 | none by name (lawyer pack 2 L-49) | 2027-01-02, Android emulator, ad26e49a on a stack of its own (tester, the self-check of BUG-105) | | | |
| BUG-108 | The record that staff opened a claim's file goes after about a day, though two rules read it | S3 | FIXED | ST-052, ST-053 | DEC-066, DEC-128 | 2027-01-02, API, main bfb4e247, read in the code (tester, from the review of #351) | `fix/keep-opened-evidence-records` | integration `StaffEvidenceDeletionTests.A_file_opened_days_ago_still_counts_as_opened`, `ClaimRetentionTests.EvidenceViews` | |
| BUG-105 | No dark-pattern self-check is written, one tick accepts both the Terms and the Notice, and "withdraw a consent" has no control | S2 | BLOCKED | ST-080 | LEG-04 (lawyer pack 2 L-22) | 2027-01-01, web and Android, main 2445bf71, read in the code (tester, from the review of lawyer pack 2) | | | |
| BUG-104 | The Privacy Notice and its draft say nothing of the record kept of each tap on Call or Directions (90 days, no user id) | S3 | FIXED | ST-117, ST-080 | LEG-04 (lawyer pack 2 L-58, L-61) | 2027-01-01, web, main 2445bf71, read in the code (tester, from the review of lawyer pack 2) | `fix/launch-gaps-097-103-104-106` | web `legal-pages.test.tsx` (BUG-104) | 2027-01-02, tester: web passed; waits for the lawyer (L-58) |
| BUG-103 | Lawyers and notaries can join, be verified, rank and carry Call; chartered accountants are fully open | S2 | BLOCKED | ST-064 | 08 §5 Q4 (lawyer pack 2 L-42, L-44) | 2027-01-01, API, main 2445bf71, read in the migrations (tester, from the review of lawyer pack 2) | `fix/launch-gaps-097-103-104-106` (part 1: closed, migration 0091); `fix/bug-103-hide-lawyers` (part 2: hidden, migration 0092) | `IntegrationTests/ClosedCategoryTests`, `HiddenCategoryTests`; web `closed-kinds.test.ts` | |
| BUG-102 | The starter listings' design has not settled their filter for regulated categories, their "unverified" label or their Call button | S2 | FIXED | ST-083 | none by name (lawyer pack 2 L-67) | 2027-01-01, main 2445bf71, read in the backlog and the decisions (tester, from the review of lawyer pack 2) | `st-083-starter-listings`: the design (§3, §4, §5, §9) and DEC-124 | none: a design. The import's own tests come with ST-083's slice 1 | |
| BUG-101 | "Verified business" says nothing of what was checked, nor that no trade licence was | S3 | FIXED | no story | D012 (lawyer pack 2 L-47) | 2027-01-01, web and Android, main 2445bf71, read in the code (tester, from the review of lawyer pack 2) | `fix/launch-gaps-098-099-101` | web `legal-pages.test.tsx`, `NearbySection.test.tsx`, `ProfileView.test.tsx`, `e2e/legal-links.spec.ts` (BUG-101); mobile `result_cards_test.dart`, `nearby_section_test.dart`, `branch_profile_screen_test.dart` (BUG-101) | 2027-01-02, tester: web and Android passed; waits for the lawyer's reading (L-47) |
| BUG-100 | Nothing screens a business's name, its description or a catalog item for barred goods; the prohibited list is a draft, and no seller accepts it | S2 | NEW | ST-117, ST-064 | LEG-07, 08 §5 Q1 (lawyer pack 2 L-41, L-67) | 2027-01-01, API and web, main 2445bf71, read in the code (tester, from the review of lawyer pack 2) | | | |
| BUG-099 | No page says how results are ordered, and the category page names three factors where the ranking has five | S2 | FIXED | no story (words: ST-119, ST-032) | SRCH-04 (lawyer pack 2 L-40, L-39) | 2027-01-01, web, main 2445bf71, read in the code (tester, from the review of lawyer pack 2) | `fix/launch-gaps-098-099-101` | web `ranking-factors.test.ts`, `legal-pages.test.tsx` (BUG-099); mobile `legal_screen_test.dart` | 2027-01-02, tester: web and Android passed; waits for the lawyer's reading (L-40) |
| BUG-098 | No page says who runs the service: no legal name, office address or customer-care contact, and no setting for a postal address | S2 | BLOCKED | ST-080, ST-117 | LEG-01 (lawyer pack 2 L-22, L-65) | 2027-01-01, web and Android, main 2445bf71, read in the code (tester, from the review of lawyer pack 2) | `fix/launch-gaps-098-099-101` (part 1: the settings and the pages) | `PublishedDetailsTests`, `PipelineTests` (BUG-098), `GrievanceStatusTests`; web `legal-pages.test.tsx`, `OperatorLine.test.tsx`; mobile `legal_screen_test.dart`, `legal_test.dart` | |
| BUG-097 | A grievance is given 15 days and one clock, where the rules now ask for 7 days, and 36, 3 and 2 hours for removals | S2 | BLOCKED | ST-080 | LEG-01, LEG-05 c, OPS-01.7 (lawyer pack 2 L-26) | 2027-01-01, API, web and Android, main 2445bf71, read in the code (tester, from the review of lawyer pack 2) | `fix/launch-gaps-097-103-104-106` (part 1: 7 days) | web `legal-pages.test.tsx`, `grievance-page.test.tsx`, `legal.test.ts` (BUG-097); `GrievanceRulesTests`, `GrievanceApiTests`, `GrievanceStatusTests` | |
| BUG-095 | On a real first visit the home and the results move down as the visitor's area becomes known | S4 | NEW | ST-119, ST-097 | none by name | 2026-12-31, web, main 646e338b on a stack of its own (tester, verifying BUG-075) | | | |
| BUG-091 | "personal care products" finds nothing: a word the catalog knows is never left out, though it names nothing by itself | S3 | FIXED | ST-032 | NFR-05, 01 §3.2 | 2026-12-31, relevance corpus run 1b3868f1 (developer, ST-060 Q6) | `fix/bug-091-general-words` | `UnitTests/GeneralWordsTests`, `IntegrationTests/ShopSearchTests` (BUG-091); corpus er-069, er-077 to er-079 | |
| BUG-090 | With full catalogs a search misses 500 ms at 40 req/s, and one of only a place is at the limit from 20 | S3 | PAUSED | ST-032, ST-060 | NFR-01 | 2026-12-31, perf runs at 8db06145, 5 lakh stocked documents (developer) | In part: `fix/bug-089-090-covering-reads` (a place at 20 req/s 427 → 356 ms; `search` at 40 still 657 ms) | `IntegrationTests/PlaceCutTests` (the place searches) | |
| BUG-089 | The home's "Nearby" gives out between 20 and 40 req/s when 3 in 10 of 5 lakh listings are verified | S3 | FIXED | ST-119 | NFR-01 | 2026-12-31, perf runs at 8db06145, 5 lakh launch-like documents (developer) | `fix/bug-089-090-covering-reads` | `IntegrationTests/PlaceCutTests`; perf `discovery-home` at 40 req/s | |
| BUG-010 | Kannada word forms don't match: "ವೈರ್" misses "ವೈರ್‌ಗಳು", "ಹಣ್ಣಿನ" misses "ಹಣ್ಣು" | S3 | DEFERRED (DEC-031) | ST-031 | NFR-05, SRCH-02 | 2026-12-09, relevance corpus run e05e37e (developer) | | | |
| BUG-008 | Kannada typed in Latin letters finds nothing unless it is a curated alias ("friju ripeari", "fyaan angadi") | S3 | DEFERRED (DEC-031) | ST-031 | NFR-05, SRCH-02.1 | 2026-12-09, relevance corpus run e05e37e (developer) | | | |

## Closed bugs

| ID | Title | Sev | Story | Fix | Regression test | Closed |
|---|---|---|---|---|---|---|
| BUG-112 | Business mode on Android: the open keyboard covers "Send to our team" | S4 | ST-050 | `fix/bug-111-112-android-taps` | Android `foot_bar_test.dart` (BUG-112) | 2027-01-02 (tester, the fix on a stack of its own, Android emulator, as an owner: on the claim's reply page the button stands right above the keyboard, also with text at 200 %, and sends without closing it. On its side the phone has 150 dp left, and the field stays in sight. The test failed before the fix) |
| BUG-111 | On an Android card, "Verified business" takes a tap on 26 dp of height, where the rule is 48 | S4 | ST-032, ST-119 | `fix/bug-111-112-android-taps` | Android `nearby_section_test.dart` (BUG-111), `result_cards_test.dart` | 2027-01-02 (tester, the fix on a stack of its own, Android emulator, as a guest: on the home and on both kinds of result card a tap 2 px inside the top and the bottom of the 48 dp opens the meaning, and one above or beside the mark opens the card. The tests failed before the fix) |
| BUG-106 | Nobody is told not to send an Aadhaar card, and staff have no step for one that arrives | S3 | ST-050, ST-052 | `fix/launch-gaps-097-103-104-106`, `fix/bug-106-delete-aadhaar-file` (merged, migration 0093) | `IntegrationTests/StaffEvidenceDeletionTests`; web `EvidenceUpload.test.tsx`, `EvidencePanel.test.tsx`, `ClaimPage.test.tsx`; Android `claim_evidence_test.dart`, `claim_evidence_removal_test.dart` (BUG-106) | 2027-01-02 (tester, main 150ccaa1 on a stack of its own, web and an Android emulator, as the owner and a moderator: the owner reads the line before choosing a file; staff delete an opened file for this one reason; the owner reads why in the app, sends another paper, and the claim is in review again. The tests fail without the line and without the words) |
| BUG-110 | On a computer, "Run by …" at the foot of the page starts 16 px left of the links above it | S4 | ST-080 | #364 | web `e2e/legal-links.spec.ts` (BUG-110) | 2027-01-02 (tester, main f695f298 on a stack of its own, web, as a guest: on five pages, at 1280, 800, 360 and 320 px, "Run by …" starts where the first link does. The test failed at 16 px before the fix) |
| BUG-109 | On a card, "Verified business" takes a tap on 36 px of height, where the rule is 44 | S4 | ST-032, ST-119 | #364 | web `e2e/results.spec.ts`, `e2e/nearby.spec.ts` (BUG-109) | 2027-01-02 (tester, main f695f298 on a stack of its own, web, as a guest: on the home, the results and a category's list, at 1280, 360 and 320 px, every mark takes a tap on 45 px of height, a click on its first and last row opens the meaning, and no name or button loses height to it. The test failed at 37 px before the fix) |
| BUG-107 | "Keep the file" and "Delete the file" touch on the staff's claim page, and deleting can't be undone | S4 | ST-052 | #359 | web `e2e/small-parts.spec.ts` (BUG-107) | 2027-01-02 (tester, main f0e10927 on a stack of its own, web, as a moderator: the two stand at least 8 px apart at 1280, 412 and 320 px, and "Keep" and "Delete" still do what they say. The test failed at 0 px before the fix) |
| BUG-096 | Business console: on a phone an item's name and category touch the left edge of its card | S4 | ST-053, ST-097 | `fix/bug-096-catalog-card-edge` (merged) | web `e2e/provider-catalog.spec.ts` (BUG-096) | 2027-01-01 (tester, main 343232bd on a stack of its own, web: with two items in the list every cell starts 16 px in at 320, 360, 412 and 599 px, and nothing is off the screen from 320 to 1,280 px) |
| BUG-094 | "brush" finds no toothbrush any more, and "lock" no padlock: a word that stands only at the end of a longer one, with no alias that helps | S3 | ST-032 | `fix/bug-094-lock-brush` (merged, migration 0090) | `IntegrationTests/WordInsideAWordSearchTests`, `QueryInterpreterSeedTests` (BUG-094); corpus eh-089 to eh-092, er-074 to er-076 | 2027-01-01 (tester, main 343232bd on a stack of its own, API with the relevance seed: "brush", "colgate brush" and "oral b brush" list toothbrushes, "lock", "godrej lock" and "padlock" the padlock first, "lock repair" the key maker, and "cement" no replacement. With migration 0090's words taken out, "colgate brush" and "oral b brush" find nothing) |
| BUG-073 | Business console: on a slow line or a very slow computer the tab now and then keeps "PeekNear for businesses" in place of the page's own title | S4 | ST-053 | `fix/bug-073-tab-title` (merged) | web `e2e/tab-title.spec.ts`, `src/lib/use-page-title.test.tsx` (BUG-073) | 2027-01-01 (tester, main b3aee9e2 on a stack of its own, web, built with the fix and without it: an owner opens a branch's products and one of them, goes back and on to the overview. With Next's title held back the product's page kept its own title 5 of 5 times, and without the fix it was "PeekNear for businesses" 5 of 5 times; the pages gone to afterwards were named right. The regression tests fail without the fix) |
| BUG-071 | Now and then React draws a customer page a second time in the browser (error #418), more often on a slow network | S4 | ST-024, ST-088 | `fix/bug-071-drawn-twice` (merged) | web `src/test/next-react.test.ts` (BUG-071) | 2027-01-01 (tester, main b3aee9e2 on a stack of its own, web, built with the fix and without it: the home and `/en/categories?cluster=HOME_SERVICES`, their data in pieces 60 and 150 ms apart, were drawn a second time in 107 of 240 loads without the fix and in none of 240 with it. The regression test fails without the fix) |
| BUG-093 | On a phone the opened "Account" menu hangs over the window's left edge; at 200 % text half of it can't be read | S3 | ST-097 | `fix/bug-092-account-in-header` (merged) | web `e2e/console-account.spec.ts` (BUG-093, "the open menu") | 2026-12-31 (tester, main 646e338b on a stack of its own, web: on a customer's, an owner's and a staff page at 320 to 1280 px and text at 100 to 200 %, the open menu and each of its lines are inside the window. The regression tests fail without the fix) |
| BUG-092 | Signed in, on a phone 389 to 394 px wide: a customer page moves down 48 px as "Account" appears in the header | S4 | ST-097 | `fix/bug-092-account-in-header` (merged) | web `e2e/first-visit.spec.ts` (BUG-092, "a signed-in person's header") | 2026-12-31 (tester, main 646e338b on a stack of its own, web: signed in, `/en/for-business` with its scripts and font 1.2 s late keeps its header's height at 14 widths from 320 to 430 px, 0.005 at most. The regression tests fail without the fix) |
| BUG-075 | On a first visit a customer page jumps as its font arrives | S4 | ST-097 | `fix/bug-075-first-visit-font` (merged) | web `e2e/first-visit.spec.ts`, `AccountNav.test.tsx` (BUG-075) | 2026-12-31 (tester, main 646e338b on a stack of its own, web: with the scripts and the font 1.5 s late nothing moves as the font arrives, and the header stays, at 320 to 412 px. What still moves is what only the scripts can know: BUG-095. The regression tests fail without the fix) |
| BUG-045 | A message staff send with an approval or an upheld appeal is kept but never shown to the person, nor put in their data file | S4 | ST-052, ST-115 | `fix/bug-045-staff-message` (merged) | integration `ClaimMessageTests`; web `ClaimPage.approved.test.tsx`, `Overview.verification.test.tsx` (BUG-045); mobile `claim_message_test.dart` | 2026-12-31 (tester, main 646e338b on a stack of its own, web and Android 17 emulator: the message with an approval and the one with an upheld appeal, before the next decision, are on the claim's page, with a way there from the overview and from Today, and in the person's file. The regression tests fail without the fix on all three) |
| BUG-088 | The owner's preview of the hours: "Show all days" does nothing, as every day shows already | S4 | ST-053, ST-097 | `fix/bug-088-preview-hours` (merged) | web `e2e/small-parts.spec.ts` (BUG-088) | 2026-12-31 (tester, main 646e338b on a stack of its own, web, before and after the branch was published: at 412, 360 and 320 px the preview shows today's hours, "Show all days" opens the week and "Show less" folds it; at 1280 and 1024 px the week shows and there is no button. The shop's own page does the same at 1280 and 412 px. The regression test fails at both widths without the preview's style, and on the desktop without its width; with both it passed in main's own check of this commit) |
| BUG-085 | "cement" also lists tap, laptop and phone "replacement" offers, and near three of them no cement at all | S4 | ST-032 | `fix/bug-085-cement` (merged) | `IntegrationTests/WordInsideAWordSearchTests`, `UnitTests/WordStartTests`; corpus eh-087, eh-088 | 2026-12-31 (tester, main 646e338b on a stack of its own, API with the relevance seed: "cement" and "cement dealer" from four places, near the cement, 11 km from it and among the replacements, list the cement or its shop and no replacement. "cemment", "cemen", "replacment", "laptop screen replacement" and "1200" still find what they should. 2 of the 8 regression tests fail without the fix. What the fix gave up is BUG-094) |
| BUG-087 | The list of a PG, a plumber or a rental can be filtered by stock, which nothing in it has: every choice empties the list | S4 | ST-060 | `fix/bug-087-stock-filters` (merged) | web `catalog-rules.test.ts`, `CatalogPage.words.test.tsx` (BUG-087) | 2026-12-30 (tester, main d84295e1 on a stack of its own, web: a plumber, a rental and a PG are offered no stock filter and no "Stock needs confirming", an old address with either lists everything, and a shop keeps both. 4 of the regression tests fail without the fix) |
| BUG-083 | A business that customers can find already: its claim's page still says what to publish first | S4 | ST-053, ST-054 | `fix/bug-056-057-058-061-062-083` (merged) | web `ClaimPage.approved.test.tsx` (BUG-083); mobile `claim_screen_test.dart` (BUG-083) | 2026-12-30 (tester, main d84295e1 on a stack of its own, web and Android 17 emulator: the claim says what to publish while there is no branch, a draft or a hidden one, and nothing of it once one is published, also when the app's Today was opened before. The regression tests fail without the fix on both) |
| BUG-062 | Staff console: Suspend, Lock and Unlock in lighter type and touching the card below; a tick above its label; "on track" and "On track" | S4 | ST-081, ST-052 | `fix/bug-056-057-058-061-062-083` (merged) | web `e2e/small-parts.spec.ts` (BUG-062), both `admin/grievances` page tests | 2026-12-30 (tester, main d84295e1 on a stack of its own, web at 1280, 412 and 320 px: every button and field of Suspend, Lift, Lock and Unlock is at least 48 px high, each button in the usual weight and apart from the card under it; the tick stands beside its label, and "On track" reads the same in both lists. The regression tests fail without the fix) |
| BUG-061 | Owner's first pages: bullets beside every category, a claim's link split in two on a phone, Remove touching its text (the shrinking circles: done, ST-120) | S4 | ST-050, ST-053 | `fix/bug-056-057-058-061-062-083` (merged) | web `e2e/small-parts.spec.ts` (BUG-061) | 2026-12-30 (tester, main d84295e1 on a stack of its own, web, both widths: a category is one row under its two headings with no bullet, the claim's line is one sentence, and "Remove" stands apart from its file's line. The regression tests fail without the fix) |
| BUG-058 | A message that is no longer true stays on the page: "Saved … as a draft" above "… is published"; "Hidden" after publishing again | S4 | ST-060, ST-053 | `fix/bug-056-057-058-061-062-083` (merged) | web `CatalogPage.add.test.tsx`, `BranchPage.publish.test.tsx` (BUG-058) | 2026-12-30 (tester, main d84295e1 on a stack of its own, web: a draft published from "More", and a branch hidden, published and hidden again: only the last result is said each time. The regression tests fail without the fix) |
| BUG-057 | The questions before archiving, hiding and permanently closing are the browser's bare box: a black frame, no style | S4 | ST-053, ST-051 | `fix/bug-056-057-058-061-062-083` (merged) | web `e2e/small-parts.spec.ts` (BUG-057) | 2026-12-30 (tester, main d84295e1 on a stack of its own, web at 1280, 412 and 360 px: archiving, hiding, closing for good and withdrawing a claim ask in a rounded sheet, at a phone's foot and in a desktop's middle, with no frame. The regression tests fail without the fix) |
| BUG-056 | The buttons that choose a product's category read "ChooseFans": the space is lost | S4 | ST-060 | `fix/bug-056-057-058-061-062-083` (merged) | web `e2e/small-parts.spec.ts` (BUG-056), `e2e/accessibility.spec.ts` (`splitSentences`) | 2026-12-30 (tester, main d84295e1 on a stack of its own, web at 1280, 412 and 360 px: "Choose Fans" and every other category keep their space. The regression test fails without the fix) |
| BUG-086 | Android's Today tells a verified owner with no published branch that nothing needs their attention, and not that customers can't find the business | S4 | ST-054 | `fix/bug-086-today-unpublished` (merged) | mobile `today_verification_test.dart` (BUG-086) | 2026-12-30 (tester, main 7f24377c on a stack of its own, Android 17 emulator: a verified plumber with no branch and a verified shop with a draft one both read the sentence, and "Open on web" opens the business's page. It is gone once a branch is published, and while the branches can't be read) |
| BUG-054 | The owner's pages speak of shops and products to a PG, a home-visit service and a rental: a women's PG is "Service at the customer's place" | S3 | ST-114, ST-051, ST-060, ST-110, ST-098 | `fix/bug-054-owner-words` (merged) | web `business-kind.test.ts`, `CatalogPage.words.test.tsx`, `OfferEditorPage.words.test.tsx`, `OfferEditPage.words.test.tsx`, `BranchPage.stay.test.tsx`, `Standee.test.tsx`, `e2e/stay.spec.ts` (BUG-054) | 2026-12-30 (tester, main 1f97a2a6's code on a stack of its own, web: a plumber who visits homes, scooters on rent, a PG for women and a shop, each with a published branch and an empty one. Overview, branches, branch page, list, add and edit forms, the refusal of the same thing twice and the QR page all have DEC-112's words, and none of the old ones. The PG and the plumber still show no address to customers. 45 of the regression tests fail with the words switched off) |
| BUG-084 | An everyday item the catalog has no word for finds nothing as soon as another word stands beside it: "toor dal urgent" | S3 | ST-032 | `fix/bug-084-listing-words` (merged) | `UnitTests/SecondLookTests`, `SecondLookSearchTests`; `IntegrationTests/ShopSearchTests` (BUG-084); corpus er-067, er-068 | 2026-12-30 (tester, main 159c1e39 on a stack of its own, web and API with the relevance seed: "toor dal urgent", "toor dal bestest" and "rose bouquet today" find the item, and the page says which words it used; "zubaida 2 kg" and nonsense stay empty) |
| BUG-082 | Android sign-in: "Enter the 6-digit code." stays after the code is typed | S4 | ST-014 | `fix/bug-082-code-error` (merged) | mobile `code_step_test.dart` (BUG-082) | 2026-12-30 (tester, main 159c1e39 on a stack of its own, Android 17 emulator: the error after an empty box and after a wrong code both stay at five digits and go at the sixth; the right code signs in) |
| BUG-079 | A verified person who has no shop is told that their business "has no shop location" | S4 | ST-053, ST-054 | `fix/bug-078-scan-copy` (merged) | web `ClaimPage.approved.test.tsx`, `Overview.test.tsx`; mobile `claim_screen_test.dart` | 2026-12-30 (tester, main 159c1e39 on a stack of its own, web and Android 17 emulator: a plumber with no shop, approved and with no branch, reads the new sentence on the overview and the claim. Kannada isn't offered yet (ST-096), so its sentence was read in the two dictionaries only) |
| BUG-078 | When the check of an uploaded file fails for good, a copy of it stays in our private store with its location, and nothing deletes it | S3 | ST-050, ST-052 | `fix/bug-078-scan-copy` (merged) | `IntegrationTests/StoredCopyDeletionTests` | 2026-12-30 (tester, main 159c1e39 on a stack of its own, web, the worker's scanner pointed at nothing: the scan gave up after 10 tries and left both objects, the copy with the photo's own data; at 29 days both stay, at 31 days both are gone; a deleted file whose deletion job never ran stays at 60 minutes and is swept at 75) |
| BUG-055 | A price report shows staff no price: only the branch, its phone and its address | S3 | ST-071 | `fix/bug-055-report-price` (merged) | `StaffReportTests.A_case_about_an_item_shows_its_price_and_when_the_shop_confirmed_it`, web `admin/reports/[caseId]/page.test.tsx` | 2026-12-30 (tester, main 159c1e39 on a stack of its own, web: staff read the fan's ₹2,499, its stock and "Price confirmed by the shop: 30 Dec 2026, 1:41 pm", the same as the item's page and the database; an item taken off sale says that customers can't see it) |
| BUG-070 | Leaving a page just as it renews the session signs the person out | S3 | ST-013 | `fix/bug-070-renewal` (merged) | web `e2e/leaving-page.spec.ts`, `lib/left-renewal.test.ts`, `lib/auth.test.ts` | 2026-12-30 (tester, main b356c2a9 on a stack of its own, Chromium: with the answer held back 150 ms, an imitation of the old web signed out in 8 of 8 tries and the fixed web in none of 16; none of 34 more at 0 ms, 1 s, 2.5 s and right after signing in) |
| BUG-012 | "electrical shop" misses shops named "… Electricals": a name's word form doesn't match, and "shop" is required | S3 | ST-032 | `fix/bug-007-012-search` (merged) | `UnitTests/ShopQueryTests`, `CatalogWordsTests`; `IntegrationTests/ShopSearchTests`; corpus eh-006 | 2026-12-30 (tester, main b356c2a9 on a stack of its own, web and API: "electrical shop" in Jayanagar puts Balaji Electricals first; 13 shop searches list shops before offers, and "havells dealer" keeps offers first) |
| BUG-011 | A category query from a sparse area ranks offers 20 km away above the store 0.4 km away | S3 | ST-032 | `fix/bug-007-012-search` (merged) | `IntegrationTests/ShopSearchTests`, `SearchRingReadTests`; `UnitTests/ShopQueryTests`; web `ResultList.test.tsx`; corpus er-013, er-032 | 2026-12-30 (tester, main b356c2a9 on a stack of its own, API: "grocery store" and "ದಿನಸಿ ಅಂಗಡಿ" in Hesaraghatta put the village store, 0.13 km away, first) |
| BUG-009 | One keyword that matches nothing empties the answer: every keyword is required | S3 | ST-032 | `fix/bug-007-012-search` (merged) | `UnitTests/SecondLookTests`, `SecondLookSearchTests`; `IntegrationTests/ShopSearchTests` | 2026-12-30 (tester, main b356c2a9 on a stack of its own, web and API: the six reported searches find the shops they should; so do words of the tester's own, such as "laptop repair zubaida"; what stays empty is BUG-084) |
| BUG-007 | A typo finds nothing when no title resembles it: similarity covers titles, not category names or aliases | S3 | ST-032 | `fix/bug-007-012-search` (merged) | `UnitTests/CatalogWordsTests`, `SecondLookTests`, `SecondLookSearchTests`; `IntegrationTests/ShopSearchTests`; web `SearchNotices.test.tsx`; mobile `results_other_words_test.dart` | 2026-12-30 (tester, main b356c2a9 on a stack of its own, web, API and Android 17 emulator: the six reported searches and 10 misspellings of the tester's own find what was meant, and the page says which words it used) |
| BUG-081 | The "For businesses" page says that clinics can't join yet, but eye clinics and vets can | S4 | none (BUG-051's page) | `fix/bug-081-who-can-join` (merged) | web `closed-kinds.test.ts`, `CategoryPicker.test.tsx`, `for-business/page.test.tsx`, `e2e/for-business.spec.ts` (BUG-081) | 2026-12-30 (tester, main 689accbf on a stack of its own: 15 searches in the form, each closed kind named with its reason and who can join instead; "clinic" offers vets and opticians and says why doctors' clinics are closed; the link opens "Who can join" and the form keeps what was typed) |
| BUG-077 | About 1 id in 30 is broken in logs and job errors: the phone mask takes ten of its digits for a mobile number | S3 | ST-082 | `fix/bug-077-ids-in-logs` (merged) | `UnitTests/LogRedactorTests` (BUG-077) | 2026-12-30 (tester, main 689accbf on a stack of its own: the worker failed 60 deliveries whose event ids hold ten digits like a mobile number, the report's own among them: all 60 whole in the job, its attempt and its dead letter, and in the log; the API's log of the journeys masks 51 numbers and shows none) |
| BUG-051 | The "For business" page isn't built: "For businesses" leads a visitor to one line | S3 | none (02 names the page; no story has it) | `fix/bug-051-for-business` (merged) | `web/e2e/for-business.spec.ts`, web `for-business/page.test.tsx`, `business/BusinessLinks.test.tsx` | 2026-12-30 (tester, main 2b344ef0 on a stack of its own: "For businesses" opens the page from seven kinds of page, without scripts too, at 320, 412 and 1280 px; a new owner went from it through the sign-in to a claim sent in, with one document and one photo; an owner still gets their business; "Claim it" leads there; its promises hold, but for BUG-081. English only, as offered) |
| BUG-080 | Signing out at the moment a device renews its session can leave that device signed in | S3 | ST-010, ST-081 | `fix/bug-080-sign-out` (merged) | `IntegrationTests/SessionRaceTests` | 2026-12-30 (tester, API and web of main 9e23e5df on a stack of its own, and the same checks on f8c08d35, before the fix: one device, all devices and another device signed out as it renewed are out, where each stayed in before; in 60 races with nothing held none stayed in, before all 60; two browsers, 10 times of 10; the other devices stay; a deletion beside a renewal goes through, before it deadlocked) |
| BUG-052 | No customer page links to the Terms, the Privacy Notice, the Grievance Officer or the complaint form, and the legal pages have no header | S3 | ST-080 | `fix/bug-052-legal-links` (merged) | `web/e2e/legal-links.spec.ts`, web `components/SiteFooter.test.tsx`, `legal-pages.test.tsx`, `grievance-page.test.tsx`, `grievance-sign-out.test.tsx` | 2026-12-29 (tester, main 6dda947b on a stack of its own: the four links end 22 kinds of page at 1280 and 412 px; each opens from the home, the results and a shop, with the header and the way back; at 320, 360 and 412 px the Call bar covers none; on a complaint and a report the words stay at sign-in and go at sign-out; the owner's and staff's pages have no footer. English only, as offered) |
| BUG-074 | Android: an item whose deposit is typed as a number of 20 digits or more doesn't open | S3 | ST-114, ST-066 | `st-119-s4b-home-android` (merged) | mobile `offer_text_test.dart`, web `rental-text.test.ts` (BUG-074) | 2026-12-29 (tester, Android 17 emulator, debug APK and API of main 3025c59a on a stack of its own: a room whose stored deposit is "1,000,000,000,000,000,000,000" opens and shows it as stored, with no error in the log; the same on the web. An owner can't type it any more: the form takes a number that long for a phone number, so it was put in the database) |
| BUG-069 | Android: to a screen reader the sign-in number box covers the whole form, ticks and button included | S4 | ST-014 | `fix/bug-053-059-060-068-069` (merged) | mobile `phone_step_test.dart` (BUG-069) | 2026-12-29 (tester, Android 17 emulator, debug APK and API of main 3025c59a on a stack of its own: in the accessibility tree the number box and the code box are 996 x 145 px, each with its own name only. TalkBack itself wasn't tried) |
| BUG-068 | Android sign-in: the red error stays after the number is put right | S4 | ST-014 | `fix/bug-053-059-060-068-069` (merged) | mobile `phone_step_test.dart` (BUG-068) | 2026-12-29 (tester, Android 17 emulator, debug APK and API of main 3025c59a on a stack of its own: the number's error stays at "99999" and goes at a right number; the Terms' error goes when they are accepted) |
| BUG-064 | When sending codes is paused for a number, the web says "Try again shortly", with the button on | S3 | ST-013, ST-014 | `fix/bug-064-065-public-link` (merged) | `SignInForm.phone.test.tsx`, `YourData.code.test.tsx`; `mobile/test/features/account/phone_step_test.dart` | 2026-12-29 (tester, web 2026-12-29, main 3f060eb0; Android 17 emulator, debug APK and API of main 3025c59a on a stack of its own: "We can't send codes right now. Try again in 15 minutes.", Send code held, and another number gets its code at once) |
| BUG-060 | Android: the appeal's hint is cut off: "Someone who didn't make this decision will r…" | S4 | ST-054, ST-093 | `fix/bug-053-059-060-068-069` (merged) | mobile `claim_appeal_test.dart` (BUG-060), at 1x and 2x text | 2026-12-29 (tester, the refused claim's form on main 3025c59a, drawn by the test engine as when it was found: the sentence is read to its end; on the emulator its box grows at 200 % text. The app refuses a screenshot of this screen, as designed) |
| BUG-059 | A room's deposit reads "10000": no ₹ and no comma, beside "₹9,500 / month" | S4 | ST-114 | `fix/bug-053-059-060-068-069` (merged) | web `rental-text.test.ts`, `page.rental.test.tsx`; mobile `offer_text_test.dart`, `offer_kinds_test.dart` (BUG-059) | 2026-12-29 (tester, web 2026-12-29, main 3f060eb0; Android 17 emulator, debug APK and API of main 3025c59a on a stack of its own: a room's "₹10,000", a rental's "₹2,000") |
| BUG-053 | A shop's screen is headed by the branch's name on Android and by the business's name on the web | S3 | ST-043, ST-042 | `fix/bug-053-059-060-068-069` (merged) | mobile `shop_title_test.dart`, `branch_profile_screen_test.dart` (BUG-053) | 2026-12-29 (tester, Android 17 emulator, debug APK and API of main 3025c59a on a stack of its own: "Sri Balaji Electricals" is the title with "Jayanagar" under it, and "Green Nest PG" with "Jayanagar 3rd Block") |
| BUG-018 | Every API test host stays in memory after its test: a full integration run's test process reaches about 18 GB | S3 | ST-001 | fix/bug-018-test-hosts-not-released, PR #138 (merged) | `ApiTests/ApiHostReleaseTests`, `IntegrationTests/ApiHostReleaseTests` | 2026-12-29 (tester, main 3025c59a, 130 tests of sign-in, codes and search in one process: its memory stayed between about 280 and 480 MB with no rise, 384 MB at the end; both regression tests passed. A whole integration run wasn't measured) |
| BUG-013 | A search from within about 10 km of the 180° line or a pole answers 500 | S3 | ST-034 | st-034-search-tuning, PR #39 (merged) | `IntegrationTests/SearchLocationCellTests::A_search_from_the_edge_of_the_map_is_answered`, `UnitTests/LocationCellsTests` | 2026-12-29 (tester, API of main 3025c59a on a stack of its own: eight searches on and beside the 180° line and both poles each answered 200 with OUTSIDE_COVERAGE) |
| BUG-072 | After a reload, Back to the search results now and then forgets the area they were for, and the place in the list | S3 | ST-035 | `fix/bug-072-back-after-reload` (merged) | web `components/search/HistoryWatch.test.tsx`; `e2e/results.spec.ts` (race 12) | 2026-12-29 (tester, main 3f060eb0 on a stack of its own: after another area and a reload, Back kept the first area and said so 20 times of 20) |
| BUG-067 | "Your data": a refused download reads "Try again in {seconds} s.", the braces shown | S4 | ST-115 | `fix/bug-064-065-public-link` (merged) | `web/src/components/account/YourData.test.tsx` ("why a file can't be fetched") | 2026-12-29 (tester, main 3f060eb0 on a stack of its own: a download answered with 429 says "Too many attempts. Try again in 42 s.") |
| BUG-066 | The web says "Closed now" of an open shop on a page read before it opened | S3 | ST-042, ST-066 | `fix/bug-047-048-android-screens` (merged) | web `recorded-branch.test.ts`; `IntegrationTests/RecordedBranchAnswerTests` | 2026-12-29 (tester, main 3f060eb0 on a stack of its own: a page opened at 9:20 am said "Closed now", and the same page at 9:35 am "Open now · Closes 9:00 pm", by the browser's clock) |
| BUG-065 | A shop's earlier phone numbers are kept with no end date | S3 | ST-051 | `fix/bug-064-065-public-link` (merged) | `IntegrationTests/ContactHistoryRetentionTests` | 2026-12-29 (tester, main 3f060eb0 on a stack of its own: the daily job blanked the number of a change 91 days old and kept that of one 89 days old; both rows stay) |
| BUG-063 | An owner and a staff member can't sign out, and nothing says who is signed in | S3 | ST-053, ST-081 | `fix/bug-063-sign-out-everywhere` (merged) | web `e2e/console-account.spec.ts`, `ConsoleAccount.test.tsx`, `StaffPages.test.tsx`, `ProviderShell.guard.test.tsx` (BUG-063) | 2026-12-29 (tester, main 3f060eb0 on a stack of its own: an owner and a moderator each see their masked number, Your data, Back to customer site and both sign-outs, and are signed out after it) |
| BUG-050 | A form's errors are plain text, and stay on screen after the field is put right | S3 | ST-051, ST-052, ST-080 | `fix/bug-050-form-errors` (merged) | web `e2e/form-errors.spec.ts` | 2026-12-29 (tester, main 3f060eb0 on a stack of its own: Add branch and the complaint form: each message in the error colour, gone once its field is right) |
| BUG-049 | Seven forms have no layout: labels touch their boxes and nothing lines up; two run off a phone's screen | S3 | ST-053, ST-051, ST-080, ST-091, ST-081 | `fix/bug-049-form-layout` (merged) | web `e2e/form-layout.spec.ts` | 2026-12-29 (tester, main 3f060eb0 on a stack of its own: the nine forms at 1280 and 412 px: each name above its box, nothing past the edge; the week's Opens and Closes stand beside theirs by design) |
| BUG-046 | The last day to reply or to appeal ends at the hour it began, though the page names the whole day | S3 | ST-050, ST-053 | `fix/claim-last-day` (merged) | `IntegrationTests/ClaimFollowUpApiTests.The_last_day_to_reply_is_the_claimants_to_its_end_in_India` and `The_last_day_to_appeal_…` | 2026-12-29 (tester, main 3f060eb0 on a stack of its own: with both windows begun at 0:01 on their first day, a reply and an appeal were taken on the last day, and the expiry job left the claim open) |
| BUG-048 | Android: every icon is an empty box: the app doesn't include the icon font | S2 | ST-005, ST-097 | PR #263 | mobile `icon_font_test.dart` | 2026-12-28 (tester, Android 17 emulator, debug APK of main c01652c4: the icons are drawn on the shop's screen: Back, the badge's tick, the pin, Call and Directions; the regression tests passed in #263's CI) |
| BUG-047 | Android: no shop or product screen opens: the app can't read the status the API sends | S1 | ST-043, ST-066 | PR #263 | mobile `recorded_branch_test.dart`, `public_branch_reader_test.dart`, `card_contact_buttons_test.dart` (BUG-047); `IntegrationTests/RecordedBranchAnswerTests` | 2026-12-28 (tester, Android 17 emulator, debug APK of main c01652c4: a product, a shop, a service, a rental and a PG each open, and after "Sign in to call" on a result the dialler opens with the number; the regression tests passed in #263's CI) |
| BUG-044 | The alert "claim evidence retention late" reads only the first of its two measures, so a claim's papers that are never dated raise nothing | S3 | ST-093, ST-116 | st-116-claim-words (merged) | `infra/scripts/observability-check.sh` with `alert_rule_cases.py` (CI's `observability` check) | 2026-12-28 (tester: promtool: the rule's four cases pass; with the rule before the fix three of the four give 0) |
| BUG-043 | The home page tells search engines nothing about the site: no `WebSite` data, no canonical address | S3 | ST-042 | PR #258 | web `src/app/[locale]/page.test.tsx`, `layout.test.tsx`, `e2e/home.spec.ts` (BUG-043) | 2026-12-28 (tester, main c0fe1688 on a stack of its own: the home has its data and address, its search address opens the results, and four kinds of page name the picture, which opens) |
| BUG-042 | Rentals: a service apartment's deposit is "Paid to the PG", and an empty rent says "Enter the price." | S4 | ST-114, ST-110 | PR #258 | web `page.rental.test.tsx`, `offer-errors.test.ts`; mobile `offer_kinds_test.dart` (BUG-042) | 2026-12-28 (tester, main c0fe1688 on a stack of its own: "Enter the rent.", and "Paid to the host, not through StepNear.") |
| BUG-041 | Three values the owner settled in DEC-072 aren't in the product: live status up to 24 h, 5 free branches, stock and price freshness | S3 | ST-053, ST-051, ST-023, ST-060 | PR #258 | `UnitTests/LiveStatusRulesTests`, `ShopLocationOptionsTests`; `IntegrationTests/BranchScheduleApiTests`, `LaunchCatalogTests`; web `StatusPage.writes.test.tsx`; mobile `live_status_screen_test.dart` (BUG-041) | 2026-12-28 (tester, main c0fe1688 on a stack of its own: six lengths with 4 hours as the standard, 24 hours "tomorrow"; a sixth branch refused; stock 1 day and prices 7, on a database that had data before migration 0081) |
| BUG-040 | The admin who refused a claim can take its appeal and fill in a decision, and is then told a wrong reason | S3 | ST-052 | PR #258 | `IntegrationTests/VerificationAppealTests.Who_refused_a_claim_cannot_take_its_appeal_and_is_told_so_before`; web `page.admin.test.tsx` (BUG-040) | 2026-12-28 (tester, main c0fe1688 on a stack of its own: who refused the claim gets no "Take case" and the reason, and the API answers 403; a second admin upheld the appeal) |
| BUG-039 | Weekly emergency hours an owner enters are shown to no customer | S3 | ST-042, ST-043 | PR #258 | web `ProfileHours.test.tsx`; mobile `profile_hours_section_test.dart`, `hours_text_test.dart` (BUG-039) | 2026-12-28 (tester, main c0fe1688 on a stack of its own: a guest reads "Emergency service: Every day: Open 24 hours", at a shop and at a home-visit branch) |
| BUG-038 | After new Terms, a signed-in owner is locked out: "We can't find this page", with no way to accept them | S2 | ST-013 | PR #254 | web `e2e/consents.spec.ts`, `ConsentsSheetHost.test.tsx`, `SignInSheet.signed-in.test.tsx` | 2026-12-28 (tester, main c0fe1688 on a stack of its own: the Terms raised under a signed-in owner and customer: both were asked, went on, and kept what they had typed; no code was sent) |
| BUG-036 | A data file or an account deletion that failed for good can't be asked for again: the person is stuck | S2 | ST-015, ST-115 | PR #224 (API), PR #254 (web) | `IntegrationTests/AccountDeletionProcessingTests.A_request_whose_job_failed_for_good_is_carried_out_when_it_is_asked_for_again`; web `YourData.test.tsx` (BUG-036) | 2026-12-28 (tester, main c0fe1688 on a stack of its own: a file whose job died: "Ask again" after a minute and at once after a reload; the file came and downloaded) |
| BUG-037 | When the database hangs, `/health/ready` asks it one more question each second, and each holds a connection | S3 | security scan slice 2 (#230) | branch `fix/bug-037-readiness-one-question` | `UnitTests/DatabaseReadinessTests.A_question_open_for_longer_than_a_second_stays_the_only_one` | 2026-12-27 (tester, main ca82848f on a stack of its own: the database locked for 12 s under 90 probes: one question open, 503, then 200) |
| BUG-035 | A guest is asked to sign in to call a shop that has no phone number | S3 | ST-042 | PR #224 | web `ContactActions.test.tsx`, `CardActions.test.tsx`; `IntegrationTests/ProfileContactTests`, `SearchCardPrivacyTests` | 2026-12-27 (tester, main ca82848f on a stack of its own: a shop without a phone asks no guest to sign in to call) |
| BUG-034 | A moderator can take an appeal or a high-risk case that only a platform admin may decide | S3 | ST-052 | PR #219 | web `admin/verification/[caseId]/page.admin.test.tsx` (BUG-034) | 2026-12-27 (tester, main ca82848f on a stack of its own: a moderator gets no "Take case" on an appeal) |
| BUG-033 | After a rejection the overview says "Not submitted for verification yet", and nothing of the appeal | S3 | ST-053 | PR #219 | web `Overview.verification.test.tsx`, `ProviderHome.test.tsx` (BUG-033) | 2026-12-27 (tester, main ca82848f on a stack of its own: after a rejection the overview says why and how to appeal) |
| BUG-032 | A deleted owner's shop stays verified and managed, with their phone number, and nobody can take it over | S2 | ST-050 | PR #220 | `IntegrationTests/OwnerlessBusinessTests`, `OwnerDataScrubTests`, `OwnerlessReclaimTests` | 2026-12-27 (tester, main ca82848f on a stack of its own: the owner deleted the account: the shop is unmanaged, unverified, without a phone, and another person claimed it) |
| BUG-031 | A claim whose appeal was upheld can't be approved: the page offers only Uphold and Deny | S2 | ST-052 | PR #219 | web `admin/verification/[caseId]/page.admin.test.tsx` (BUG-031) | 2026-12-27 (tester, main ca82848f on a stack of its own: after an upheld appeal the admin approved the claim on the page) |
| BUG-030 | A signed-in owner is refused "Too many requests" after half a minute of ordinary use; everyone behind one connection shares the limit | S2 | ST-001 | PR #214 | `UnitTests/RequestLimitTests`, `ApiTests/RequestLimitTests` | 2026-12-27 (tester, main ca82848f on a stack of its own: 3 minutes of an owner's pages: 324 calls, none refused) |
| BUG-029 | The web's unit tests send fault reports to whatever API runs on port 5080 | S4 | ST-088 | PR #211 | web `src/test/no-network.test.ts` | 2026-12-27 (tester, main ca82848f on a stack of its own: `states.test` with an API answering on 5080: no call reached it) |
| BUG-028 | A new branch's location notice speaks of a previous location | S4 | ST-053 | PR #211 | web `BranchPage.location.test.tsx`, `BranchPage.preview.test.tsx` (BUG-028) | 2026-12-27 (tester, main ca82848f on a stack of its own: a new branch's notice speaks of its own location only) |
| BUG-027 | Right after a branch is published, its products page says customers can't see it | S3 | ST-053 | PR #211 | web `ProviderShell.refresh.test.tsx`, `BranchPage.publish.test.tsx` (BUG-027) | 2026-12-27 (tester, main ca82848f on a stack of its own: the products page right after publishing says nothing of customers not seeing it) |
| BUG-026 | The overview says "Not submitted for verification yet" after the claim was submitted | S3 | ST-053 | PR #211 | web `Overview.verification.test.tsx` (BUG-026) | 2026-12-27 (tester, main ca82848f on a stack of its own: after submitting, the owner's pages say "Submitted – waiting for review") |
| BUG-025 | "Localities you serve" refuses every locality, and doesn't say which | S2 | ST-051 | PR #211 | web `BranchPage.area.test.tsx` (BUG-025), `branch-settings-form.test.ts` | 2026-12-27 (tester, main ca82848f on a stack of its own: a home-visit branch saved the distance it serves and was published) |
| BUG-024 | A new owner whose only business isn't verified yet is offered no way to verify it | S2 | ST-053 | PR #211 | web `Overview.verification.test.tsx` (BUG-024) | 2026-12-27 (tester, main ca82848f on a stack of its own: the home, the list and the overview of an unverified business offer the verification) |
| BUG-023 | A server-rendered page can be of any age, not 5 minutes, for its first visitor after a quiet time | S3 | ST-042 (found in ST-066) | branch fix/bug-023-guest-read-age | `web/src/lib/server-api.test.ts::is read again, once, before the first visitor sees it`, `::says not found at once for what was removed meanwhile`, `::is unavailable, never old, when the API doesn't answer` | 2026-12-27 (tester, main ca82848f on a stack of its own: a price changed, nobody on the page for 6 minutes: the first visitor read the new one) |
| BUG-022 | The evidence retention job can deadlock with a claimant's file removal or with an appeal decision | S3 | ST-093 (code of ST-050/ST-053) | st-093 (merged) | `IntegrationTests/ClaimRetentionTests.Locks.cs::A_removal_waiting_on_a_held_row_and_the_job_both_finish` | 2026-12-27 (tester: a deadlock has no steps to repeat by hand; the regression test was read, and it forces the lock) |
| BUG-021 | A draft's creator is offered no "Price still correct" and no stock save, which the API allows them | S3 | ST-053 | branch st-053-slice-e2 | `catalog-access.test.ts::lets a draft's creator write, never publish, on its unverified business`, `::offers a draft's creator the confirms and the stock save (BUG-021)`, `CatalogPage.actions.test.tsx::offers a draft's creator the confirms and says its offers stay drafts` | 2026-12-27 (tester, main ca82848f on a stack of its own: a draft's creator saved the stock of a draft) |
| BUG-020 | A branch manager or catalog editor reads "Only the business owner can publish", but the API lets them publish | S3 | ST-053 | branch st-053-slice-e2 | `catalog-access.test.ts::reads a branch manager's rights from API-40.4's roles` (and a catalog editor's), `CatalogPage.actions.test.tsx::offers a catalog editor the stock, the price and Publish (S-77, BUG-020)` | 2026-12-27 (tester, main ca82848f on a stack of its own: a branch manager saved a draft and published it) |
| BUG-019 | A claim whose appeal was denied can be appealed again, within 30 days of the denial | S3 | ST-053 (code of ST-050/ST-052) | st-053-slice-f0, PR #156 | `VerificationDecisionTests.A_denied_appeal_is_final` | 2026-12-27 (tester, main ca82848f on a stack of its own: a denied appeal: no form, and the API answers 422 `appeal_not_allowed`) |
| BUG-017 | The e2e journey "the home offers All categories last" fails whenever a local API answers on port 5080 | S4 | ST-022 | PR #73 (72f1e74) | web `lib/api.test.ts`, `e2e/categories.spec.ts` | 2026-12-27 (tester, main ca82848f on a stack of its own: `categories.spec.ts` and `home.spec.ts` with an API answering on 5080: 14 passed) |
| BUG-006 | On a fresh database the worker logs two errors at start-up: it polls before the API has applied the migrations | S4 | ST-002 | PR #77 (62627ec) | `infra/scripts/local-stack-smoke.sh` ("the worker started without an error") | 2026-12-27 (tester, main ca82848f on a stack of its own: an empty volume: the worker started without an error) |
| BUG-005 | API and worker log every SQL statement at Information level (`Npgsql.Command`), about 2.5 lines a second while idle | S3 | ST-001 | PR #76 (f397a80) | `IntegrationTests/ShippedLogLevelTests` | 2026-12-27 (tester, main ca82848f on a stack of its own: 200 lines of the API's log and none is an SQL statement) |
| BUG-004 | Local smoke and perf scripts can silently test a non-compose process on `localhost:5080` | S3 | ST-002 | PR #78 (36404a4) | `perf/test/api-port-owner-sh.test.mjs` | 2026-12-27 (tester, main ca82848f on a stack of its own: another program on the port: named, exit 1; the Docker API on it: exit 0) |
| BUG-016 | During a database outage each worker logs about 6 errors a second, each with a stack trace | S3 | ST-015 | PR #44 (3ea4fd7) | `IntegrationTests/WorkerOutageTests`, `PollPacerTests` | 2026-12-10 (tester: the report's steps with a worker from before the fix and two with it, in the same 55 s outage: 362 errors and 7,865 lines for the old one, 39 errors and at most 279 lines for each fixed one; 9 of the 14 tests fail with the fix taken out) |
| BUG-015 | A phone number ending in a line break counts as a second phone, so one phone can get twice its codes | S3 | ST-010 | PR #37 (198662c) | `IntegrationTests/AuthChallengeTests::Invalid_challenge_requests_are_rejected`, `::The_database_refuses_a_second_spelling_of_a_phone`, `UnitTests/IdentityTests::Only_Indian_mobile_numbers_can_sign_in` | 2026-12-10 (tester: the report's steps on the API built from main c0409fa, fresh database: the line-break spelling is 400 `validation_failed` and no code is stored or sent, where the API built from f8f95ea answered 202 five more times and then 500 on sign-in; the three tests fail with the fix taken out) |
| BUG-014 | A session in regular use never reaches its 90-day limit: the purge deletes the row the limit is counted from | S2 | ST-017 | PR #37 (198662c) | `IntegrationTests/RetentionTests::Purging_a_long_sessions_first_row_does_not_move_its_90_day_limit` | 2026-12-10 (tester: API and worker built from main c0409fa, fresh database, time moved by shifting the session rows' timestamps, the worker's purge before each refresh: 200 up to day 89 with an expiry never past day 90, then 401 on days 91 and 100, where the builds from f8f95ea answered 200 up to day 380; the test fails with the fix taken out, 200 on day 90) |
| BUG-003 | `/health/live` and `/health/ready` share the guest rate limit, so load-balancer probes can get 429 | S3 | ST-002 | branch fix/bug-003-health-rate-limit (merged) | `ApiTests/PipelineTests::Health_endpoints_answer_even_when_the_guest_rate_limit_is_used_up` | 2026-12-01 (tester: fresh compose stack on main 4e6f03a, 30 rapid `/health/live` calls all 200; the test first proves the guest bucket is empty with a 429, then expects live 200 / ready 503, so it fails without the fix) |
| BUG-002 | `GET /v1/categories` returns 500 after the API migrates a fresh database, until it restarts | S3 | ST-001 | PR #5 (36ef494) | `IntegrationTests/MigrationTests::Types_created_by_migrations_are_readable_through_the_same_data_source`, `local-stack-smoke.sh` | 2026-11-29 (tester: fresh compose stack on main 23cbd54, `/v1/categories?lang=en|kn` 200 with Kannada names; regression test shown to fail without the fix) |
| BUG-001 | Kannada pages declare `<html lang="en">` | S3 | ST-004 | PR #2 (4abef75) | `web/src/app/[locale]/layout.test.tsx`, `web/e2e/home.spec.ts` | 2026-11-29 (tester: production build, `/kn` and `/kn/search` → `lang="kn"`, `/en` and `/provider` → `lang="en"`; tests assert the attribute; e2e green in CI) |

## Bug template (copy into a section below)

```
### BUG-<nnn>: <short title>
Severity: S1 | S2 | S3 | S4        Status: NEW        Story: ST-<nnn>
IDs violated: <e.g. LOC-05.1>
Client / version: <web sha | Android x.y.z (build n) | API sha>
Role / language / location: <guest / kn / manual Jayanagar>
Steps to reproduce:
  1. …
Expected (cite doc §): …
Actual: …
Evidence: <screenshot path, response body with phones/OTP redacted, X-Correlation-Id>
Fix: <PR link, commit>          Regression test: <path::test name>
Verification: <date, client, result>
```

## Bug details

### BUG-113: Closing an account from the app asks for a second sign-in on the website, with the Terms accepted again

Severity: S3        Status: NEW        Story: ST-115

- **IDs violated:** none by name. Digital Personal Data Protection Act, s.6(4), from 13 May 2027: withdrawing consent is as easy as giving it
  (lawyer pack 2, L-49)
- **Role / language / client:** customer / en / Android emulator, ad26e49a on a stack of its own
- **Steps:** 1. Sign in to the app. 2. Account, then "Your data: Download it, or delete your account".
- **Expected:** the person can close the account with about as many steps as it took to open it.
- **Actual:** the website opens with "Sign in to see your data": the number, both ticks and a code again, and then a second code to delete.
  Joining takes one code. Someone who wants to leave must first accept the Terms again.
- **Clear ask:** either the app gets the page itself (download, and delete with one code), or it hands its sign-in to the website once. The
  first needs screens and the same words; the second needs a security design. `GET /v1/me/account-closure` and the code's purpose exist.
- **When (owner, 2027-01-02, DEC-134):** later, before the Android app goes public. The pilot is on the web only.
- **Found:** 2027-01-02, the self-check of BUG-105

### BUG-112: Business mode on Android: the open keyboard covers "Send to our team"

Severity: S4        Status: CLOSED        Story: ST-050

- **IDs violated:** none by name
- **Role / language / client:** owner / en / Android emulator (1080×2400, 420 dpi), main 150ccaa1 on a stack of its own
- **Steps:** 1. Staff ask for more on a claim. 2. In the app, open the claim, then "Write your reply". 3. Type a message and, with the
  keyboard still open, look for the button.
- **Expected:** the button that sends stands above the keyboard: a page's one button is "always in sight at its foot" (`ActionFootBar`, UX Q6).
- **Actual:** the keyboard takes the screen from y 1517 down, and the button stands at 2243 to 2369, behind it. The field has several lines,
  so its Enter key starts a new line and doesn't close the keyboard. After Back closes it, the button shows and sends.
- **Cause, read in the code:** `message_page.dart` gives `ActionFootBar` as the page's `bottomNavigationBar`, which a `Scaffold` doesn't lift
  above the keyboard. `special_form_screen.dart` (special days) and `claim_screen.dart` place their bars the same way; not run.
- **Found:** 2027-01-02, verifying BUG-106
- **Fix:** `ActionFootBar` stands on the keyboard, on every page that has it, while at least 280 dp are left above the keyboard. A phone on
  its side has less, so there the keyboard still covers the bar and the field stays in sight.

### BUG-111: On an Android card, "Verified business" takes a tap on 26 dp of height, where the rule is 48

Severity: S4        Status: CLOSED        Story: ST-032, ST-119

- **IDs violated:** UX-DS-13 (touch targets of 48 × 48 dp on mobile)
- **Role / language / client:** guest / en / Android emulator (1080×2400, 420 dpi), main 150ccaa1 on a stack of its own
- **Steps:** 1. Open the home with a verified shop in "Nearby". 2. Tap the mark, then 2 px above it.
- **Expected:** a tap anywhere within 48 dp of height around the mark says what it means.
- **Actual:** the mark takes y 1218 to 1286, about 26 dp. A tap 2 px above it opens the shop.
- **Cause, read in the code:** `VerifiedMark` (`mobile/lib/features/customer/verified_mark.dart`) is a `GestureDetector` as high as its label.
  The result card and a category's list use the same widget; only the home's was measured. BUG-109 was the same fault on the web.
- **Not affected:** TalkBack has the meaning as an action of the whole card, and the link on a shop's or an item's page is 48 dp high.
- **Found:** 2027-01-02, verifying BUG-101
- **Fix:** the card gives the mark each tap on the 48 dp around its middle (`VerifiedMarkReach`); the mark and the card look as before.

### BUG-110: On a computer, "Run by …" at the foot of the page starts 16 px left of the links above it

Severity: S4        Status: CLOSED        Story: ST-080

- **Role / language / client:** guest / en / web at 1280 px, main f0e10927. At 800 and 360 px both start at the same place.
- **Steps:** Open `/en` on a computer and look at the foot of the page.
- **Expected:** "Run by …" starts under the first link.
- **Actual:** the links start at 176 px and "Run by …" at 160; on the results page 76 and 60. Both are at most 960 px wide, but
  `.site-operator` is `content-box`, so its padding is added outside that width (`web/src/app/globals.css`).
- **Clear ask:** one width for both, and a browser test that compares where they start at 1280 px. **Needs first:** nothing.
- **Found:** 2027-01-02, while verifying BUG-101
- **Fix:** both are as wide with their padding. The test compares where they start at 1280, 800 and 360 px.

### BUG-109: On a card, "Verified business" takes a tap on 36 px of height, where the rule is 44

Severity: S4        Status: CLOSED        Story: ST-032, ST-119

- **IDs violated:** UX-DS-13 (44 × 44 px on the web), NFR-11
- **Role / language / client:** guest / en / web at 360 px, main f0e10927
- **Steps:** On the home's "Nearby", a result card or a category's list, tap just above or below the mark.
- **Expected:** the mark takes taps on at least 44 px of height.
- **Actual:** about 36 px: the mark is 24 px high and `.verified-mark::after` adds 6 px on each side (`web/src/app/globals.css`). Just
  outside that area, at its middle, nothing else takes the tap.
- **Clear ask:** a taller area that covers no button or title beside it, and a browser test of its height. **Needs first:** nothing.
- **Found:** 2027-01-02, while verifying BUG-101
- **Fix:** the mark adds 10 px above and below. The test also found the shop's name giving the last 8 px of its 48 to the line under it,
  from before this; the name now stands above that line. Each keeps its height beside the other and the card's buttons.

### BUG-108: The record that staff opened a claim's file goes after about a day, though two rules read it

Severity: S3        Status: FIXED        Story: ST-052, ST-053

- **IDs violated:** DEC-066 (an owner can't take back a file that staff opened), DEC-128 (staff delete a file they have opened)
- **Role / language / client:** owner and moderator / en / API, read in the code of main bfb4e247
- **Steps:** 1. A moderator opens a file of a claim. 2. More than a day later the same moderator opens any other file.
- **Expected:** the first file still counts as opened, for both rules.
- **Actual:** the viewer deleted its caller's rows older than a day, so the file counted as never opened.
- **Found:** 2027-01-02, from the review notes on #351
- **Fix (owner, 2027-01-02: "yes", to keeping the record):** it stays as long as the file. The claim evidence retention job deletes what no rule
  reads (design ST-052 §32, migration 0095).


### BUG-107: "Keep the file" and "Delete the file" touch on the staff's claim page

Severity: S4        Status: CLOSED        Story: ST-052

- **Role / language / client:** moderator / en / web, 1280 px wide, main 6e06f98c
- **Steps:** 1. Open a claim in the staff console. 2. Open a file. 3. Press "This file shows an Aadhaar number".
- **Expected:** a clear gap between the two answers, as deleting can't be undone.
- **Actual:** the two buttons stand edge to edge, with no gap, and look the same (`EvidencePanel.tsx`, the group `delete-file-question`).
- **Clear ask:** put a gap between them, and check the page at phone width. **Needs first:** nothing.
- **Found:** 2027-01-02, while verifying BUG-106
- **Fix:** the two buttons share a row with an 8 px gap, which wraps on a narrow screen. The test measures it at 1280, 412 and 320 px.

### BUG-106: Nobody is told not to send an Aadhaar card, and staff have no step for one that arrives

Severity: S3        Status: CLOSED        Story: ST-050, ST-052

- **Launch row:** C1 (no row of its own)
- **IDs violated:** none by name. Lawyer pack 2, L-48 and launch item 10
- **Role / language / client:** owner and moderator / en / web and Android, read in the code of main 2445bf71. Not run.
- **Steps:** 1. Read what the claim's upload page says before a file is chosen. 2. Look for what a moderator does with a file that shows an
  Aadhaar number.
- **Expected (`Docs/legal/lawyer-review-pack-2-paid-services.md`, L-48):** we never ask for, accept or store an Aadhaar number or card.
  Aadhaar Act, 2016, s.8A(4)(b): no offline verification-seeking entity shall "collect, use, or store an Aadhaar number"; s.33A: a civil
  penalty up to one crore rupees **[Confirmed]**. UIDAI's position on masked copies and photocopies: **[To confirm]**.
- **Actual:** No form asks for Aadhaar: the types are a GST certificate, a shop registration, a bill, a trade licence, an Udyam certificate,
  two kinds of photo and "other" (`infra/db/migrations/0087_claim_work_photo.sql:8`). But the upload page says only who sees the files and how
  long they are kept (`web/src/lib/copy-claims.ts:209`, `wp.upload.privacy`), and nothing of what not to send. No document gives a moderator
  steps: `Docs/ops/runbooks/` has none for the verification queue, and the case page has no reason or button for "shows an Aadhaar number".
- **Clear ask:**
  1. One line on the upload page, web and Android: don't send an Aadhaar card, and cover the number if a paper shows one. Files:
     `web/src/lib/copy-claims.ts`, the Android upload screen's strings (`mobile/lib/l10n/app_en.arb`).
  2. One step for moderators, in a new `Docs/ops/runbooks/verification-queue.md`: what to do when a file shows an Aadhaar number (ask for
     another paper, and have the file deleted), and who deletes it.
  3. **Done when:** both lines are in place, each with a test that reads it, and the Privacy Notice draft says the same.
  4. **Needs first:** nothing for 1 and 2. The lawyer's answer to L-48 may change the words (masked copies). Whether staff can delete one
     file of a claim that they have seen is a product question: today a seen file can't be removed by the claimant.
- **Beside it, not this bug:** a rental's page may say "ID proof (such as Aadhaar or passport)" (`mobile/lib/l10n/app_en.arb:1318`). That is
  what the shop asks of its customer, and it is with the lawyer already (security review ST-110 S-2).
- **Found:** 2027-01-01, from the review of lawyer pack 2
- **Fix:** the line stands on the upload form, web and Android; `Docs/ops/runbooks/verification-queue.md` has the staff's steps; the draft notice
  says the same.
- **Decided (DEC-128, owner, 2027-01-01):** any staff member who reviews claims may delete one file, only because it shows an Aadhaar number.
  Built on `fix/bug-106-delete-aadhaar-file` (API-90.2b, migration 0093): the button stands beside the open file, the owner reads it on their
  claim's page (web and Android), and no approval rests on a deleted file. Tests: `IntegrationTests/StaffEvidenceDeletionTests`, web
  `EvidencePanel.test.tsx`, `ClaimPage.test.tsx`, Android `claim_evidence_removal_test.dart`.
- **Verified on the web, 2027-01-02 (main 6e06f98c, own stack), owner and moderator:** the owner reads the line before choosing a file. Staff
  can't delete a file they haven't opened (409) or for another reason (400), and "Keep the file" keeps it. After "Delete the file" the
  object is gone from storage, the other file of the claim is still there, opening it again answers 410, and the audit names who and why.
  Approval is refused until the owner sends another paper, and then goes through. The owner reads why. `StaffEvidenceDeletionTests` 10 of 10;
  the web tests fail without the upload line and without the "Deleted by staff" words.
- **Not checked:** the picture of the paper itself (the test browser draws no PDF). One file on two claims is covered by its test only.
- **Verified on Android, 2027-01-02 (main 150ccaa1, emulator, own stack), owner:** the claim's page shows the line before a file is chosen, and
  for the deleted licence "Our team deleted this file because it showed an Aadhaar number. If we ask for another paper, cover the number
  first." The owner added an electricity bill and sent the reply; the claim is in review again, with the bill "Added" and the deleted file
  still gone. The Android tests fail without the line and without the words. Found beside it: BUG-112.
- **Later:** the lawyer's answer to L-48 may change the words (masked copies).

### BUG-105: No dark-pattern self-check is written, one tick accepts two documents, and "withdraw a consent" has no control

Severity: S2        Status: BLOCKED        Story: ST-080 (the consent); no story for the self-check

- **Launch row:** C5, C1
- **IDs violated:** LEG-04. Lawyer pack 2, L-22 and launch item 9
- **Role / language / client:** customer / en / web and Android, read in the code of main 2445bf71. Not run.
- **Steps:** 1. Look for a written check of our screens against the dark-pattern list. 2. Open the sign-in form. 3. Read "Your rights" in the
  Privacy Notice, then look for the control.
- **Expected (lawyer pack 2, L-22):** Consumer Protection (E-Commerce) Rules as amended in 2026, rule 4(15): comply with the Dark Patterns
  Guidelines, 2023 "and also conduct yearly self-audit … and a certificate to this effect shall be displayed prominently" **[Confirmed]**; in
  force from 1 January 2027. Whether the Rules bind us from the pilot is the lawyer's question (L-22); our proposed answer is yes. Who signs
  the certificate and by when: L-22 sub-question 2, open. The helpline step (rule 4(7)) as a duty: **[Likely]**. Digital Personal Data
  Protection Act, s.6(4): withdrawal "with the ease of doing so being comparable" to giving consent, in force 13 May 2027 **[Confirmed]**
  (L-49). The pack states no rule on one tick for two documents: it is pack 1's L-06, unanswered.
- **Actual:** 1. No self-check exists: "dark pattern" stands only in the research, the marketing papers and the lawyer packs. 2. One tick
  reads "I accept the {terms} and the {privacy}" (`web/src/lib/i18n.ts:200`), with a second for 18+. Nothing is ticked beforehand. 3. The
  notice says a person may "withdraw a consent, or close your account" (`web/src/app/[locale]/legal/privacy/page.tsx:106`). No page or screen
  offers it. `PUT /v1/me/consents` would record `granted: false`, but nothing sends it, and nothing says what happens to the account then.
- **Clear ask:**
  1. Write `Docs/legal/dark-pattern-self-check.md`: each of the 2023 Guidelines' patterns against our sign-in, consent, claim, report,
     grievance and account-closing screens on the web and Android, with the date, the commit and who checked. The tester and
     ux-localization do it; each finding becomes a bug.
  2. A decision (product owner, DEC): is consent withdrawn by a control of its own in "Your account", or only by closing the account? Then
     either the control is built (web `account`, Android account screen, with what the person is told) or the notice's sentence is changed to
     what is true. Files: `web/src/app/[locale]/legal/privacy/page.tsx`, `Docs/legal/draft-privacy-notice.md` §"Your rights".
  3. A decision, after the lawyer: one tick or two for the Terms and the Notice (`SignInForm`, Android `consent_step.dart`).
  4. **Done when:** the self-check is in the repository with no open finding above S3, the notice promises only what a screen does, and the
     lawyer has said who signs the certificate and where it is shown.
  5. **Needs first:** nothing for 1. The product owner for 2. The lawyer for 3, for the certificate, and for the helpline step, which the
     company (DEC-119) starts.
- **Part 1 done, 2027-01-02:** `Docs/legal/dark-pattern-self-check.md`. Of the 13 patterns none was found in the free service, but for one
  fault, BUG-113 (S3). Part 3 waits for the lawyer.
- **Part 2 done, 2027-01-02 (DEC-134):** the notice and its draft say that closing the account withdraws consent, and where to do it. Test: web
  `legal-pages.test.tsx` (BUG-105).
- **Found:** 2027-01-01, from the review of lawyer pack 2

### BUG-104: The Privacy Notice and its draft say nothing of the record kept of each tap on Call or Directions

Severity: S3        Status: FIXED        Story: ST-117 (the draft), ST-080 (the page)

- **Launch row:** C5
- **IDs violated:** LEG-04. Lawyer pack 2, L-58, L-61 and launch item 8
- **Role / language / client:** customer / en / web, read in the code of main 2445bf71. Not run.
- **Steps:** Read `/en/legal/privacy` and `Docs/legal/draft-privacy-notice.md` for the record of a tap on Call or Directions.
- **Expected (lawyer pack 2, L-58):** the notice names every record we keep. Sections 4 to 7 of the data-protection Act **[Confirmed]**. Until
  May 2027 the notice is judged by the 2011 Rules and by consumer law: "a notice that leaves out a record we keep risks being a misleading
  statement" **[To confirm]**. The pack's words for the pilot: "A record of each tap on Call or Directions: the time, the button and the
  business. Why: to give the business its count of contacts and to find false taps. The business never learns who tapped."
- **Actual:** Each tap is stored by `POST /v1/events/contact-click` as CALL_CLICK, DIRECTIONS_CLICK or WHATSAPP_CLICK, with a rotating session
  id and no user id, IP or phone, and dropped after 90 days (`infra/db/migrations/0036_analytics_events.sql:1-6`, `:17`). Neither the page
  (`web/src/app/[locale]/legal/privacy/page.tsx`) nor the draft has a row for it. The draft's rows at lines 29 and 30 cover search events only.
- **Clear ask:**
  1. One row in the draft's table and one line in the page's list: what is kept (time, button, business, a session id that changes), why,
     90 days, and that the business sees totals only. Say WhatsApp too, as the table stores it.
  2. **Done when:** both have the row, `legal-pages.test.tsx` reads it, and the lawyer has approved the words (L-58). A changed notice is a
     new version (LEG-04).
  3. **Needs first:** nothing to write it. The lawyer's approval before C5 is DONE.
- **Fix:** `Docs/design/ST-083-starter-listings.md`: the filter and its record (§3, §9.3, §9.4), the label's words and where they stand (§4, §9.5),
  no Call before a claim (§7), the removal and its 36 hours (§9.6), and its part in ranking (§9.5). Decided in DEC-124; reviewed by the
  architect and security-privacy (`Docs/security/reviews/ST-083.md`). The lawyer's answers on L-67 still gate showing the listings.
- **Found:** 2027-01-01, from the review of lawyer pack 2
- **Fix:** both the page and the draft name the record. **The 90 days above are wrong:** the job drops a month once it ended 90 days ago,
  so a tap lives 90 to about 120 days (`EventPartitions.cs`). Both say "about 4 months at the most". They also name the place in the
  results, which is stored too. The page's version stays "draft-2026-11", as with its earlier changes: nobody uses the site yet.
- **Verified on the web, 2027-01-02 (main 6e06f98c, own stack):** the page shows both lines. A signed-in customer's tap on Call, made on a
  shop's own page, stored one row: the time, the button, the business and its branch, and a random id. It had no user id, phone or IP. A tap
  from a list of results, made later that day on main f0e10927, stored its place too (1) and still nobody's id. The test fails when either line is changed.
- **Don't close before** the lawyer has approved the words (L-58, C5).

### BUG-103: Lawyers and notaries can join, be verified, rank and carry Call; chartered accountants are fully open

Severity: S2        Status: BLOCKED        Story: ST-064

- **Launch row:** C1 (no row of its own)
- **IDs violated:** 08 §5 Q4 as the lawyer pack now reads it. Lawyer pack 2, L-42, L-44 and launch item 7
- **Role / language / client:** owner and guest / en / API, read in the migrations of main 2445bf71. Not run.
- **Steps:** 1. Read which categories are closed to businesses. 2. Read the profiles of `lawyers-advocates`, `notary` and `ca-tax-gst-filing`.
- **Expected (lawyer pack 2, L-42):** for the pilot the category is hidden, imported entries included, and no claim is taken from an advocate.
  Bar Council of India Rules, Part VI, Chapter II, Section IV, Rule 36: "An advocate shall not solicit work or advertise, either directly or
  indirectly" **[Confirmed]**. *P.N. Vignesh* (Madras HC, 3 July 2024): listing sites "are estopped from taking shelter under section 79"
  **[Likely]**; the Supreme Court issued notice and refused interim relief **[Likely]**; later orders **[To confirm]**. No text was found that
  permits a bare third-party entry. Accountants (L-44): Chartered Accountants Act, First Schedule, Part I, clauses (6) and (7), and ICAI's
  2008 Guidelines, para 3.5 **[Confirmed]**: no listing with aggregators for services reserved to chartered accountants, and no restriction
  for the others. Company secretaries, cost accountants, architects: **[To confirm]**.
- **Actual:** `lawyers-advocates` (16003) and `notary` (16004) have the DIRECTORY profile: no prices, promotions or reviews
  (`infra/db/migrations/0015_taxonomy_launch_catalog.sql:42-43`, `:718-721`). Neither is among the seventeen that
  `0069_category_closed_to_businesses.sql` closes, so a lawyer can create a business, claim it, get "Verified business", be ranked and show
  Call and Directions. `ca-tax-gst-filing` (16001) and `accountants-bookkeeping` (16002) are OPEN_OFFICE, with no rule at all.
- **Clear ask:**
  1. Now, safe whatever the lawyer says: a migration that sets `is_closed_to_businesses = true` for `lawyers-advocates` and `notary`, as 0069
     does, with `ClosedCategoryTests` and the "For businesses" page's list of who can't join yet (BUG-081's words) kept true.
  2. A decision (product owner, DEC): are the two categories hidden from customers as well, in browse, search, suggestions, the sitemap and
     ST-083's import? Closing to businesses leaves the category visible, and a listing already in it stays.
  3. The lawyer's answer on accountants (L-44): may `ca-tax-gst-filing` stay open, and with which words?
  4. **Done when:** no lawyer or notary can enter, the decision in 2 is recorded and built, and L-42 and L-44 are answered.
  5. **Needs first:** nothing for 1. The product owner for 2; the lawyer for 3 and to reopen either.
- **Found:** 2027-01-01, from the review of lawyer pack 2
- **Fixed so far (2027-01-01, DEC-123):** part 1. Migration 0091 closes both categories, and the "For businesses" page and the form say why.
  Part 2, DEC-122: the owner had the categories taken out for now, so migration 0092 hides both: no page, list, search word, suggestion or
  sitemap entry has them (`HiddenCategoryTests`). The starter listings leave them out too (ST-083).
- **Waits for:** the lawyer on part 3 (accountants), and on how lawyers may be shown.

### BUG-102: The starter listings' design has not settled their filter, their "unverified" label or their Call button

Severity: S2        Status: FIXED        Story: ST-083

- **Launch row:** C8, C6
- **IDs violated:** none by name. Lawyer pack 2, L-67 and launch items 4 and 6
- **Role / language / client:** none: ST-083 is TODO and has no design. Read in `Docs/delivery/backlog.md`, DEC-051 and DEC-113 on main 2445bf71.
- **Steps:** Read what is decided about an imported listing that nobody has claimed.
- **Expected (lawyer pack 2, L-67):** the blocked-category and barred-word screen runs on the import before a listing shows, its result is
  kept, and what fails is hidden; advocates are left out (L-42); the free "verified" mark is never on an unclaimed listing; a removal request
  from the business is met within 36 hours. CCPA order of 28 October 2026, para 34: a platform that "compiles data from various sources into
  its database" goes "beyond merely providing access"; paras 36 and 37: acting only on notice is "inherently insufficient" for regulated and
  hazardous goods **[Confirmed]**. Section 79(2)(b) **[Confirmed]**. Whether a one-person business's name, address and phone from map data are
  personal data: **[To confirm]**. No ruling on imported listings was found.
- **Actual:** Decided: the listings are imported for all of Bengaluru, shown as unverified with OpenStreetMap's attribution until claimed
  (DEC-113, DEC-051). Not decided anywhere: which categories and words the import leaves out; the words of the label and where it stands;
  whether an unclaimed listing carries Call, Directions only, or neither, and whether it takes part in ranking; how a business asks for its
  entry to be removed.
- **Clear ask:**
  1. Before any code, `Docs/design/ST-083-starter-listings.md` settles: the filter (the closed categories of 0069, BUG-103's two, 08 §3.26's
     blocked list and BUG-100's barred words, with the result stored for each row); the label's words (with BUG-101); Call or no Call; the
     removal path and its 36 hours (BUG-097).
  2. A decision (product owner, DEC) on the Call button for an unclaimed listing, after the lawyer's advice on L-67 option (c): a plain entry
     with Directions only.
  3. **Done when:** the design is approved by the architect and security-privacy, the decision is recorded, and ST-083's row names both.
  4. **Needs first:** the lawyer on L-67 questions 1, 2 and 4; the product owner's decision.
- **Found:** 2027-01-01, from the review of lawyer pack 2

### BUG-101: "Verified business" says nothing of what was checked, nor that no trade licence was

Severity: S3        Status: FIXED        Story: no story

- **Launch row:** C1 (no row of its own)
- **IDs violated:** D012 in spirit. Lawyer pack 2, L-47 and launch item 5
- **Role / language / client:** guest / en / web and Android, read in the code of main 2445bf71. Not run.
- **Steps:** Find the mark on a result card, a shop's page, an item's page and the home's "Nearby", and look for what it means.
- **Expected (lawyer pack 2, L-47):** the free mark says exactly what was checked and what was not, beside the mark or one tap away.
  *IndiaMART v. Puma* (Delhi HC, 2 June 2025), para 83: it is necessary "to prominently indicate" what was verified, so that "no one is
  deceived" **[Confirmed]**. CCPA order of 28 October 2026, para 29: "Verified" indicators "convey to a visitor that the sellers have been
  vetted" **[Confirmed]**. No "trusted", "popular" or "top" wording anywhere.
- **Actual:** The mark is the two words alone (`web/src/lib/copy-trust.ts:9`; `mobile/lib/l10n/app_en.arb:422`), on `ResultCard.tsx`,
  `ProfileView.tsx:38`, `OfferView.tsx:138` and `NearbySection.tsx:69`, and on the same four Android screens. It has no link and no tap. Only
  a category page explains it, among four questions at its foot: "We checked papers that show who runs the business. We don't check the
  quality of its work." (`web/src/lib/copy-profile.ts:71-73`). Nowhere is it said that no trade licence was checked.
- **Clear ask:**
  1. A short line beside the mark on the shop's and the item's page, and a tap or link from the mark on a card, to one explanation: what we
     checked (a paper that shows who runs the business, and a photo), when, and that we checked no licence for the trade and not the quality.
     Files: `copy-trust.ts`, `copy-profile.ts`, the four components above, the Android strings and screens, the standee's "Verified business".
  2. **Done when:** from every place the mark shows, its meaning is one tap away at most, on the web and Android, with tests; the words are
     those the lawyer approved (L-47, sub-question 5: may "verified" be used when the licence wasn't checked?).
  3. **Needs first:** ux-localization for the words and the place; the lawyer for L-47. The build needs neither to start.
- **Fixed (2027-01-01):** `/en/legal/verified-business` says which papers and photo we look at, when, and what we don't check: the trade's
  licences, the quality, the prices, and the address in person. The mark on a card (results, the home's "Nearby", a category's list) leads
  there on the web and Android; the shop's and the item's page say it in a line beside the mark, with the link. The standee keeps the two
  words: it is paper, and its QR code opens the shop's page, where the line stands. The lawyer still reads the words (L-47, sub-question 5)
  before C1 closes.
- **Verified on the web, 2027-01-02 (main f0e10927, own stack), guest:** the mark on the home's "Nearby", a result card and a category's list
  leads to its meaning at 1280 and 360 px, and Back returns. A shop's and an item's page say beside it "We checked who runs it, not its
  trade licences or the quality of its work", with the link. Four tests fail when the mark and the line are taken out. Found beside it:
  BUG-109, BUG-110.
- **Verified on Android, 2027-01-02 (main 150ccaa1, emulator, own stack), guest:** the mark on the home's "Nearby", a result card and a
  category's list opens its meaning in the browser. A shop's and an item's page say the line beside the mark, with the link. The two card tests
  fail when the tap is taken out. TalkBack itself was not run; its action has a test. Found beside it: BUG-111.
- **Still to do before it closes:** the lawyer's reading (L-47).
- **Found:** 2027-01-01, from the review of lawyer pack 2

### BUG-100: Nothing screens a business's name, its description or a catalog item for barred goods

Severity: S2        Status: NEW        Story: ST-117 (the list and the gate), ST-064; no story for the screen

- **Launch row:** C8
- **IDs violated:** LEG-07 (proposed), 08 §3.26 and §5 Q1. Lawyer pack 2, L-41, L-67 and launch item 4
- **Role / language / client:** owner / en / API and web, read in the code of main 2445bf71. Not run.
- **Steps:** 1. Look for what reads a business name, a description or an item's name before it is saved or shown. 2. Read the prohibited
  list. 3. Look for the seller's acceptance of it.
- **Expected (lawyer pack 2, L-41 and L-67):** explosives and hazardous chemicals, weapons, tobacco and e-cigarettes, liquor, prescription
  medicines, wildlife and the other "not listed at all" rows are blocked before they show, in the catalog, in search and in the import, and a
  record is kept that the block ran. CCPA order of 28 October 2026, paras 36 and 37: removal on notice is "reactive" and "inherently
  insufficient"; "the burden of ensuring that only lawful and compliant products are promoted rests upon the platform" **[Confirmed]**.
  COTPA s.5(1), the e-cigarettes Act s.4, Arms Act s.5, Drugs and Magic Remedies Act s.3 **[Confirmed]**. Liquor online in Bengaluru, and
  pesticides, acids and other licensed chemicals: **[To confirm]**.
- **Actual:** 1. No blocked category exists, and proposals for one are refused (08 §5 Q1). But in an open category nothing reads the words: a
  hardware shop can list a licensed chemical, a general store cigarettes. The only text check is for phone numbers and emails
  (`backend/src/BuildingBlocks/ItsNearby.SharedKernel/ContactText.cs`). What is found is suspended after a report (RPT-02.3). 2. The list is a
  draft with the lawyer's placeholder in it (`Docs/legal/draft-seller-terms.md` §B, "[LAWYER L-04: the list]"), and the Terms page has none.
  3. No acceptance gate is built (ST-117 is BLOCKED).
- **Clear ask:**
  1. A barred-word list as data (a migration, English and the usual local spellings), and a check of the business name, the branch name, the
     description and each item's name and description when saved. The result is stored with its date and list version. A design first
     says what a hit does: refuse, or hold for staff. Files: the Provider and Catalog modules, a new migration, the staff queue.
  2. The same check over what is stored already, once, and over ST-083's import (BUG-102).
  3. The prohibited list in the Terms and the Seller Terms, and the acceptance gate at verification and first publish (ST-117, C8).
  4. **Done when:** a barred word can't reach a public page without staff having seen it, each check has a stored result, and the published
     Terms carry the lawyer's list.
  5. **Needs first:** the lawyer's list (pack 1 L-04, pack 2 L-41) for 3 and for the list's final content; the architect's design and a
     product decision (refuse or hold) for 1. A first list from 08 §3.26 and the "not listed at all" rows can be built now.
- **Found:** 2027-01-01, from the review of lawyer pack 2

### BUG-099: No page says how results are ordered, and the category page names three factors where the ranking has five

Severity: S2        Status: FIXED        Story: no story (the words: ST-119, ST-032)

- **Launch row:** C1 (no row of its own)
- **IDs violated:** SRCH-04 in what is said of it. Lawyer pack 2, L-40, L-39 and launch item 3
- **Role / language / client:** guest / en / web, read in the code of main 2445bf71. Not run.
- **Steps:** 1. Look for a public page on the order of results. 2. Read "Can a business pay to come first?" on a category page. 3. Read the
  weights.
- **Expected (lawyer pack 2, L-40):** "How results are ordered" is published before the first invited shop, with the parameters in descending
  order of weight. E-Commerce Rules as amended in 2026, rule 5(3)(f): "an explanation of the main parameters in descending order"; rule
  4(11)(c): no misleading of users "by manipulating search result" **[Confirmed]**. Whether the Rules bind us from the pilot: L-22, the
  lawyer's question; our proposed answer is yes. L-39: publish only promises the code enforces.
- **Actual:** 1. There is no such page, on the web or in the app. 2. The answer reads: "No. The order comes from how well it matches, how near
  it is and how fresh its details are. Payment never changes it." (`web/src/lib/copy-profile.ts:74-77`, again at `:160-163`). 3. The score is
  0.40 match, 0.20 distance, 0.15 freshness, 0.15 trust, 0.10 quality (`SearchOptions.cs:143-149`; `ReqSec/07` SQ-5). Trust and quality,
  a quarter of the score, are not named; and exact offers stand before possible sellers whatever the score (SRCH-01.1). The "For businesses"
  page says "mainly" already (`web/src/lib/copy-business.ts:25`); the category page does not.
- **The branch `copy/order-cant-be-bought`** (local, not pushed, not merged) rewords both: "The order of results can't be bought", "Are these
  results paid for?", and that advertisements will be marked "Ad". It keeps the three factors in the category answer, without "mainly".
- **Clear ask:**
  1. A short page, `/en/legal/how-results-are-ordered` or beside the FAQ, linked from the footer and the Android Legal screen: the groups
     (exact offers first), then the five factors in the order of their weight, in plain words, what "trust" and "quality" count, and that
     payment is none of them. The words come from `Search:Weights`, and a test fails when a weight's order changes and the page doesn't.
  2. The category answer and the "For businesses" body name the same factors in the same order, or link to the page. If
     `copy/order-cant-be-bought` merges first, it carries this.
  3. **Done when:** the page is live in both clients, every sentence about the order agrees with the weights, and the lawyer has read it (L-40).
  4. **Needs first:** search-relevance for the true list; ux-localization for the words. The lawyer's reading before C1 closes, not before
     the build.
- **Fixed (2027-01-01):** `/en/legal/how-results-are-ordered` gives the groups of DEC-117, then the five factors by weight, linked from the
  footer, the Terms, the category page and the Android Legal screen. `web/src/lib/ranking-factors.test.ts` reads the API's `Search:Weights`
  and fails when their order and the words differ, also for the category answer and "For businesses". The page says that a verified business
  can count for a little less while staff look into a possible fraud (DEC-104), without the number of reports; the owner agreed to that
  sentence on 2027-01-02. The lawyer still reads the page (L-40) before C1 closes.
- **Verified on the web, 2027-01-02 (main f0e10927, own stack), guest:** the page opens from the footer, the Terms, a category page and the
  "Verified business" page. The groups, the five factors, the tie and the two sorts agree with `SearchRanker` and the weights, read side by
  side. The category answer and "For businesses" name the same five in the same order, and a search for "plumber" listed the plumber before
  a related service. The page fits 320 px. The test fails when a weight's order changes. The small catalog had no "may sell it" result to look at.
- **Verified on Android, 2027-01-02 (main 150ccaa1, emulator, own stack), guest:** from the home, "Terms, privacy and grievances" opens the
  Legal screen, whose "How results are ordered" opens the page in the browser, and Back returns to the app. The Legal screen's test fails
  when the row leads elsewhere.
- **Still to do before it closes:** the lawyer's reading (L-40).
- **Found:** 2027-01-01, from the review of lawyer pack 2

### BUG-098: No page says who runs the service: no legal name, office address or customer-care contact, and no setting for a postal address

Severity: S2        Status: BLOCKED        Story: ST-080 (the setting and the pages), ST-117 (C7)

- **Launch row:** C7, C10, C2
- **IDs violated:** LEG-01 (name, email and postal address). Lawyer pack 2, L-22, L-65 and launch item 2
- **Role / language / client:** guest / en / web and Android, read in the code of main 2445bf71. Not run.
- **Steps:** Read the footer, the Terms, the Privacy Notice, the Grievance Officer page and the Android Legal screen for who operates the
  service and where to write.
- **Expected (lawyer pack 2, L-22 and L-65):** the company's legal name, registered office, CIN, customer-care contact and the Grievance
  Officer's contact are shown. E-Commerce Rules, rule 4(2) **[Confirmed]**; IT Rules r.3(2)(a): the officer's name and contact details
  "prominently" published **[Confirmed]**; Companies Act, 2013, s.12(3)(c) **[Confirmed]** (as enacted); the website rule of the Companies
  (Incorporation) Rules, r.26: **[To confirm]**. Whether the officer may be shown by role alone: L-22 sub-question 6, open.
- **Actual:** The API gives the officer's name and email only, and both are placeholders: "To be appointed" and an `.example` address
  (`GrievanceOptions.cs:35-36`, `GrievanceEndpoints.cs:65`). There is no setting for a postal address, as DEC-079 noted, so LEG-01's third
  part can't be published. `OfficerContact.tsx` shows the two lines. No page, and not the footer (`SiteFooter.tsx`), names an operator, an
  office, a company number or a customer-care contact; there is no "About" page.
- **Clear ask:**
  1. Now, with placeholders: settings for the operator (legal name, registered office, CIN, customer-care email and phone) and for the
     officer's postal address, under `Support:Grievances` or a new `Legal:Operator`, given by `GET /v1/legal/policies`; shown in the footer,
     the Terms, the Privacy Notice's "Contact", the Grievance Officer page, an "About and legal" page and the Android Legal screen. Outside
     Development the API refuses to start while any of them is a placeholder. Files: `GrievanceOptions.cs`, `GrievanceEndpoints.cs`,
     `web/src/lib/legal.ts`, `OfficerContact.tsx`, `SiteFooter.tsx`, the three legal pages, `mobile/lib/core/legal.dart`, `legal_screen.dart`.
  2. Later, in the deploy settings only and never in the repository (DEC-079, L-65): the values, once the company exists.
  3. **Done when:** every place above shows the operator and the officer from settings, a production start with a placeholder fails, and
     the deployed site shows the company's own details.
  4. **Needs first:** nothing for 1. For 2: the company (DEC-119: a One Person Company; the pilot waits for it), the owner's values, and
     the lawyer on whether the officer is named or shown by role (L-22 sub-question 6).
- **Fixed so far (2027-01-01):** part 1. `Legal:Operator` and `Support:Grievances:OfficerPostalAddress`, given by
  `GET /v1/legal/policies`, stand in the footer, the Terms, the Privacy Notice, the Grievance Officer page, "About and contact"
  (`/en/legal/about`) and the Android Legal screen. Outside Development the API doesn't start while one is a placeholder.
- **Waits for:** part 2, the company's own values in the deploy settings (DEC-119), and the lawyer on the officer's name.
- **Found:** 2027-01-01, from the review of lawyer pack 2

### BUG-097: A grievance is given 15 days and one clock, where the rules now ask for 7 days, 36 hours, 2 hours and 3 hours

Severity: S2        Status: BLOCKED        Story: ST-080

- **Launch row:** C10, C2
- **IDs violated:** LEG-01, LEG-05 c, OPS-01.7. Lawyer pack 2, L-26 and launch item 1
- **Role / language / client:** guest and moderator / en / API, web and Android, read in the code of main 2445bf71. Not run.
- **Steps:** 1. Read the grievance settings and how a ticket's dates are set. 2. Read every page and paper that quotes the period.
- **Expected (lawyer pack 2, L-26):** acknowledge in 24 hours and resolve in 7 days; 36 hours for a request to remove unlawful content; 2
  hours for intimate or impersonating images; 3 hours after a court order or an authorised officer's intimation. IT (Intermediary
  Guidelines and Digital Media Ethics Code) Rules, 2021, India Code text "updated as on 10.02.2026", rule 3(2)(a)(i): "resolve such
  complaint within a period of [seven days]", substituted for "fifteen days" by G.S.R. 120(E); its proviso: "[thirty-six hours]"; rule
  3(2)(b): "[two hours]"; rule 3(1)(d): "[three hours]" **[Confirmed]** (read on India Code by us and again by the reviewer). In force from
  20 February 2026: **[Likely]**. Which periods bind us when the pilot starts is the lawyer's to confirm.
- **Actual:**
  1. `ResolveWithinDays` is 15 and `AcknowledgeWithinHours` 24 (`backend/src/Modules/Support/ItsNearby.Modules.Support/GrievanceOptions.cs:11-13`),
     and a unit test holds the 15 (`GrievanceRulesTests.cs:160`).
  2. Every ticket gets the same two dates whatever its category: `GrievanceIntake.cs:54-55`. CONTENT and IMPERSONATION have no shorter
     clock, and nothing records an official order. 05 LEG-01 says a takedown "follows the shorter statutory window"; nothing builds it.
  3. "15 days" is said to the public on the Grievance Officer page (`web/src/app/[locale]/legal/grievance-officer/page.tsx:38`), in the
     Terms (`legal/terms/page.tsx:73`) and on the grievance form's page (`grievance/page.tsx:31`).
  4. It is in the papers: `ReqSec/05` LEG-01 (line 98), `ReqSec/01` OPS-01.7 (line 767), `ReqSec/00` LEG-05 (line 215),
     `Docs/design/ST-080-legal-and-grievances.md:98`, `Docs/ops/runbooks/alerts.md:193`, `Docs/ops/runbooks/locked-account-data-rights.md:7`,
     `Docs/delivery/proposals/seller-terms-and-legal-blockers.md:51`, and the coverage map's grievance rows.
  5. The draft Seller Terms (section C) and Privacy Notice (section 6) give "24 hours" and "reply within 48 hours", and no period to resolve.
- **Clear ask:**
  1. Now, safe whatever the lawyer says: the default becomes 7 days, in `GrievanceOptions.cs` and its test, and every place in 3 and 4 says
     7. The pages should take the figure from `GET /v1/legal/policies`, so that a setting can't disagree with a page again. The two drafts
     get the period to resolve.
  2. A design and a decision (architect, product owner, DEC) for the three shorter clocks: which category or which tick on the form starts
     36 hours and 2 hours; how staff record an order and its 3 hours; the queue's due dates, its states and the `grievance-sla` alert, which
     is not paged today (DEC-049 Q3); what an open ticket made under 15 days gets; who covers the officer's absence.
  3. **Done when:** a new ticket is due in 7 days or sooner by its kind, no page or requirement says 15, the alert fires on the shorter
     clocks in time to act, and LEG-05 c is closed by the lawyer's answer to L-26.
  4. **Needs first:** nothing for 1. For 2: the owner, on cover for 36, 3 and 2 hours with one officer (L-26 sub-question 1), and the
     lawyer, on which periods bind us and whether trade mark complaints are on the 7-day clock (sub-question 3).
- **Found:** 2027-01-01, from the review of lawyer pack 2
- **Fixed so far (2027-01-01, DEC-123):** part 1. The default is 7 days; `GET /v1/legal/policies` gives both periods, and the three pages
  say what it gives, or no figure when it can't be reached. The requirements, runbooks, packs and drafts say 7. A ticket made earlier
  keeps its dates.
- **Decided (DEC-127):** a backup stands in for the officer, and a picture complained of as intimate or impersonating is hidden first. No
  picture is public yet, so the hiding comes with the first story that shows one.
- **Waits for:** part 2's design (due times by kind, the question on the form, the alert to both people), and the lawyer (L-26).

### BUG-096: On a phone an item's name and category touch the left edge of its card

Severity: S4        Status: VERIFIED → CLOSED 2027-01-01        Story: ST-053, ST-097

- **IDs violated:** none by name
- **Role / language / client:** owner / en / web, desktop Chromium at 360 px
- **Steps:** Open a branch's "Products and services" in a window narrower than 600 px.
- **Expected:** All of an item's card starts at the same distance from its edge.
- **Actual:** The name and "Product · Fans" start at the card's edge, 0 px in. The price, the stock and the status start 16 px in. From 600 px
  everything has 16 px, and the list of branches has it at every width.
- **Cause:** `globals.css` gives the cells 16 px by `.provider .branch-table :is(th, td)`, and below 600 px the later
  `.catalog-table th[scope="row"]`, as strong, sets the name's padding to `0.25rem 0`.
- **Found:** 2027-01-01, while testing ST-060
- **Fix:** the later rule sets no padding, so the name has the 16 px of the other cells. The test fails without it, at 360 and 599 px.

### BUG-095: The home and the results move down as the visitor's area becomes known

Severity: S4        Status: NEW        Story: ST-119, ST-097

- **IDs violated:** none by name, as BUG-075. The usual limit for layout shift is 0.1
- **Role / language / client:** guest / en / web, desktop Chromium at a phone's widths
- **Steps:** With an empty browser and an API that knows an area for the visitor's address, open 1. `/en`; 2. `/en/search?q=fan`; 3. the same
  with the `lat` and `lon` of a place.
- **Expected:** The page keeps its place while it finishes loading.
- **Actual:** 1. The home moves by 0.20 at 320 and 360 px, 0.23 at 390 px and 0.17 at 412 px: "Nearby" comes in above "Browse categories" and
  pushes it down 196 px, then gives back 75 px, as no shop was near. 2. The results move by 0.14 at 320 and 360 px and 0.06 to 0.09 from 390 px:
  the button with the area's name takes a second line. 3. They move by 0.19 to 0.22, most of it the notice "These results are for another
  place". Up to 0.10 of each results page is the footer, which comes into the window as nothing was found.
- **Not the cause:** the font and the header, which stay still (BUG-075). It is the same with nothing held back.
- **Why no test sees it:** `e2e/first-visit.spec.ts` answers the area with none, so "Nearby", the area's name and the notice never come.
- **Not measured:** the home with shops near, a results page that has results, a phone.
- **Found:** 2026-12-31, while verifying BUG-075

### BUG-094: "brush" finds no toothbrush, and "lock" no padlock

Severity: S3        Status: VERIFIED → CLOSED 2027-01-01        Story: ST-032

- **IDs violated:** NFR-05, 07 SD-5 (typo tolerance is for typos, and still finds what is there)
- **Role / language / location:** guest / en / Indiranagar, API with the relevance seed
- **Steps:** Search "brush", "colgate brush", "oral b brush", "lock" and "godrej lock".
- **Expected:** The toothbrushes, and the padlock 0.9 km away, as before BUG-085's fix.
- **Actual:** the three with "brush" find nothing at all. "lock" gives a key maker, and "godrej lock" the same key maker as a shop that may
  sell it. The padlock, which the corpus grades as the best answer to "godrej lock" (eh-012), isn't listed.
- **Compared** with the API just before that fix (e518616e), on the same data: "Colgate ZigZag toothbrush" and "Oral-B toothbrush" came for
  "brush", and "Godrej Ultra 7-lever padlock" first for "lock" and "godrej lock". Of 22 searches from four places, only these five and the two
  with "cement" changed. Of the corpus's queries without filters, eh-012 lost its best answer and er-064 ("lakshmi stores") a weak one,
  "Mahalakshmi Provision Stores"; no other lost one that it should have. "locks" still finds the padlock, by the category's name.
- **Cause:** since BUG-085 a typed word that stands only inside a longer word of the title doesn't resemble it. "brush" in "toothbrush" is to that
  rule what "cement" in "replacement" is. Its note counted on categories' names and aliases; Personal care & toiletries has "toothbrush" but
  not "brush", and Locks & door hardware is named "Locks" and has neither "lock" nor "padlock".
- **For the fix:** where the word stands can't decide it: "replacement" ends in "cement" as "toothbrush" ends in "brush". Best are words in the
  catalog's data, checked one by one: "lock" and "padlock", "brush" for a toothbrush and for a paint brush too, so it can't name one category.
  Judged queries for them come first. A look for words inside words when nothing else is found would list "replacement" again wherever there is
  no cement. ST-060's Q6 doesn't touch this part. "bike" and "motorbike" weren't tried: the seed has none.
- **Fix:** words in the catalog's data (migration 0090), and no change to how titles are compared. "Lock" also searches "padlock", and "brush"
  also "toothbrush", "paintbrush" and "hairbrush"; "paint brush" and "hair brush" are phrases of their own. "Lock", "padlock" and "door lock"
  name Locks & door hardware, and "paint brush" names Paints & painting supplies. "Lock repair", "lock opening" and "locksmith" name the
  locksmiths: with "lock" as a name alone, "lock repair" had begun to ask for a lock to buy, and lost the key maker.
- **Seen:** on the relevance seed, before (15b1e006) and after (ddf85c41), 98.6 % of the queries pass instead of 97.6 %, and nDCG is 0.816 instead of
  0.803. "Lock", "godrej lock" and "padlock" give the padlock first; "brush", "colgate brush" and "oral b brush" the toothbrushes, where they
  found nothing. "Cement" still finds no "replacement". The regression tests fail without the migration.
- **Left:** "paint brush" (eh-092) lists the paint shop's paint and putty, as no document in the seed is a paint brush. It found nothing before, and
  the query still counts as failing. "Bike" and "motorbike" still weren't tried.
- **Found:** 2026-12-31, while verifying BUG-085

### BUG-093: The opened "Account" menu hangs over a phone's left edge

Severity: S3        Status: VERIFIED → CLOSED 2026-12-31        Story: ST-097

- **IDs violated:** NFR-11.1: WCAG 2.1 AA 1.4.4, text can be made twice as large and still be read and used
- **Role / language / client:** signed in / en / web, a phone up to 394 px wide; with larger text at 412 px too
- **Steps:** 1. Signed in, open any customer page on a phone 360 px wide. 2. Press "Account". 3. The same with the text at 200 %.
- **Expected:** The menu stands inside the window, and each of its lines can be read.
- **Actual:** Its left 14 px are outside the window, so its edge is cut off. At 200 % text and 390 px it reaches 178 px past the edge:
  of "Sign out" nothing is seen, and of "Sign out of all devices" only "f all".
- **Cause:** the menu opened to the left from its button. On a small phone, and with larger text, the header has more rows and the button
  stands at the left of one. So since the menu was built (ST-097 slice 4). The place of the menu was tested in both consoles
  (BUG-063), not in the customer's header.
- **Fix:** in the customer's header the menu opens from the row that holds the button, and that row stands at the right.
  Nothing is new for a guest at the usual text size; with larger text "For businesses" and "Sign in" stand at the right of a second row.
- **Seen:** the tests failed before the fix, and again with each of its three rules taken out. Text at 125, 150 and 200 % at 320 to 640 px, on
  an owner's, a staff member's and a customer's page. In Chrome on the Android emulator at 360 and 392 px, at the usual text size.
- **Found:** 2026-12-31, by measuring the narrower button for BUG-092, which would have cut off 26 px

### BUG-092: Signed in, a customer page moves down as "Account" appears

Severity: S4        Status: VERIFIED → CLOSED 2026-12-31        Story: ST-097

- **IDs violated:** none by name, as BUG-075
- **Role / language / client:** signed in / en / web, a phone 389 to 394 px wide
- **Steps:** Signed in, open `/en/for-business` on a phone 390 px wide.
- **Expected:** The page keeps its place while it finishes loading.
- **Actual:** The header keeps the place of "Sign in" (81 px) until the session is known. "Account" is 99 px wide, so the menu goes
  under the logo and the page moves down 48 px. The header has one row again from 395 px. Up to 388 px it has two rows from the start.
- **Fix:** up to 409 px "Account" has 10 px at its sides in place of 16. The row needs 350.6 px then, and a phone of 389 px has 357. The
  button is 87 px wide and 48 px high. From 410 px on nothing changes, so the workflow pictures (412 and 1280 px) stay true.
- **Seen:** the tests failed before the fix and again with its rule taken out. With the letters 0.2 px and the stand-in fonts 3 %
  narrower or wider the header keeps its rows. In Chrome on the Android emulator (Android 17) at 392 px the page moved by 0.189 in all
  before, and by 0.0002 with the fix. Not seen on an iPhone.
- **UX review** (2026-12-31, both bugs): the button keeps its 48 px, its words and its place in the keyboard's order; axe finds nothing
  in the open menu at 412 and 1280 px, light and dark. No new words.
- **Found:** 2026-12-31, by measuring the header for BUG-075. Before that fix it did so on every phone up to 406 px

### BUG-091: "personal care products" finds nothing

Severity: S3        Status: FIXED        Story: ST-032

- **IDs violated:** NFR-05, 01 §3.2 (understanding a query)
- **Role / language / client:** anyone / en / API, relevance seed of `st-060-q6-queries` (query er-069)
- **Steps:** Search "personal care products" beside a supermarket with nine personal-care offers and near a fancy store.
- **Expected:** The shops and offers of Personal care & toiletries.
- **Actual:** No result.
- **Cause (by reading):** every word must match. "products" stands in one alias, "cleaning products", so the catalog knows it, and
  a second look never leaves out a word the catalog knows (`SecondLookWords.TextsOf`). No document has all three.
- **To decide with the fix:** which words name nothing by themselves ("products", "items"), by the lesson on lists of words to ignore.
- **Fixed by:** "product", "item" and "thing" and their plurals are general words, which a second look leaves out unless the query names a
  category (design `BUG-007-second-look.md` §3.4). "milk products" found nothing either, and does now; "cleaning products" keeps its word.
  The corpus went from 98.3 % to 99.0 % (fc06b2fb, 4d9f6d13).
- **Found:** 2026-12-31, the first run of ST-060's Q6 queries

### BUG-090: Search over full catalogs is too slow at 40 req/s

Severity: S3        Status: PAUSED        Story: ST-032, ST-060

- **IDs violated:** NFR-01 (p95 at most 500 ms)
- **Steps:** `PERF_STOCKED_SHOPS=1 bash perf/run.sh search search-signed-in --rates 10,20,40` (design ST-060 §23.17)
- **Expected:** p95 at most 500 ms, for each kind of query.
- **Actual:** 298, 362 and 870 ms; signed in 322, 370 and 1,599 ms. A search of only a place: 367, 499 and 1,108 ms. Over the launch-like
  shape the same searches take 97, 169 and 180 ms.
- **Cause of the place searches (the plan pass):** 298 and 481 ms went into one statement, `PlaceSearchSql`'s candidates. It reads every
  offer whose service area may cover the place, 33,895 of them, and sorts the 22,052 that do to keep 1,000. Each offer of a home-visit
  business carries its whole area. The other kinds' cause isn't looked into.
- **Also at 5 users at once** (2026-12-31, evening, design §23.18): 506 and 516 ms on `main` 935311bd and 519 ms with DEC-117, so the speed
  gate can fail on it whatever a change does. The afternoon's runs took 354 to 384 ms, with 17,652 pages read in that statement, not 22,814.
- **Bearing:** not at launch, when shops list little. The seed lets a quarter of the shops be home-visit businesses, with up to 999
  offers each; real ones list far fewer, so this is the bad end.
- **Fixed in part** (2027-01-02, design `BUG-089-place-reads.md` §3.3): the statement checks areas only until it has 1,000. A
  search of only a place takes 289 and 356 ms at 10 and 20 req/s, where `main` took 364 and 427 the same day; signed in 278
  and 320, not 375 and 456.
- **Left:** 40 req/s. `search` 657 ms (`main` 635), signed in 889 (`main` 1,457), and a place 872 and 1,083. Most other kinds are
  over 500 ms too, with Postgres at 4.9 processors, and their cause isn't looked into.
- **Found:** 2026-12-31, ST-060 slice 7

### BUG-089: The home's "Nearby" gives out between 20 and 40 req/s

Severity: S3        Status: FIXED        Story: ST-119

- **IDs violated:** NFR-01 (p95 at most 500 ms; an error rate of at most 1 %)
- **Steps:** `bash perf/run.sh discovery-home --rates 10,20,40` over 5 lakh launch-like documents (design ST-060 §23.17)
- **Expected:** p95 at most 500 ms.
- **Actual:** 220 and 294 ms at 10 and 20 req/s; at 40, 3.3 s, 11 % of the requests failed, and Postgres kept 6.3 processors busy.
- **Bearing:** its cost grows with the verified businesses. In the seed they are 30 % of all; with 110 it took 33 ms one at a time and 67 ms
  at five (developer notes, ST-119 slice 4a). Every opening of the home asks for it, so it comes before the search does.
- **Cause:** the statement checked and sorted every verified service area in the cell to keep 1,000, and read the nearest
  storefronts even when those had filled the list.
- **Fixed by:** it checks areas only until the list is full and reads storefronts only for the room left, with an index of the
  verified ones by cell (0097, 0098; design `BUG-089-place-reads.md`). On 2027-01-02: 101, 121 and 195 ms at 10, 20 and 40 req/s
  and no errors, where `main` took 214, 280 and 3,571 ms with 24 % failed.
- **Found:** 2026-12-31, ST-060 slice 7

### BUG-088: "Show all days" does nothing in the owner's preview

Severity: S4        Status: VERIFIED → CLOSED 2026-12-31        Story: ST-053, ST-097

- **IDs violated:** SCR-WP-05 (the preview shows what customers will see)
- **Role / language / client:** owner / en / web, 1280 and 412 px
- **Steps:** 1. As an owner open a branch that has opening hours. 2. Under "What customers will see" press "Show all days".
- **Expected:** As on the customer's page: a phone shows today and opens the week on a tap; a wide window shows the week and no button.
- **Actual:** Every day shows at both widths, and the button only changes its own words to "Show less".
- **Cause:** the week is folded by `profile.css`, for what stands in `.profile`. The preview draws the same hours without either.
- **Fix:** the preview has the shop page's style. The hours fold as there, and open or closed stands in its coloured box; on a wide window the
  preview is at most 640 px wide, so a day and its hours read as one line.
- **Found:** 2026-12-30, while verifying BUG-058

### BUG-087: Rooms, services and items for rent can be filtered by stock

Severity: S4        Status: VERIFIED → CLOSED 2026-12-30        Story: ST-060

- **IDs violated:** DEC-112 (each business's own words), SCR-WP-09
- **Role / language / client:** owner / en / web
- **Steps:** 1. As the owner of a PG, of a home-visit service or of a rental, open the branch's list. 2. Open "Filters".
- **Expected:** Only filters that can find something in this list.
- **Actual:** "Stock: In stock, Low stock, Out of stock, More stock on the way, Not sure", and "Stock needs confirming" under "Needs confirming".
  Rooms, services and items for rent have no stock, so each of them empties the list.
- **Fix:** both are left out where everything the business does is a service, a rental or a stay. An address that already holds one lists
  everything, as with every filter the page doesn't offer (D-E6, S-81). Seen on a stack of its own with a plumber, a rental, a PG and a shop.
- **Found:** 2026-12-30, while verifying BUG-054

### BUG-086: Android's Today says nothing of a business that customers can't find

Severity: S4        Status: VERIFIED → CLOSED 2026-12-30        Story: ST-054

- **IDs violated:** DEC-059 item 3 (a new business isn't found until a branch is published, and its owner is told), SCR-MP-01
- **Role / language / client:** owner / en / Android 17 emulator
- **Steps:** 1. Get a new business verified and add no branch. 2. Open the app in business mode.
- **Expected:** As on the web's overview: "Customers can't find it until you publish your shop's address or the areas you serve."
- **Actual:** "Verified – we've confirmed you run this business." and "Needs your attention (0)  Nothing needs your attention." The app says the
  sentence on the claim only, and Today no longer links to a claim once it is approved.
- **For the fix:** the web shows it when the business is verified and `publishedBranchCount` is 0. A branch is added on the web, so the app
  could offer "Open on web" beside it.
- **Fix:** the verification card says the web's sentence and offers "Open on web", when the business is verified, the user is its owner and
  no branch is published. Not while the branches can't be read, and not when one is suspended, as on the web.
- **Found:** 2026-12-30, while verifying BUG-079

### BUG-085: "cement" also lists "replacement" offers

Severity: S4        Status: VERIFIED → CLOSED 2026-12-31        Story: ST-032

- **IDs violated:** NFR-05, 07 SD-5 (typo tolerance is for typos)
- **Role / language / location:** guest / en / Bengaluru, API with the relevance seed
- **Steps:** 1. Search "cement" or "cement dealer".
- **Expected:** Cement, and the shops that sell it.
- **Actual:** These come, and with them "Tap or washer replacement" and the laptop replacements.
  Worse, found while fixing it: a search ends at the first ring with three offers, so with three replacements nearby the cement 8 km away
  isn't listed at all.
- **Cause:** five of the seven three-letter pieces of "cement" are in "replacement", so its likeness is 0.71, over the 0.6 that `<%` in
  `SearchSql.cs` asks for. It doesn't come from BUG-007's fix: the word is typed right, and no second look is made.
- **Fix:** a title that has the typed word only inside a longer one, at the start of no word, doesn't resemble it. Misspelt words, the
  beginning of a word ("photo" for "photographer") and a part of a model number ("1200" for "HS1200") are found as before.
- **What it costs:** "lock" no longer finds "padlock" by its title alone, nor "brush" "toothbrush" or "bike" "motorbike". The word needs a
  category's name or an alias that finds it, and "lock" and "brush" have none: BUG-094.
- **Measured** (2026-12-31, local): relevance 98.9 % before (568386c5), 99.3 % after (a24f7868), nDCG@10 0.782 and 0.784, corpus a6aa4aa037d0 of
  272 queries. eh-087 ("cement", 11.4 km away) failed and passes; no query got to fail, but the brand queries' nDCG went from 0.745 to 0.734.
  Speed, 40,000 documents: `search` p95 92.0 ms (main 90.6 and 92.9), `search-second-look` 143.8 ms (main 133.5 and 141.1). Two earlier
  sessions, one of them failed, had other work on the laptop; they are in the history with that note.
- **Found:** 2026-12-30, while verifying BUG-007

### BUG-084: An everyday item with one more word finds nothing

Severity: S3        Status: VERIFIED → CLOSED 2026-12-30        Story: ST-032

- **IDs violated:** NFR-05, SRCH-01
- **Role / language / location:** guest / en / Bengaluru, API with the relevance seed
- **Steps:** 1. Search "toor dal": offers come. 2. Search "toor dal urgent", "toor dal bestest" or "rose bouquet today".
- **Expected:** What "toor dal" finds, and the page says which words it used, as for "laptop repair zubaida".
- **Actual:** Nothing. The second look keeps the words the catalog knows, from its categories, brands and synonyms. It knows neither "toor" nor "dal",
  though shops list them, so it has nothing left to search for.
- **For the fix:** `Docs/design/BUG-007-second-look.md` §3.2 names this limit. Either words for such items (grocery first), or a second look that also
  knows the words of the listings.
- **Found:** 2026-12-30, while verifying BUG-009
- **Fix:** when the catalog knows none of the words, the offers' titles are asked which of them they have, and the others are left out; the page
  says so. Design §3.3.

### BUG-083: The claim's page says what to publish first, to a business that has published

Severity: S4        Status: VERIFIED → CLOSED 2026-12-30        Story: ST-053, ST-054

- **Steps:** Get a new business verified, publish its first branch, then open its claim again ("See your claim").
- **Expected:** Nothing about being found, or that customers can find it.
- **Actual:** "Customers can't find it until you publish your shop's address or the areas you serve." on the web and in the app. The words
  before BUG-079 stayed as well, and said something untrue ("it has no shop location"). The business's overview is right: it looks at the
  branches.
- **Cause:** the claim's page knows the claim only, and shows the sentence for every approved claim of a new business.
- **Fix:** the page reads the business's branches, and says it only while none has been published or each is hidden. While they
  are read, or when they can't be, it says nothing. The app reads them when the claim opens, not from what Today kept.
- **Found:** 2026-12-30, by reading (UX review of BUG-079, U-2)

### BUG-082: Android sign-in: the code's error stays after the code is typed

Severity: S4        Status: VERIFIED → CLOSED 2026-12-30        Story: ST-014

- **IDs violated:** NFR-11. BUG-068 was the same at the number and the Terms; its fix left the code's box out.
- **Steps:** 1. Ask for a code. 2. Press "Verify and sign in" with the box empty. 3. Type the six digits.
- **Expected:** The error goes when six digits are typed.
- **Actual:** "Enter the 6-digit code." stays, in red, until the button is pressed again. The code is accepted then.
- **For the fix:** `code_step.dart` doesn't tell the flow of a change, as `phone_step.dart` does with `changeMobile`.
- **Found:** 2026-12-30, Android 17 emulator, main 689accbf
- **Fix:** the error at the box goes once six digits are typed; "No attempts left" stays until a new code is asked for. The web's code boxes
  did this already.
- **Checked before the merge:** 2026-12-30, Android 17 emulator, the branch's own build: the error stays at five digits and goes at the
  sixth, after an empty box and after a wrong code; the right code then signs in.

### BUG-081: "Clinics" on the "For businesses" page is wider than what is closed

Severity: S4        Status: VERIFIED → CLOSED 2026-12-30        Story: none (BUG-051's page)

- **IDs violated:** DEC-078 (which kinds are closed for the pilot), DEC-106 (the page's words are true of what is built)
- **Role / language / client:** guest / en / web
- **Steps:** 1. Open `/en/for-business` and read step 2. 2. Sign in, add a business, and find the category "clinic".
- **Expected:** The page names only kinds that can't join.
- **Actual:** "Some kinds of business can't join yet, such as clinics, home tutors and home-made food." The form offers "Veterinary clinics" and
  "Eye clinics & opticians"; only "Clinics & doctors" is closed. A vet or an optician may leave after reading it.
- **For the fix:** name the closed kind, such as "doctors' clinics". The words are the owner's to approve (DEC-106).
- **Found:** 2026-12-30, main 2b344ef0 on a stack of its own
- **Fix:** the page says "doctors' clinics", and under "Who can join" names each closed kind with the reason and who close to it can join, and
  what is never allowed. The form's category search says the same for what it finds (owner, 2026-12-30, DEC-111). One list serves both, and
  a test compares it with the migrations.

### BUG-080: A sign-out can miss a device that is renewing its session

Severity: S3        Status: VERIFIED → CLOSED 2026-12-30        Story: ST-010, ST-081

- **IDs violated:** ID-X1, DB-01.2, API-10.5; CS-46 (two requests at once)
- **Role / client:** anyone signed in; the API, so every client
- **Steps:** 1. A device renews its session. 2. At that moment the person signs it out, or all their devices.
- **Expected:** The device is signed out.
- **Actual:** The sign-out ended the session it saw and missed the one the renewal was adding, so the device stayed signed in. The same for
  one device ended from the list, and when a used renewal token came back. Without any timing: a sign-out with the access token from
  before the last renewal left that device's session live, and "all devices" answered 401.
- **Cause:** a renewal and a sign-out locked no row in common that covers a session still being added, and a sign-out looked for the
  token's own session, not for the device's.
- **Fix:** both take the user's row first, so they come one after the other, and a device is its whole refresh family. This is also the
  order in which a deletion takes them, so it no longer deadlocks with a renewal.
- **Found:** 2026-12-29. The first design of ST-081 had this fix (its finding S-1); the design that was built instead left it out.

### BUG-079: "It has no shop location", said to someone who has no shop

Severity: S4        Status: VERIFIED → CLOSED 2026-12-30        Story: ST-053, ST-054

- **Steps:** As a plumber who goes to customers, get a new business verified and open its overview, or the claim in the app.
- **Expected:** What to do so that customers find it, in words that fit someone without a shop.
- **Actual:** "Customers can't find it yet – it has no shop location." (web `wp.claim.approvedNoShop`, Android `mpClaimApprovedNoShop`). The
  sentence is older than ST-120, but since then more of the people who read it have no shop.
- **Fix:** "Customers can't find it until you publish your shop's address or the areas you serve." (the owner's word, 2026-12-30), in both
  places and on Android, in Kannada as well. The keys are now `wp.claim.approvedUnpublished` and `mpClaimApprovedUnpublished`.
- **UX review** (2026-12-30): U-1, it names what to do, in words that fit a shop, a home service and both: done. U-2: on the claim's page it
  stays after the business has published: BUG-083.
- **Found:** 2026-12-29, by reading (UX review of ST-120, UX-9)

### BUG-078: A file whose check fails for good leaves a copy that is never deleted

Severity: S3        Status: VERIFIED → CLOSED 2026-12-30        Story: ST-050, ST-052

- **IDs violated:** DEC-036 (a file that reaches no claim is deleted after 30 days), LOC-05 (the location is taken out of every photo)
- **Steps:** Upload a photo with a location on the web while the malware scanner doesn't answer, until the job has used up its tries.
- **Expected:** After 30 days nothing of the file is left.
- **Actual:** `MediaScanJob` first copies the upload to `scanned/…` and takes the location out only after the scan. If the job never gets that far, the row
  keeps the upload's key, and `MediaObjectDeletionJob` deletes that key alone. The copy stays, with the location in it.
- **Who can see it:** nobody through the product: the store is private, and no address is given out for a file that isn't READY.
- **Fix:** whatever deletes a file deletes both of its objects (`StoredObjectKeys.DeleteFileAsync`), and the hourly sweep goes over each
  deleted file once more (migration 0089). Three more ways to the same end were found on the way and are closed by that sweep: a scan that
  still runs when the file is deleted, an upload sent again before its address expires, and a deletion job that gives up while the store is
  down. The migration sends the files deleted before it through the sweep as well. Security review: `Docs/security/reviews/BUG-078.md`.
- **Found:** 2026-12-29, by reading (security review of ST-120, S-3); then seen in a test with a scanner that always fails, 2026-12-30

### BUG-077: The phone mask breaks random ids

Severity: S3        Status: VERIFIED → CLOSED 2026-12-30        Story: ST-082

- **IDs violated:** ARC-09.1: its mask is for phones. Who looks for a failed job's event finds a broken id
- **Steps:** Run `OutboxDispatcherTests.A_delivery_for_an_event_no_longer_stored_fails_and_is_retried` until its random id has ten digits in a
  row, hyphens apart, that begin with 6 to 9.
- **Expected:** "Outbox event 01a2c117-5875-7440-8e24-67a083434d4e is no longer stored."
- **Actual:** "Outbox event 01a2c11+91XXXXXX4408e24-67a083434d4e is no longer stored." The id can't be read back, in the job's `last_error` and in
  every log line that goes through `LogRedactor.Redact`. The test fails in as many runs, on GitHub too.
- **How often:** 3.4 % of the ids made on the day it was found, 4 % over a year of them (the pattern of `PhoneRegex` on 300,000 random ids each).
- **Cause:** `PhoneRegex` allows a hyphen between any two digits, and an id is mostly digits and hyphens.
- **Fix:** an id in its whole shape (8-4-4-4-12) is left alone, and nothing else: the text before, between and after the ids is masked as before, so a
  phone number beside one still goes. Security review: `Docs/security/reviews/BUG-077.md`.
- **Found:** 2026-12-29, one failure in the full backend suite while testing BUG-051

### BUG-075: On a first visit a customer page jumps as its font arrives

Severity: S4        Status: VERIFIED → CLOSED 2026-12-31        Story: ST-097

- **IDs violated:** none by name: the requirements set no limit for layout shift. The usual limit is 0.1
- **Steps:** With an empty browser cache, on a phone 390 px wide, open `/en/search?q=fan` with an area, and
  `/en/legal/grievance-officer`.
- **Expected:** The text keeps its place while the page finishes loading.
- **Actual:** The page is drawn in the phone's own font first and again in Inter, whose letters are of another
  width, so lines break elsewhere. Chromium counts a shift of 0.24 on the results page, with or without the
  footer of BUG-052, and of 0.17 on the Grievance Officer page (0.03 without the footer, which moves with the text
  above it). Under 0.06 on the home, shop, sign-in, account and complaint pages.
- **Causes:** 1. The device's font and Inter have letters of another width. 2. The header's row had 1.3 px to spare at 390 px, so the font
  of the moment decided whether it broke in two. 3. "Sign in" appears once the page's scripts have run, and on a phone under 389 px it
  started a second row then: with the right font too, a shift of 0.19 to 0.25 at 320, 360 and 375 px.
- **Fix:** until Inter is there, the device's own Arial or Roboto stands in at Inter's width and height (`stand-in-fonts.css`). Up to
  388 px the menu has a row of its own, by the window's width and not by the letters'; above that it stands beside the logo with no gap
  asked for. Up to 409 px the results' quick buttons are as wide as on a phone of 360 px, so they always take two rows. The place of
  "Sign in" is kept unseen from the first drawing, as in the consoles.
- **Seen:** in their first form the regression tests failed on main (6 of 19) and without the kept place (3 of 19). GitHub's Linux, whose
  stand-in is Liberation Sans, failed at 375 px (the header) and at 402 px (the quick buttons) before the two rules by width. With the
  stand-ins 3 % narrower or wider only the labels in a result's card still wrap (0.07 by the font). At 320 px the results page moves
  by 0.107 in all, 0.016 of it by the font: the rest is mostly the notice "These results are for another place". On the emulator
  (Android 17, Chrome 145, its own Roboto) at 360, 384 and 411 px the pages move by 0.027 at most; at 360 px it was 0.28. Not seen on
  an iPhone, a Mac or an older Android: the developer notes (ST-097) say what is known of them.
- **UX review** (2026-12-31): a guest's header is as before at every width. On a phone of 402 px the quick buttons
  take two rows, as they do at 390. A person who is signed in still never sees "Sign in" flash. No new words.
- **Found:** 2026-12-29, a production build of `fix/bug-052-legal-links`, desktop Chromium at a phone's width

### BUG-074: Android: an item with an endless deposit doesn't open

Severity: S3        Status: VERIFIED → CLOSED 2026-12-29        Story: ST-114, ST-066

- **IDs violated:** 02 §1.4 (a screen shows its content or says what is wrong)
- **Role / client:** guest and signed in / Android; the web showed a wrong amount, as it can't count that far either
- **Steps:** 1. As an owner, type "1,000,000,000,000,000,000,000" as a room's deposit. 2. Open the room in the app.
- **Expected:** The deposit as it was typed.
- **Actual:** `FormatException: Positive input exceeds the limit of integer` while the page is drawn.
- **Cause:** BUG-059's fix reads a deposit that is only an amount as a whole number, and its pattern took any number of groups.
- **Evidence:** `offer_text_test.dart`, which failed so before the fix. Not tried on a phone.
- **Found:** 2026-12-29, by the architect review of the merge of #273
- **Fix:** on both clients an amount of more than 12 digits is left as typed.

### BUG-073: Business console: the tab now and then keeps "PeekNear for businesses"

Severity: S4        Status: VERIFIED → CLOSED 2027-01-01        Story: ST-053

- **IDs violated:** WCAG 2.4.2 (NFR-11), UX U19 (a page's own title)
- **Role / client:** owner / web, production build
- **Steps:** 1. Open a branch's products. 2. Press a product, on a computer whose processor is fully busy.
- **Expected:** The tab says "Edit a product or service – {branch} – {business} – PeekNear".
- **Actual:** Once, it said "PeekNear for businesses" for the 5 seconds the test looked.
- **Evidence:** 1 failure of `e2e/provider-offer-edit.spec.ts` in a whole run at 100 % processor; 0 of 15 on the test alone, and 0 of 12
  while the title's changes were recorded, 6 of them with the browser slowed 8 times. The record shows what can go wrong: on each
  move inside the console Next takes the `<title>` out and puts the layout's in, and the page writes its own over it afterwards
  (`usePageTitle` in `ProviderParts.tsx`). If the page writes first, the layout's stays. That order itself was not seen then.
- **Cause** (2026-12-31): Next's answer to a move comes in parts, and the layout's title is in one of the last. When that part comes after the
  page has named the tab, the layout's title goes in over it. A slow line is enough: with that part held back until then, it happened 10 of 10
  times.
- **Fix:** the page names the tab again when Next puts another `<title>` in. The error pages use the same hook. What is written into the
  title the page has named is left alone, such as a browser's translation: answering that could go on without end.
- **Measured:** the browser test holds that part back: 10 of 10 failed on the site built without the fix, 10 of 10 passed with it.
- **Found:** 2026-12-29, while testing ST-119 slice 4a

### BUG-072: After a reload, Back to the results now and then forgets their area and the place in the list

Severity: S3        Status: VERIFIED → CLOSED 2026-12-29        Story: ST-035

- **IDs violated:** AC-SRCH-06, SRCH-06 (coming back shows the same results at the same place), DEC-026
- **Role / client:** anybody / web, production build
- **Steps:** 1. Search from a saved place and scroll down. 2. Go to the home page, and reload it (or choose another area there first).
  3. Press Back.
- **Expected:** The same cards at the same place, for the area of that search: "These results are for another place."
- **Actual:** Now and then the list starts at the top, or is searched again from the area the visitor is in now, without a word.
- **Evidence:** on main at dfd544e4 `e2e/results.spec.ts` (race 12) failed 7 of 40 and `e2e/results-place.spec.ts` ("after a reload,
  keeps its place") 6 of 80, both on a busy machine; on BUG-063's branch 1 of 20 and 0 of 40. CI runs a failed test again, so it hides there.
- **Cause:** after a reload, `HistoryWatch` goes live a moment after the rest of the page, as it has a boundary of its own. When Back
  came in between, the first address it told was still that of the page being left, and the store then forgot the entry Back had come to.
- **Fix:** the store asks the browser, not the page, whether that entry was left. Race 12's test also waited for a button the server's
  page has too, so it could press Back before the page listened; it now waits for the visitor's place on it.
- **Regression tests:** `HistoryWatch.test.tsx` ("tells its own URL late"), which fails without the fix; and the browser journeys.
  Race 12 and "after a reload, keeps its place" with their neighbours, 20 times each at both widths: 200 of 200 passed.
- **Found:** 2026-12-28, while testing BUG-063

### BUG-071: React draws a customer page a second time

Severity: S4        Status: VERIFIED → CLOSED 2027-01-01        Story: ST-024, ST-088

- **IDs violated:** UX-WEB-10 (the page is drawn twice), NFR-09 (a fault report that says nothing went wrong)
- **Role / client:** guest, with an area or without / web, production build
- **Steps:** 1. As a guest choose an area. 2. Load the home, a category's page and a shop's products, again and again.
- **Expected:** No error in the browser's console.
- **Actual:** Now and then "Minified React error #418": what the server sent and what the browser drew differ, so React throws the
  server's away and draws the page again. Nothing wrong was seen on the screen; each one also becomes a fault report (ST-088).
- **Evidence:** 1 of 90 loads on main at dfd544e4 and 2 of 45 on BUG-063's branch; 0 of 196 for a guest without an area. Met in the
  walkthrough on the home and on a shop's products.
- **It isn't the area** (2026-12-31, main 646e338b, on a busy laptop): 15 of 600 loads with an area and 15 of 600 without one. It is how the page
  arrives. Alone on the laptop none of 600 loads had it; with the page's data in pieces, as on a slow network, 93 of 240 had it, and 72 of the
  120 of a category's page. The browser reports about 4 in 10 of them as an error.
- **Cause:** React's own. A large page's data comes in parts. When React meets an element whose part isn't there yet, it stops and starts that
  element again; its place in the server's page was then already at the element's first child, so it found a card where it looked for the list.
  React repaired it on 2026-01-13 (facebook/react#35494), but Next.js 15.5 brings a React of August 2025, up to 15.5.31.
- **Fix:** React's own change, laid over that copy at each install (`web/patches/`), until a Next.js that has it; 16.5.3 does.
- **Measured** on the built site without the fix and with it, side by side, the data in pieces 60 and 150 ms apart: 93 of 240 loads and 0 of 240.
- **To see it:** without the fix, load `/en` and `/en/categories?cluster=HOME_SERVICES` in one tab, again and again. The category's page
  had it in 78 of 120 loads and the home in 29 of 120 when the fix was verified. With a new browser window for each load it came in none
  of 240, the home among them: why wasn't looked into.
- **Found:** 2026-12-28, while testing BUG-063

### BUG-070: Leaving a page just as it renews the session signs the person out

Severity: S3        Status: VERIFIED → CLOSED 2026-12-30        Story: ST-013

- **IDs violated:** ID-01 (a session lasts until it ends or is ended), API-10.4
- **Role / client:** anybody signed in / web
- **Steps:** 1. Sign in. 2. Load a page and go to another one 5 to 15 ms after the first has asked for a renewed session.
- **Expected:** The person stays signed in.
- **Actual:** Sometimes the next page says "Sign in". The API had taken the old refresh token and sent a new one, which the browser dropped
  with the page it left; the old one is then refused as used twice (`REFRESH_REUSE`, `SessionService.cs`), and the session is over.
- **Evidence:** signed out in 3 of 24 tries at 5 and 15 ms, 0 of 36 at 0, 40 and 100 ms, on a fast local stack. A slow phone network
  makes the window longer: not measured. The renewal's code is older than BUG-063's fix, which didn't touch it.
- **For the fix:** `keepalive` on the renewal, so its answer is taken when the page has gone, or a few seconds in which the API takes the
  token just used. The second loosens a protection: security-privacy decides.
- **Seen again:** 2026-12-30, main 689accbf, three times in the tester's scripts: signed out on going to another page the moment the
  sign-in ended, as the first page was renewing. 0 of 4 when tried on purpose with other people; 0 of 2 after a wait of 3 s.
- **Found:** 2026-12-28, while testing BUG-063
- **Fix:** on the web only. The renewal is sent with `keepalive`, so the browser takes the new cookie after the page is left. The
  page also notes that a renewal began; the next page waits for its answer, 3 seconds from that moment at the most, before it
  uses the cookie. The API still takes each token once, with no grace (DEC-098 item 1).
- **Checked on a real API** (developer, 2026-12-30, the API of #300 on a stack of its own, Chromium), the page left 5 and 15 ms after
  it asked: with the answer held back by 150 ms, as a slower network does, the old web signed out in 8 of 8 tries and the fixed one
  in none of 48 (left at 0 to 40 ms); with 1 s in none of 24, with 2.5 s in none of 12. With no delay the old web did it in none of
  84, so a check on a fast machine alone proves nothing.
- **Still possible:** in a browser that ignores `keepalive` (Firefox before 133), and when the answer takes longer than 3 seconds
  or is lost on the way.
- **Verified:** 2026-12-30, main b356c2a9 on a stack of its own, Chromium, with a proxy that holds the answer back. An imitation of the old web
  signed out in 8 of 8 tries at 150 ms. The fixed web did in none of 16 at 150 ms, 16 at 0 ms, 8 at 1 s, 4 at 2.5 s and 6 right after signing in, nor
  over six pages in a row or in two tabs. A sign-out just after leaving a page signs out both tabs. The next page can take up to 3 s longer, as
  designed.
- **Also still possible, rare:** in a browser without Web Locks, one page left as it renews **and** two tabs that load at the same instant: signed
  out in the one try. Either alone: 0 of 8. Firefox and Safari were not tested.

### BUG-069: Android: to a screen reader the sign-in number box covers the whole form

Severity: S4        Status: VERIFIED → CLOSED 2026-12-29        Story: ST-014

- **IDs violated:** NFR-11
- **Steps:** Open Sign in and read Android's accessibility tree (`uiautomator dump`).
- **Expected:** The number box is as large as it is drawn.
- **Actual:** It is 996 x 830 px, from the line above it to below "I am 18 or older", and its name takes in "We'll send a
  6-digit code to your WhatsApp." The code box is the same. A press in its middle hits a tick instead.
- **Not checked:** what TalkBack does with it.
- **Found:** 2026-12-28, Android 17 emulator, main 349bb0cd
- **Fix:** the number and the code boxes are each a node of their own.

### BUG-068: Android sign-in: the red error stays after the number is put right

Severity: S4        Status: VERIFIED → CLOSED 2026-12-29        Story: ST-014

- **IDs violated:** NFR-11. The web's forms do the same: BUG-050.
- **Steps:** 1. Press "Send code" with no number. 2. Type a correct number.
- **Expected:** The error goes when the number is right.
- **Actual:** "Enter a 10-digit Indian mobile number starting with 6, 7, 8 or 9." stays, in red, until "Send code" is pressed.
- **Found:** 2026-12-28, Android 17 emulator, main 349bb0cd
- **Fix:** the error at the number goes when the number is right, and the one at the Terms when they are accepted.

### BUG-066: The web says "Closed now" of an open shop on a page read before it opened

Severity: S3        Status: VERIFIED → CLOSED 2026-12-29        Story: ST-042, ST-066

- **IDs violated:** 01 §4.6, DEC-041 (a page up to 5 minutes old never shows a wrong state); 03 §3.2
- **Role / language / client:** anyone / en, kn / web: a shop's page, a product's page and the owner's preview
- **Steps:** 1. Open a shop's page before it opens (or get the page kept from then, up to 5 minutes old). 2. Look again after it has opened.
- **Expected:** "Open now · Closes 9:00 pm".
- **Actual:** "Closed now", without a next time, until the page is read again. Up to the answer's next change the page shows
  the API's own state, which was right; after it the browser works the state out, and `isBusinessClosed` took every
  status but `OPERATIONAL` for a closed business. The API sends `ACTIVE`: the same wrong word as BUG-047.
- **Why it was missed:** the web's test data said `OPERATIONAL` too, and the browser tests read a scripted API.
- **Fix:** only `TEMPORARILY_CLOSED` and `PERMANENTLY_CLOSED` close a business, as in the API's `ProfileBuilder.IsClosed`.
- **Found:** 2026-12-28, while fixing BUG-047

### BUG-067: A refused download shows the braces of its message

Severity: S4        Status: VERIFIED → CLOSED 2026-12-29        Story: ST-115

- **IDs violated:** UX copy, 02 §1.4 (errors)
- **Role / language / client:** a signed-in person / en / web
- **Steps:** 1. Ask for your data file. 2. Press "Download" until the API refuses with 429.
- **Expected:** "Too many attempts. Try again in 42 s."
- **Actual:** "Too many attempts. Try again in {seconds} s.": the page took the sign-in's message and didn't fill it in.
- **Found:** 2026-12-28, by reading, while fixing BUG-064
- **Fix:** branch `fix/bug-064-065-public-link`: the download's box shows the notice with its values, as the sheet that asks for a code does.
- **Regression test:** `web/src/components/account/YourData.test.tsx`, the rows of "why a file can't be fetched"

### BUG-065: A shop's earlier phone numbers are kept with no end date

Severity: S3        Status: VERIFIED → CLOSED 2026-12-29        Story: ST-051

- **IDs violated:** 05 §4 (each kind of personal data has an end date); security review ST-051 S-19: 90 days, "before launch"
- **Steps:** Change a branch's phone number. Read `provider.branch_contact_changes.previous_phones` 90 days later.
- **Expected:** The earlier numbers are blanked after 90 days. Staff need them only to see a takeover.
- **Actual:** Only an account's deletion or an archived branch empties them (`OwnerDataScrub.cs`); no job does it by age. The review asked for it
  before the launch, and it stood in the developer notes only: no story has it.
- **Found:** 2026-12-28, by reading (the evidence of ST-051)
- **Fix:** branch `fix/bug-064-065-public-link`: migration 0082 and the worker's daily `ContactHistoryRetentionJob` (90 days, DEC-102), not while staff
  have the branch's phone changes to check. The change's row stays: the phone rule counts it.
- **Regression test:** `IntegrationTests/ContactHistoryRetentionTests`

### BUG-064: When sending codes is paused, the web says "Try again shortly"

Severity: S3        Status: VERIFIED → CLOSED 2026-12-29        Story: ST-013, ST-014

- **IDs violated:** DEC-005 (owner: "The client shows 'SMS isn't working right now, try again later'"; a 503 with `Retry-After` means paused)
- **Role / language / client:** guest / en / web; Android by reading
- **Steps:** 1. Let the last two codes for a number end in `SEND_FAILED`. 2. Ask for a code.
- **Expected:** Codes can't be sent right now, with when to try again, and "Send code" held until then.
- **Actual:** 503 `dependency_unavailable` with `Retry-After: 866`; the page says "Couldn't send the code. Try again shortly." and the button stays on, so
  the person tries again and again for a quarter of an hour. `explain` in `sign-in-errors.ts` drops the wait. The words need the owner's yes:
  codes now go by WhatsApp, not by SMS.
- **Found:** 2026-12-28, main c0fe1688 on a stack of its own
- **Fix:** branch `fix/bug-064-065-public-link`, web and Android: "We can't send codes right now. Try again in 15 minutes." (DEC-102), with the button
  held until then, at most a day. Typing another number ends the wait. The same where "Your data" asks for a code.
- **Regression tests:** web `SignInForm.phone.test.tsx` and `YourData.code.test.tsx`; app `phone_step_test.dart` and
  `sign_in_notice_test.dart`

### BUG-037: When the database hangs, the readiness check asks it one more question each second

Severity: S3        Status: VERIFIED → CLOSED 2026-12-27        Story: security scan slice 2 (#230)

- **IDs violated:** ARC-09.3, NFR-08
- **Role / language / client:** anyone, as the endpoint is open / API
- **Steps:** 1. On the local stack, hold an exclusive lock on `platform.schema_migrations` for 12 s, as a database that hangs would. 2. Send 10 probes a second to `/health/ready`. 3. Count the open questions in `pg_stat_activity`.
- **Expected:** One question at a time, however many probes come: that is why they share an answer.
- **Actual:** One more each second until the first gives up after 5 s: 5 at once, half of the API's 10 connections. Only the time since the last question was looked at, not whether it was still open.
- **Found:** 2026-12-26 (architect hook, on merging #230 into ST-115)
- **Fix:** branch `fix/bug-037-readiness-one-question`: while a question is open, every probe waits for its answer. Measured again the same way: 1 at once.
- **Regression test:** `DatabaseReadinessTests.A_question_open_for_longer_than_a_second_stays_the_only_one`

### BUG-047: Android: no shop or product screen opens

Severity: S1        Status: VERIFIED → CLOSED 2026-12-28        Story: ST-043, ST-066

- **IDs violated:** J01 (find a product, open the shop, call); 03 §3.2 (`operational_status` is `ACTIVE`,
  `TEMPORARILY_CLOSED` or `PERMANENTLY_CLOSED`)
- **Role / language / client:** anyone / en / the Android app, drawn by Flutter's test engine against the real API.
  Seen on an Android 17 emulator too, on 2026-12-28.
- **Steps:** 1. Search for "havells fan". 2. Press the result, or the shop's name.
- **Expected:** The product's or the shop's screen.
- **Actual:** "We couldn't load this page. Try again shortly." for every shop and product. `GET /v1/branches/{id}`
  answers `"operationalStatus":"ACTIVE"`. `mobile/lib/core/profile/public_branch.dart` knows `OPERATIONAL`,
  `TEMPORARILY_CLOSED` and `PERMANENTLY_CLOSED`, and refuses any other word.
  "Sign in to call" on a result card failed too, seen on the emulator on 2026-12-28: the sign-in succeeded and nothing
  opened. A failing test showed the same of "Directions" there. That had a second cause of its own: signing in reads the
  list again, which took the card away, and the action that waited in it, before the shop's answer came.
- **Why it was missed:** the app's test data (`mobile/test/support/branch_profile.dart`) says `OPERATIONAL`: the word
  the app expects, not one the API has ever sent. Every test of the screen passes.
- **Evidence:** `Docs/testing/workflows/img/android-as-built/shop-page-fails-as-built.webp`.
- **Fix:** the app reads `ACTIVE`, and `NEVER_MANAGED` beside the other two words of `management_status`. A status word it doesn't
  know, from an API newer than the app on the phone, is reported and the page still shows. The app and the web are now tested with
  answers recorded from the API (`backend/tests/fixtures/public-branch-answers.json`), and a backend test fails when the API
  answers anything else. Every other list of words the app reads was compared with the API's and the database's: no other differs.
  A card's action is now held by the search on screen (`card_contact_runner.dart`), not by the card. The app's test of it had
  passed because the shop's answer came at once there; the new ones hold it back.
- **Found:** 2026-12-27, main cd2a28bb on a stack of its own

### BUG-048: Android: every icon is an empty box

Severity: S2        Status: VERIFIED → CLOSED 2026-12-28        Story: ST-005, ST-097

- **IDs violated:** 02 §1 (design system); NFR-11 (a button that is only an icon must be recognisable)
- **Role / language / client:** anyone / en / the Android app
- **Steps:** Open the app.
- **Expected:** The search glass, the back arrow, the account and legal buttons, Call, Directions, the bin.
- **Actual:** A box for each. `mobile/pubspec.yaml` has no `uses-material-design: true`, so the app carries no icon
  font: the bundle's `FontManifest.json` lists Inter only, and lists `MaterialIcons` once the line is added.
- **Why it was missed:** widget tests draw icons from the SDK's own font.
- **Limits:** checked in the test bundle's font list and by drawing the screens without the SDK's font, not in a
  release build on a phone. Seen again on 2026-12-28 on an Android emulator (API 37, a debug build of ee9dc59a): crossed
  boxes on the home screen.
- **Evidence:** `Docs/testing/workflows/img/android-as-built/home-as-built.webp`, `results-as-built.webp`.
- **Fix:** `uses-material-design: true`. A test reads the bundle's own font list.
- **Found:** 2026-12-27, main cd2a28bb

### BUG-049: Seven forms have no layout

Severity: S3        Status: VERIFIED → CLOSED 2026-12-29        Story: ST-053, ST-051, ST-080, ST-091, ST-081

- **IDs violated:** 02 §1 (design system), NFR-11
- **Role / client:** visitor, owner, staff / web at 1280 px and at 412 px
- **Where:** the complaint form (`/en/grievance`); the staff's authenticator forms (`/admin/authenticator`); Business
  profile; Add branch and the branch page's Location and Contacts; the holiday's From and To; the grievance ticket's
  decision; the new name's reason.
- **Expected:** As the product form is (`w06-22`): the label above its box, a hint below, one width.
- **Actual:** The label is on the box's line and touches it, so each box starts where its label ends and none line up;
  rows touch. At 412 px the complaint form's first box and the new name's reason are wider than the screen.
- **Evidence:** `Docs/testing/workflows`, as the pictures were before the fix: `w01-13`, `w01-14`, `w03-05` to `w03-08`,
  `w04-03`, `w04-10`, `w04-15`, `w04-30`, `w08-10`, `w08-21` (phone)
- **Found:** 2026-12-27, main cd2a28bb on a stack of its own
- **Cause:** a form laid itself out by its markup, and each of these had a shape the style sheet had no rule for: a bare
  `label` and `input` beside each other. No test measured a form.
- **Fix (2026-12-28):** one class, `.field`, for the label, the box, the hint and the problem. A grid column that
  may be narrower than a select's longest option keeps the boxes on a phone's screen, also in the older staff forms.
  The hours page's "Add service hours" and "Add emergency hours", which touched each other on a phone, have a row of
  their own.
- **Regression test:** `web/e2e/form-layout.spec.ts`; its first version failed 15 of 18 times on the old forms.

### BUG-050: A form's errors are plain text and stay after the field is put right

Severity: S3        Status: VERIFIED → CLOSED 2026-12-29        Story: ST-051, ST-052, ST-080

- **IDs violated:** NFR-11 (errors tied to their fields), 02 §11
- **Steps:** 1. As an owner press "Add branch" on the empty form. 2. Fill in the name, the address and the pincode.
- **Expected:** Each message in the error colour at its field, gone when the field is right.
- **Actual:** "Use 2 to 120 characters.", "Enter this." and "Enter a Bengaluru pincode…" are plain black text and stay
  under the filled-in boxes until the next press of the button. The same on the staff's Escalate ("Choose a reason."
  beside a chosen reason), the claim's decision, the complaint form and the report form.
- **Evidence:** `Docs/testing/workflows`, as the pictures were before the fix: `w04-11`, `w04-13`, `w04-14`,
  `w03-23`, `w03-51`, `w01-14`, `w07-52`
- **Found:** 2026-12-27, main cd2a28bb on a stack of its own
- **Cause:** each form kept the messages of its last press in a state of its own and drew them its own way. Nothing
  asked again whether a field was still wrong, and only the product form had a style for an error.
- **Fix (2026-12-29):** one message (`FieldError`), one field (`FormField`) and one rule for when a message goes
  (`useFieldProblems`), on every form of the web that checks a field. A refused press says everything that is missing
  at once, each thing under its box in the error colour, with the box's edge in it too; the focus goes to the first; a
  message goes as soon as its field is right. Signing in says it at the number, the tick and the code, no longer under the
  button; a closure's date is checked in the page's words, not in the browser's bubble. "Enter this." is now "Enter the
  shop number, building and street." (a home's: "the house or flat number") or "Enter a phone number.", and "Choose the
  locality." is "Type your area, then choose it from the list."
- **Regression test:** `web/e2e/form-errors.spec.ts` (twelve forms, desktop, phone and 320 px, light and dark; its first
  ten failed at both widths on the old forms), `field-problems.test.ts`, `use-focus-on-refusal.test.tsx`

### BUG-051: The "For business" page isn't built

Severity: S3        Status: VERIFIED → CLOSED 2026-12-30        Story: none

- **IDs violated:** 02 §4, the route `/for-business` and SCR-WC-13: "Explains the free tier (ENT-01), states that paid
  plans never affect search ranking (D010), and links to sign-in → onboarding"
- **Steps:** As a visitor press "For businesses" in the header.
- **Expected:** The page that says what a listing is, that it is free, and how to start.
- **Actual:** `/provider`, with one line: "Sign in to manage your business". `/en/for-business` answers "We can't find
  this page". No story in the backlog names the page.
- **Evidence:** `w01-18`
- **Found:** 2026-12-27, main cd2a28bb on a stack of its own
- **Fix:** the page `/{language}/for-business` (design `Docs/design/BUG-051-for-business.md`, approved by the owner, DEC-106).
  "For businesses" and "Claim it" on a shop's page lead a visitor to it, and a signed-in person to their business as before.
  "List your business" asks to sign in over the page and goes on to the first step.

### BUG-052: No customer page links to the legal pages or the complaint form

Severity: S3        Status: VERIFIED → CLOSED 2026-12-29        Story: ST-080

- **IDs violated:** LEG-01 (the Grievance Officer "is published … on the website", and a web "Raise a grievance"
  form), LEG-04
- **Steps:** Open the home page, a results page and a shop's page, and look for the Terms, the Privacy Notice, the
  Grievance Officer and the complaint form.
- **Expected:** A link to each from every customer page, as a footer.
- **Actual:** None. The Terms and the Privacy Notice are linked from the sign-in ticks; the officer and the form only
  from those pages and from "Report wrong info". The four legal pages have no header, so no way back to the site.
- **Evidence:** `w01-01`, `w07-03`, `w07-21`, `w01-10` to `w01-13`
- **Found:** 2026-12-27, main cd2a28bb on a stack of its own
- **Fix:** every customer page ends with the four links, and the four pages have the site's header. The owner's and
  the staff's pages have no footer. The room a shop's Call bar needs on a phone is now at the page's end, so the bar
  doesn't cover the links. On a page where someone writes (sign-in, a complaint, "Report wrong info") the links open in a new
  tab, and signing in from the header no longer loses what was written. Signing out empties a complaint and a report, so
  nothing of one person is left for the next.

### BUG-053: A shop's screen is headed by the branch on Android and by the business on the web

Severity: S3        Status: VERIFIED → CLOSED 2026-12-29        Story: ST-043, ST-042

- **IDs violated:** 02, the branch profile's header (one screen, two clients)
- **Steps:** Open Sri Balaji Electricals' branch "Jayanagar" in the app and on the web.
- **Expected:** The same name first on both: the business's.
- **Actual:** The app's large title is "Jayanagar", with the business under it in small type (as ST-043's design
  lists them: "name, business name"); the web's is the business, with the branch under it. A PG reads "Jayanagar 3rd
  Block" as its name.
- **Evidence:** `a01-15`, `a01-34`, `w07-21`
- **Found:** 2026-12-27, main cd2a28bb on a stack of its own
- **Fix:** the app follows the web's and the API's rule (DEC-084): the business is the title, its branch the line under it, and one name alone when it holds the other. The contact bar, Share and the report name the shop the same way.

### BUG-054: The owner's pages speak of shops and products to a PG, a home-visit service and a rental

Severity: S3        Status: VERIFIED → CLOSED 2026-12-30        Story: ST-114, ST-051, ST-060, ST-110, ST-098

- **IDs violated:** DEC-077 (a PG is a business listing of its own kind), UX copy
- **Actual, each seen on the web:**
  1. A PG that shows only its area: "Type: Service at the customer's place", "We use it only to check where you work.
     Customers see the areas you serve", "Set the areas you serve" (`w06-92`). The form before it says it rightly.
  2. A PG that shows its address: "Shop number, building and street", "I'm at my shop now" (`w06-90`).
  3. Rooms: the page is "Products and services", its button "Add a product or service", a room is tagged "Service",
     and "Tell customers whether they can rent it now" (`w06-96`).
  4. A service's and a rental's form: "What makes it this service: the name, brand, model and these details decide
     which product it is", "SKU", and the example "Usha ceiling fan 1200 mm" (`w06-74`, `w06-80`).
  5. A home-visit branch: "Add opening hours so customers know when to come", and a QR page "for your counter or
     wall" (`w06-73`).
- **Expected:** Each kind's own words, as the room form already has ("Add a room type", "Rent for one person").
- **Found:** 2026-12-27, main cd2a28bb on a stack of its own. BUG-042 has two more wrong words on rentals.
- **Fix:** DEC-112, every word in `Docs/design/BUG-054-owner-words.md`. The list and the Today page go by everything the business does,
  the forms by the category chosen, and the branch page by what customers see of the address. The service form has no Brand and Model.
  The API is unchanged.

### BUG-055: A price report shows staff no price

Severity: S3        Status: VERIFIED → CLOSED 2026-12-30        Story: ST-071

- **IDs violated:** DEC-071 (the report queue R0 needs), OPS-01
- **Role / client:** platform admin / web
- **Steps:** 1. A customer reports "The price" on an item and writes what it should be. 2. Open the report as staff.
- **Expected:** The price customers see now, and when the shop confirmed it.
- **Actual:** "What customers see" has the branch, its phone and its address. The price in dispute isn't on the page:
  staff must open the shop's own page to judge.
- **Evidence:** `w08-51`
- **Found:** 2026-12-27, main cd2a28bb on a stack of its own
- **Fix:** "What customers see" begins with the item: its name, a link to its page, its price and stock in the customers'
  words, and "Price confirmed by the shop" with the day and hour, to compare with the reports' own. An item customers can't
  see says so. The API gives the item's public card (`offerNow`), the one the item's own page has.

### BUG-056: The buttons that choose a product's category read "ChooseFans"

Severity: S4        Status: VERIFIED → CLOSED 2026-12-30        Story: ST-060

- **Steps:** As an owner, "Add a product or service".
- **Expected:** "Choose Fans", or the category's name alone with "Choose" for a screen reader.
- **Actual:** "ChooseFans", "ChooseSwitches, sockets & wiring", "ChooseCables & wires". The text is "Choose
  {category}" (`wp.offer.category.choose`); the space is lost where the two parts are drawn (`LeafPicker.tsx`).
- **Cause:** a button is a flex box, and in one the loose words and the name's `<bdi>` are two boxes.
- **Fix:** a sentence with a name in it is one `<span>` (`Titled.tsx`, `named-line.tsx`), wherever it stands.
- **Evidence:** `w06-21`, both widths
- **Found:** 2026-12-27, main cd2a28bb on a stack of its own

### BUG-057: The questions before archiving, hiding and permanently closing are the browser's bare box

Severity: S4        Status: VERIFIED → CLOSED 2026-12-30        Story: ST-053, ST-051

- **Steps:** As an owner press "Archive branch", "Hide from customers", or save "Permanently closed".
- **Expected:** A dialog like the sign-in sheet's (`w07-40`): rounded, padded, its buttons in a row.
- **Actual:** A square box in a thick black frame; on a desktop the archive box touches the window's foot; on a phone
  the second button is indented under the first.
- **Fix:** each question is the sign-in's sheet: rounded, at the foot of a phone, in the middle of a wider screen. Its two
  buttons stand one under the other, as in the account's approved sheet, not in a row as asked here. The item editor's
  "Cancel", indented on a phone by the same rule, starts where the button over it does.
- **UX review** (2026-12-30, with BUG-056, 058, 061, 062 and 083): the retaken pictures of 48 steps beside the old ones, on a desktop
  and a phone, and 320 px in the browser tests. Whole sentences, 48 px targets, the safe answer first and strongest: nothing to change.
- **Evidence:** `w06-62`, `w06-97`, `w11-40`
- **Found:** 2026-12-27, main cd2a28bb on a stack of its own

### BUG-058: A message that is no longer true stays on the page

Severity: S4        Status: VERIFIED → CLOSED 2026-12-30        Story: ST-060, ST-053

- **Steps:** 1. Save an item as a draft, then publish it from its row's "More". 2. Hide a branch, then publish it again.
- **Expected:** The last result only.
- **Actual:** 1. "Saved Finolex copper wire 1.5 sq mm as a draft – customers don't see it until it's published." stays
  above "Finolex copper wire 1.5 sq mm is published." 2. "Hidden. Customers can't find this branch now." stays under
  "Published. Customers can find this branch now."
- **Fix:** 1. The editor's "Saved …" goes once a row is written to; "Add another in …" stays. 2. "Published …" is said only
  while the branch is published, and "Hidden …" only while it is hidden.
- **Evidence:** `w06-33`; the second by the page's text in the W-11 run
- **Found:** 2026-12-27, main cd2a28bb on a stack of its own

### BUG-059: A room's deposit reads "10000"

Severity: S4        Status: VERIFIED → CLOSED 2026-12-29        Story: ST-114

- **IDs violated:** 02 §2 (money as `₹1,299`, Indian grouping)
- **Steps:** Open a room that has a deposit.
- **Expected:** "₹10,000".
- **Actual:** "Deposit 10000", under a rent of "₹9,500 / month".
- **Also:** on Android, 2026-12-28 (main c01652c4): the same room, and a rental's "Deposit 2000". One fix for both clients and both kinds.
- **Evidence:** `w07-33`
- **Found:** 2026-12-27, main cd2a28bb on a stack of its own
- **Fix:** on both clients a deposit that is only an amount is written as money, "₹10,000"; any other text ("One month's rent") stays as typed.

### BUG-060: Android: the appeal's hint is cut off

Severity: S4        Status: VERIFIED → CLOSED 2026-12-29        Story: ST-054, ST-093

- **Steps:** As a refused owner in the app: "See details", "Write your appeal".
- **Expected:** "20 to 2000 characters. Someone who didn't make this decision will review it."
- **Actual:** "… Someone who didn't make this decision will r…": the sentence that reassures is the one cut.
- **Evidence:** `a02-34`
- **Found:** 2026-12-27, main cd2a28bb, drawn by the test engine
- **Fix:** the character count has a line of its own under the appeal and the reply: beside the hint it left it little room, and none in large text. A hint may take 10 lines.

### BUG-061: Owner's first pages: four small faults of layout

Severity: S4        Status: VERIFIED → CLOSED 2026-12-30        Story: ST-050, ST-053

- **Actual:** 1. A bullet beside every category's circle, and each category on two rows under a heading that reads as
  two columns (`w02-12`). 2. On a phone the claim's link on "Choose a business" breaks into two columns: "Sri Balaji /
  Electricals" and ": Submitted – waiting for / review" (`w02-30`). 3. On a phone a circle or a tick shrinks when its
  label takes two lines (`w02-14`, `w02-20`). 4. "Remove" touches the file's line on a desktop and breaks into it on a
  phone (`w02-22`, `w02-23`).
- **Fix:** 1. A category is one row, its two choices under their two headings, with no bullet. 2. The claim's line is one
  sentence (BUG-056's fix). 3. By ST-120 (`globals.css`: a circle and a tick keep their size), as its new choice has the
  longest label. 4. Each file is a row with "Remove" at its end, or under its line on a narrow phone.
- **Found:** 2026-12-27, main cd2a28bb on a stack of its own

### BUG-062: Staff console: three small faults of layout

Severity: S4        Status: VERIFIED → CLOSED 2026-12-30        Story: ST-081, ST-052

- **Actual:** 1. "Suspend this business", "Suspend", "Lock this account", "Lift the suspension", "Unlock" and their
  "Cancel" are in lighter type than every other button, and the first of each touches the card under it (`w08-31`,
  `w08-33`, `w08-41`). 2. "Overdue only" has its tick above its label (`w08-03`). 3. The same state is "on track" in
  Grievances and "On track" in Claims (`w08-03`, `w03-10`).
- **Fix:** 1. These buttons look as every other. The card under them was no longer touched when this was taken up (16 px
  between them); only the weight was left. 2. The tick stands beside its label. 3. "On track" in both; a complaint's own
  page shows the state in the same coloured words.
- **Found:** 2026-12-27, main cd2a28bb on a stack of its own

### BUG-063: An owner and a staff member can't sign out

Severity: S3        Status: VERIFIED → CLOSED 2026-12-29        Story: ST-053, ST-081

- **IDs violated:** ID-01 (a session can be ended by its owner), 02 §4 (navigation)
- **Role / client:** owner, moderator, platform admin / web
- **Steps:** Sign in and open `/provider` or `/admin`. Look for a way to sign out, for who is signed in, and for a way
  back to the customer's site.
- **Expected:** An account menu, as the customer's site has ("Account": Your data, Sign out, Sign out of all devices).
- **Actual:** None of the three, on any page of either. No file under `app/(console)` or its components has a
  sign-out. An owner on a shop's shared phone must know to open `/en` and use the menu there.
- **Evidence:** every picture of W-02 to W-06 and W-08
- **Fix:** "Account" on every page of both, also while an owner's page is loading: who is signed in (the masked number), Your
  data, Back to customer site, Sign out, Sign out of all devices. The customer's own menu says who is signed in now too. A staff page keeps
  nothing of the person who signed out: before, what it had read stayed in the page, unseen, until the next person's read. Design:
  `Docs/design/BUG-063-console-account-menu.md`; security review: `Docs/security/reviews/BUG-063.md`.
- **Found:** 2026-12-27, main cd2a28bb on a stack of its own

### BUG-046: The last day to reply or to appeal ends in the middle of it

Severity: S3        Status: VERIFIED → CLOSED 2026-12-29        Story: ST-050, ST-053

- **IDs violated:** SM-02, PROV-03.2, UX U30, U36
- **Role / language / client:** claimant / any / API, web, Android
- **Steps:** 1. Staff ask for more at 10:00 on 4 March, or reject a claim. 2. The page says "Reply by 18 Mar 2027." or "You can appeal until 3 Apr 2027."
  3. The claimant replies, or appeals, at 18:00 on that day.
- **Expected:** It is taken: the page named the day.
- **Actual:** The claim expired within the hour after 10:00 (`ClaimExpiryJob`), or the appeal is refused (`ClaimAppeals.IsAppealableSql`): both count
  to the second, and the pages show only the date, in India's time.
- **Found:** 2026-12-27 (security review of ST-116's code, C-1). The last day of a claim never sent in is right since ST-116: once the day is over in
  India. The same rule would fit both.
- **Fix:** branch `fix/claim-last-day`: one rule, `ClaimLastDay`, for the last day to send a claim in, to reply and to appeal: the window ends
  with that day in India.
- **Regression tests:** `ClaimFollowUpApiTests.The_last_day_to_reply_is_the_claimants_to_its_end_in_India` and
  `The_last_day_to_appeal_is_the_claimants_to_its_end_in_India` (open on its last day, over the day after).

### BUG-045: A message with an approval or an upheld appeal is never shown

Severity: S4        Status: VERIFIED → CLOSED 2026-12-31        Story: ST-052, ST-115

- **IDs violated:** PROV-03.1, UX-AD-03, DEC-092 item 1
- **Role / language / client:** claimant / any / API, web, Android
- **Steps:** 1. Staff approve a claim, or uphold its appeal, with a note to the claimant. 2. The claimant opens the claim, or downloads their data.
- **Expected:** The message is shown, or staff can't write one there.
- **Actual:** `DecisionWrites` stores it in `claims.decision_note` or `claim_appeals.decision_note`; the claim's read gives a note only for
  REJECTED and INFO_REQUESTED (`ClaimService.ReadAsync`), and the data file takes the page's read. `PersonalDataCoverageTests` says of
  `claim_appeals.decision_note` that it is said elsewhere, which isn't so here.
- **Fix:** the message is shown, as the staff's form promises for every decision ("The claimant sees this note."). It is on the claim's
  page while its decision stands: with an approval, and after an upheld appeal until the person answers or the next decision. The list of
  claims says that there is one (`hasMessage`), so the web's overview calls its link "Message from our team" in place of "See your claim",
  and Android's Today has a button to it: an approved claim had no way there at all. The person's file has every message that is kept, an
  appeal's own among them, also once the page has gone on to the next step; a question stays a question there.
- **Security review** (2026-12-30): `Docs/security/reviews/BUG-045.md`, APPROVE.
- **UX review** (2026-12-31, from a walk through the web at two widths and the app): U-1, the way to the message stays for as long as
  the message is kept, read or not. On the web it only renames a link that was always there; in the app it is one more button, above
  the live status, which stays in sight. Kept so: nothing records what was read. U-2, on an approved claim the message stands below
  our own lines, which would read as part of it under its heading. No new words.
- **Found:** 2026-12-27 (security review of ST-116's design, S-14)

### BUG-044: The alert for late claim papers reads only its first measure

Severity: S3        Status: VERIFIED → CLOSED 2026-12-28        Story: ST-093, ST-116

- **IDs violated:** OD-11, NFR-10, security ST-093 S-1
- **Steps:** Give the rule `itsnearby-claim-evidence-retention-late` a worker whose `..._oldest_due_seconds` is 0 and whose
  `..._oldest_undated_seconds` is 259,200 (3 days).
- **Expected:** The rule's value is 259,200, past its limit of 172,800.
- **Actual:** 0. PromQL's `or` drops a series on its right whose labels match one on its left, whatever the metric's name, and both
  measures come from one worker. Run with promtool on 2026-12-27. Nothing is deployed, so no alert was missed.
- **Found:** 2026-12-27 (architect A-3 and security S-1, reviews of ST-116's design)
- **Fix:** branch `st-116-claim-words`: the rule reads its measures by `__name__`, now four with the claim's words and late drafts.
- **Regression test:** `infra/scripts/alert_rule_cases.py`, run by `observability-check.sh`: each measure alone, three days late, must give the
  rule's value. With the old rule three of the four gave 0.

### BUG-043: The home page tells search engines nothing about the site

Severity: S3        Status: VERIFIED → CLOSED 2026-12-28        Story: ST-042

- **IDs violated:** 02 §4.2, the Home row: `WebSite` and `SearchAction` data
- **Steps:** Open `/en` and read its source.
- **Expected:** `WebSite` data with a `SearchAction`, and a canonical address, as the shop's page has its own.
- **Actual:** Neither. No page names an `og:image` either, so a shared link has no picture.
- **Found:** 2026-12-27, main ca82848f on a stack of its own
- **Fix:** branch `fix/bug-039-to-043`: `WebSite` data with a `SearchAction`, a title and a canonical address on the home page. Every customer page names
  the branded picture `public/brand/share-card.png` for a shared link (02 §4.2).

### BUG-042: Two wrong words on rentals

Severity: S4        Status: VERIFIED → CLOSED 2026-12-28        Story: ST-114, ST-110

- **IDs violated:** UX copy
- **Steps:** 1. A service apartment with a deposit: the customer reads "Paid to the PG, not through StepNear." (`RentalTerms.tsx`, `offer_sections.dart`: the PG's words for every stay; found by reading). 2. Save a rental without a rent: "Enter the price." (seen on the web).
- **Expected:** "Paid to the host", or the shop's words; "Enter the rent."
- **Found:** 2026-12-27
- **Fix:** branch `fix/bug-039-to-043`: "Paid to the host, not through StepNear." for a service apartment, on the web and in the app; "Enter the rent.".

### BUG-041: Three values of DEC-072 aren't in the product

Severity: S3        Status: VERIFIED → CLOSED 2026-12-28        Story: ST-053, ST-051, ST-023, ST-060

- **IDs violated:** DEC-072 (owner, 2026-12-23) items 1, 2 and 6
- **Steps:** Open a branch's live status; read `Provider:MaxBranchesPerBusiness`; read the categories' freshness in migration 0015.
- **Expected:** 1, 2, 4, 8, 12 or 24 hours with 4 as the standard; 5 free branches; stock fresh for 1 day and prices for 7, in every group.
- **Actual:** 2 hours is the standard, the longest is 12; 50 branches; stock 2 days for groceries and 72 hours otherwise, prices 30 days or more.
  Item 7 (3 reports a day a device, 10 a network) is built, and items 3, 4, 5 and 8 changed nothing here.
- **Why it was missed:** the decision named the documents it affects and no story; ST-086 is for the documents, after the launch.
- **Found:** 2026-12-27, main ca82848f on a stack of its own
- **Fix:** branch `fix/bug-039-to-043`: the three values, with migration 0081 for the freshness. The web now says "tomorrow" for a status that ends then,
  and the app's six lengths are short chips, so that its three buttons stay in view on a small phone.

### BUG-040: Who refused a claim can take its appeal

Severity: S3        Status: VERIFIED → CLOSED 2026-12-28        Story: ST-052

- **IDs violated:** J10 ("appeal to another reviewer"), OPS-01.4
- **Role / client:** platform admin / web
- **Steps:** 1. As an admin, refuse a high-risk claim. 2. The claimant appeals. 3. As the same admin, open the case and take it.
- **Expected:** No "Take case", with the reason, as a moderator gets (BUG-034).
- **Actual:** The case is taken and the Uphold and Deny form shows. Saving is refused, rightly (403), with "You are part of this claim or hold a role on the
  business, so you can't review it.", which isn't so. Another admin can take over, so nothing is stuck.
- **Found:** 2026-12-27, main ca82848f on a stack of its own
- **Fix:** branch `fix/bug-039-to-043`: one rule (`DecisionBars`) for reading a case, taking it and deciding it. Who refused the claim, or linked it to its
  listing, can't take it (403), and the page says why before they try. They can still hand it to someone else.

### BUG-039: Weekly emergency hours are shown to no customer

Severity: S3        Status: VERIFIED → CLOSED 2026-12-28        Story: ST-042, ST-043

- **IDs violated:** PROV-05, 01 §4.6 ("shown as 'Emergency service' with separate hours"), 02 `HoursBlock` ("Shows emergency hours separately")
- **Role / language / client:** guest / en / web at phone width; Android by reading
- **Steps:** 1. As an owner, "Add emergency hours", "Open 24 hours", all days, save. 2. Open the shop's page and "Show all days".
- **Expected:** Emergency service with its hours.
- **Actual:** Only the opening hours, there and in the owner's preview. `GET /v1/branches/{id}` sends the EMERGENCY rows; neither page draws them.
- **Found:** 2026-12-27, main ca82848f on a stack of its own
- **Fix:** branch `fix/bug-039-to-043`: the web and the app show "Emergency service" under the week's hours, days in a row with the same hours in one
  line ("Every day: Open 24 hours"). Service hours that stand beside opening hours were left out in the same way, and show too.

### BUG-038: After new Terms, a signed-in owner is locked out

Severity: S2        Status: VERIFIED → CLOSED 2026-12-28        Story: ST-013

- **IDs violated:** ID-02.0, DEC-006 ("the app shows the consent screen"), LEG-04
- **Role / language / client:** owner / en / web
- **Steps:** 1. Sign in as an owner. 2. Raise `Identity:Privacy:TermsVersion` and restart the API. 3. Open `/provider`.
- **Expected:** The owner is asked to accept the new Terms and goes on.
- **Actual:** "We can't find this page, or you don't have access to it." (403 `consent_required` on every provider call). Signing out and in again helps, and nothing says so. A customer's
  shop page shows "Sign in to call" while the header shows "Account". The staff pages and the app handle the code.
- **Why it matters:** it happens to every signed-in owner on the day the lawyer's Terms replace the drafts.
- **Found:** 2026-12-27, main ca82848f on a stack of its own
- **Fix:** branch `fix/bug-036-038-terms-and-file`: the web notes every 403 `consent_required` in one place (`missing-consents.ts`). On the owners' and
  the staff's pages a sheet then asks for the Terms, the Privacy Notice and 18 or older, over the page: a refused save keeps what was
  typed, and a page that couldn't be read reads again. On a shop's page the link still says "Sign in to call", as the API answers this
  person as a guest; it now asks for the terms, not for a phone number and a code, and then calls.
- **Regression test:** `web/e2e/consents.spec.ts` (all six failed on the build before), `ConsentsSheetHost.test.tsx`,
  `SignInSheet.signed-in.test.tsx`

### BUG-036: A data file or an account deletion that failed for good can't be asked for again

Severity: S2        Status: VERIFIED → CLOSED 2026-12-28        Story: ST-015, ST-115

- **IDs violated:** ID-05.1, ID-05.3, AC-ID-05.a, B4
- **Role / language / client:** anyone signed in / API, as no page offers it yet
- **Steps:** 1. Let the job of a request (`identity.process-deletion-request`) fail 10 times, as a lasting database error would. 2. Ask again.
- **Expected:** The request is carried out once the fault is over.
- **Actual:** The job is DEAD and the request stays REQUESTED. Asking again finds the open request (`ux_deletion_open`), returns it and enqueues nothing (`DeletionRequestService`); the file answers 409 for ever, and the account is never deleted. Only a person replaying the dead letter helps; its alert exists.
- **Found:** 2026-12-25 (architect review of ST-115's design, A-2)
- **Fix:** PR #224: asking again enqueues the request's job once more; the job's dedup key keeps at most one active, so a repeat does something only when the first failed for good.
- **Regression test:** `AccountDeletionProcessingTests.A_request_whose_job_failed_for_good_is_carried_out_when_it_is_asked_for_again` (both kinds)
- **Reopened 2026-12-27** (tester, main ca82848f on a stack of its own): the API's part works; on the web a data file still can't be asked for again. Steps: ask for
  "Get my data"; let its job end DEAD; reload. "Preparing your file…", after a minute "This takes longer than usual. Come back in a
  few minutes", at every visit, and no button (`DownloadBox.tsx` reads REQUESTED as being prepared, and `YourData.test.tsx` pins
  it). An account deletion can be repeated.
- **Fix of the web's part:** branch `fix/bug-036-038-terms-and-file`: once a file takes longer than a minute, "Ask again" is there, and the API starts the
  job once more. A request that is already older than that shows it as the page opens, while the page still looks for the file.
- **Regression test of the web's part:** `web/src/components/account/YourData.test.tsx` (three tests), `account-api.test.ts`

### BUG-034: A moderator can take an appeal or a high-risk case that only a platform admin may decide

Severity: S3        Status: VERIFIED → CLOSED 2026-12-27        Story: ST-052

- **IDs violated:** J10, API-90.4
- **Role / language / client:** moderator / en / web
- **Steps:** 1. As a moderator open a case of the Appeal or High risk queue, take it, and record a decision.
- **Expected:** The page says that a platform admin decides it, and offers no decision.
- **Actual:** Taking it works and the whole form is offered; only sending it answers "You don't have the role for this". The case then stays with the moderator until someone takes it over.
- **Found:** 2026-12-25, real local stack, main a8dba927 (tester session, `pilot-journeys-2026-12-25.md`)
- **Fix:** PR #219: in the queues of platform admins the page tells a moderator so and offers nothing.
- **Regression test:** web `admin/verification/[caseId]/page.admin.test.tsx` (BUG-034)

### BUG-033: After a rejection the overview says "Not submitted for verification yet", and nothing of the appeal

Severity: S3        Status: VERIFIED → CLOSED 2026-12-27        Story: ST-053

- **IDs violated:** J03, PROV-03.2, SCR-WP
- **Role / language / client:** owner with one business / en / web
- **Steps:** 1. Have a claim rejected. 2. Open `/provider`.
- **Expected:** That the claim wasn't approved, and that it can be appealed until a date.
- **Actual:** Home goes straight to the overview, past "Your claims", which would list it. The overview says "Verify your business" and "Not submitted for verification yet."; only "See your claim" leads to the decision. The fix of BUG-026 covers open claims only.
- **Found:** 2026-12-25, real local stack, main a8dba927 (tester session, `pilot-journeys-2026-12-25.md`)
- **Fix:** PR #219: home lists a claim that can be appealed, and the overview says the newest claim's state and leads to the appeal.
- **Regression test:** web `Overview.verification.test.tsx`, `ProviderHome.test.tsx` (BUG-033)

### BUG-035: A guest is asked to sign in to call a shop that has no phone number

Severity: S3        Status: VERIFIED → CLOSED 2026-12-27        Story: ST-042

- **IDs violated:** ADR-12, API-21.0, V2-LIF-02.2
- **Role / language / client:** guest / en / web (the app draws the same buttons)
- **Steps:** 1. As a guest, open the page of a shop whose owner deleted their account, or find it in search. 2. Tap "Sign in to call" and sign in.
- **Expected:** No call is offered, as the shop has no number.
- **Actual:** The page and the search card offer "Sign in to call"; only after signing in does the page say that there is no number. A guest's answer never says whether a number exists, and until BUG-032 every published shop had one. Hiding the button on every unmanaged shop would be wrong: a listing we seeded can have a number.
- **Found:** 2026-12-25, real local stack (developer, checking BUG-032)
- **Fix:** PR #224: the profile and the search card say whether there is a phone (`hasPhone`), never which; the web offers a guest "Sign in to call" only then, and a PG without a number no longer says "Call for the address". The app follows the same rule since ST-066's slice s3 (2026-12-27): its page, its search card and an offer's page.
- **Regression test:** web `ContactActions.test.tsx`, `CardActions.test.tsx`, both page tests (BUG-035); `IntegrationTests/ProfileContactTests`, `SearchCardPrivacyTests`, `OwnerlessBusinessTests`

### BUG-032: A deleted owner's shop stays verified and managed, with their phone number, and nobody can take it over

Severity: S2        Status: VERIFIED → CLOSED 2026-12-27        Story: ST-050

- **IDs violated:** ID-05.2, ID-04.4, D036, AC-ID-05.a, V2-LIF-03.1
- **Role / language / client:** owner / API, as no page offers it
- **Steps:** 1. As the only owner of a published, verified shop, delete the account (`POST /v1/me/deletion-requests`). 2. Open the shop's page signed in as someone else. 3. As a third person, search for the shop to claim it.
- **Expected:** The roles are revoked and the business becomes UNMANAGED; what is shown of it follows from that.
- **Actual:** The account is anonymised within 9 seconds and its role revoked, but the business stays VERIFIED and MANAGED. Its page shows "Verified business" and the deleted person's own number, which was the shop's contact. A claimant reads "This business already has a verified owner". The coverage map has had the requirement as NOT_BUILT; no story builds it in R0.
- **Found:** 2026-12-25, real local stack, main a8dba927 (tester session, `pilot-journeys-2026-12-25.md`)
- **Fix:** PR #220 (design `Docs/design/BUG-032-ownerless-business.md`, DEC-089): when the last owner's account closes, the business becomes UNMANAGED without its badge, everything personal goes from it, its staff's roles end, and it can be claimed; a platform admin decides. A draft that an account leaves behind loses its number and address too.
- **Regression test:** `IntegrationTests/OwnerlessBusinessTests`, `OwnerDataScrubTests`, `OwnerlessReclaimTests`
- **Checked on the real local stack** (2026-12-25, API, worker, database, storage and the web's pages): the page and search follow within 4 s of the deletion; no table but the sign-in codes' (24 h) holds the owner's or the shop's number or the legal name; a stranger's claim goes to a platform admin, and the new owner reads none of it. BUG-035 was found here.

### BUG-031: A claim whose appeal was upheld can't be approved: the page offers only Uphold and Deny

Severity: S2        Status: VERIFIED → CLOSED 2026-12-27        Story: ST-052

- **IDs violated:** J03, J10, PROV-03.2, API-90.4
- **Role / language / client:** platform admin / en / web
- **Steps:** 1. Reject a claim; its owner appeals. 2. As a platform admin take the case and choose "Uphold the appeal (review again)".
- **Expected:** The claim is reviewed again, so the page offers Approve, Reject and Ask for more information (ST-052: "uphold sends the claim back to IN_REVIEW in the APPEAL queue").
- **Actual:** It still offers Uphold and Deny, which the API now refuses (422 `invalid_state_transition`). No page can finish the case. The API does take the approval. The page goes by the case's queue (`APPEAL`), not the claim's status (`APPEALED`): `admin/verification/[caseId]/page.tsx`, `isAppeal`.
- **Found:** 2026-12-25, real local stack, main a8dba927 (tester session, `pilot-journeys-2026-12-25.md`)
- **Fix:** PR #219: the page goes by the claim's state, not the case's queue.
- **Regression test:** web `admin/verification/[caseId]/page.admin.test.tsx` (BUG-031)

### BUG-030: A signed-in owner is refused "Too many requests" after half a minute of ordinary use

Severity: S2        Status: VERIFIED → CLOSED 2026-12-27        Story: ST-001

- **IDs violated:** 03 §4.3 (the 60 a minute are for guests), 05 T-06
- **Role / language / client:** owner / en / web, desktop
- **Steps:** 1. Sign in as an owner with one branch. 2. Open the overview, branches, the branch, its hours, its products and the profile, one about every 4 seconds, again and again.
- **Expected:** An owner's ordinary work isn't refused, and one person's use doesn't refuse another's.
- **Actual:** The first 429 came 33 seconds in, on the ninth page; by 66 seconds 11 of 96 calls were refused. A page makes 4 to 8 calls. The limiter (`Program.cs`, 20 at once and 60 a minute) counts by address, signed in or not, so a shop's Wi-Fi, or customers behind one mobile network's address, share it.
- **Note for the fix:** a limit of its own for each signed-in user, and what guests behind one address may do, are for the architect and the security review. The local stack sees one address for everybody; behind Cloudflare the client's own is used (ST-084).
- **Found:** 2026-12-25, while verifying BUG-024 to BUG-029 on the real local stack
- **Fix:** PR #214, `Docs/design/BUG-030-request-limits.md` (DEC-087): a person's own pages are counted by the person.
- **Regression test:** `ApiTests/RequestLimitTests`

### BUG-029: The web's unit tests send fault reports to whatever API runs on port 5080

Severity: S4        Status: VERIFIED → CLOSED 2026-12-27        Story: ST-088

- **IDs violated:** ARC-08.1 (test harness)
- **Role / language / client:** none / vitest
- **Steps:** 1. Run a local API on 5080. 2. `pnpm exec vitest run states.test`
- **Expected:** A unit test calls no server.
- **Actual:** The API logs "Web fault render Error on unknown": the offer page's error screen reports for real in `states.test.tsx`, as its `fetch` isn't replaced.
- **Found:** 2026-12-24, real local stack, main 1ca20995 (tester session, `pilot-journeys-2026-12-24.md`)
- **Fix:** PR #211: the tests' set-up refuses a `fetch` that a test didn't replace.
- **Regression test:** web `src/test/no-network.test.ts`

### BUG-028: A new branch's location notice speaks of a previous location

Severity: S4        Status: VERIFIED → CLOSED 2026-12-27        Story: ST-053

- **IDs violated:** UX copy
- **Role / language / client:** owner / en / web
- **Steps:** 1. Add a branch whose location waits for a check.
- **Expected:** Words for a branch that has never been public.
- **Actual:** "Customers still see the previous location.", on a page that also says that customers can't see the branch.
- **Found:** 2026-12-24, real local stack, main 1ca20995 (tester session, `pilot-journeys-2026-12-24.md`)
- **Fix:** PR #211: a draft's notice says it can be published after the check.
- **Regression test:** web `BranchPage.location.test.tsx`, `BranchPage.preview.test.tsx` (BUG-028)

### BUG-027: Right after a branch is published, its products page says customers can't see it

Severity: S3        Status: VERIFIED → CLOSED 2026-12-27        Story: ST-053

- **IDs violated:** J04, SCR-WP
- **Role / language / client:** owner / en / web
- **Steps:** 1. Publish a branch. 2. Open "Products and services" by its link.
- **Expected:** No such notice: the branch is public, and was in search at the same moment.
- **Actual:** "Customers can't see this branch yet, so they don't see these either, even when published." It stays until the page is reloaded.
- **Found:** 2026-12-24, real local stack, main 1ca20995 (tester session, `pilot-journeys-2026-12-24.md`)
- **Fix:** PR #211: the shell reads the business again after a branch is published, hidden or archived.
- **Regression test:** web `ProviderShell.refresh.test.tsx`, `BranchPage.publish.test.tsx` (BUG-027)

### BUG-026: The overview says "Not submitted for verification yet" after the claim was submitted

Severity: S3        Status: VERIFIED → CLOSED 2026-12-27        Story: ST-053

- **IDs violated:** J03, SCR-WP
- **Role / language / client:** owner / en / web
- **Steps:** 1. Submit a claim with its files. 2. Open the business's overview.
- **Expected:** "Being checked. This usually takes up to 3 working days." (`wp.overview.verification.PENDING`).
- **Actual:** "Not submitted for verification yet.", above a link to a claim that says "Submitted – waiting for review". The backend never sets the business to PENDING while a claim is open, so that line is never shown.
- **Found:** 2026-12-24, real local stack, main 1ca20995 (tester session, `pilot-journeys-2026-12-24.md`)
- **Fix:** PR #211: the overview says where the open claim stands.
- **Regression test:** web `Overview.verification.test.tsx` (BUG-026)

### BUG-025: "Localities you serve" refuses every locality, and doesn't say which

Severity: S2        Status: VERIFIED → CLOSED 2026-12-27        Story: ST-051

- **IDs violated:** PROV-04, J06, SQ-8, DEC-014
- **Role / language / client:** owner / en / a branch "Service at the customer's place"
- **Steps:** 1. Under "Areas you serve", pick BTM Layout and JP Nagar, set 6 km, Save.
- **Expected:** The localities are saved, or the choice isn't offered.
- **Actual:** 422 `locality_boundary_missing`: "One of these localities can't be used as an area yet. Remove it…". None of the 1,632 localities has a boundary, so it always fails, and nobody can tell which one to remove. A distance alone works. The developer notes know the refusal; the screen still offers it.
- **Found:** 2026-12-24, real local stack, main 1ca20995 (tester session, `pilot-journeys-2026-12-24.md`)
- **Fix:** PR #211: the form offers a distance only, unless the branch lists localities already (DEC-084).
- **Regression test:** web `BranchPage.area.test.tsx` (BUG-025), `branch-settings-form.test.ts`

### BUG-024: A new owner whose only business isn't verified yet is offered no way to verify it

Severity: S2        Status: VERIFIED → CLOSED 2026-12-27        Story: ST-053

- **IDs violated:** J03, J04, PROV-03
- **Role / language / client:** owner / en / web, desktop
- **Steps:** 1. Sign in with a new number, add a business, and leave before step 3 (reload, or close the tab). 2. Open `/provider`.
- **Expected:** The way on to verification, as `ProviderHome` offers it ("Start verification", ST-053 §28.1): without it the business is never published.
- **Actual:** `/provider` sends a person with one business and no open claim straight to its overview, past the list that holds the link. The overview says "Nothing needs your attention" and "Not submitted for verification yet.", and no page of the business links to verification. The same holds after a claim is withdrawn, by the same code (read, not tried). The only way through is to add a business again and claim the one it finds.
- **Found:** 2026-12-24, real local stack, main 1ca20995 (tester session, `pilot-journeys-2026-12-24.md`)
- **Fix:** PR #211: ST-053's overview offers verification in "Needs your attention", for the person who made the draft and has no open claim on it.
- **Regression test:** web `Overview.verification.test.tsx` (BUG-024)

### BUG-023: A server-rendered page can be of any age, not 5 minutes, for its first visitor after a quiet time
Severity: S3        Status: VERIFIED → CLOSED 2026-12-27 (branch fix/bug-023-guest-read-age)        Story: ST-042 (found in ST-066)
IDs violated: DEC-041 (a page is up to 5 minutes old), INV-06 (nothing old shown as current)
Client / version: web on main 5b950e20
Role / language / location: guest, any
Steps to reproduce:
  1. Open a category page, and leave it unvisited while a price on it changes.
  2. More than 5 minutes later, open it again.
Expected: the new price.
Actual: the old one, however old; only the next visitor gets the new one. Next's `unstable_cache` answers with an
  expired entry at once and refreshes it behind. Category and area pages, the legal versions and the sitemap are
  affected; a profile only when its refresh after an edit (DEC-046) fails, or for what no refresh covers.
Fix: `guestRead` keeps when an answer was read, and reads an expired one again before answering. Seen on a production
  build with the limit at 3 s: after 20 quiet seconds the first page was 21 s old without the fix, 0 s with it.
  With the API down, an expired page is now unavailable where it was old.
Verification: pending tester.

### BUG-022: The evidence retention job can deadlock with a claimant's file removal or with an appeal decision
Severity: S3        Status: VERIFIED → CLOSED 2026-12-27 (branch st-093-appeal-files)        Story: ST-093 (fixed in its backend slice; code of ST-050 and ST-053)
Numbered BUG-020 in commits 00ba2112 and 3126b965 (main took that number for ST-053 while ST-093 was open).
IDs violated: CS-45 (no lock cycle between paths)
Client / version: API main 9cc4bb0a
Role / language / location: claimant on the web or Android; the worker's `provider.claim-evidence-retention` job
Steps to reproduce (a race; found by reading the code):
  1. The job's stamp dates or clears a claim's evidence rows, and keeps those row locks while `PurgeAsync` waits on
     each due claimant's advisory lock (`ClaimEvidenceRetentionJob.cs`).
  2. Meanwhile the same claimant asks to remove one of those rows: the removal takes the claimant lock and then
     locks the row `FOR UPDATE` before it checks whether removal is allowed (`ClaimEvidenceRemoval.cs`,
     `LockEvidenceAsync`). Or an appeal's DENY holds the claim and waits on a stamped row, while the claimant's
     attach holds the claimant lock and waits on the claim.
Expected (cite doc §): no two paths take the same locks in opposite orders (coding standards CS-45).
Actual: a lock cycle; Postgres ends one transaction with `40P01` (a 500 for the claimant, or a failed job run).
Evidence: architect design review of ST-093, 2026-12-22 (finding 1).
Fix: the purge only tries each claimant's lock and leaves a busy claimant for the next run; a refused removal locks
  nothing. ST-093 design §4.3.          Regression test: gated race tests in ST-093's backend slice.
Verification:

### BUG-019: A claim whose appeal was denied can be appealed again, within 30 days of the denial
Severity: S3        Status: VERIFIED → CLOSED 2026-12-27 (PR #156, 2026-12-20)        Story: ST-053 (the code is ST-050's and ST-052's)
IDs violated: PROV-03.2 ("Appeal allowed once per rejection"), design ST-053 AC-f4
Client / version: API on main 852729fb (read in the code; to be shown by a failing test first)
Role / language / location: provider (claimant), platform admin (the appeal decision)
Steps to reproduce:
  1. A moderator rejects a claim; the claimant appeals it (API-40.23).
  2. A platform admin denies the appeal (API-90.4, `DENY`): the claim returns to REJECTED.
  3. Read the claim (API-40.21) and appeal again.
Expected: `appealable` is false and a second appeal is 422 `appeal_not_allowed`.
Actual (from the code): the denial is a final decision, so `MoveClaimAsync` (`DecisionWrites.cs:79`) sets
  `claims.decided_at` to the denial's time; `ClaimAppeals.IsAppealableSql` (`ClaimFollowUps.cs:27-30`) looks for an
  appeal created at or after `decided_at`, finds none, and the claim is appealable for 30 more days, again and again.
Why it matters: an appeal goes to a platform admin each time; the rule is one appeal per rejection.
Fix: (slice f0) the appealable rule refuses a claim with any appeal on its current rejection, a denied one included
  (`ClaimAppeals.AppealUsedSql`). Regression test: `VerificationDecisionTests.A_denied_appeal_is_final`, which failed
  before the fix (it moves the test clock, so the denial isn't at the appeal's own time).

### BUG-018: Every API test host stays in memory after its test
Severity: S3        Status: VERIFIED → CLOSED 2026-12-29        Story: ST-001
IDs violated: CS-40, CS-42 (test harness: what is created is disposed with its owner; no unbounded growth)
Client / version: backend tests on st-082-alerts 9f76a1b and main 236ed32; Windows 11, 32 GB
Role / language / location: none
Steps to reproduce:
  1. Run `backend/scripts/coverage.ps1`, or `dotnet test` on `ItsNearby.IntegrationTests`.
  2. Watch the `testhost` process's memory (Task Manager, or `dotnet-counters monitor -n testhost`).
Expected: memory stays level; each test's host is released once the test disposes it (CS-40, CS-42).
Actual: memory grows by about 20 MB a test host and is never returned. About 45 minutes into a full run the
  second-generation heap held 16.4 GB with 1,811 live timers (working set 18 GB), and the machine had under 1 GB free.
  74 sign-in tests alone grew the process from 0.1 to 1.46 GB. A heap dump after 41 of them held 42
  `WebApplication`s; the oldest was reachable from the timer queue through a `DefaultPartitionedRateLimiter`'s timer
  and the execution context captured when that host started.
Why it matters: full local runs took 49 minutes to 1 h 43 min, against about 16 minutes on CI, and one had four
  sign-in tests time out after 2 to 4 minutes, which were taken for flaky tests. CI's growth wasn't measured.
Cause: ASP.NET Core never disposes the rate limiters in a host's pipeline: the API's `GlobalLimiter` (`Program.cs`)
  and the rate-limiting middleware's own limiter for endpoint policies. Each runs a timer, which holds the host.
  Production has one host a process, so it isn't affected.
Evidence: `dotnet-counters` and a heap dump (`dotnet-dump`, `gcroot`) of the test process, 2026-12-18.
Fix: `RateLimiterDisposal` (`ItsNearby.ApiTests`, linked into IntegrationTests) disposes the pipeline's limiters
  with the host's services; `ApiFactory` and `DatabaseApiFactory` register it. Test code only.
Regression test: `ApiTests/ApiHostReleaseTests::A_disposed_api_host_is_released` and
  `IntegrationTests/ApiHostReleaseTests::A_disposed_api_host_is_released`: 3 of 3 hosts stayed in memory without the
  fix, and with either of the two limiters left undisposed. With the fix, the 74 sign-in tests kept the process
  between about 100 and 255 MB.
Verification:

### BUG-017: The e2e journey "the home offers All categories last" fails whenever a local API answers on port 5080
Severity: S4        Status: VERIFIED → CLOSED 2026-12-27        Story: ST-022
IDs violated: ARC-08.1 (test harness: a local run should give the same answer as CI)
Client / version: web main e92dc27, production build, Playwright desktop and Pixel 7 projects
Role / language / location: guest / en / none
Steps to reproduce:
  1. Have the compose stack up, so the API answers on `localhost:5080`.
  2. In `web/`: `pnpm build && pnpm exec playwright test e2e/categories.spec.ts`.
Expected (cite doc §): the journey passes locally as it does in CI, where no API runs.
Actual: both projects fail at the last step: `getByText("We couldn't load categories. Try again shortly.")` isn't
  found, because the categories loaded. The spec's comment says "The API is not running here", which holds in CI
  only. Built with `NEXT_PUBLIC_API_BASE_URL=http://localhost:5999` (nothing listens), all 6 tests of the file pass.
Why it matters: a developer or tester with the stack up sees a red journey that isn't a product bug, and learns to
  ignore e2e failures.
Note for the fix: `page.route` can't stub this answer, as the page fetches categories on the Next.js server. Either
  give the e2e server an API address nothing listens on (`webServer` in `playwright.config.ts`), or stop asserting
  the error message in this journey.
Evidence: `Skill/tester/references/test-cases/in-test-2026-12-12.md`, "Results".
Fix: the web server reads `WEB_SERVER_API_BASE_URL` before `NEXT_PUBLIC_API_BASE_URL` (fixed into the build), and
  `playwright.config.ts` starts the e2e server with `WEB_SERVER_API_BASE_URL=http://127.0.0.1:5999`, where nothing listens.
  PR #73 (72f1e74).
Regression test: web `lib/api.test.ts` ("prefers the server's own API address"); `e2e/categories.spec.ts`, run with
  the compose API up on 5080: all 98 e2e tests pass (the journey failed there before).
Verification:

<!-- Add BUG-nnn sections here, newest first. -->

### BUG-016: During a database outage each worker logs about 6 errors a second, each with a stack trace
Severity: S3        Status: VERIFIED → CLOSED 2026-12-10        Story: ST-015
IDs violated: ARC-09 (logs), 05 §4 (application logs 30 d hot / 90 d archive: log volume and cost)
Client / version: worker, main c0409fa (two replicas as host processes, a throwaway database)
Role / language / location: n/a
Steps to reproduce:
  1. Run the API and a worker against a database.
  2. Make the database refuse connections for about a minute: `ALTER DATABASE itsnearby ALLOW_CONNECTIONS false`, end
     its sessions with `pg_terminate_backend`, and allow connections again afterwards.
Expected (cite doc §): the worker keeps running and reports the outage without flooding the log, as the recurring-job
  scheduler does (one error per 30-second check).
Actual: in 55 seconds each worker wrote about 340 error entries (246 "Job run failed", 91 from the outbox dispatcher),
  each with a 22-line stack trace: about 7,400 lines per worker. The five job runners and the dispatcher try again every
  second with no back-off. Both workers recovered by themselves and ran the next purge.
Why it matters: an outage of an hour would write about half a million lines per worker, at the moment the logs are
  needed, and logs cost by volume (see BUG-005).
Evidence: tester session 2026-12-10 (ST-017 sign-off), counts from the workers' logs.
Fix: PR #44 (3ea4fd7). The job runners and the outbox dispatcher double their wait after each failure in a
  row, up to 30 seconds (`PollPacer`). Only a new error has a stack trace, the same error again is one line, and a line
  says when the loop works again. The recurring-job scheduler is unchanged: one error with its stack trace every 30
  seconds, which this report gives as the expected behaviour.
  The steps above with the fix, one worker, 55 seconds (developer, 2026-12-10): 39 error entries and 257 lines. A job
  queued when the database came back was done within 7 seconds.
Regression test: `IntegrationTests/WorkerOutageTests` (the two `…_logs_one_stack_trace_for_the_whole_outage` tests logged 3
  before the fix), `IntegrationTests/PollPacerTests`
Verification: 2026-12-10, tester, in the session that wrote the fix. One worker built from 3528598 (before the fix) and two
  from `main` 3ea4fd7's sources, on one throwaway database.
  - The steps above, 55 s, all three workers in the same outage: the old one wrote 362 errors and 7,865 lines, the fixed
    ones 39 errors each and 257 and 279 lines. With only the fixed ones left, a job and an outbox event queued when the
    database was back were done after 6 s.
  - The server stopped for 150 s: 60 errors and at most 449 lines per worker; in the last minute 14 errors and 58 lines.
    New work was done 15 s after the server was back, and all 6 loops of each worker reported that they work again.
  - Connections cut once, database up: one error per worker, and new work done within 3 s.
  - Both fixed workers kept running throughout. No recurring job was created twice, and no job was left unfinished.
  - With the old behaviour put back (a fixed pace, a stack trace every time) 9 of the 14 tests fail. With the fix they
    pass, as do the job runner, dispatcher, queue, retention and account deletion suites (73 tests in all).
  - No P0 invariant concerns the worker's polling or its log. The automated ones ran in PR #44's CI.

### BUG-015: A phone number ending in a line break counts as a second phone
Severity: S3        Status: VERIFIED → CLOSED 2026-12-10        Story: ST-010
IDs violated: DB-01.1 (5 codes an hour and 10 a day per phone), API-10.1 (the phone format)
Client / version: API f8f95ea
Role / language / location: guest / n/a / n/a
Steps to reproduce:
  1. `POST /v1/auth/otp/challenges` with `{"phone": "+919999900001", "purpose": "LOGIN"}` until it answers 429 (the 6th).
  2. Send it again with `"phone": "+919999900001\n"`.
Expected (cite doc §): 400 `validation_failed` (API-10.1).
Actual: 202, and 5 more codes go to the same phone. Signing in with one of them answers 500, because `identity.users`
  refuses the number.
Cause: the pattern ended in `$`, which in .NET also matches before a final line break.
Fix: PR #37 (198662c). The phone and code patterns end in `\z`. `ck_otp_phone_e164` (migration 0029) makes the database
  refuse such a number too, whichever code path writes it.
Regression test: `IntegrationTests/AuthChallengeTests::Invalid_challenge_requests_are_rejected` (answered 202 before the
  fix), `AuthChallengeTests::The_database_refuses_a_second_spelling_of_a_phone`,
  `UnitTests/IdentityTests::Only_Indian_mobile_numbers_can_sign_in`
Verification: 2026-12-10, tester. The API built from `main` c0409fa on a fresh database, and the API built from f8f95ea
  (with `main`'s package versions, so that it builds) on its own, for comparison.
  - `main`: step 2 answers 400 `validation_failed`, and no code is stored or sent for that spelling. Twelve other
    spellings are 400 too, among them CR LF, a space or a tab at the end, a space or a line break in front, U+2028, a
    digit of another script and a full-width plus. The database refuses an INSERT and an UPDATE of such a phone.
  - f8f95ea: step 2 answers 202 five times, and signing in with one of those codes answers 500, as reported.
  - A code with a line break, or in Kannada or Devanagari digits, is 400 on `main` and spends no attempt. On f8f95ea
    each was 401 and spent one.
  - With the fix's source files as in f8f95ea and without migration 0029, the three tests above fail, and so do the two
    new rows of `AuthVerifyTests::Invalid_verify_requests_are_rejected`. On `main` they pass.
  - Invariant 9 on the same API: five wrong codes lock the challenge and the right code is then 429, a used code is
    `otp_already_used`, a resend at once is 429.
  - The web and the app check the phone and the code before they send them, and take only the digits 0-9.

### BUG-014: A session in regular use never reaches its 90-day limit
Severity: S2        Status: VERIFIED → CLOSED 2026-12-10        Story: ST-017
IDs violated: ID-X1 (refresh token: 30 days sliding, 90 days absolute)
Client / version: API and worker f8f95ea (since ST-017, PR #19)
Role / language / location: signed-in user / any / any
Steps to reproduce:
  1. Sign in, and refresh the session at least every 30 days while the hourly purge runs.
  2. Refresh it again after day 90.
Expected (cite doc §): 401 `unauthenticated`, so the user signs in again (01 §1.3).
Actual: 200. With a refresh every 20 days the session still worked on day 380, where the test stopped.
Cause: the limit was counted from the oldest row of the session's family, and the purge deletes a row 30 days after its
  refresh expiry. The oldest row left was never more than about 60 days old. No test ran refreshes and the purge together.
Severity reasoning: S2. The limit is what ends a stolen session that nobody notices. Nothing is deployed yet.
Fix: PR #37 (198662c). Every session row stores when its family signed in (`identity.sessions.family_started_at`,
  migration 0028), and the limit is read from that. A session from before the migration is counted from the oldest row
  it still has.
Regression test: `IntegrationTests/RetentionTests::Purging_a_long_sessions_first_row_does_not_move_its_90_day_limit` (answered
  200 on day 90 before the fix). For the release before the migration:
  `AuthSessionTests::A_family_stored_without_its_start_is_capped_from_its_oldest_row`,
  `AuthSessionTests::A_refresh_by_the_previous_release_does_not_move_the_cap`
Verification: 2026-12-10, tester. The API and worker built from `main` c0409fa on a fresh database, and those built from
  f8f95ea (with `main`'s package versions, so that they build) on their own, for comparison. Time was moved by shifting
  the timestamps of the session's rows back, and the worker ran its purge job before each refresh.
  - `main`: refreshes on days 20, 40, 60 and 80 answer 200, and the expiry they return never passes day 90. Day 89 is
    200. Days 91 and 100 are 401 `unauthenticated`. The purge had deleted the sign-in's row on day 60.
  - f8f95ea: 200 on every refresh up to day 380, as reported. From day 80 the expiry it returns is past day 90.
  - Rolling deploy, with f8f95ea's API on the migrated database next to `main`'s: a session that f8f95ea started, and
    one that it refreshed once in between, both get an expiry of day 90 and a 401 on day 100 from `main`'s API.
  - With the fix's source files as in f8f95ea, the named test fails with 200 on day 90. On `main` it passes, as do the
    185 integration tests of sign-in, accounts and the purges.

BUG-007..012 come from the relevance corpus's reference run (corpus a552be4cb7b3, 89.4 % against NFR-05's 90 %;
DEC-023 item 3). Each is reproduced by `bash perf/relevance/run.sh` (a guest search from the query's origin over the
fixed seed): the record's `failingQueries` lists the ids below with their top 3. The judgments are drafts
(`perf/relevance/corpus.jsonl`, DEC-022), so a fix that moves a judgment needs the search-relevance skill's review.
A fix's regression test is the corpus query passing in a committed run, plus a unit or integration test of the
behaviour.

### BUG-013: A search from within about 10 km of the 180° line or a pole answers 500
Severity: S3        Status: VERIFIED → CLOSED 2026-12-29        Story: ST-034
IDs violated: LOC-01.6 (an origin outside Bengaluru is searched, with a notice), API-20.1 (`lat` -90 to 90, `lon` -180
  to 180)
Client / version: API 21a4941 (since PR #33, migration 0025)
Role / language / location: guest / en / 12.97, 179.99
Steps to reproduce:
  1. `GET /v1/search?q=plumber&lat=12.97&lon=179.99` (or `lat=89.99&lon=77.59`).
Expected (cite doc §): 200 with no results and the notice OUTSIDE_COVERAGE (LOC-01.6).
Actual: 500 `internal`. `search.ring_cells` asks `ST_GeoHash` for the names of cells past the line or the pole, which it
  refuses: "Geohash requires inputs in decimal degrees".
Evidence: the steps above on a local stack. No customer searches from there, but any guest can cause the error.
Fix: the API works the cells out (`LocationCells`, DEC-025 step 4): across the line they go on from the other side, and
  there are none past a pole.
Regression test: `IntegrationTests/SearchLocationCellTests::A_search_from_the_edge_of_the_map_is_answered` (failed
  before the fix in all four cases), `UnitTests/LocationCellsTests`
Verification:

### BUG-012: "electrical shop" misses shops named "… Electricals"
Severity: S3        Status: VERIFIED → CLOSED 2026-12-30        Story: ST-032
IDs violated: NFR-05, SRCH-01
Client / version: API e05e37e
Role / language / location: guest / en / Jayanagar (12.9265, 77.584)
Steps to reproduce:
  1. `bash perf/relevance/run.sh`; query eh-006 "electrical shop".
Expected (cite doc §): Balaji Electricals (graded 3) and the other electrical shops near Jayanagar in the top 3
  (NFR-05.1).
Actual: only shops whose description says "electrical shop" (whitefield-volt-electricals, hoskote-electricals, both
  far). "electricals" in a name doesn't match "electrical" (no stemming in `itsnearby_simple`), and "shop" is a
  required keyword.
Evidence: `perf/relevance/history/2026-12-09T102658Z_e05e37e.json`.
Fix: "shop" and the like ask for shops (DEC-110; `search_synonyms.kind = SHOP`, migration 0088), so the word leaves the keywords unless
  it may be part of a name. "Electrical" finds these shops through their category, and shops come before a business that only comes to you.
Regression test: `UnitTests/ShopQueryTests`, `CatalogWordsTests`; `IntegrationTests/ShopSearchTests`; corpus queries eh-006 and eh-085
Verification: 2026-12-30, main b356c2a9 on a stack of its own, web and API: eh-006 puts jayanagar-balaji-electricals first. 13 shop searches list shops
  before offers, show no shop's offers a second time and none as "may sell". A brand ("havells dealer"), a product, a service and the
  lowest price keep their order.

### BUG-011: A category query from a sparse area ranks offers 20 km away above the store 0.4 km away
Severity: S3        Status: VERIFIED → CLOSED 2026-12-30        Story: ST-032
IDs violated: NFR-05, 01 §3.6 (tiers first, then score with geo), D002
Client / version: API e05e37e
Role / language / location: guest / en and kn / Hesaraghatta (13.138, 77.48)
Steps to reproduce:
  1. `bash perf/relevance/run.sh`; queries er-013 "grocery store" and er-032 "ದಿನಸಿ ಅಂಗಡಿ".
Expected (cite doc §): the village store 0.4 km away (hesaraghatta-village-store, graded 3) in the top 3.
Actual: three grocery offers about 20 km away (Indiranagar, Koramangala, Whitefield) fill the top 3: EXACT_OFFER is
  the first tier (D002) even when the query names a category, not a product. It needed a ruling on whether
  D002's tiers apply to such a query: DEC-110.
Evidence: `perf/relevance/history/2026-12-09T102658Z_e05e37e.json`.
Fix: a search that asks for a shop lists shops before offers, and three shops end the widening (DEC-110, the exception to D002).
Regression test: `IntegrationTests/ShopSearchTests`, `SearchRingReadTests`; `UnitTests/ShopQueryTests`; web `ResultList.test.tsx` (the
  groups in the API's order); corpus queries er-013 and er-032
Verification: 2026-12-30, main b356c2a9 on a stack of its own, API: er-013 and er-032 both put hesaraghatta-village-store first, at 0.13 km.

### BUG-010: Kannada word forms don't match their stem
Severity: S3        Status: DEFERRED (DEC-031)        Story: ST-031
IDs violated: NFR-05, SRCH-02
Client / version: API e05e37e
Role / language / location: guest / kn / the query's origin
Steps to reproduce:
  1. `bash perf/relevance/run.sh`; queries eh-029 "ವೈರ್" (Whitefield), eh-027 "ನೀರಿನ ಟ್ಯಾಂಕ್" (Yelahanka),
     er-033 "ಹಣ್ಣಿನ ಅಂಗಡಿ" (Koramangala).
Expected (cite doc §): "ವೈರ್" finds "ವೈರ್‌ಗಳು" (wires), "ನೀರಿನ ಟ್ಯಾಂಕ್" finds "ನೀರಿನ ಟ್ಯಾಂಕ್‌ಗಳು" (water tanks),
  "ಹಣ್ಣಿನ" (of fruit) finds "ಹಣ್ಣು" (fruit).
Actual: eh-029 and er-033 find nothing; eh-027 finds only tank cleaning (citywide-sparkle). Kannada plural and case
  suffixes are separate words to `itsnearby_simple`.
Evidence: `perf/relevance/history/2026-12-09T102658Z_e05e37e.json`.
Fix:          Regression test:
Verification:

### BUG-009: One keyword that matches nothing empties the answer
Severity: S3        Status: VERIFIED → CLOSED 2026-12-30        Story: ST-032
IDs violated: NFR-05, SRCH-02.1 (mixed-language queries)
Client / version: API e05e37e
Role / language / location: guest / mixed and kn-Latn / the query's origin
Steps to reproduce:
  1. `bash perf/relevance/run.sh`; queries ar-035 "laptop repair maadtare", er-048 "chicken ಅಂಗಡಿ", ar-049 "mobile
     screen ಬದಲಾವಣೆ", eh-050 "Asian Paints ಬಣ್ಣ", eh-041 "LED ಬಲ್ಬ್", eh-047 "Exide ಬ್ಯಾಟರಿ".
Expected (cite doc §): the shops the known words find (laptop repair in Koramangala, the chicken shop in JP Nagar,
  and so on).
Actual: nothing. Every keyword must match a document, so one word that matches no title ("maadtare", "ಅಂಗಡಿ",
  "ಬದಲಾವಣೆ", "ಬಣ್ಣ", "ಬಲ್ಬ್", "ಬ್ಯಾಟರಿ") empties the answer. ST-031's filler and synonym rows would cover some of
  these words, but not an unknown word in general.
Evidence: `perf/relevance/history/2026-12-09T102658Z_e05e37e.json`.
Fix: when nothing is found, the words are searched again without those the catalog doesn't know, and the page says so (DEC-110). The words
  listed above have had rows of their own since migration 0030; this is for the unknown word in general.
Regression test: `UnitTests/SecondLookTests`, `SecondLookSearchTests`; `IntegrationTests/ShopSearchTests`
Verification: 2026-12-30, main b356c2a9 on a stack of its own, web and API: the six queries above find the results graded good. So do "laptop repair
  zubaida", "exide battery hurryup", "havells festiva immediately" and "colgate toothbrush pleasee", and the page says what it searched.
  A page at a time gives the same results as all at once. Still empty: a query none of whose words the catalog knows (BUG-084).

### BUG-008: Kannada typed in Latin letters finds nothing unless it is a curated alias
Severity: S3        Status: DEFERRED (DEC-031)        Story: ST-031
IDs violated: NFR-05, SRCH-02.1
Client / version: API e05e37e
Role / language / location: guest / kn-Latn / the query's origin
Steps to reproduce:
  1. `bash perf/relevance/run.sh`; queries ar-029 "friju ripeari", ar-030 "tivi ripeari", eh-032 "fyaan angadi",
     eh-034 "paint angadi", eh-039 "neerina tank".
Expected (cite doc §): the same results as the English or Kannada query (fridge repair, TV repair, fan shop, paint
  shop, water tank).
Actual: nothing. Transliteration matches only curated aliases; the developer notes' ST-031 entry on sound keys
  describes the gap.
Evidence: `perf/relevance/history/2026-12-09T102658Z_e05e37e.json`.
Fix:          Regression test:
Verification:

### BUG-007: A typo finds nothing when no title resembles it
Severity: S3        Status: VERIFIED → CLOSED 2026-12-30        Story: ST-032
IDs violated: NFR-05, 07 SD-5 (typo tolerance)
Client / version: API e05e37e
Role / language / location: guest / en and kn-Latn / the query's origin
Steps to reproduce:
  1. `bash perf/relevance/run.sh`; queries ar-008 "refrigirator repair", eh-017 "led blub", er-017 "grocry store",
     er-018 "bakary", eh-037 "simentu", hs-052 "eletrishiyan".
Expected (cite doc §): the fridge repairers, bulbs, grocery stores, bakeries, cement and electricians the corrected
  query finds.
Actual: nothing. Trigram similarity covers document titles only, not category names or aliases, so a typo of a
  category word ("grocry", "bakary") matches no title. ST-033's "Did you mean" may offer the correction, but the
  answer itself is empty.
Evidence: `perf/relevance/history/2026-12-09T102658Z_e05e37e.json`.
Fix: when nothing is found, each word is corrected to the catalog's nearest one, searched again, and the page says so (DEC-110). The words
  listed above have had rows of their own since migration 0030; this is for a misspelling in general.
Regression test: `UnitTests/CatalogWordsTests`, `SecondLookTests`, `SecondLookSearchTests`; `IntegrationTests/ShopSearchTests`; web
  `SearchNotices.test.tsx`; mobile `results_other_words_test.dart`
Verification: 2026-12-30, main b356c2a9 on a stack of its own: the six queries above find the results graded good, and so do 10 misspellings of the
  tester's own ("locksmyth", "refridgerator gaas", "cemant dealer"). "Nothing found for “carpentar”. Showing results for “carpenter”."
  shows on the web at 412 and 1280 px and on the Android 17 emulator. Still empty: "weldding work", though "weldding" and "welding
  work" are found; probably corrected to another word ("wedding"), not confirmed.

### BUG-006: On a fresh database the worker logs two errors at start-up
Severity: S4        Status: VERIFIED → CLOSED 2026-12-27        Story: ST-002
IDs violated: ARC-09 (an error-level log should mean something needs attention)
Client / version: local compose stack, main @ 4e6f03a (Windows, Docker Desktop)
Role / language / location: n/a
Steps to reproduce:
  1. `docker compose -f infra/docker-compose.yml --profile app down -v`
  2. `docker compose -f infra/docker-compose.yml --profile app up -d --build`
  3. `docker logs itsnearby-worker-1 | grep fail:`
Expected: no error logs on a normal start.
Actual: `OutboxDispatcher` and `JobRunner` each log `42P01: relation "platform.outbox_events" / "platform.jobs" does not exist`
once. The worker only waits for the API container to start (`depends_on: service_started`), while the API is still
applying the migrations. Both loops recover on the next poll, and the export and deletion jobs then ran fine.
Since ST-017 the worker has a third loop, `RecurringJobScheduler`, which queries `platform.jobs` at start-up too, so a fresh start can log a third error from it; the fix below covers all three.
Evidence: worker log lines 9 and 46 of the session.
Suggested fix: give the API a compose healthcheck on `/health/ready` and make the worker wait for `service_healthy`.
In deployed environments the migrations run as a deploy step before the worker (ARC-08), so this is local only.
Fix: the compose API has a healthcheck on `/health/ready` (bash's `/dev/tcp`: the image has no curl or wget), and
  the worker waits for `service_healthy`. PR #77 (62627ec)
Regression test: `infra/scripts/local-stack-smoke.sh` fails on any `fail:` line in the worker's log after a cold start
  (CI job `local-stack`).

### BUG-005: API and worker log every SQL statement at Information level
Severity: S3        Status: VERIFIED → CLOSED 2026-12-27        Story: ST-001
IDs violated: ARC-09.1 (structured, redacted logs), 05 §4 application logs (30 d hot, 90 d archive): volume and cost
Client / version: API and worker containers, main @ 4e6f03a
Role / language / location: n/a
Steps to reproduce:
  1. Start the compose stack and leave it idle for 3 minutes.
  2. `docker logs itsnearby-worker-1 | grep -c "Npgsql.Command"`
Expected: SQL command logs only at Debug, or when a query is slow.
Actual: 465 `info: Npgsql.Command[2001] Command execution completed` entries in about 3 minutes while idle: the outbox
poll (500 ms) and the job poll (1 s). That is about 200k lines a day per worker replica. The API logs every query the
same way. Only the SQL text is logged, never parameter values (scan for the session's test phones: 0 hits), so this is
noise and cost, not a privacy leak.
Evidence: `docker logs itsnearby-worker-1 | grep -E "^(info|fail):" | sort | uniq -c`.
Suggested fix: `"Npgsql": "Warning"` under `Logging:LogLevel` in both hosts' appsettings.json. Keep slow-query
visibility through OpenTelemetry (ST-082).
Regression test: a unit test that the configured log level for `Npgsql` is Warning or higher in both hosts.
Note (ST-033, 2026-12-08): `perf/compose.perf.yml` sets `Logging__LogLevel__Npgsql: "Warning"` meanwhile, because this
logging rotated away the lines the perf gate counts. Remove that override with the fix.
Fix: `"Npgsql": "Warning"` in both hosts' `Logging:LogLevel`; the `compose.perf.yml` override removed. PR #76 (f397a80)
Regression test: `IntegrationTests/ShippedLogLevelTests` (both hosts' shipped settings; failed for both before the fix).

### BUG-004: Local smoke and perf scripts can silently test a non-compose process on `localhost:5080`
Severity: S3        Status: VERIFIED → CLOSED 2026-12-27        Story: ST-002
IDs violated: ARC-08.1 (the local stack check must check the stack)
Client / version: local harness, main @ 23cbd54 (Windows, Docker Desktop)
Role / language / location: n/a
Steps to reproduce:
  1. Run the API on the host: `dotnet run --project backend/src/Host.Api --launch-profile http` (listens on 127.0.0.1:5080 and [::1]:5080).
  2. Run `bash infra/scripts/local-stack-smoke.sh` or `bash perf/run.sh localities`.
Expected: the scripts check the compose API container (or stop with "port 5080 is taken by another process").
Actual: `localhost` resolves to the loopback listener of the host process, which wins over Docker's 0.0.0.0 mapping. Health, data and storage checks run against the wrong API, so they can pass or fail for reasons unrelated to the stack. In this session a host process started at 22:33 IST served the requests; its type cache was stale after the compose database was recreated, so it returned 500 for categories while the container was correct.
Evidence: `Get-NetTCPConnection -LocalPort 5080` → `ItsNearby.Api` (pid 4784) on 127.0.0.1/::1 and `com.docker.backend` on `::`; the container logs had no request lines for the calls.
Suggested fix: before starting, fail if anything other than Docker already listens on 5080, or address the API through the compose network / container port rather than `localhost`. CI is not affected (clean runners).
Fix: `infra/scripts/api-port-owner.sh` lists the processes listening on 5080 (Get-NetTCPConnection on Windows, `ss`
  on Linux) and refuses any but Docker's (com.docker.backend, wslrelay, vpnkit, docker-proxy): Docker Desktop's
  wslrelay listens on the loopback addresses too, so the address alone can't tell them apart. The smoke script checks
  before starting the stack, and `perf/lib/stack.sh`'s `wait_for_ready_api` before each perf or relevance run.
  PR #78 (36404a4)
  A listener whose owner `ss` can't read (another user's) passes with a warning.
Regression test: `perf/test/api-port-owner-sh.test.mjs` (a stand-in `ss`: a dotnet listener is refused, Docker's four
  processes pass, an unreadable owner warns); by hand on Windows, a Python listener on a spare port is refused.

### BUG-003: Health endpoints share the guest rate limit, so load-balancer probes can get 429
Severity: S3        Status: VERIFIED → CLOSED 2026-12-01        Story: ST-002
IDs violated: ARC-09.3 (`/health/live` and `/health/ready` are for the load balancer), NFR-03 availability
Client / version: API, main @ 23cbd54 (compose stack)
Role / language / location: guest (load balancer) / n/a / n/a
Steps to reproduce:
  1. From one IP, send about 20 API requests within a few seconds (any endpoints).
  2. `GET /health/ready` from the same IP.
Expected: health endpoints always answer with the real health (200 or 503); they are not rate-limited.
Actual: `429 rate_limited`. The guest token bucket (03 §4.3, burst 20, 60/min per IP) covers every endpoint, including health.
Why it matters: behind the DigitalOcean load balancer, probes come from the balancer's IPs. If `Network:TrustedProxies` is missing or wrong in an environment, all user traffic also appears to come from those IPs, the bucket empties, readiness returns 429, and the balancer takes every instance out of rotation: a full outage caused by load.
Evidence: tester exploratory run, after ~30 requests: `/health/ready -> 429`, then `200` after the bucket refilled.
Fix: `DisableRateLimiting()` on both health endpoints. Because readiness opens a DB connection and is now unthrottled, it must not be reachable from the internet: ST-084 denies `/health/*` at Cloudflare and the load balancer except for the probe source.
Regression test: `backend/tests/ItsNearby.ApiTests/PipelineTests.cs::Health_endpoints_answer_even_when_the_guest_rate_limit_is_used_up` (fails before the fix with 429).
Verification: pending tester.

### BUG-002: `GET /v1/categories` returns 500 after the API migrates a fresh database
Severity: S3        Status: FIXED        Story: ST-001
IDs violated: API-20.6 (categories), ARC-08.4 (migrations)
Client / version: API, main @ 6644b99 (local compose stack, `Database:MigrateOnStartup=true`)
Role / language / location: guest / en and kn / any
Steps to reproduce:
  1. `docker compose -f infra/docker-compose.yml --profile app up -d --build` on an empty volume.
  2. `curl "localhost:5080/v1/categories?lang=en"`.
Expected (API-20.6): 200 with the seeded root categories.
Actual: 500 `internal_error`: "Reading as 'System.Object' is not supported for fields having DataTypeName '-.-'". It returns 200 once the API restarts.
Cause: the API migrates with the same `NpgsqlDataSource` it then serves from. The migrator's first connection loads Npgsql's type catalogue before migration 0001 creates `citext`, so `taxonomy.categories.slug` (citext) has no known type. Integration tests missed it because the API under test gets its own data source after migration.
Severity reasoning: S3. Only local/dev migrate on start; staging and production run migrations as a separate deploy step before the app starts (devops deploy rules). But it broke the README "check it works" table on every first start, and the same thing would happen to any migration that adds a type while the app runs on that data source.
Evidence: first ST-003 smoke run (`categories`: 100 % failed requests); `docker compose logs api` → `System.InvalidCastException` in Npgsql `AdoSerializerHelpers`.
Fix: `SqlMigrator` reloads the data source's types (`NpgsqlDataSource.ReloadTypesAsync`) after applying at least one migration.
Regression test: `backend/tests/ItsNearby.IntegrationTests/MigrationTests.cs::Types_created_by_migrations_are_readable_through_the_same_data_source` (fails before the fix with the same exception). Stack level: `infra/scripts/local-stack-smoke.sh` checks `/v1/categories?lang=en|kn` and `/v1/localities` return 200 from the API process that just migrated (fails before the fix with 500).
Verification: pending tester.

### BUG-001: Kannada pages declare `<html lang="en">`
Severity: S3        Status: FIXED        Story: ST-004
IDs violated: 02 §11 accessibility (WCAG 2.1 AA 3.1.1 "Language of page"), D013 bilingual
Client / version: web, main @ 081f074
Role / language / location: guest / kn / any
Steps to reproduce:
  1. Open `/kn`.
  2. Inspect the `<html>` element.
Expected: `lang="kn"` on Kannada pages, so screen readers use Kannada pronunciation and browsers offer the right fonts and translation.
Actual: `lang="en"` on every page. The single root layout hard-codes it.
Evidence: `web/src/app/layout.tsx` rendered `<html lang="en">` for all routes.
Fix: the customer routes get their own root layout, `app/[locale]/layout.tsx`, with `lang={locale}`. Provider and admin move to the `(console)` route group with their own root layout. URLs are unchanged.
Regression test: `web/src/app/[locale]/layout.test.tsx::sets the page language to the route locale`, `web/e2e/home.spec.ts::Kannada home declares lang=kn`.
Verification: pending tester.

### BUG-021: A draft's creator is offered no "Price still correct" and no stock save
Severity: S3        Status: VERIFIED → CLOSED 2026-12-27 (branch st-053-slice-e2)        Story: ST-053 (slice e1)
IDs violated: ST-060 S-13 and S-14 as built: `OfferAccess.cs:67` lets a draft creator confirm on an unmanaged business
Client / version: web on main a03ae976 (read in the code; to be shown by a failing test first)
Role / language / location: provider (DRAFT_CREATOR of an unverified business), en
Steps to reproduce:
  1. As a draft creator, open a branch's catalog with an offer whose price is AGING.
Expected: "Price still correct" and the stock save are offered (API-50.6 accepts them).
Actual (from the code): `cardActionsOf` (`catalog-access.ts:90`) offers them only on a verified, managed business.
Fix: `catalogRightsOf` gains `canWrite` (managed, or a draft's creator), which the confirms and the stock save
  read; the draft creator's banner says its offers stay drafts. Regression tests: the three named in the table,
  which failed before the fix (with it taken out, 11 of the catalog's 148 tests fail).
Verification:

### BUG-020: A branch manager or catalog editor reads "Only the business owner can publish"
Severity: S3        Status: VERIFIED → CLOSED 2026-12-27 (branch st-053-slice-e2)        Story: ST-053 (slice e1)
IDs violated: ST-060 S-2 (only a draft's creator can't publish; `PublishChecks.cs:40`)
Client / version: web on main a03ae976 (read in the code; to be shown by a failing test first)
Role / language / location: provider (BRANCH_MANAGER or CATALOG_EDITOR of a verified, managed business), en
Steps to reproduce:
  1. As a catalog editor, open a branch's catalog with a draft and open "More for {title}".
Expected: "Publish" (the API publishes it).
Actual (from the code): `catalog-access.ts:41` sets `canPublish` for OWNER only, so the row says only the owner can
  publish, which is untrue and keeps the draft off the site until an owner acts.
Fix: `canPublish` is every catalog role but a draft's creator; the draft creator reads "Drafts can be published
  once your business's ownership is verified". Regression tests: the two named in the table, which failed before
  the fix.
