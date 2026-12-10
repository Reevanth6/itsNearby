# Strategy toolkit

How to think through the go-to-market for itsNearby, in the order a strategist works. Each section says what to decide and how. Read it whole for a strategy; read one section when a campaign or a question touches only that step. Rule numbers refer to "Rules that hold for the whole task" in `SKILL.md`.

## Contents

1. [The choices a strategy makes](#1-the-choices-a-strategy-makes)
2. [Situation](#2-situation)
3. [Market size, from the ground up](#3-market-size-from-the-ground-up)
4. [Segments and jobs](#4-segments-and-jobs)
5. [The first cells](#5-the-first-cells)
6. [Positioning](#6-positioning)
7. [The two-sided cold start](#7-the-two-sided-cold-start)
8. [Funnel and unit economics](#8-funnel-and-unit-economics)
9. [Growth loops](#9-growth-loops)
10. [Choosing channels](#10-choosing-channels)
11. [Phases and budget](#11-phases-and-budget)
12. [Experiments](#12-experiments)
13. [Keeping people](#13-keeping-people)
14. [Brand](#14-brand)
15. [Risks](#15-risks)
16. [The strategy document](#16-the-strategy-document)

## 1. The choices a strategy makes

A strategy is a set of choices that fit together, not a list of activities. Write these five down first; everything else follows from them.

1. **What winning means** in twelve months, in one measurable sentence. For example: in each launch cell, most searches for its common needs end in a contact click.
2. **Where to play**: which neighbourhoods, categories and kinds of customer and provider, and which are deliberately left for later.
3. **How to win there**: the reason a person in that cell picks itsNearby over what they do today.
4. **What must be true** for that to work: product capabilities, supply quality, the owner's time. Each is an assumption to test.
5. **What is measured**, and which result would change the plan.

A plan that tries to reach all of Bengaluru at once has made no choice. Say what is left out, and why.

## 2. Situation

Cover five things, briefly, with sources:

- **Customers**: who looks for local products and services, how they do it today (asking neighbours, apartment and family groups, the shop they know, a maps app, a directory, a tradesperson's number saved years ago), and where that fails. Use the research log first.
- **Company**: what the released product does well (rule 1), what it lacks, the money and hours available.
- **Competitors and substitutes**: for each, what it is good at, what it charges providers, what annoys its users. The strongest substitute is usually habit and word of mouth, not an app.
- **Collaborators**: who already has the trust or the footfall. Traders' and market associations, apartment associations and the apps they use, wholesalers and distributors whose staff visit shops, institutes that train tradespeople, local press.
- **Context**: seasons and festivals, language, phones and data cost, regulation, changes in the city.

Where the research log is thin, the cheapest evidence is ten conversations in the first cell: five shop owners, five residents. Write the questions for the owner to ask (what they did the last time they needed this, what went wrong, what they pay to be listed elsewhere), and record the answers without names.

End with strengths, weaknesses, opportunities and threats only as a summary of the above, and only the items that change a choice.

## 3. Market size, from the ground up

Size the market per cell, because the plan is per cell: households in the neighbourhood × the share with the need in a month, and the providers of that category in that neighbourhood. Sources: census and ward figures, the locality gazetteer in the product, a count from walking the main streets, the seeded listings, a competitor's listing count for the area. Label each figure "estimate", with its arithmetic and the source's date.

Give three levels: the city (the horizon), the launch cells (the plan), and what the owner's hours and money can reach in 90 days (the target). A top-down figure ("x % of a ₹y crore market") plans nothing.

## 4. Segments and jobs

Segment by the job and the moment, not by age or income.

Customers, by moment of need:

- **Urgent fix**: a tap, a fuse, a fridge. Wants someone nearby who answers now. Rare for any one household, so the product must be found or remembered at that moment.
- **Planned purchase**: a fan, a saree, a class. Compares price and availability before going out. Values confirmed prices and stock.
- **New to the area**: just moved, knows nobody, needs everything within weeks. The highest need for local discovery, and reachable through movers, brokers, apartment handovers and PG owners.
- **Kannada-first**: more at ease searching and reading in Kannada, and poorly served by English-first products.
- **The asker**: the person others turn to ("do you know a good electrician?"). Few, and worth more than any advertisement.

Providers, by how they work today:

- **Counter shop with no online presence**, or only a WhatsApp number.
- **Shop already listed elsewhere**, tired of paying for leads or position.
- **Tradesperson working from home**: lives by word of mouth, cares about privacy and about calls that are real.
- **Classes and tutors**: already advertise with pamphlets, and want parents nearby.
- **Retailer with several branches**: wants the catalog import and analytics that come in later releases.

For each segment chosen, write the job in their words, what they do today, what would make them switch, and what would stop them.

## 5. The first cells

A **cell** is one neighbourhood × one category cluster. The network becomes useful cell by cell: a search is local and specific, so ten providers in one cell are worth more than a hundred spread over the city.

Score candidate cells, starting from the owner's named neighbourhoods and the clusters to recruit first (OD-02, 08 §5 Q15):

| Factor | Ask |
|---|---|
| Need | How often does a household here need this, and how urgent is it? |
| Supply | How many providers are there, how concentrated (one market street beats scattered homes), and can the owner reach them in person? |
| Freshness burden | How often do price and stock change? A category whose data goes stale in days needs providers who update daily |
| Gap | How badly do today's alternatives serve this need here? |
| Spread | Do people here talk to each other (apartment groups, a market association), so that one user brings the next? |
| Access | Does the owner know anyone, live nearby, or speak the language of the street? |

Pick two or three cells, sharing a hub where possible. A hub to look for and test: the hardware and electrical shop, where the area's plumbers and electricians buy materials and where customers ask for a tradesperson. One relationship there can open two clusters. Treat such a pattern as a hypothesis until a week of visits confirms it.

Define **liquid** for a cell before starting, as numbers the owner agrees. For example: its twenty most common searches each return at least three exact offers confirmed within their freshness window. Coverage and freshness thresholds for launch are an open owner decision (see the coverage row in `Docs/launch-readiness.md`), so propose them; don't assume them. The zero-result report in the admin console shows where a cell is still dry.

## 6. Positioning

Write one statement per side, and test every piece against it:

> For <segment> who <job, at the moment of need>, itsNearby is the <frame of reference> that <the one benefit>, unlike <what they use today>, because <proof from the product, with IDs>.

- **Frame of reference**: what people will compare it with. "A local search app" invites comparison with the largest maps app on coverage, which a new product loses. Frames that fit what this product is best at: confirmed prices and stock nearby; the neighbourhood's shops and tradespeople, in Kannada; a directory where nobody pays for position.
- **Points of parity**, which must be good enough: it finds the place, shows hours, lets me call. **Points of difference**, the reason to switch: the provider confirmed this price and stock on this date; I can search the way I speak; the order isn't for sale. On the provider's side: free, fair, private.
- Don't fight on a competitor's strength. The strongest difference is one a competitor can't copy without hurting its own income: a directory that earns from selling position and leads can't promise that position isn't for sale.
- Name competitors inside the strategy document, with findings; never in a public piece (see the claims list).
- A position is a sacrifice. If it says four things, pick the one the chosen segment cares about most and let the rest be proof.

## 7. The two-sided cold start

- **Providers first**, and specifically providers with offers that carry prices. An empty result loses a customer for good, while a provider will wait some weeks for customers if listing cost little effort.
- **Give the provider a reason that doesn't depend on customers arriving.** A free page with hours, a price list and a link to send on WhatsApp or print as a QR code is useful on day one. Check which of these the released product gives; what is missing is a growth suggestion.
- **Seeded listings open the door; they are not supply.** An unclaimed listing with no confirmed offers gives the customer little. The pitch it enables: "your shop is already listed; claim it and put your prices on it".
- **Light demand only in liquid cells**, with placements inside the cell (the shop counter, the apartment notice board, the street), so that the people reached are the people the supply can serve.
- **Let each side pull the other**: show providers the searches that found nothing in their category and area; give them the count of people who viewed their page and tapped Call when that is released; put customers' saved shops and reviews to work.
- **Watch the ratio, not the totals.** A thousand providers and no searches, or a thousand searches into empty cells, are both failures that look like growth.

## 8. Funnel and unit economics

Map every plan onto the funnel, with the product's own events (`ReqSec/02 §3`) and platform measures (`ReqSec/01 §11.2`: search success, search-to-contact, verified coverage, catalog freshness, activation, retention). Check that an event is built before relying on it.

| Stage | Customer | Provider |
|---|---|---|
| Reach | Saw a piece, a page in a search engine, a shared link | Was visited; heard from a peer or an association |
| Acquire | Opened the site or the app (`screen_viewed`), then `location_set` | `claim_started` or `business_draft_created` |
| Activate | A search that showed an exact offer (`search_results_shown` with exact results), then `result_opened` | `claim_submitted`, verified, first `offer_published` |
| Contact (the value moment) | `otp_verified`, then `call_clicked` or `directions_clicked` | The first week with page views and contact clicks |
| Return | A second need searched within 30 days; `business_saved` | `price_reconfirmed` or `stock_reconfirmed` in the week; `live_status_set` |
| Refer | Shared a listing; told a neighbour | Displays the QR code, shares the page, brings the next shop |

- **North-star measure**, to propose to the owner: contact clicks on fresh, provider-confirmed listings per week, per cell. It moves only when both sides work.
- **Cost per activated user, by channel**: all money, plus a value for the hours spent, divided by the users from that channel who reached "Activate". Cost per install or per sign-up flatters bad channels.
- **A customer costs money twice**: the placement, and the OTP message at sign-in (ADR-07). A channel that brings people who sign in once and never return is the most expensive kind.
- **Lifetime value is unknown before V2.** Until providers can pay (R4), judge spending against the owner's cash and the cost per activated user, not against a payback model. When modelling V2, state every assumption (the share of providers who pay, the plan price in `ReqSec/04 §18`, months retained), mark the plan price provisional, and show the result at half and at double each assumption.
- **Marginal, not average.** The next thousand rupees in a channel buy less than the first. Decide on the latest results.

## 9. Growth loops

A loop is a cycle whose output feeds its next turn, so effort compounds. Prefer completing one loop to adding a channel. Candidates for this product; for each, find which links the released product has and which are missing:

1. **Counter loop**: a provider lists, displays a QR code at the counter, walk-in customers scan and save the shop, the provider sees views and contact clicks, and so keeps prices fresh and the code on display.
2. **Page loop**: a provider publishes offers, the site gains indexable profile, offer and neighbourhood × category pages, people arrive from search engines, contact clicks follow, and the provider adds more offers. A neighbourhood × category page is indexable only above a minimum number of first-party listings (`ReqSec/02 §4.2`), so density drives this loop too.
3. **Share loop**: a provider sends their own page to customers and groups; a customer shares a listing with family. Each share is an introduction from someone known.
4. **Review loop**: a contact, a review, a richer page, more contacts. Never reward or filter reviews.
5. **Demand loop**: searches that found nothing become the recruiting list for that cell; new providers mean fewer dead ends.

For each loop in the plan, name the trigger (why act now), the reward (what they get at once) and the friction (steps and seconds). A loop with a missing link is a growth suggestion with a clear case.

## 10. Choosing channels

1. List every channel that could reach the chosen segment in the chosen cell (the channel playbook has them).
2. Score each on: reach inside the cell; expected cost per activated user, sourced or estimated; days to a readable result; whether each placement can be tracked; whether it compounds; legal and brand risk; the owner's hours.
3. Pick three to five for small tests, each with a similar modest budget and its own tracked link.
4. After the tests, put most effort into the one or two that worked and keep one experiment running. A common later split is about 70 % on what is proven, 20 % on what is promising and 10 % on new tests.

A channel is not "social media". It is a specific placement that reaches a specific person at a specific moment with one message.

## 11. Phases and budget

Tie phases to the launch gate and the release plan (`README.md §4`), not to calendar months.

| Phase | When | What marketing does |
|---|---|---|
| **Prepare** | Before the launch gate reads READY | Choices and positioning; pieces drafted and checked; target streets and associations chosen (no personal data in the repository); the owner's first conversations with providers in the clusters to recruit first (08 §5 Q15); store listing and page titles drafted; tracking planned. Whether any provider lists before the gate opens is the owner's decision, and collecting anyone's details goes through security-privacy first |
| **Seed supply** | From launch | Field work in the first cells: claims, verification, first offers with prices, the counter kit. No spending on customers |
| **Light demand** | When a cell is liquid | Placements inside the cell, pages indexed, shares. Measure contact clicks per cell |
| **Expand** | When a cell holds its numbers for a month without a push | The next cells, with the playbook and the costs learned. Citywide media only when many adjoining cells are liquid |
| **Monetise** | V2 (R4), after the legal sign-off the requirements demand | Plan and coupon campaigns for providers, never touching the free listing or ranking |

Budget from the bottom: cells × (field hours + printed kit + placements), plus a test reserve, plus a reprint reserve while the brand is open. Show the plan at the owner's stated budget and at half of it, and say what is cut first.

## 12. Experiments

- One change at a time, written down before it runs: the hypothesis, the measure, the floor below which it stops, the date it is read.
- Offline tests are small. Use counts and cost per result; don't compare percentages built on a handful of scans.
- Run variants one after another or in similar streets, and say that the comparison is rough.
- Record every test in `Docs/marketing/campaigns.md`, including the failures. A failed test that isn't written down gets paid for twice.

## 13. Keeping people

Acquisition without return is a leak.

- **Customers** need any one category rarely; the habit comes from the range of needs, so the second search, in a different category, matters most. Levers: saved shops, recent searches, alerts when their release is out, seasonal home shortcuts (an admin setting, no code).
- **Providers** keep the product alive by confirming prices and stock. What keeps them is proof of being seen: the count of views and contact clicks, and the reminders the product sends. Plan a provider's first two weeks as carefully as the pitch: verified, hours set, five offers with prices, QR code on the counter, first confirmation.

## 14. Brand

The name and domain are open (OD-01), so the brand rests on the promise and the behaviour: honest labels, Kannada treated as a first language, the same words in every piece as in the app. Until the owner closes the name: keep one colour, one mark and one line of Kannada the same across pieces; print small runs; don't pay for brand-awareness media. Recommend a name check (trademark search, domain, how the name sounds and reads in Kannada) as a decision for the owner.

## 15. Risks

Before finishing, write the pre-mortem: "it is six months after launch and this plan failed; what happened?" The usual answers for a two-sided local product: demand was lit before supply was fresh; effort was spread over too many cells; providers listed once and never confirmed a price again; the sign-in before Call lost first-time users; a claim in a piece turned out untrue; the owner's hours ran out. For each risk that is real here, name the early sign and the response.

## 16. The strategy document

`Docs/marketing/strategy.md` keeps these headings, in this order. Rewrite sections in place as things are learned; the change log says what changed and why.

1. Summary (three minutes: the choices, the moves for the next 30 days, the decisions needed)
2. Inputs and assumptions (confirmed by the owner, or `ASSUMED`)
3. Situation
4. Segments and first cells (with the numbers that define "liquid")
5. Positioning and messages
6. Plan by phase (30, 60 and 90 days inside the present phase)
7. Channels and budget
8. Measures and targets
9. Risks
10. Product suggestions
11. Facts and sources (fact, value, source, date)
12. Decisions for the owner (numbered; decided ones keep their answer and date)
13. Change log
