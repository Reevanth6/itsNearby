# PeekNear go-to-market strategy

The living marketing plan, written by the [marketing](../../Skill/marketing/SKILL.md) skill and decided by the owner. Sections are rewritten in place as things are learned; the change log says what changed and why. Keep the headings and their order.

Last updated: 2026-12-11 (first strategy; the decisions in §12 await the owner)

## 1. Summary

**Where things stand.** PeekNear isn't released. The launch gate reads NOT READY (0 of 23 rows) and 12 of the 53 R0 stories are done. Profiles, Call, provider listing and prices with their dates are still to be built, so nothing can be claimed in public today. Each phase below starts when the gate allows it, not on 2027-01-01.

**The choice.** Win one neighbourhood before touching a second: **Jayanagar, for repairs**. That means plumbers, electricians and appliance repair, with the electrical and hardware shops as the way in. Providers come first. Customers are invited only when the common repair searches in Jayanagar each return three confirmed providers.

Why:

- **Your hours are the limit, not your money.** At about 10 hours a week you can bring in roughly 25 to 50 providers in two months (estimate, §8). That fills one neighbourhood, not five.
- **Jayanagar is dense and settled.** Its four wards held about 31,000 households in 6 km² at the 2011 census: as dense as Indiranagar, and more than twice as dense as Koramangala or HSR Layout. Kannada should matter most there, on both sides of the counter, and Kannada search is the part of the product that is hardest to copy. That second point is a reading, and move 1 tests it.
- **Repair listings stay fresh with the least work.** A repair price stays fresh for 60 days. A hardware shop's stock stays fresh for 7 days and a grocery's for 2 (`ReqSec/01 §5.4`, provisional).
- **The seeded map data won't supply them.** Within 1.5 km of Jayanagar's centre, OpenStreetMap holds 2 tradespeople and 5 hardware, electrical or building-supply shops, and only 20 of the 274 shops and workshops mapped there carry a phone number. The seed (ST-083) won't fill this cell. Visits will.

Left for later, on purpose: the other four priority areas; groceries and clothing; paid ads, hoardings, pamphlets and creators. The Android app is not the way in: every code and link opens a web page.

**Five moves for the next 30 days.** All are preparation. Nothing goes public.

| # | Move | Cost | Your hours | Result expected |
|---|---|---|---|---|
| 1 | Walk Jayanagar on two mornings and HSR Layout on one, as the contrast. Count the shops and hold ten conversations (§6) | About ₹600 travel (estimate) | 10 | The first cell confirmed or switched, against a floor set in advance |
| 2 | Take the decisions in §12 | ₹0 | 2 | Field work is unblocked: the launch thresholds have numbers, and you know what a tradesperson working from home must show |
| 3 | Line up 25 providers in person: the hub shops and the tradespeople they introduce. No listing yet | About ₹1,200 travel (estimate) | 16 | 25 providers (range 15 to 30) who agreed to a visit on the day listing opens |
| 4 | Get the provider kit drafted and checked, unprinted: pitch, leave-behind card, counter card and shop poster, in Kannada and English | ₹0 to ₹2,000 (a Kannada proofread and proofs; quotes needed) | 5 | Pieces that pass the claims check and wait only for the released screens |
| 5 | Make the launch countable and installable: a tracked link per placement on your domain, the funnel's events agreed, and the Play closed test started if your account needs one | $25 once for the Play account, if not yet paid (ADR-10) | 5 | Every placement can be counted, and the Android app doesn't decide the launch day |

That is about 38 hours and under ₹4,000. The rest of the budget waits for print and placements after the gate opens.

**Decisions needed from you.** All eight are in §12. Four block field work:

1. The first cell: Jayanagar for repairs, unless move 1 says otherwise.
2. The launch thresholds (launch tracker row A8): count the first cell only.
3. Whether invited providers may list before the gate reads READY. Without that, A8 can't be met.
4. What a tradesperson who works from home shows for verification (OD-09).

## 2. Inputs and assumptions

| Input | Value | Confirmed by the owner, or `ASSUMED` |
|---|---|---|
| Money per month, and for how long | ₹10,000 to ₹30,000 a month for the first three months, for print, travel and small tests. Hosting and sign-in messages are outside it | Confirmed 2026-12-11. The plan is drawn at ₹20,000 a month and at ₹10,000: the ₹20,000 figure is `ASSUMED` |
| Who does field work, and hours per week | The owner alone, 6 to 15 hours a week | Confirmed 2026-12-11. The plan is drawn at 10 hours: `ASSUMED` |
| First neighbourhoods and categories | No preference. Marketing recommends Jayanagar for repairs (§4) | "No preference" confirmed 2026-12-11. The choice is decision 1 |
| Brand and domain final? | No. The name people see is "PeekNear" for now (DEC-103, 2026-12-28), after StepNear (DEC-081); it is not confirmed, trademarks are unchecked and there is no domain yet | On 2026-12-11 the owner called "itsNearby" and its domain final; DEC-081 and DEC-103 replaced that. itsNearby stays the name of the repo, the code and the database |
| What has been tried | Nothing: no provider or customer has been approached | `ASSUMED` |
| Field language | The owner can pitch in Kannada | `ASSUMED` |
| Unspent money carries into the next month | Yes | `ASSUMED` |
| Play developer account | Not known: personal or organisation, and when it was created | Open (decision 6) |

## 3. Situation

### Customers

There is no first-hand evidence yet on how Jayanagar households find a plumber, an electrician or a repair shop. The research log has scanned two of its nine themes; provider pain points and Bengaluru context have never been scanned. What it does hold:

- People report calls and messages from unknown vendors after using Justdial (FND-003, medium confidence). A customer who has been through that will expect the same when PeekNear asks for a phone number before Call (ADR-12).
- Wrong phone numbers found through search cost Bengaluru residents money in 2026 (FND-004, medium). The number beside Call is what a customer most needs to trust.
- Most Indian platforms still use dark patterns (FND-005, medium). A product without them is rare.

The ten conversations in move 1 are the cheapest way to fill the gap (§6).

### The product

- **Built and waiting for the tester:** search in English, Kannada and Kannada typed in Latin letters, with suggestions and "Did you mean" (ST-031 to ST-033); sign-in on the web and Android (ST-013, ST-014); categories and locations (ST-020 to ST-024). The web results page is in progress (ST-035).
- **Not built:** profiles and Call (ST-040, ST-041), the pages a search engine can index (ST-042), sharing (ST-043), provider listing and verification (ST-050 to ST-054), offers with prices and confirmations (ST-060, ST-062), the provider's impact card (ST-063), reviews, reports, legal pages (ST-080), seeded listings (ST-083), staging (ST-084) and the store release (ST-087).
- **Not specified anywhere:** a QR code for a shop, a tracked link or placement code, and a record of where a visit came from (§10). None of the analytics events in `ReqSec/02 §3` is in the code yet.
- **People:** one person does the field work. Launch row D5 (moderation and support staffed) hasn't started, so the same person is likely to decide verifications too.
- **Money:** ₹10,000 to ₹30,000 a month for marketing. Hosting (about ₹11,000 to ₹16,000 a month at launch, ADR-10) is outside it.

### Competitors and substitutes

Named here with their sources, never in a public piece.

| What people use today | Good at | What a provider pays | What goes wrong | Source |
|---|---|---|---|---|
| The saved number, a neighbour, the shop's recommendation | Trust and speed | Nothing | Fails for a newcomer, for an unusual need, and when the number doesn't answer | A reading: no evidence yet (move 1) |
| Google Maps and Business Profile | Coverage and reviews; a WhatsApp or text chat button on verified profiles | The profile is free | No dated price or stock for a small shop (a reading); phone numbers planted in photos | FND-002, FND-004 |
| Justdial | 57.4 million listings | It sells leads, visibility and "Trusted" and "Verified" badges; about 1.1 % of listings carry a paid campaign | Calls and messages from vendors after an enquiry | FND-001, FND-003 |
| Urban Company (home services) | Not researched | A commission on each job. In 2021 it cut its highest slab, for beauty services, from 30 % to 25 %. What plumbers and electricians pay today is not confirmed | Not researched | Company blog, 2021 (§11) |
| Delivery apps, for products | Not researched | Not researched | Not researched | — |
| Apartment apps with vendor lists | Not researched | Not researched | Not researched | — |

The strongest substitute is the first row: habit. It costs nothing and works most days.

### Who already has the trust

Each is a hypothesis. Nobody has been approached.

- **Electrical and hardware shops.** Tradespeople buy their materials there, and customers ask the shopkeeper for a plumber or an electrician. One relationship could open two clusters.
- **The market's traders' association and the blocks' residents' associations.**
- **Dealers' representatives** who visit these shops every week (pipes, paints, switches).
- **Institutes that train tradespeople.**

### Context: seasons and rules

| Fact | What it means for the plan |
|---|---|
| Sankranti falls on 14 to 15 January 2027, Ugadi on 7 April 2027 (one calendar says 8 April) | Shops are busiest just before a festival: no first visits in those days |
| Needs for fans, coolers, AC service and water purifiers rise from March (channel playbook §7: a pattern, not a sourced figure) | Appliance repair should be listed by the end of February, if the gate allows |
| Outdoor advertising in Bengaluru is licensed. The Greater Bengaluru Area (Advertisement) Rules, 2025 are reported as notified, with the five city corporations auctioning the rights. Putting up a notice in a public place without permission is an offence | No public walls, poles, trees or bus shelters. Only private premises, with the owner's consent kept in writing. Any outdoor piece needs a legal check first |
| In 2024 the city warned printers against printing flexes and banners without a permission letter | Use paper, card and acrylic, not flex. Expect the printer to ask what a piece is for |
| State law asks for 60 % Kannada on establishments' name boards (2024). Nothing found says whether it reaches a poster inside a shop | Lead with Kannada in any case |
| The E-Commerce (Amendment) Rules, 2026 start on 2027-01-01 and ask platforms to say how results are ranked (FND-006). Whether they cover PeekNear is open (IDEA-001) | "The order can't be bought" may become something every platform has to explain. PeekNear can explain it in one sentence |
| Google Play: a personal developer account created after 2023-11-13 must run a closed test with at least 12 testers for 14 days in a row before it can apply for production | If that is your account, the Android app can go public 14 days after its first test build at the earliest. Plan the launch on the web |

Sources and dates are in §11.

### What this adds up to

- **Build on:** search the way people speak, in Kannada; an order that money can't change (`README.md §3`, invariant 2); a home address that is never shown.
- **Plan around:** one person; a sign-in before Call; no way yet to count a placement.
- **Opening:** providers who pay elsewhere for leads, position or commission are offered a listing that is free and fair. Summer repairs start about ten weeks after the R0 target.
- **Threat:** habit, and a free Google profile.

## 4. Segments and first cells

### Segments chosen

| Segment | The job, in their words | Today | Would switch if | Would stop at |
|---|---|---|---|---|
| Customer with an **urgent fix** | "Something broke. I need someone nearby who answers, at a fair starting price" | The saved number, a neighbour, the hardware shop | The usual person doesn't answer, or there is no usual person | Giving a phone number before calling; an empty result |
| **Kannada-first** customer | "Let me type it the way I say it" | Asks someone | The search understands "nalli repair" and the page reads in Kannada | English-only pieces and pages |
| **Tradesperson working from home** | "I want calls from people nearby, and I keep what I earn" | Word of mouth; some pay a commission or buy leads | It is free, takes minutes, and nobody sees where they live | Papers they don't have; a form in English |
| **Counter shop** with no online presence, or only WhatsApp | "People should know I have it, and at what price" | The board outside; regulars | The listing is free and the order of results can't be bought; one tap keeps it right | Having to update stock every few days |

Left for later: customers planning a purchase (they need product catalogs with fresh stock, which cell B starts to give); people new to the area (few in Jayanagar; the main segment if HSR Layout is chosen); shops already listed elsewhere and tired of paying; classes; retailers with several branches (catalog import comes in R2).

### Where: the five priority areas compared

A **cell** is one neighbourhood × one category cluster. The five areas are the provisional priority neighbourhoods (OD-02).

| Area (2011 census wards) | People per km², 2011 | Growth 2001 to 2011 | Shops mapped within 1.5 km of the centre | Of those, hardware, electrical and building supplies | Tradespeople mapped | Mapped places with a phone number |
|---|---|---|---|---|---|---|
| Jayanagar (153, 168, 169, 170) | 21,721 | +3 % | 271 | 5 | 2 | 20 of 274 |
| Indiranagar (80, 88, 89) | 21,892 | +1 % | 925 | 34 | 7 | 59 of 949 |
| Koramangala (151) | 10,356 | +8 % | 416 | 2 | 3 | 34 of 423 |
| HSR Layout (174) | 8,878 | +155 % | not counted | not counted | not counted | not counted |
| Whitefield (84) | 4,012 | +95 % | 186 | 8 | 5 | 10 of 192 |

How to read it: the census figures are fifteen years old, and ward lines only roughly match the neighbourhoods. The map counts are what volunteers have added to OpenStreetMap, not what exists; they matter because the product's seeded listings come from the same data (ST-083). HSR Layout is "not counted" because the public query service failed for it on 2026-12-11.

| Area | Verdict | Why (the figures are above; the rest is a reading until move 1) |
|---|---|---|
| Jayanagar | **First** | Densest, with Indiranagar. One market core around the 4th Block. Settled households who arrange their own repairs. Kannada on both sides of the counter, where the product's search is hardest to copy. The gazetteer already has its blocks as separate localities, so a tradesperson could pick the blocks they serve once those blocks have mapped boundaries (launch row A7) |
| HSR Layout | Contrast walk in move 1; the likely second area | Fastest growing, so the most newcomers, who need local discovery most. Less dense, and the most used to apps |
| Indiranagar | Later | As dense, with the most mapped shops. More chains, and managers in place of owners at the counter, which slows a sit-down listing |
| Koramangala | Later | Half the density; much like HSR Layout without the growth |
| Whitefield | Later | Under a fifth of Jayanagar's density, long trips for you, and apartment complexes with their own vendor lists |

### What: the clusters compared

`ReqSec/08 §5` Q15 approves six clusters for recruiting first. This plan starts with three and says when the others follow.

| Cluster | Verdict | Why |
|---|---|---|
| Home services; appliance repair | **First (cell A)** | Every household needs them, rarely and urgently. The price stays fresh for 60 days and there is no stock to confirm. "Free, no commission, your address stays private" fits a tradesperson who lives by word of mouth |
| Electrical and hardware | **First, alongside (cell B)** | The owner is at the counter all day. It may be the hub for cell A. Stock stays fresh for only 7 days, so it needs the one-tap habit (ST-062) |
| Classes and learning | Next, for March to June | Fees stay fresh for 90 days (`08 §2`). Centres can list at R0; individual home tutors wait for R1 (`08 §5` Q6). Pieces speak to parents, never to children |
| Clothing and textiles | Later | Many one-off items make a heavy catalog. Jayanagar has plenty (77 mapped clothing, tailoring and jewellery shops), so it is a natural third wave |
| Groceries and daily needs | Later | Stock stays fresh for only 2 days, and buying is a daily habit with strong substitutes (a reading: not researched) |

### When a cell is "liquid"

Proposed numbers, for you to agree (decision 2). The same numbers are proposed as the threshold for launch row A8.

- **Cell A, Jayanagar × repairs:** for each of its 15 most common needs, a search from Jayanagar returns at least 3 verified providers who serve the area, each with a starting price confirmed inside its freshness window. The list of 15 is fixed after move 1, from `ReqSec/08 §3.1` and `§3.2`. A provider covers two or three needs, so this takes about 20 to 25 providers.
- **Cell B, Jayanagar × electrical and hardware:** at least 8 verified shops, each with at least 10 offers whose price is confirmed inside its window.
- **Holding:** the numbers are still true four weeks later without a visit from you.

The zero-result report (ST-033, built) shows where a cell is still dry.

### Market size

- **The city (the horizon):** about 21 lakh households and 84 lakh people in the 198 wards at the 2011 census. It is much larger now.
- **The launch cell:** about 31,000 households in Jayanagar's four wards (2011). How often a household needs a repair isn't in any source found; the conversations in move 1 ask it. How many tradespeople and shops there are is counted on the walk.
- **What 90 days can reach:** 25 to 50 activated providers (§8). No customer number is given, because nothing yet supports one.

## 5. Positioning and messages

**To customers.** For households in Jayanagar who need something repaired today, PeekNear is the neighbourhood's own list of tradespeople and repair shops, in Kannada and English, that shows who serves your street and the starting price they confirmed, unlike asking around or a directory that passes your enquiry on, because each price shows when its provider last confirmed it (D002, D017), "verified" means ownership was checked (D004), and the order of results takes no payment (D010).

**To providers.** For tradespeople and counter shops in Jayanagar who live by word of mouth, PeekNear is the free listing where people nearby find your prices and call you directly, unlike lead sellers and commission apps, because the listing is free and stays free (D023, ENT-01), the order of results can't be bought (D010, DEC-114), and a home address is never shown (D008, LOC-05).

- **Must simply work (parity):** it finds the provider, shows the hours, and lets the customer call. None of this is true of the cell until the cell is liquid.
- **The reason to switch (difference):** for customers, a confirmed starting price from someone who serves their street, searched in their own words. For providers: free, fair, private.
- **Not the fight to pick:** how many listings there are. A new product loses that comparison.

### The lines

Each line is true only when its stories are released: search (ST-032), profiles and Call (ST-040, ST-041), listing and verification (ST-050 to ST-052), service areas (ST-051), offers with prices and confirmations (ST-060). Check every line against the claims list in the skill's creative guide before it is used. The Kannada is a **draft: needs a native check** (ux-localization), and the app's own word for "listing" is ಪಟ್ಟಿ.

| For | English | Kannada (draft) | Proof |
|---|---|---|---|
| Customers: the promise | Need a plumber or an electrician nearby? See who serves your area and their starting price. Call them yourself. | ಹತ್ತಿರದಲ್ಲಿ ಪ್ಲಂಬರ್ ಅಥವಾ ಎಲೆಕ್ಟ್ರಿಷಿಯನ್ ಬೇಕೇ? ನಿಮ್ಮ ಏರಿಯಾಗೆ ಯಾರು ಬರುತ್ತಾರೆ, ದರ ಎಷ್ಟರಿಂದ ಆರಂಭ ಎಂದು ನೋಡಿ. ನೀವೇ ಕರೆ ಮಾಡಿ. | SRCH-01, CAT-02, ADR-12 |
| Customers: the proof | Each price shows when the provider last confirmed it. | ಪ್ರತಿ ದರದ ಜೊತೆ, ಅದನ್ನು ಕೊನೆಯದಾಗಿ ಯಾವಾಗ ದೃಢೀಕರಿಸಿದರು ಎಂದು ಕಾಣುತ್ತದೆ. | D017 |
| Customers: with any line that mentions calling | Search without an account. To call, sign in once with your phone number. | ಹುಡುಕಲು ಖಾತೆ ಬೇಡ. ಕರೆ ಮಾಡಲು ಒಮ್ಮೆ ಫೋನ್ ನಂಬರ್ ಕೊಟ್ಟು ಸೈನ್ ಇನ್ ಮಾಡಿ. | ID-01, ADR-12 |
| Providers: the promise | Your listing is free, and stays free. | ಇಲ್ಲಿ ನಿಮ್ಮ ಅಂಗಡಿ ಅಥವಾ ಸೇವೆ ಸೇರಿಸಲು ಹಣ ಬೇಡ. ಮುಂದೆಯೂ ಬೇಡ. | D023, ENT-01 |
| Providers: fairness | The order of results can't be bought. Ads, when they come, are always marked. | **To be redone by a fluent reader** (ux-localization): the draft said the line this one replaced, and Kannada work is on hold (DEC-071) | D010, DEC-114 |
| Providers: no middleman | Customers call you directly. No commission, nobody in between. | ಗ್ರಾಹಕರು ನೇರವಾಗಿ ನಿಮಗೇ ಕರೆ ಮಾಡುತ್ತಾರೆ. ಕಮಿಷನ್ ಇಲ್ಲ, ಮಧ್ಯವರ್ತಿ ಇಲ್ಲ. | D001 |
| Providers who work from home | Work from home? Your address is never shown. You choose the areas you serve. | ಮನೆಯಿಂದಲೇ ಕೆಲಸ ಮಾಡುತ್ತೀರಾ? ನಿಮ್ಮ ವಿಳಾಸ ಯಾರಿಗೂ ಕಾಣುವುದಿಲ್ಲ. ಯಾವ ಏರಿಯಾಗಳಿಗೆ ಹೋಗುತ್ತೀರಿ ಎಂಬುದು ನಿಮ್ಮ ಆಯ್ಕೆ. | D008, LOC-05 |
| On a listed shop's counter | Our prices are on PeekNear. | ನಮ್ಮ ದರಗಳು PeekNear ನಲ್ಲಿವೆ. | CAT-06 |

Not to be said until the product says it: anything about what happens to a customer's phone number (IDEA-002 is awaiting your decision), and "no dark patterns" (IDEA-001's check comes first).

## 6. Plan by phase

| Phase | Starts when | Ends when | What marketing does |
|---|---|---|---|
| **Prepare** (now) | Today | Invited providers can list (decision 3), or the gate reads READY | The five moves |
| **Seed supply** | Providers can list | Cells A and B pass the liquid test (§4) | Visits and sit-down listing; the first two weeks with each provider. No customer placements |
| **Light demand** | The gate reads READY and cell A is liquid | The cell holds its numbers for four weeks without a visit | Counter cards, shop posters, the home sticker, notice boards, providers sharing their page; pages indexed |
| **Expand** | The cell holds | — | Classes in Jayanagar for March to June, then the next neighbourhood, with the costs learned |
| **Monetise** | R4, after the legal and GST sign-off (`README.md §3`, invariant 9) | — | Not planned here. Until then the pitch says only that paid extras are planned for later: marked ads and a Growth plan; the normal order is never for sale (D010, DEC-114) |

### Days 1 to 30: the five moves

**Move 1. Choose the cell on foot.** Two mornings in Jayanagar, starting from the 4th Block market, and one in HSR Layout. Mornings, because that is when tradespeople are expected at the hardware counter (a hypothesis this walk tests).

Confirm Jayanagar if, within about a 1 km walk of the market:

- at least 10 electrical, hardware or repair shops have the owner at the counter;
- at least 3 of the 5 shop owners you talk to say they would list their prices;
- at least 2 of them name tradespeople they would introduce.

If not, walk the contrast area the same way and take the better one.

Ten conversations, without writing down a name or a number:

| Ask 5 shop owners | Ask 5 residents |
|---|---|
| When a customer asks you for a plumber or an electrician, what do you do? | When did you last need a repair at home, and how did you find the person? |
| Where is your shop listed today, and what does it cost you? | What went wrong, if anything? |
| How do customers learn your prices before they come? | Would you call someone you found online if you saw their starting price? Would you give your phone number first? |
| Would you keep ten prices right on your phone if it took a minute a week? What would stop you? | In which language would you type the search? |

**Move 2. Take the decisions in §12.** Decisions 1 to 4 block the field work. The rest can follow within the month.

**Move 3. Line up 25 providers.** Start with the hub shops, then the tradespeople they name. Say what is true: it isn't open yet, the listing will be free, and you will come back on the day it opens to set it up with them. Before taking anyone's number, ask security-privacy what to tell them about why you are taking it. Keep the list outside the repository.

**Move 4. Prepare the kit, unprinted.** One campaign brief (the next free `CMP-nnn`) with four pieces: the 30-second pitch with answers to objections, a leave-behind card, the counter card, and a shop poster. Kannada first. Get two printers' quotes on paper, card and acrylic. Print nothing until each piece has been checked against the released screens.

**Move 5. Make it countable and installable.**

- One short link per placement on your own domain, so that a printed code can be counted and re-pointed (§10, suggestion 1). Until the product has it, ask devops for a redirect on the domain.
- A code never opens the home page, where a visitor must choose an area before seeing results (DEC-016). It opens a listed shop's page or a neighbourhood × category page.
- Agree with the developer which events exist when Light demand starts (§8).
- If the Play account is personal and was created after 2023-11-13, find 12 testers now. Draft the store listing in both languages (title 30 characters, short description 80, full description 4,000).

### Where home-service providers come from

Plumbers, electricians, AC technicians, carpenters, painters, cleaners and tutors mostly have no shop, so no open
source lists them. Across Bengaluru, OpenStreetMap holds 14 electricians (none with a phone), 29 carpenters (2 with a
phone) and almost no plumbers, AC technicians or painters (downloaded 2026-12-12, §11). The directories that do list
them (Urban Company, Justdial, Sulekha, Google Maps) forbid copying their listings, and their numbers are mostly
people's own mobiles, which DPDP protects. So supply is recruited, not imported. Four routes, used from move 3 on:

1. **Provider self sign-up with a referral reward.** Each pro lists themselves and agrees to be listed, so their
   details and service area are their own and consent is on record. Every listed pro gets a short link to invite
   others they trust; the reward is decided with the product owner (no plan or payment changes ranking, D010).
   Needs: provider listing in a phone's browser (§10, suggestion 2), placement codes to count invites (§10,
   suggestion 1).
2. **Field drives through supply shops.** Hardware, electrical, paint and plumbing-supply counters see every local
   pro each morning. A counter visit plus a QR standee in each locality signs pros up in person, which is move 3's
   hub-shop route. Starting list: OpenStreetMap has 336 such shops in Bengaluru (174 hardware, 44 electrical,
   42 appliance), 30 with a phone; the visit list is kept outside the repository.
3. **Partnerships.** Resident-welfare associations and apartment-complex vendor lists (the pros residents already
   trust), the industrial training institutes that train electricians and plumbers, and trade associations. Each
   introduces pros who then sign themselves up as in route 1; no partner hands over a list of numbers.
4. **This plan as a launch-supply campaign.** Routes 1 to 3 run as one campaign in `campaigns.md` (the next free
   `CMP-nnn`) with its own codes per route, so the cost per listed pro is known for each.

Before any of these: security-privacy on what a pro is told when their number is taken (move 3), and the
OpenStreetMap licence question (ODbL share-alike) if its shops are imported rather than used as a visit list
(decision for the owner).

### Days 31 to 60

- **If providers can list:** Seed supply. Visit the 25, list each one on their own phone, and follow the first two weeks below. Then recruit against the 15 needs that are still thin.
- **If not:** grow the line-up to 40, and check each piece again against the newest build. Print nothing.

### Days 61 to 90

- Cell A liquid, then cell B. Hand the numbers to the product owner as the evidence for A8.
- Once the gate reads READY: three small customer tests inside the cell, each with its own codes (counter cards at listed shops, shop posters, the home sticker handed over the counter). First reading at day 90 (§8).

Each week's delay in "providers can list" moves days 31 to 90 by a week. No piece carries a date.

### A provider's first two weeks

| When | What |
|---|---|
| The visit | Listed with you beside them: business details, hours, the areas they serve, 3 priced offers (shops: 10), evidence submitted |
| Within one working day | The verification decided. The provisional rule allows three (PROV-03.5); in the field, a day keeps the promise fresh. Verify exactly as the rule says, even for providers you recruited: "verified" is the claim the whole pitch rests on |
| Day 7 | A return visit or a call: their page, the missing prices, and the counter card for shops |
| Day 14 | Their first "All still correct" confirmation (ST-062) |
| Day 21 | One more visit to anyone who hasn't confirmed, then leave them be |

### Who else is needed

- **product-owner:** decisions 2, 4, 5 and 7; whether the 360 px rule (UX-WEB-11) binds the provider dashboard (§10, suggestion 2).
- **security-privacy:** before the pilot in decision 3; before you keep any list of people; the placement codes.
- **ux-localization:** the Kannada lines in §5, before any print.
- **search-relevance:** any search phrase a piece prints, tried on the released product.
- **devops:** the redirect on the domain; the sign-in message spend caps before Light demand (ADR-07).
- **researcher:** provider pain points and Bengaluru context (themes T3 and T4, never scanned); what platforms charge tradespeople today.
- **tester:** provider listing on a low-cost Android phone's browser.

## 7. Channels and budget

### The channels to test

| Channel | Side | Phase | What drives its cost | Counted by | Does it compound? | To clear first |
|---|---|---|---|---|---|---|
| Street visits with sit-down listing | Providers | Seed supply | Your hours | Your tally: visited, listed, verified, still confirming | Yes: each shop introduces the next | Nothing |
| Introductions: the hub shop names tradespeople; a listed provider brings a peer | Providers | Seed supply | Your hours | Who came through whom (a tally, no names in the repository) | Yes | No reward beyond thanks: credits and coupons belong to V2 |
| Counter card at a listed shop | Customers | Light demand | One print per shop | One code per shop | Yes: the card keeps working, and gives the shop a reason to keep prices right | The shop owner's consent |
| Shop poster, residents' notice boards, and a home sticker handed over the counter | Customers | Light demand | Print | One code per shop, board or batch | The sticker stays for the day something breaks | The consent of the site's owner or the association, kept in writing. Never a public wall |
| Pages in search engines; providers sharing their own page | Customers | From READY | Nothing | Visits from search by page type; shares | Yes | Nothing |

A neighbourhood × category page can be indexed only with at least 3 first-party results (`ReqSec/02 §4.2`, provisional). The liquid test asks for the same 3, so a liquid cell is also a cell whose pages can be found.

**Not now, and why:**

- Pamphlets and newspaper inserts: low response, and only worth testing inside a liquid cell.
- Paid search and social ads: only after an unpaid channel shows what a visitor from the cell does, so there is a cost to beat.
- Creators, radio, hoardings and transit media: they cover the city, not a cell, and can't be counted per placement.
- Bulk SMS or WhatsApp to customers: the product itself sends customers messages only for sign-in codes (`ReqSec/01 §10.1`).
- A press story: when the cell is liquid. A story needs a proof.

### Budget for the three months

Prices are caps to plan with, not quotes. Listings found on 2026-12-11 are undated and often exclude print and tax, so get two quotes before spending (§11).

| Item | Basis | At ₹60,000 | At ₹30,000 |
|---|---|---|---|
| Travel | 13 weeks × 2.5 trips × ₹200 a trip (estimate: put in your own figure) | 6,500 | 6,500 |
| Kannada proofread and proofs | Quote needed. ₹0 for the proofread if a fluent friend reads it | 2,000 | 500 |
| Leave-behind cards for providers | 300 cards; quote needed | 1,500 | 1,000 |
| Counter cards | 30 shops × up to ₹300. Listings show A5 acrylic stands at ₹145 to ₹350 and A6 at ₹13 to ₹110. At half: 20 shops × ₹150 | 9,000 | 3,000 |
| Shop posters, A3 | 40 × up to ₹60. One Bengaluru listing shows ₹10 a piece. At half: 20 | 2,400 | 1,200 |
| Home stickers | A cap; the quantity follows the quote | 8,000 | 4,000 |
| Notice-board prints | 50 × ₹15 (estimate) | 750 | 750 |
| One paid test, by pin code | Only after an unpaid baseline | 5,000 | 0 |
| Test reserve | For the channel that shows promise | 8,000 | 4,000 |
| Reprint reserve | Screens and wording can change at release | 4,000 | 2,000 |
| Not allocated | Held | 12,850 | 7,050 |
| **Total** | | **60,000** | **30,000** |

- **Cut first at half the money:** the paid test, then half the stickers, then cheaper counter cards for fewer shops. Field work is untouched, because it costs hours, not rupees.
- **What the top of your range would add** (₹90,000): not more print. The only spend that raises this plan's ceiling is a part-time, Kannada-speaking field helper in the seed phase. Decide once the pitch works, after about 15 activated providers, with rates from two sources. A helper sees providers' documents, so security-privacy comes first.
- **Sign-in messages** are outside this budget, but worth knowing: each new customer who taps Call costs one message, about ₹0.25 plus GST by SMS, so 1,000 sign-ins cost about ₹300. WhatsApp's rate is reported lower and isn't confirmed. The real cost of the sign-in is the people who stop there.

## 8. Measures and targets

**North-star measure (proposed, decision 8):** contact clicks on fresh, provider-confirmed listings, per week, in the cell. It moves only when both sides work.

### The funnel, and what can be counted today

| Stage | Customer | Provider | Can it be counted today? |
|---|---|---|---|
| Reach | Scans and visits per placement code | Visits made, introductions | No. The requirements have no placement code or redirect (§10, suggestion 1). The provider side is your tally |
| Acquire | `screen_viewed`, `location_set` | `claim_started`, `business_draft_created` | Specified in `ReqSec/02 §3`. Not built: no analytics event is in the web, mobile or backend code (checked 2026-12-11) |
| Activate | `search_results_shown` with exact results, then `result_opened` | `claim_submitted`, verified, `offer_published` | Specified, not built |
| Contact | `otp_verified`, then `call_clicked` or `directions_clicked` | The first week with page views and contact clicks | Contact clicks come with ST-041. The sign-in events don't say where the sign-in began, so the Call sign-in can't be told apart (noted under IDEA-002) |
| Return | A second need searched within 30 days; `business_saved` | `price_reconfirmed` in the week | Specified, not built; ST-062 |
| Refer | `share_clicked` | The counter card on display; a peer introduced | Specified, not built |

Until the events exist, the counts come from the database and from your tally.

### Targets

Ranges, with what each rests on. None is a promise.

| Measure | Target | Rests on |
|---|---|---|
| Providers lined up before listing opens | 25 (15 to 30) | 16 field hours in move 3: about 40 minutes for each provider who agrees |
| Activated providers, eight weeks after listing opens | 25 to 50 | 8 weeks × 10 hours = 80 hours; 80 % of it in the field = 64 hours; 1.25 to 2.5 hours for each activated provider. Set this again after the first two outings |
| Cell A liquid | Within those eight weeks | 15 needs × 3 providers, at two or three needs a provider: 20 to 25 providers |
| Activated providers who confirm again in their second week | At least 6 in 10: a floor, not a forecast | The first two weeks in §6 |
| Scans per placement; the share of Call taps that finish sign-in; contact clicks a week | No target yet | Nothing supports a number before the first two weeks of placements. Set the floors then |

**Activated** means: verified, hours and service areas set, at least 3 priced offers (shops: 10), and one confirmation made.

### Results that would change the plan

- Move 1's floor isn't met in Jayanagar: decision 1 reopens.
- Fewer than 4 of the first 20 providers visited finish a listing: stop, and change the pitch or the listing steps before the next 20.
- Fewer than 5 in 10 activated providers confirm in their second week: stop recruiting and fix that first.
- The zero-result report shows needs outside the 15: change the list.
- Most Call taps end at the sign-in sheet: bring the count to the owner under ADR-12's own "revisit when".

## 9. Risks

The pre-mortem: it is six months after launch and this plan failed. What happened?

| What happened | Early sign | Response |
|---|---|---|
| Customers were invited before the cell was fresh | A placement is planned for a cell that fails the liquid test; zero-result searches in the cell rise | No customer placement until the test passes. Recruit against the zero-result list |
| Your hours ran out, or went to two areas at once | Fewer than two outings a week, two weeks running | Keep cell A only, and consider the helper (§7) |
| Providers listed once and never confirmed a price again | Fewer than 5 in 10 confirm in their second week | Stop recruiting. Run the first two weeks properly, with fewer offers for each provider |
| The sign-in before Call lost first-time customers (ADR-12 expects some loss) | Most Call taps end at the sign-in sheet | IDEA-002's line at the sign-in; then the count goes to the owner under ADR-12 |
| A printed claim turned out untrue | A story that a piece leans on isn't DONE, or its screen changed | Nothing is printed before its story is released and tried. A version code on every piece; the reprint reserve |
| The gate slipped, and people were told a date | The lawyer's sign-off (C1), the message templates (C6) or the Play closed test hasn't started | Plan to the gate. No date on any piece. Before the gate, only conversations and drafts |
| Tradespeople couldn't pass verification, or couldn't be met in the day | Move 3 lines up fewer than 10 tradespeople | Decision 4 first. Meet them through the hub shop in the morning. If still dry, lead with repair shops and cell B |
| The first customers landed on seeded listings with no number to call | A code or page leads to an unclaimed listing | Placements point only to first-party pages: a listed shop, or a neighbourhood × category page |

## 10. Product suggestions

<!-- One "### <short name>" block per suggestion, strongest first, in the format of the skill's growth-review guide. -->

These come from the plan's own needs, not from a full growth review. Each is a raw idea for the business analyst to validate once you name it.

### Placement codes: a link you control, counted from scan to contact click
Helps: customer, at Reach and every measure after it   Depends on it: every printed piece in Light demand
Problem: A printed code can't be changed. Pointing it straight at a page means it can never be re-pointed or counted, and nothing in the product records where a visit came from.
Suggestion: A short path on the product's own domain (for example `/go/<code>`) that counts the visit by code and day, then forwards to the target page in the piece's language. Keep the code on that session's later events, such as sign-in and contact click, as an aggregate property. The codes and their targets are a small admin list.
Why it should work: reasoning: without it no offline placement can be compared, so money can't follow what works (channel playbook §6).
Already there: nothing found; searched `ReqSec/`, both backlogs, the idea register and the decision log on 2026-12-11 for "QR", "utm", "campaign", "referral" and "install referrer". Nearest: deep links (UX-NAV-02); `screen_viewed` carries only `referrer_screen`.
Invariants: none. A code names a placement, not a person, and the counts are aggregate. security-privacy to confirm; small counts shown to a provider follow the k rule (ANA-01.2).
Measure: visits per code per week; contact clicks per code.
Status: SUGGESTED

### Provider listing that can be finished in a phone's browser
Helps: provider, at Activate   Depends on it: Seed supply (sit-down listing on the provider's own phone)
Problem: In the field the provider's phone is the only device. The Android app may not be publicly installable on day one (the Play closed-test rule, §3), and the web onboarding is specified as a multi-column form (SCR-WP-02).
Suggestion: Make the onboarding wizard, the claim status, the offer editor and the one-tap confirmation usable at 360 px wide on a low-cost Android phone's browser, and test them there. No new feature.
Why it should work: reasoning: a listing finished on the spot is worth several promised (channel playbook §2).
Already there: ST-053 (provider dashboard on the web, TODO) and ST-054 (Android provider mode, TODO). The 360 px breakpoint (UX-WEB-11) is written in the customer web section; whether it binds the provider dashboard is a question for the product owner.
Invariants: none.
Measure: the share of `claim_started` in a phone browser that reach `claim_submitted`; minutes from start to submit in the field.
Status: SUGGESTED

### A QR code and a printable counter card from the provider's own screens
Helps: provider and customer, at Refer   Depends on it: the counter-card test (until it exists, each code is made by hand from the shop's link)
Problem: The counter is where a shop's customers stand, and the shopkeeper's word is the trust. The product gives a provider a Share action but nothing to print.
Suggestion: On the provider's listing screen, "Print my counter card": one page with the shop's name, "Our prices are on PeekNear" in Kannada and English, and a QR code to the shop's page through the link in the first suggestion.
Why it should work: reasoning: one print works for months, and it gives the provider a reason to keep prices right.
Already there: Share on the profile (SCR-MC-07, ST-043). Nothing found for "QR" (searched as above).
Invariants: none. For a service-area provider the card carries no address (LOC-05).
Measure: providers who download the card; scans per card per week.
Status: SUGGESTED

### Something true to show a provider while the counts are under 10
Helps: provider, at Return   Depends on it: the first two weeks in Seed supply
Problem: The impact card (ST-063) shows a number only at 10 or more (ANA-01.2). In a new cell most providers will see "<10" for weeks, at the very time they decide whether confirming prices is worth it.
Suggestion: Give the card a low-count state that is useful and true: how complete and fresh the listing is, and the searches in their area and categories that found nothing, as totals over at least seven days and only above the threshold.
Why it should work: reasoning: proof of being seen is what keeps a provider confirming (strategy toolkit §13), and an empty card teaches the opposite.
Already there: ST-063 (TODO); demand insights in provider analytics (ANA-02, ST-205, R2); zero-result counts by locality (ST-033, built). The business analyst has already noted that ST-063's title says "called", while a click is never called a call (UX-INV-06).
Invariants: none. Aggregates only (D022).
Measure: `price_reconfirmed` in a provider's second week.
Status: SUGGESTED

### A liquidity view for each neighbourhood and cluster
Helps: the owner, at supply quality   Depends on it: the decision to start Light demand, and the evidence for launch row A8
Problem: Customers may be invited only into a liquid cell, and A8 needs coverage and freshness thresholds, but no admin screen shows either for a neighbourhood.
Suggestion: One admin table: for each locality and cluster, the verified providers, the offers by freshness state, and the week's zero-result searches. A saved query is enough to start.
Why it should work: reasoning: it turns "is this cell ready?" from a judgment into a number.
Already there: the zero-result report (ST-033, built). The platform measures are named in `ReqSec/01 §11.2` without a screen, and AD-01 to AD-23 (`ReqSec/02 §10`) have no coverage view.
Invariants: none.
Measure: the view exists, and A8 is evidenced from it.
Status: SUGGESTED

**Ideas already in the register that this plan leans on** (not new): IDEA-002, the line at the Call sign-in; IDEA-001, a public page on how results are ranked; IDEA-003, phone numbers a customer can trust. See decision 7.

## 11. Facts and sources

"Summary" in the source column means the fact was read in a search result's summary on that date and the page itself was not opened. Check it before relying on it.

| Fact | Value | Source | Date |
|---|---|---|---|
| Launch gate | NOT READY, 0 of 23 rows done | `Docs/launch-readiness.md` | Read 2026-12-11 |
| R0 progress | 53 stories: 12 done, 11 in test, 2 in progress, 28 pending | `Docs/delivery/backlog.md` | Updated 2026-12-10 |
| Freshness windows (provisional) | Home services and repair: price 60 days, service details 90 days. Electrical and hardware: stock 7 days, price 30 days. Groceries: stock 2 days, price 14 days | `ReqSec/01 §5.4`. `README.md §13` gives 72 hours for stock; ST-086 is to align such values | Read 2026-12-11 |
| Indexing minimum for neighbourhood × category pages | At least 3 first-party results (provisional) | `ReqSec/02 §4.2` | Read 2026-12-11 |
| Verification (provisional) | One document plus a phone match or a storefront photo; first decision within 3 business days | `ReqSec/01 §4.3` (PROV-02.2, PROV-03.5); `ReqSec/02` SCR-MP-02 | Read 2026-12-11 |
| Home-service pros and supply shops in OpenStreetMap, all Bengaluru | Electricians 14 (0 with a phone), carpenters 29 (2), plumbers, AC technicians and painters almost none; hardware, electrical, appliance, paint and building-supply shops 336 (30 with a phone) | OpenStreetMap via the Overpass API, bbox 12.83,77.45 to 13.14,77.78 (ODbL); workbook kept outside the repository | Downloaded 2026-12-12 |
| Clusters approved for recruiting first | Home services, appliance repair, electrical and hardware, groceries, classes, clothing | `ReqSec/08 §5` Q15 | Approved 2026-11-27 |
| Running cost at launch | About ₹11,000 to ₹16,000 a month, plus sign-in messages | `ReqSec/06` ADR-10 | Approved 2026-11-27 |
| Sign-in SMS | About ₹0.25 plus GST at small volumes | `Docs/guides/sms-otp-dlt.md §6` | Checked 2026-12-06 |
| WhatsApp authentication message, India | About ₹0.115 in several third-party guides, ₹0.145 in one. Not confirmed | Summary. Confirm on [Meta's pricing page](https://developers.facebook.com/docs/whatsapp/pricing) | 2026-12-11 |
| Bengaluru at the 2011 census | 21,02,835 households and 84,37,379 people in 198 wards (sum of the table) | [Wikipedia, List of wards in Bangalore (2009–2023)](https://en.wikipedia.org/wiki/List_of_wards_in_Bangalore_(2009%E2%80%932023)), which cites the census | Read 2026-12-11 |
| Jayanagar, wards 153, 168, 169, 170 | 6.1 km², 30,974 households, 1,32,497 people, 21,721 per km², +3.2 % from 2001 | Same table; sums and rates worked out here | Read 2026-12-11 |
| Indiranagar, wards 80, 88, 89 | 4.9 km², 27,424 households, 1,07,272 people, 21,892 per km², +0.6 % | Same | Read 2026-12-11 |
| Koramangala, ward 151 | 3.7 km², 9,719 households, 38,316 people, 10,356 per km², +8.4 % | Same | Read 2026-12-11 |
| HSR Layout, ward 174 | 7.1 km², 16,847 households, 63,033 people, 8,878 per km², +154.7 % | Same | Read 2026-12-11 |
| Whitefield, ward 84 (Hagadooru) | 12.6 km², 13,419 households, 50,556 people, 4,012 per km², +95.1 % | Same | Read 2026-12-11 |
| Places mapped within 1.5 km of each area's centre point | The table in §4. "Shops" have a `shop` tag. "Hardware, electrical and building supplies" are the shop types hardware, doityourself, electrical, paint, bathroom_furnishing, tiles, lighting, trade, houseware and locksmith. "Tradespeople" have a `craft` tag for a building, repair or garden trade. "With a phone number" counts any phone tag on a shop or craft | © OpenStreetMap contributors, through the Overpass API | Queried 2026-12-11 |
| Google Play closed test | Personal accounts created after 2023-11-13: at least 12 testers opted in for 14 days in a row before applying for production | Summary of [Play Console Help](https://support.google.com/googleplay/android-developer/answer/14151465) | 2026-12-11 |
| Google Play listing limits | Title 30 characters, short description 80, full description 4,000 | Summary of [Play Console Help](https://support.google.com/googleplay/android-developer/answer/13393723) | 2026-12-11 |
| Outdoor advertising rules | The Greater Bengaluru Area (Advertisement) Rules, 2025: a draft in November 2025, later reported as notified, with the city corporations auctioning rights | Summary of [News Karnataka](https://newskarnataka.com/bengaluru/bengaluru-unveils-draft-2025-rules-to-overhaul-outdoor-advertising/17112025/) and a Deccan Herald report. The gazette text was not read: needs a legal check | 2026-12-11 |
| Notices in public places | Karnataka Open Places (Prevention of Disfigurement) Act, 1981, section 3. News reports give up to six months or ₹1,000 or both; the Act was amended in 2020 and its present text was not read | Summary; [the Act](https://prsindia.org/files/bills_acts/acts_states/karnataka/1982/1982KR35.pdf). Needs a legal check | 2026-12-11 |
| Flex and banner printing | A 2024 city notice warned printers of a ₹2 lakh penalty and a year's imprisonment for printing flexes and banners without approval | Summary of [Asianet Newsable](https://newsable.asianetnews.com/amp/business/bengaluru-bbmp-warns-of-rs-2-lakh-penalty-1-year-imprisonment-for-printing-flexes-banners-without-approval-vkp-shqdxj) | 2026-12-11 |
| Kannada on name boards | 60 % of the space on establishments' name boards, by a 2024 amendment to the state's Kannada language law. In March 2024 the High Court restrained coercive action. Nothing found on posters | Summary of [The News Minute](https://www.thenewsminute.com/amp/story/karnataka/60-kannada-mandatory-on-signboards-bill-tabled-in-assembly) and [Udayavani](https://www.udayavani.com/english-news/kannada-signage-rule-hc-directs-ktaka-govt-not-to-take-precipitative-action-against-shops) | 2026-12-11 |
| E-Commerce (Amendment) Rules, 2026 | In force from 2027-01-01; ranking disclosure, dark-pattern self-audit; whether they cover PeekNear is unknown | FND-006, IDEA-001 | 2026-12-10 |
| Justdial; Google Business Profile | See the findings | FND-001 to FND-004 | 2026-12-10 |
| Urban Company commission | Highest slab, for beauty services, cut from 30 % to 25 % in 2021. 2026 figures in secondary sources conflict | Summary of the [company's blog](https://www.urbancompany.com/blog/urban-company-announces-12-point-program-to-improve-partner-earnings-and-livelihood) | 2026-12-11 |
| Festival dates, 2027 | Makara Sankranti 14 to 15 January; Ugadi 7 April (one calendar: 8 April) | Summary of [officeholidays.com](https://www.officeholidays.com/holidays/india/karnataka/sankranti) and [drikpanchang.com](https://www.drikpanchang.com/sankranti/sankranti.html?year=2027) | 2026-12-11 |
| Print prices, indicative only | A6 acrylic QR stands ₹13 to ₹110; A5 acrylic stands ₹145 to ₹350; A3 poster printing ₹10 a piece; vinyl ₹40 a square foot. Undated listings, often without print or tax | Summary of IndiaMART listings ([stands](https://m.indiamart.com/impcat/qr-code-stand.html), [posters](https://m.indiamart.com/impcat/poster-printing.html)) | 2026-12-11 |

## 12. Decisions for the owner

| No. | Decision needed | Recommendation | Owner's answer and date |
|---|---|---|---|
| 1 | The first cell | Jayanagar for repairs (cells A and B, §4), confirmed or switched by move 1's floor | |
| 2 | The thresholds for launch row A8, which says "thresholds to be agreed" (OD-02) | Count the first cell only: A8 is met when cell A passes the liquid test in §4. One person can't fill five neighbourhoods before launch | |
| 3 | May invited providers in the first cell list before the gate reads READY? | Yes, as a closed pilot, on three conditions: provider listing is built and tested; the Privacy Notice and Terms a provider accepts have the lawyer's sign-off (C5); security-privacy has reviewed how evidence documents are handled. Otherwise A8 can't be met at all: it needs providers before launch, while ADR-04 opens production only at READY | Yes, on the three conditions (2026-12-23, DEC-071) |
| 4 | What a tradesperson who works from home shows for verification (OD-09, provisional) | Settle it with the product owner and security-privacy before move 3. The documents listed today (GST certificate, shop licence, trade licence, utility bill with a storefront photo) fit shops. `ReqSec/08 §5` Q6 already names a government ID with a phone OTP for the individuals who arrive in R1 | The photo is settled: someone without a shop sends one of their tools, or of them at work (DEC-106, DEC-108, ST-120, 2026-12-29). Which documents fit them is still open (OD-09) |
| 5 | Confirm the name and buy the domain (OD-01) | "PeekNear" is provisional (DEC-103). Before printing, the domain or the store listing: confirm it, run a trademark search, and check how it reads in Kannada. ST-087 (the store release and the app's permanent ID) waits on it | Open: the 2026-12-11 "final" was replaced by DEC-081 and DEC-103 |
| 6 | The Play developer account | If it is a personal account created after 2023-11-13, start the closed test (12 testers, 14 days in a row) as soon as ST-087 gives a signed build, and plan the public launch on the web | |
| 7 | IDEA-002 (the line at the Call sign-in) and IDEA-001 (how results are ranked), both awaiting your decision | Approve both, and build IDEA-002's line with ST-041. Until the product makes that promise, no piece may say anything about what happens to a customer's number | |
| 8 | The north-star measure | Contact clicks on fresh, provider-confirmed listings, per week, per cell | |

## 13. Change log

| Date | What changed | Why |
|---|---|---|
| 2026-12-31 | §5: the providers' fairness line is "The order of results can't be bought. Ads, when they come, are always marked.", and its Kannada waits for a fluent reader; §4 and §5 say "the order of results" where they said "position"; §6: the Monetise row names marked ads and a Growth plan | DEC-114: up to 2 advertisements, each marked "Ad", are planned above the normal results, so "Nobody can pay to appear above you" would stop being true. The owner chose to change the wording before the pilot |
| 2026-12-12 | §6: where home-service providers come from (four routes) | The owner asked for these routes in the first runs; OpenStreetMap was checked and holds almost no home-service pros |
| 2026-12-11 | First strategy written: one cell first (Jayanagar for repairs), five moves for the Prepare phase, eight decisions | The owner asked for the go-to-market strategy for the launch, and gave the budget, the hours and the brand status |
