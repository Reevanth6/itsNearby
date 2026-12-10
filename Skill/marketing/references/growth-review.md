# Growth review

How to answer "which features would attract and keep users?" from the product itself. The result is a short, ranked list of growth suggestions, each tied to a step in the funnel. A suggestion is a raw idea: the business analyst validates it, and the owner decides.

## Contents

1. [Walk the product](#1-walk-the-product)
2. [Map the funnel](#2-map-the-funnel)
3. [Lever list](#3-lever-list)
4. [What a suggestion must show](#4-what-a-suggestion-must-show)
5. [Format, and handing over to discovery](#5-format-and-handing-over-to-discovery)
6. [What not to suggest](#6-what-not-to-suggest)

## 1. Walk the product

Go through the product as five people, from the requirement journeys (`ReqSec/01 §14`, with their exception tables), the screens in `ReqSec/02`, and what is released (`README.md §11`):

1. A customer who scanned a QR code at a shop, or opened a shared link: on the web, not signed in.
2. A customer who arrived from a search engine on a neighbourhood × category page.
3. A customer who opens the app for the first time with an urgent need, in Kannada.
4. A shop owner whose listing was seeded, claiming it during a visit.
5. A tradesperson who works from home, creating a listing alone on a low-end Android phone.

At each step, note: what they see first; what they must do; what could stop them (a permission, a sign-in, an empty result, English-only text, a wait for verification); what would bring them back; what would make them tell someone.

If a local stack is already running, look at the real screens. Don't start one for this. A difference between a requirement and what is built is the tester's to hear about, not a growth suggestion.

## 2. Map the funnel

Use the funnel table in the strategy toolkit (section 8). For each stage: is its event built? Where is the largest drop, and why? Before launch there are no numbers, so rank the drops by reasoning and say that it is reasoning. After launch, use the counts.

The step most likely to lose people is the one where the product asks for something before it has given something: a location permission, a phone number, documents for verification. Look hardest there.

## 3. Lever list

For each lever, search the requirement set and both backlogs to learn whether it exists, is planned (story and release) or is absent. Absent or weak levers become suggestions. For a planned lever, marketing may argue its timing ("the launch plan needs this before its release, because…"); moving anything between releases stays the owner's decision (ADR-01).

**Reach**

- Pages a search engine can index, titled in the words people search, with structured data.
- A share action on shop and offer pages, with a preview that looks right in WhatsApp and shows nothing private.
- A QR code and a printable counter kit for each shop, from the provider's own screens.
- Links that survive: a redirect the owner controls; campaign parameters kept from landing to sign-in; the install source.
- A hand-over from web to app that doesn't nag: the web page does the job, and the app is offered after it has.
- "Is this your business? Claim it" on unclaimed listings.
- A way for a provider to invite another provider.
- A link or mark providers can put on their own WhatsApp profile, bills or visiting cards.

**Activation**

- Time to the first useful result: no wall before search, a location chosen quickly, examples of what to search in both languages.
- Dead ends that recover: an empty result offers the nearest alternatives, a wider radius, and "tell us what you were looking for", which feeds the demand loop.
- The sign-in sheet at Call: why it is asked, what happens to the number (only what the Privacy Notice promises), and the action completed afterwards.
- Provider onboarding: the steps and minutes to a verified listing with five priced offers; templates; what can be done while verification is pending; a waiting time that is stated and kept.

**Return**

- Saved shops, recent searches, alerts, seasonal shortcuts.
- For providers: the count of views and contact clicks; the searches nobody answered in their area and category; one-tap confirmation; reminders.

**Referral**

- A share prompt at a moment of success (after a contact click, after saving a shop), never on entry.
- A review prompt that doesn't assume a purchase: a contact click is not a call or a sale.
- "New in your area" as something people forward.

**Trust**

- Plain pages on how listings work and how results are ordered; the date beside every price; a visible way to report wrong information; what "verified" means, one tap away.

**Supply quality**

- The share of offers with fresh prices and stock, per cell; photos; hours. A cell's liquidity as a number the admin can see.

**Measurement**

- An event for each funnel stage, built and tested; the source of a visit kept through sign-in; counts per placement code; weekly cohorts. All aggregate, within the analytics privacy rules (`ReqSec/01 §11.2`, `ReqSec/02 §3`).

**Levers that need no code**

- Home shortcuts by season; synonyms and aliases for the words that pieces use; the zero-result report as a recruiting list. These are requests to the product owner or an admin.

## 4. What a suggestion must show

- The person and the funnel stage it helps, the problem in a sentence, and the smallest version that would test it.
- The effect expected, as a direction and a rough size, with its basis: a finding, a comparable product's published result with its source, or reasoning labelled as reasoning.
- That it is new: what was searched (`ReqSec/`, `Docs/delivery/backlog.md`, `Docs/delivery/future-backlog.md`, `Docs/discovery/ideas.md`) and the nearest existing item.
- The invariant check (`README.md §3`): none, or the tension named.
- How it will be known to have worked: the event or count.
- Which move in the plan depends on it, if any.

Rank by effect on the funnel's worst step, then by how little it needs. Leave scoring (RICE) to the business analyst.

## 5. Format, and handing over to discovery

In the strategy's "Product suggestions" section:

```
### <short name>
Helps: <customer | provider>, at <funnel stage>   Depends on it: <CMP-nnn, a move in the plan, or "nothing">
Problem: <one or two sentences>
Suggestion: <the smallest version, in two to four sentences; no design>
Why it should work: <finding ID, a sourced comparison, or "reasoning: …">
Already there: <nearest requirement or story and its status, or "nothing found; searched …">
Invariants: none | tension with D0xx because …
Measure: <event or count>
Status: SUGGESTED | RAISED as IDEA-nnn | DROPPED: <reason>
```

When the owner names suggestions to take forward:

1. Find the idea register the way the researcher skill does: in the worktree on branch `discovery/pipeline` if `git worktree list` shows one, otherwise in this checkout.
2. Search it once more for the same capability. If it is there, add the point to that idea's evidence and stop.
3. Take the next free `IDEA-nnn`. Add a row to the register and a card in the researcher's idea format: `Status: NEW`, `Raised: <date> by marketing`, the existing tags, and an `Evidence:` line with finding IDs or "none: marketing reasoning; question for research: …". Problem and idea come from the suggestion.
4. Keep budgets, campaign results and partners out of the card.
5. At most three cards per session. Set each suggestion's status to `RAISED as IDEA-nnn`.

## 6. What not to suggest

Each of these breaks an invariant, a law or the position. If the evidence for one is strong, report it to the owner as an invariant challenge; don't dress it as a feature.

- Paid or boosted position, paid badges, "featured" places among organic results (D010). The reserved sponsored slot is an owner decision behind a flag, not a growth lever.
- Selling leads, or passing customers' numbers to providers (D022, ENG-04).
- Coupons, cashback or rewards for customers (D040, D001).
- Booking, payment, delivery or chat (D001).
- A sign-in wall before searching or viewing (UX-INV-05).
- Reading the contact list, background location, or pushes triggered by location (D029).
- False urgency or scarcity, pre-ticked consent, repeated prompts, dialogs that are hard to refuse (dark patterns).
- Paid, rewarded or filtered reviews, or asking only happy users for one (`ReqSec/01 §7`).
- Posting or messaging on a user's behalf.
- Profiling or targeting children (LEG-02).
