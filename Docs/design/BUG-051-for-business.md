# BUG-051 The "For businesses" page: design

Status: approved by the owner with its words, 2026-12-29 (DEC-106). The UX and copy review of the same day then changed seven of
its sentences, two of which weren't true for everybody (§6); the owner sees them before the merge.
Requirements: 02 §4 (`/for-business`), SCR-WC-13 ("explains the free tier (ENT-01), states that paid plans never affect search
ranking (D010), and links to sign-in → onboarding"), PROV-01, UX-WEB-01 and -02. Decisions it follows: DEC-072 (5 branches),
DEC-094 (no page is stored, so it is drawn per request and not SSG as 02 §4 has it), DEC-103 (the name), ST-096 (English only
for now). Finding: UX-15 of `Docs/testing/workflows/ux-review.md`.

## 1. What is missing

A shop owner who presses "For businesses" sees one line, "Sign in to manage your business". Nothing says what a listing is, what
it costs or what is needed. `/en/for-business` answers "We can't find this page".

## 2. The page: `/{language}/for-business`

One page, top to bottom, on a phone and on a wide screen:

1. **What it is**, one sentence, and one button: "List your business". Under it, for who has done that: "Already run your listing
   here? Manage your business".
2. **Four cards**, each with one promise: free, direct, fair, private.
3. **How to start**, four steps, with the documents we take, so that nobody finds out after signing in that a paper is missing.
4. The same button once more, for who has read to the end.

Every sentence is true of what is built, by marketing's claims list (`Skill/marketing/references/creative-and-claims.md` §2):

| Sentence | True because |
|---|---|
| Free, and stays free; up to 5 branches | ENT-01, D023, DEC-072 |
| Products and services with prices, hours, open or busy now | ST-060, ST-053 |
| Customers call you; no commission, no orders or payments through us | D001, ADR-12 |
| The order of results can't be bought; payment never changes it | D010, INV-02 |
| When we add advertisements, each is marked "Ad" and shown apart from the normal results | DEC-114 items 1, 2 and 4. Nothing of it is built: it is the one sentence about what may come, and it took the place of "Nobody can pay to appear above you" on 2026-12-31 |
| Who goes to their customers: your address is never shown. If customers come to you, it is | D008, LOC-05: only `SERVICE_AREA_ONLY` hides it |
| For businesses in Bengaluru | 01 §4.4: only pincodes 560xxx and 562xxx are taken |
| Some kinds can't join yet | DEC-078 closes seventeen; the page names three of them |
| The code comes by WhatsApp | DEC-061 |
| Results are ordered mainly by match, nearness and how recently the shop confirmed | 01 §3.6 (0.40, 0.20, 0.15 of the score) |
| One document and one photo of the shop front; the five documents | API-40.20, PROV-02.2 |
| We usually check within 3 working days | the words of the claim page (`wp.claim.reviewTime`) |

Not said, as it isn't built or isn't sure: reviews, visitor numbers, the Android app, the QR standee (switched on per site),
"more customers", and any date.

## 3. Where the ways in lead

| Pressed | Guest | Signed in |
|---|---|---|
| "For businesses" in the header; "Is this your business? Claim it" on a shop's page | this page | `/provider`, as today |
| "List your business" | sign-in (the sheet), then `/provider/onboarding` | `/provider/onboarding` |
| "Already run your listing here? Manage your business" | `/provider`, which asks to sign in | `/provider` |

- An owner opens the dashboard from the header every day, so for them it stays one press.
- A signed-in person with no business comes to "You don't run a business on PeekNear yet": it gets a link to this page.
- Until the session is known the links are a guest's, as the server draws them. Without scripts they work as they are. So for a
  signed-in person the address of "For businesses" changes once, a moment after the page opens: that is meant, and pressed before
  it changes, it opens this page.

## 4. What else changes with it

- While English stands in for Kannada, the page's words are marked as English on `/kn` as well (WCAG 3.1.2). It isn't on the list
  of English-only pages (`isEnglishOnlyPath`), as those move for good and this one gets its Kannada with ST-106.
- Search engines may list the page: its own title and description, canonical and language links, and a line in the sitemap.
- `/for-business` without a language leads to it (the middleware's list).
- The page joins the list of pages that a fault can name, on the web and in the API (`ClientErrorRules.Pages`).
- The workflow pages: W-01 shows the page; W-02 begins on it and signs in from it.

## 5. Decided on the way

- **A tradesperson who works from home has no shop front to photograph**, though every claim needs that photo (API-40.20). They
  may send a photo of their tools or of them at work instead (owner, 2026-12-29, DEC-106). ST-120 built it, and changed step 3 of
  the page with it.

## 6. What the review changed

| Where | Approved | Now, and why |
|---|---|---|
| Intro | People nearby search PeekNear for what you sell or do. … | "PeekNear is for businesses in Bengaluru. When people nearby search …": nobody else can publish, and they would find out after sending their papers |
| Private | Work from home? Your address stays private | "Work from home and visit customers? …", and "If they come to you instead, your address is shown": a shop or home that customers visit shows its address |
| Fair | ordered by how well they match, how near they are and how recently they were confirmed | "mainly by …, and how recently the shop confirmed its details": two smaller things count too |
| Step 1 | We send you a code | "a 6-digit code to your WhatsApp": there is no SMS |
| Step 2 | Its name, and what you sell or do | "If it is already on PeekNear, claim it …", for who pressed "Claim it"; and three examples of the kinds that can't join yet |
| Under the button | Already listed? | "Already run your listing here?": who comes to claim a listed business isn't sent to an empty dashboard |

Left as it was, for later: the link that a signed-in person has the focus on is drawn anew when the session becomes known (as every
`SignInLink`).

## 7. Who can join (BUG-081, 2026-12-30, DEC-111)

Under the steps, a section "Who can join": most kinds; "Who can't join yet, and why", folded, as it is long and about few people; and what is
never allowed. The words of each closed kind are `copy-closed-kinds.ts`, which the form's category search uses too. It reads without
scripts, as the fold is the browser's own.
