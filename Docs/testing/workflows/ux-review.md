# What the screen-by-screen review found

Every picture in this folder was looked at: 240 web steps at two widths and 45 Android screens, on
27 December 2026, `main` at `cd2a28bb`. This page lists what is wrong or weak, where it is seen, and what would
be better. The step names (`w04-10`) are the pictures in the [journey pages](README.md).

- **Blocker:** a main path can't be finished. **Major:** people will stumble or be misled. **Minor:** costs
  time or looks unfinished. **Polish:** small.
- A finding with a `BUG-` number is a defect and is in [`Docs/delivery/bugs.md`](../../delivery/bugs.md).
  The others are advice: nothing is broken, and the owner decides whether to change it.
- Limits of this review are in the [README](README.md#what-the-pictures-are-and-what-they-are-not): no real
  phone, no screen reader, English only.

## The short version

1. **The Android app can't open a shop or a product, and shows boxes where its icons should be** (UX-01,
   UX-02). Both passed the app's tests. **Fixed on 28 December 2026.**
2. **Seven web forms have no layout** (UX-03): labels touch their boxes, edges don't line up, and two run off
   a phone's screen. The public complaint form is one of them. **Fixed on 28 December 2026.**
3. **An owner or a staff member can't sign out**, and nothing says who is signed in (UX-05). **Fixed on 28
   December 2026.**
4. **The search results tell almost every customer "few matches nearby"** (UX-18), and a closed shop can say
   "Available now" in the same box as "Closed now" (UX-22). Both make honest data look wrong.
5. **A new owner isn't led to the next step.** The overview says "Nothing needs your attention" while
   customers can't find the business (UX-34); the main button on a page is often the pale one (UX-06).
6. **The owner's pages speak of shops and products to a PG, a plumber and a rental** (UX-40). **Fixed on 30
   December 2026.**
7. **Two things the requirements name aren't there**: the "For business" page (UX-15), and any link from the
   customer's pages to the legal pages and the complaint form (UX-14). **Both are there since 29 December
   2026.**

What is good is at the [end](#what-already-works-well): keep it, and copy it where the list above says so.

## Android

<a id="ux-01"></a>
### UX-01 · Blocker · No shop or product screen opens · BUG-047 · fixed on 28 December 2026

`a01-14`, `a01-15`, `a01-31`, `a01-34`; as built: `img/android-as-built/shop-page-fails-as-built.webp`.
The API says an open shop's status is `ACTIVE`. The app knows only `OPERATIONAL`, so it shows "We couldn't
load this page. Try again shortly." for every shop and product. The app's test data used the word the app
expected, not the one the API sends.
**Better:** read `ACTIVE`; build the test data from a real answer of the API; treat an unknown status as
"open, status unknown" so that one new word can never blank the page again.

<a id="ux-02"></a>
### UX-02 · Major · Every icon is an empty box · BUG-048 · fixed on 28 December 2026

`img/android-as-built/home-as-built.webp`, `results-as-built.webp`. The app doesn't include the icon font
(`uses-material-design: true` is missing from `pubspec.yaml`). The search glass, the back arrow, the account
and legal buttons, Call, Directions and the bin are boxes. Widget tests draw icons from the SDK's own font, so
they pass. Checked in the test bundle's font list, not on a phone.

<a id="ux-53"></a>
### UX-53 · Major · The shop's screen is headed by the branch's name · BUG-053 · Fixed 2026-12-28

`a01-15`, `a01-25`, `a01-34`. The large title is "Jayanagar" and the business, "Sri Balaji Electricals &
Lights", is the small line under it. The web has it the other way round (`w07-21`). A customer reads the
shop's name as "Jayanagar". **Better:** business first, branch second, on both.

<a id="ux-54"></a>
### UX-54 · Minor · The home screen is plainer than the web's · fixed on 1 January 2027 (ST-097)

`a01-01`, `a01-10`. The category tiles have no pictures (the web's have); "Electrical, hardware & building"
touches its tile's top and bottom; the shield button has no label; half the screen is empty. The search
screen opens blank. **Better:** the web's tile with its picture; recent searches and a few categories on the
empty search screen.

<a id="ux-55"></a>
### UX-55 · Minor · Results on Android miss what the web's have · fixed on 1 January 2027 (ST-097)

`a01-06`, `a01-12`, `a01-13`. No quick choices (Open now, Nearest, Lowest price, Verified); the card has no
"Open now" or "Closed now"; the filter sheet has no "Open now" and no "Clear all"; the row of distances is cut
mid-word ("20 k"); the header is crowded by a large "Current location" pill.

<a id="ux-56"></a>
### UX-56 · Minor · The account menu has no "Your data" · fixed on 1 January 2027 (ST-097)

`a02-02`. The app offers "Switch to business mode" and the two sign-outs. Downloading your data and deleting
your account are on the web only so far (ST-115 was "the web first"). Google Play asks for a way to delete an
account from inside the app or a link to it: add at least the link before the store listing. The menu is
also drawn with a heavy black frame.

<a id="ux-57"></a>
### UX-57 · Minor · Today puts what needs an answer last · fixed on 1 January 2027 (ST-097)

`a02-03`, `a02-05`. "Needs your attention" is under the status, the hours and the holidays; it should be
first. The status card is narrower than the screen with empty space at its foot. "Busy until 12:58 AM" above
and "2 hours – until 1:04 AM" below read as two end times. A long business name is cut.

<a id="ux-58"></a>
### UX-58 · Polish · Small things on the owner's Android screens · fixed on 1 January 2027 (ST-097; BUG-060 on 28 December)

`a02-34`: the appeal's hint is cut, "Someone who didn't make this decision will r…" (BUG-060).
`a02-22`: "Choose a file" and "Take a photo" touch. `a02-33`: the history's marks look like buttons to
press, and it is newest first where the web is oldest first. `a02-06`: a "Midnight" chip that nothing
explains. `a01-28`: a two-line button label that touches the button's edges.

<a id="ux-59"></a>
### UX-59 · Minor · The web and the app say the same thing differently

| | Web | Android |
|---|---|---|
| A date | 10 Jan 2027 | 10 Jan 2027 on a claim and for holidays (ST-097); Jan 10, 2027 elsewhere |
| A time | 9:30 am | 9:30 AM |
| Freshness | Confirmed now | Confirmed just now |
| A shop's title | The business | The branch |
| The sign-in code | Six boxes | One box |
| An error | At the field, in red, since 29 December 2026 (BUG-050); it was under the button | At the field, in red |
| How long a status lasts | Behind "For how long" | Shown (better) |
| Nothing found | A link to the categories | "Change area" and "Browse categories" (better) |

Choose one of each and use it on both.

## The whole web

<a id="ux-03"></a>
### UX-03 · Major · Seven forms have no layout · BUG-049 · fixed on 28 December 2026

The label sits on the same line as its box and touches it, so every box starts where its label happens to end
and no two line up; rows touch each other.

- The public complaint form: `w01-13`, `w01-14`. On a phone its first box is wider than the screen.
- The staff member's authenticator forms: `w03-05` to `w03-08`.
- Business profile: `w04-03`. Add branch and the branch page's Location and Contacts: `w04-10` to `w04-15`.
- The holiday's From and To: `w04-30`.
- The grievance decision: `w08-10`, `w08-12`. The new name's reason on a phone runs off the screen: `w08-21`.

**Better:** the product form (`w06-22`) is right: label above, box, hint below, one width. Use its field
for all of them.

<a id="ux-04"></a>
### UX-04 · Major · Errors are easy to miss, and stay when they are put right · BUG-050 · fixed on 29 December 2026

- An error is plain black text, the same as a hint: `w01-14`, `w04-11`, `w04-51`, `w07-52`, `w03-23`.
- It stays after the field is filled in: "Use 2 to 120 characters." under a full name (`w04-13`, `w04-14`),
  "Choose a reason." beside a chosen reason (`w03-51`).
- On sign-in it is under the button, not at the field, and one at a time: `w02-02`, `w02-03`.
- "Enter this." says nothing (`w04-11`).

**Better:** the product form again (`w06-23`): a red box at the top that counts and links the problems, a red
line at each field, gone when the field is right.

<a id="ux-05"></a>
### UX-05 · Major · No sign-out, and no name, for owners and staff · BUG-063 · fixed on 28 December 2026

Every picture of W-02 to W-06 and W-08. The owner's header has the logo, the business and "Your role:
Owner"; the staff console has its menu. Neither has an account menu, a sign-out, the number that is signed
in, or a way back to the customer's site. On a shop's shared phone or a staff desk that matters. The
customer's site has all three under "Account" (`w07-60`).

<a id="ux-06"></a>
### UX-06 · Minor · The main button is often the pale one

"Publish branch" (`w06-02`), "Submit for review" (`w02-23`), "Add your business" (`w02-11`), "Add branch" on
a shop (`w04-10`, all three buttons pale) and "Take case" (`w03-20`, where the yellow one is Escalate) are
outlines, while a lesser action is yellow. "Add branch" and "Create or claim your business" are text links
(`w04-04`, `w02-06`). **Better:** one yellow button a page: the step the person came to take.

<a id="ux-07"></a>
### UX-07 · Minor · "Saved", "Sent", "Added" as loose words · BUG-058 (fixed 2026-12-30)

The answer to a press is a small plain word somewhere under the button (`w02-22`, `w02-25`, `w04-21`,
`w06-60`), or at the foot of a long page ("The decision was saved.", `w03-25`). Two can contradict each
other: "Saved … as a draft – customers don't see it" stays above "… is published." (`w06-33`), and
"Hidden. Customers can't find this branch now." stays after it is published again (W-11) (BUG-058: now only the
last result is said).
**Better:** one place at the top of the page for the last result, replaced by the next.

<a id="ux-08"></a>
### UX-08 · Minor · Words meant for the machine

Staff read "owner", "unverified, draft, never managed", "draft to submitted", "(DOCUMENTS_VERIFIED)",
"(INSUFFICIENT_EVIDENCE)", "(CLAIM_APPROVED)" (`w03-20`, `w03-25`, `w03-41`, `w08-31`), a case number of 36
characters (`w08-51`), and a watermark with the staff member's id, not a name (`w03-21`). The owner's side of
the same claim says "Not submitted yet", "Being reviewed" (`w04-02`). **Better:** the owner's words for both.

<a id="ux-09"></a>
### UX-09 · Polish · The browser's own look shows through · BUG-057, BUG-061 (both fixed 2026-12-30)

Bullets beside links and radio buttons (`w01-10`, `w02-12`, `w02-30`, `w04-13`); grey frames round groups
(`w02-14`, `w04-03`); indented lists of hours (`w06-03`, `w01-16`); and the two questions "Archive branch?"
and "Permanently closed?" in a square black box (`w06-62`, `w06-97`, BUG-057), while the sign-in sheet
(`w07-40`) shows how a dialog should look. **Now** every such question looks as that sheet does, and the categories
have no bullets.

<a id="ux-10"></a>
### UX-10 · Polish · The page changes width between steps of one job

The "create or claim" steps are a narrow centred column under a header that starts at the far left
(`w02-10`); the claim page that follows is the full width (`w02-20`).

<a id="ux-11"></a>
### UX-11 · Minor · Kannada boxes in every owner's form

"Name in Kannada", "Description in Kannada", "Per, in Kannada", "Kannada digits are fine." (`w02-12`,
`w04-10`, `w06-22`) though the launch is English only and customers can't see Kannada pages (ST-096). They
make long forms longer. **Better:** hide them with the same switch that hides the customer's Kannada pages.

<a id="ux-12"></a>
### UX-12 · Polish · The old name in two places

The authenticator page says "the code it shows for itsNearby" (`w03-05`). That is true today: the entry in
the app is named itsNearby. Change both together when the brand is final, and tell staff to scan again. The
legal pages give `grievance@itsnearby.example` (`w01-12`), already a launch blocker.

## Customers on the web

<a id="ux-13"></a>
### UX-13 · Minor · The home page says little

`w01-01`, `w07-01`. On a desktop half the first screen is empty, and nothing says what PeekNear is or why to
trust it (free, verified shops, prices the shop confirmed). On a phone the search box's hint is cut: "Search a
product, service or shor". **Better:** a shorter hint; three lines of "how it works". (It had no footer either: UX-14.)

<a id="ux-14"></a>
### UX-14 · Major · No way from the customer's pages to the legal pages · BUG-052 · Fixed 2026-12-29

The Terms and the Privacy Notice are linked from the sign-in ticks only; the Grievance Officer and the
complaint form only from those pages and from "Report wrong info". Home, results and shop pages have no link
to any of them, and the legal pages have no header to go back by (`w01-10` to `w01-13`). LEG-01 asks for the
officer to be published on the website. **Better:** a footer on every customer page with the four links.
**Now:** that footer, and the site's header on the four pages.

<a id="ux-15"></a>
### UX-15 · Major · "For businesses" leads to one line · BUG-051 · Fixed 2026-12-29

`w01-18`. A shop owner who presses it sees "Sign in to manage your business" and nothing else. The
requirements name a "For business" page (SCR-WC-13, `/for-business`): the free listing, that paying never
changes the order of results, and what is needed to verify. It isn't built and no story has it.
**Now:** that page, with one button, "List your business", which asks to sign in over the page and goes on to the first step.

<a id="ux-16"></a>
### UX-16 · Minor · The area

The chip doesn't look pressable: no arrow, no "Change" (`w01-04`; Android's says "· Change"). After "Use
current location" it says only "Current location", not the area it found (`w07-01`). In the picker the label
and hint are squeezed against the box (`w01-02`). The list has "Jayanagar 4T Block" and "Jayanagar 4th Block"
(`w01-03`): the same place twice in the area data.

<a id="ux-17"></a>
### UX-17 · Minor · Loose matches for short words

"hav" lists "Purohit & priest services" and "Hobby & collectibles" above the product "Havells" (`w07-02`,
`a01-11`). In the owner's category finder "cables" also gives "Taxi & cab operators" and "Cafés" (`w02-13`).
**Better:** products and exact starts first; a category by a loose match last, or not at all under four
letters. For the search-relevance owner.

<a id="ux-18"></a>
### UX-18 · Major · "Few matches nearby" on nearly every search

`w07-03`, `w07-10` to `w07-13`, `a01-06`. With the first shops of a launch, almost every search widens to
50 km and says so, above a shop that is 40 m away. The rule is as written (SRCH-LOC-03.1); the effect is that
the product looks empty. **Better:** say it only when what is listed is itself far away; otherwise nothing,
or "1 result near you".

<a id="ux-19"></a>
### UX-19 · Minor · The result card

The same provider is listed twice in most searches: once for the item, once under "Businesses and services",
each with its own Call (`w07-10` to `w07-13`). One card carries three marks of freshness: "Confirmed now"
under the price, "Out of stock · Confirmed now", "Provider confirmed" (`w07-03`). A long price ("Starting at
₹300 / visit") squeezes the title into a narrow column, and a dot is left at a line's end (`w07-10`).
**Better:** leave out of the second list a business already shown; one freshness line a card.

<a id="ux-20"></a>
### UX-20 · Minor · Filters on a desktop

`w07-03`, `w07-05`. The panel is 1,270 px tall beside one result and does nothing until "Show results" at
its foot. Distance is pills, the rest plain circles. "Verified businesses only" gets no chip to remove it,
the other two do. A filter chosen for one search stays on for the next word (`w07-06`). The phone's sheet is
good (`w07-04`). **Better:** apply at once on a desktop; a chip for every filter; clear the filters on a new
search, or say they are on.

<a id="ux-21"></a>
### UX-21 · Minor · Two ways of saying nothing was found

A word that finds nothing is plain text with a link (`w07-14`); a category with no business is a card with a
yellow button (`w09-10`). An empty category says "Check the spelling" though nothing was typed (`w01-07`).

<a id="ux-22"></a>
### UX-22 · Major · "Closed now" and "Available now" in one box

`w07-20`, `w07-21`; Android does the same outside the hours. The owner can set Available or Busy while the shop is closed, and the customer
reads "Closed now · Opens Monday 9:30 am" with "Available now · Updated now" under it, both in red. The
requirements keep hours and live status apart on purpose, and the control does know the shop is closed
(`w06-14`). **Better:** while closed, show the live status as the owner's words ("The owner says:
available now") or not at all; warn the owner when setting Available outside the hours.

<a id="ux-23"></a>
### UX-23 · Minor · "Directions" opens sign-in without saying so

`w07-03`, `w07-20`. For a guest, Call says "Sign in to call"; Directions says only "Directions" and then asks
for a mobile number. That is the rule (ADR-12). **Better:** "Sign in for directions", or a line under the two
buttons.

<a id="ux-24"></a>
### UX-24 · Minor · The shop's page

Items under "Products and services" look like plain text: nothing shows they open (`w07-21`). A shop without
hours says "Hours not provided" twice (`w07-30`, `w07-32`). The status box keeps an empty second line when
there is no live status (`w07-31`). WhatsApp has no picture beside Call and Directions that have (`w07-43`).
On a phone the signed-in bar is two rows, an eighth of the screen (`w07-50`).

<a id="ux-25"></a>
### UX-25 · Polish · A room's page · BUG-059 (fixed 2026-12-28)

`w07-33`. "Deposit 10000" beside "₹9,500 / month" (BUG-059). A loose line "Service details: Confirmed now".

<a id="ux-26"></a>
### UX-26 · Minor · A new room or rental is "not recently confirmed"

`w07-12`, `w07-32`, `a01-33`. Minutes after it is published, customers read "Availability not recently
confirmed": the form never asks, and the owner has to find three buttons in the list (`w06-82`, `w06-96`).
**Better:** ask "Is it available now?" in the form, or at the moment of publishing.

<a id="ux-27"></a>
### UX-27 · Minor · Signing in

The full page has no way back (`w02-01`). The code field's outline is wider than its six boxes, as if a
seventh were missing (`w02-04`). The sheet opened from "Sign in to call" is good (`w07-40`).

<a id="ux-28"></a>
### UX-28 · Minor · A locked account

`w09-20`, `w09-21`. The person is sent a code, types it, and reads "This account can't sign in." Nothing
says why or what to do. **Better:** add "If you think this is a mistake, write to our Grievance Officer",
with the link.

<a id="ux-29"></a>
### UX-29 · Minor · After a complaint is sent

`w01-15`, `w01-16`. The ticket number must be copied by hand into "Check a ticket" on the same page; there
is no copy button. The ticket's status is a bare list.

<a id="ux-30"></a>
### UX-30 · For information · A suspended shop stays visible for up to five minutes

`w09-11`. Search drops it at once; the shop's own page, with its address and "Sign in to call", is the kept
copy for up to 5 minutes (DEC-041). Staff are told "within a few minutes". For a fraud that is five minutes
of calls: worth a thought when the rule is next looked at.

<a id="ux-60"></a>
### UX-60 · Minor · The category pages search engines open

`w11-01`, `w11-02`. "Plumbing in Bengaluru" says a plumber "Serves your area" to someone whose area isn't
known. The page for one area says "No places listed here yet" while the city's page and the search list a
place in that area: check whether the rule that counts three places is meant to hide them too. Neither page
has a search box.

<a id="ux-61"></a>
### UX-61 · Polish · A shop closed for a while

`w11-31`. Two boxes say it: a grey "Temporarily closed" and a red "Closed now". Call stays yellow.
**Better:** one box, with the day it reopens when the owner gave one.

## Owners on the web

<a id="ux-31"></a>
### UX-31 · Major · Choosing categories · BUG-061 (fixed 2026-12-30)

`w02-12`, `w02-13`. Every one of about 250 categories is listed under the search before anything is typed:
a page 25,000 px long. Each takes two rows (the main choice, then "Also" under it) though the heading reads
as two columns, with a bullet beside each. **Better:** an empty list until the owner types; one row a
category with the two choices side by side. **Now** the second is done; the list still shows them all.

<a id="ux-32"></a>
### UX-32 · Minor · Uploading proof

`w02-20` to `w02-23`. After an upload the kind stays chosen ("Trade licence") and the permission tick
clears, so the next file is easily sent under the wrong kind. A file shows no name and no small picture.
The file box is the browser's tiny one. "Uploads in progress stop if you leave or reload this page." shows
all the time. On a phone a circle shrinks when its label takes two lines (BUG-061, fixed).

<a id="ux-33"></a>
### UX-33 · Minor · "Choose a business"

`w02-30`. The same business is listed twice, under "Your claims" and "Your businesses", as bare links; on a
phone the claim's link breaks into two columns (BUG-061, fixed). `w02-06`: the page's heading and its only link say
the same words. **Better:** one card a business: its name, its claim's state, one button.

<a id="ux-34"></a>
### UX-34 · Major · "Nothing needs your attention" when something does

`w04-01`: verified, and "Customers can't find it yet – it has no shop location", beside "Needs your
attention (0)" (since BUG-079 the sentence says what to publish; the count is as it was). `w02-31`: while the claim waits, nothing says the owner can add the address and hours
meanwhile. `a02-30`: a refused claim with a month to appeal, and "(0)". The card for a customer's report
(`w09-30`) is the model: what happened, by when, and the buttons. **Better:** a short list until the business
is live: add your shop's location, add a phone number, set your hours, publish; and the appeal while it is open.

<a id="ux-35"></a>
### UX-35 · Major · The branch's page

`w04-15`, `w06-03`. One page of 3,000 px (3,300 on a phone) holds eight parts and three Save buttons.
Hours, Live status and Products are small links under the title. Once published there is no link to see the
page as a customer does, and the card is still headed "Before you publish". A landmark typed in its own box
is joined to the street line and the box comes back empty. **Better:** tabs (Details, Hours, Live status,
Products); "See your page"; "Published" as the card's heading.

<a id="ux-36"></a>
### UX-36 · Minor · Hours

`w04-30` to `w04-32`. The week is the best-made form in the owner's pages. Around it: every day starts as
Closed; "Save Opening hours" touches Sunday's row; "Add service hours" and "Add emergency hours" float
between two cards; link texts written for a screen reader are on show ("Remove Monday 9:30 am – 9:00 pm",
"Delete 14 Jan to 15 Jan"); on a phone each day takes two rows. Weekly emergency hours reach no customer
(BUG-039, already reported).

<a id="ux-37"></a>
### UX-37 · Minor · How long a live status lasts

`w06-10`, `w06-14`. The choice is behind a closed "For how long" with 2 hours chosen; many owners won't
find it. Android shows it (`a02-04`). The lengths the owner decided (1, 2, 4, 8, 12, 24 hours, 4 as the
standard) aren't built: BUG-041, already reported.

<a id="ux-38"></a>
### UX-38 · Minor · The product form

`w06-21` to `w06-24`, `w06-74`, `w06-80`. The buttons to choose a category read "ChooseFans" (BUG-056, fixed). The
order of the parts differs by kind: price, stock, name for a product; price, description, name for a service;
name first for a rental. The name should always come first. Two hints run together without a full stop
("…1200 mm No phone numbers, emails or links."). The page is 2,800 to 4,000 px long. Save, Save as draft and
Cancel are offered before a category is chosen.

<a id="ux-39"></a>
### UX-39 · Minor · The list of products

`w06-25`, `w06-32`, `w06-41`, `w06-76`. "More for Havells Pacer ceiling fan 1200 mm" is on show, long, where
"More" would do. Changing stock takes a choice and "Save stock". Delete sits beside Publish, in the same
style. Five filters are stacked full width and push the list 600 px down. For a service the column shows only
the words "Service details".

<a id="ux-40"></a>
### UX-40 · Major · A PG, a plumber and a rental are spoken to as shops · BUG-054 · Fixed 2026-12-30

- A women's PG that shows only its area: "Type: Service at the customer's place", "We use it only to check
  where you work", "Set the areas you serve" (`w06-92`). The form before it had the right words (`w06-91`).
- A PG that shows its address: "Shop number", "I'm at my shop now" (`w06-90`).
- Rooms: the page and its button say "Products and services", "Add a product or service"; a room is tagged
  "Service" (`w06-96`).
- A service's and a rental's form: "What makes it this service: the name, brand, model and these details
  decide which product it is", Brand, Model, a code "SKU", and the example "Usha ceiling fan 1200 mm"
  (`w06-74`, `w06-80`).
- A plumber who visits homes: "Add opening hours so customers know when to come", and a QR page "for your
  counter or wall" (`w06-73`).

**Now:** each reads its own words (DEC-112): "Services", "Items for rent" or "Rooms", and "I'm at this branch now" for everyone.

<a id="ux-41"></a>
### UX-41 · Polish · The QR standee

`w06-50`, `w06-51`. The best-looking screen in the product. A5 and A4 look the same on screen: show the
paper's outline or its size so that the choice is seen.

<a id="ux-42"></a>
### UX-42 · Minor · A suspended business

`w09-01` to `w09-03`. The notice is calm grey for the gravest thing that can happen to an owner, says
"contact support" twice, and gives no date and no number to quote. The fields still look as if they could be
changed. The list says "Published" and "Customers see it until 1 Jan 2027". **Better:** a red notice with the
date and a reference; the pages plainly read-only; "Not shown while suspended".

<a id="ux-43"></a>
### UX-43 · Minor · The business profile

`w04-03`, `w06-60`. Categories can be changed only by writing to support. The line about a new name waiting,
with "Keep the current name", sits between two fields in the middle of the form.

## Staff

<a id="ux-44"></a>
### UX-44 · Minor · The console before signing in

`w03-01` to `w03-04`. Anyone who opens `/admin` sees the menu and the tiles, with what each role can do.
Someone without the role, or without a code yet, reads the same message twice with two filters between that
they can't use. **Better:** one sentence and one button until the person is staff with a code.

<a id="ux-45"></a>
### UX-45 · Major · Deciding a claim

`w03-21` to `w03-25`, `w05-42`. An opened file takes 1,900 px (over 2,000 on a phone), so the history and
the decision are two screens under it; the reviewer scrolls between the paper and the form. "Approve" is
chosen before the reviewer has looked, and again after a decision is saved. After saving there is a small
line at the foot of the page and no way on to the next case. A decided case still says "Due … On track".
**Better:** the file beside the form on a wide screen; no choice made in advance; "Saved. Next case" at the top.

<a id="ux-46"></a>
### UX-46 · Minor · What the claimant sent back

`w05-10`. The reply is one plain line at the foot of History, and the new file isn't marked as new.

<a id="ux-47"></a>
### UX-47 · Minor · One press here, two there

A location and a new name need "Save decision" and then "Confirm", with a line saying what will happen
(`w05-03`, `w08-21`); a claim, a grievance and a report are saved at once. The two-step way ends in a clear
"Decision saved" card with a link back (`w05-04`), the other in a small line. Use one way.

<a id="ux-48"></a>
### UX-48 · Minor · A grievance's answer is half chosen already

`w08-10`. "Resolved" and "Content removed" are chosen before staff read the ticket: a careless press sends a
complainant the wrong answer. The "Acknowledge" button floats between two cards.

<a id="ux-49"></a>
### UX-49 · Major · A price report shows no price · BUG-055 · fixed on 30 December 2026

`w08-51`. Staff see the branch, its phone and address, and what the reporter wrote ("2299"), but not the
price customers see now (₹2,499): the one thing in dispute. **Now** the page names the item, its price in the customers'
words, and the day and hour the shop confirmed it.

<a id="ux-50"></a>
### UX-50 · Minor · The owner's word closes a report

`w09-31`, `w09-40`, `w09-42`. When the owner presses "It is right" the report closes as "The shop says it
is right" and no member of staff looks. For a price that may be what is wanted; for "It has closed for good"
or a wrong address it may not be. For the product owner to confirm.

<a id="ux-51"></a>
### UX-51 · Polish · Small things in the console · BUG-062 (fixed 2026-12-30)

On a phone the lists are cut at the right and their rows are tall and empty (`w03-10`, `w03-53`, `w05-01`).
The four numbers and the table under them say the same (`w03-10`). An empty list says so two or three times
(`w05-44`, `w08-05`). "Overdue only" has its tick above its label, and "on track" is "On track" elsewhere
(`w08-03`). Suspend, Lock and their Cancel are in lighter type than every other button and touch the card
under them (`w08-31`, `w08-41`). The tick, the words and the buttons are put right (BUG-062); the lists are not.

<a id="ux-52"></a>
### UX-52 · Minor · After a suspension the branch still says "Published"

`w08-34`. The business is "Suspended. No, while it is suspended. Its branches are hidden too." and the row
under it says "JP Nagar…: Published" with a Suspend button.

<a id="ux-62"></a>
### UX-62 · Minor · After a decision on a name or a website, the card still shows the time before it

`w08-22`, `w08-62`. "Customers now see this website" stands under "Customers see now: No website", and the advice to look
before approving stays too. A new name's page has done the same since it was built. **Better:** after a decision, only what
was decided and the way back to the list.

## What already works well

- **Reporting wrong information** (`w07-51` to `w07-54`, `w11-60`): few choices, "The shop is told what is
  wrong, and never who said it", and an honest "We can't write back to you about it".
- **Your data and deleting an account** (`w07-61` to `w07-63`, `w09-50` to `w09-53`): what goes, what stays
  and for how long, a fresh code, and "Keep my account" as the main button.
- **Signing in to call** (`w07-40` to `w07-42`): it names the shop, stays over the page, and treats someone
  under 18 kindly.
- **Privacy on the screen**: a plumber's and a women's PG's address never shows; "Serves your area", "Call
  for the address"; the owner reads "Private – never shown to customers" (`w06-70`, `w06-91`, `w07-32`).
- **Honest answers**: "PeekNear doesn't list single houses or rooms" (`w07-12`); "Near Jayanagar, from your
  search" with a way out (`w07-13`); "This business already has a verified owner" (`w11-10`).
- **The owner's answer to a report** (`w09-30`) and **the week's hours** (`w04-31`).
- **The product form's errors** (`w06-23`) and its "Customers will see: ₹2,499, MRP ₹2,890" (`w06-24`).
- **The staff's report and location cases** (`w08-51`, `w05-02`) and the Suspend and Lock forms (`w08-33`).
- **The QR standee** (`w06-50`).

## A suggested order

1. BUG-047 and BUG-048, then take the Android pictures again without the two corrections. **Done on 28 December
   2026.**
2. One field (UX-03) and an account menu for owners and staff (UX-05), **both done on 28 December 2026**; and
   one way of showing errors for every form (UX-04).
3. The first week of an owner: a checklist on the overview, the right main buttons, the branch page in tabs
   (UX-34, UX-06, UX-35), and the right words for a PG, a service and a rental (UX-40).
4. The customer's trust: "few matches nearby" (UX-18), closed and available (UX-22), the footer with the
   legal links (UX-14) and the "For business" page (UX-15), **both done on 29 December 2026**.
5. The staff's desk: the file beside the form, no choice made in advance, the price on a price report
   (UX-45, UX-48, UX-49).
6. The rest, a page at a time, when that page is next opened for other work.
