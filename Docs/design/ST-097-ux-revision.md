# ST-097 UX revision: the PeekNear look

Status: **APPROVED by the owner, 2026-12-24 (DEC-082)**. The look itself is the owner's (DEC-081).

The owner's screens and the redrawn ones are kept outside this public repository: ask the owner. This note holds what a
developer needs to build from: the tokens, the rules, and where the owner's screens can't be followed as drawn.

## 1. Tokens

| Role | Value | Use |
|---|---|---|
| Amber | `#FFB300`, pressed `#E6A100` | Main buttons, the bar under the current tab, the logo. Always with ink on it |
| Amber tint | `#FFF3D1`, `#FFF8E1` | Behind category icons; behind the verified label |
| Ink | `#0F141E` | Text, dark buttons, a chosen chip, the focus ring |
| Second ink | `#4A5260` | Details and hints |
| Canvas, card | `#F7F8FA`, `#FFFFFF` | The page; cards and sheets |
| Hairline | `#E6E9EE` | Between rows and around cards; never the only edge of a control |
| Control edge | `#7E8794` | Fields, chips, second buttons |
| Good, on `#E7F6F0` | `#0A7A52` | In stock, open, available |
| Careful, on `#FEF3C7` | `#924208` | Low stock, busy, due soon |
| Bad, on `#FDE8E8` | `#B71C1C` | Out of stock, closed, overdue |
| Verified, on `#FFF8E1` | `#7A5500` | Verified business |

- Type: Inter, served from our own site (no call to a font service). Until it arrives on a first visit, the device's own
  font stands in at Inter's width and height (BUG-075). Titles 700 to 800, body 400 to 500. Figures in prices line up
  (`tabular-nums`). Body text stays 16 px, and nothing a person must read is under 13 px.
- Corners: cards 16 px, buttons and fields 12 px, chips and labels round. Spacing in steps of 4 px.
- Dark mode exists today and stays: its colours are chosen and measured in the first slice.

## 2. Rules

1. **Amber is a ground, never text.** Ink on amber is 10.3:1; white on amber, and amber on white, are 1.8:1. The
   wordmark is a logo, so it is exempt.
2. **Every control is at least 48 px tall** (NFR-11.1). A label that isn't a control may be smaller.
3. **A state is words with a colour**, never a colour alone (UX-DS-01).
4. **The name comes from one place in each app**, so that a change of name is one edit.
5. **Icons are drawn lines**, not emoji, which look different on each phone.

## 3. Where the owner's screens can't be followed as drawn

| Drawn | Built instead | Why |
|---|---|---|
| A map picture beside a result | None | ADR-13: no map anywhere |
| A result without the shop's name (phone) | The shop, its area and the distance under the title | A person chooses a shop, not only a product |
| Call and the number, on a guest's screens | "Sign in to call"; the number after sign-in | ADR-12, ID-01.1 |
| White words on the amber label; amber step names | Ink words | §2 rule 1 |
| Muted text `#7E8794` | `#4A5260` | 3.6:1 is under 4.5:1 |
| Green `#0B875B` on its tint | `#0A7A52` | 4.1:1 is under 4.5:1 |
| Buttons and chips of 32 to 44 px | 48 px | §2 rule 2 |
| The ಕನ್ನಡ switch | Hidden | DEC-071, ST-096: English only at launch |
| "Confirmed now" once for price and stock | Each says when it was confirmed | CAT-06, UX-DS-04 |
| Six separate boxes for the code | One field drawn as six | Autofill, paste and screen readers work on one field |
| "Set times" twice for a day (phone) | Closed, Set times, Open 24 hours | A slip in the picture; the web one is right |
| `PLATFORM_ADMIN` | "Platform admin" | Words, not a code |

The code samples that came with the screens are a guide to the look only: they are drawn with inline styles, hold sample
data, and leave out what the pages already do (states, errors, focus, consent versions).

## 4. Slices, web first

1. **Foundation:** the tokens, Inter, the logo, the name from one place, buttons, fields, cards, chips and labels.
2. Home and search results (ST-097b).
3. Shop page (ST-097c).
4. Sign-in as a sheet (ST-097d).
5. The owner's Today screen, opening hours and the claim steps (ST-097a).
6. The staff console takes the foundation; its layout changes only where the owner's screens show it.

Android follows before its own launch (the pilot is web only, DEC-071). It has its own slices (DEC-095):

- **A1, foundation:** the tokens and Inter (`mobile/lib/core/look/`), the logo on every customer page, the launcher icon, the
  name from one string, and the search page's header: Back, the logo, the area; the search box; the distances and Filters.
- **With ST-066's products and services:** the search card, the shop's page and the item's page, as drawn for that story.
- **A2, the customer's screens (DEC-125):** the home and the search before typing, the results with the quick choices, then sign-in
  as a sheet and the account menu. **A3:** the owner's screens. The owner approved both as drawn on 2027-01-01.

What the app does differently from the web, and why:

| On Android | Why |
|---|---|
| The area stands under the search box with "Change area", and says "last used" (LOC-01.8) | The bar holds the logo and the account |
| No title "Results for …" over the results: the number of results stands there, and a screen reader hears both | The words are in the search box above it |
| Filters in the sheet are applied with "Apply filters", the app's present words | Only the words the owner approved are new |
| The pictures on the category tiles are Android's own icons, close to the web's | The app already brings that font; the web's are drawn paths |
| "Resend code" and "Change number" stand side by side only where both fit | No half of a line is wasted, and neither is cut |
| With letters over 1.3 times the usual size, the results' header scrolls away with the results, and what stands side by side gets a line each | At twice the size the header would take half of the screen |

**Changing between customer and business mode goes to that mode's first page,** from however deep a page: the modes change the page under
all the others, which would else stay in front of it.

**Checked for words and accessibility (ux-localization, 2027-01-01), on the built screens, light, dark and at twice the letters:**

- The sheets' new words are those the owner approved; the titles "Sign in to call …", "Sign in for directions to …" and "Sign in to open the
  website of …" are the website's.
- Every control is 48 dp or more, but for the two links inside the consent's sentence, which WCAG 2.5.8 allows; "Terms, privacy and
  grievances" opens the same pages with full-size buttons.
- A wrong code is red edges and a sentence, never the colour alone. The six boxes are one field with one name to a screen reader.
- **MINOR, accepted:** TalkBack reads "I accept the …" at the box and again at its links, so that each link can be opened by itself.

**A3, the owner's screens, as built (2027-01-01).** What differs from the drawings, or wasn't in them:

| On Android | Why |
|---|---|
| "Open on web" stays, as the last row of Today | The menu that held it is gone, and branches and products are still changed on the web |
| The verification card shows only when it has something to say | "Verified business" stands under the name, and a request for more is in "Needs your attention" |
| The length sheet's button reads "Set Busy for 2 hours", or "until 9:00 PM" for closing time | It says what it does; the length alone sets nothing |
| A day's bin is there only when the day has more than one pair of times | With one, "Closed" does the same |
| The reply is a page of its own, as the appeal is, and says how many new files go with it | The claim's page has one action at its foot |
| The claim keeps the sentence about Aadhaar cards, the privacy text and the permission box | BUG-106, LEG-04 and S-32 ask for them |
| The history shows dates without times, oldest first, as on the web | UX-58, UX-59 |
| An empty date, and a file whose kind isn't chosen, read "Choose" | The field needs words |

**Checked for words and accessibility (ux-localization, 2027-01-01), on the built screens, light, dark and at twice the letters:**

- One amber button a page: what needs an answer first on Today, and the foot of every other page.
- Three states or choices stand side by side only where their words fit (`FittingRow`); else each has a line.
- The live status is read as one line, and a claim's status by itself, before its details.
- A button that is off says why, beside it or at the page's foot.

## 5. Open

- **The star rating and price type filters stay** (DEC-082), in the Filters sheet; the drawings leave them out.
- **Quick buttons (built):** Open now, Nearest, Lowest price, Verified. Open now held 40 searches a second over 5 lakh
  documents at p95 150 ms (`perf/history/search-availability/2026-12-13T014758Z_cef46ac.json`), under the 500 ms limit.
- **Small differences from the drawings (slice 2):** the side form has "Clear all" and "Show results", since its price
  fields can't search at each key; a result's brand and model have a line; the title "Results for …" stays above the list.
- **Small differences from the drawings (slice 3):** a shop with WhatsApp has a third button; the description stands above
  the products; signed in, the header still has its two sign-out links, and gets an "Account" menu with slice 4.
- **Slice 5 follows the owner's own screens** (owner, 2026-12-24: "Yes", to building from them without redrawing; the
  photographs of the built pages are theirs to see before the merge). Added: "Needs your attention". Different: the
  status set is tinted, not filled, for its contrast; how long it holds is one folded line; products show the first
  five; "Products & services" is under a branch, not a tab, as each branch has its own.
- **"For businesses"** stays in the header beside "Sign in", on a phone too: it fits. Beside "Account" it fits from 389 px,
  as that button has 10 px at its sides up to 409 px, not 16 (BUG-092).
- **The shop's QR standee:** ST-098. Nothing is printed before the name and the web
  address are final, since a printed code can't be changed.
