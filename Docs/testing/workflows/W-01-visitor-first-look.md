<!-- Written by tools/build-pages.mjs from tools/journeys/w01.txt and the pictures in img/. Change those and run it again; don't edit this page. -->

# W-01 · A visitor's first look

The first minutes of someone who has never seen the site: the home page, choosing an area, the categories, a search that finds nothing, the legal pages, a complaint, and a wrong address.

- **Who:** A visitor, not signed in. No account is needed.
- **Before:** A new, empty database: no business is listed yet.
- **Script that takes the pictures:** `Docs/testing/workflows/tools/01-visitor-first-look.mjs`

[All journeys](README.md) · [What the review found](ux-review.md)

## Home and the area

### Step 1

- **Do:** Open the site's address (`/`).
- **See:** The home page: logo, "For businesses", Sign in, the area chip, the search box, eight category tiles and, at the foot of this and every customer page, four links: Terms of Use, Privacy Notice, Grievance Officer, "Raise or check a grievance". The chip says "Choose your area" or an area guessed from the network. With an area, "Nearby" says that verified businesses are still being added there.
- **Address:** `/en` · **As:** visitor · **Picture:** `w01-01-home`
- **Known problems:** [UX-13](ux-review.md#ux-13)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w01-01-home.webp" width="620" alt="w01-01-home, desktop"> | <img src="img/phone/w01-01-home.webp" width="230" alt="w01-01-home, phone width"> |

### Step 2

- **Do:** Press the area chip.
- **See:** The area picker opens under the chip: "Use current location" and "Search for an area".
- **Address:** `/en` · **As:** visitor · **Picture:** `w01-02-area-picker`
- **Known problems:** [UX-16](ux-review.md#ux-16)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w01-02-area-picker.webp" width="620" alt="w01-02-area-picker, desktop"> | <img src="img/phone/w01-02-area-picker.webp" width="230" alt="w01-02-area-picker, phone width"> |

### Step 3

- **Do:** Type `Jaya` in "Search for an area".
- **See:** Matching areas are listed under the box.
- **Address:** `/en` · **As:** visitor · **Picture:** `w01-03-area-matches`
- **Known problems:** [UX-16](ux-review.md#ux-16)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w01-03-area-matches.webp" width="620" alt="w01-03-area-matches, desktop"> | <img src="img/phone/w01-03-area-matches.webp" width="230" alt="w01-03-area-matches, phone width"> |

### Step 4

- **Do:** Press "Jayanagar 4th Block".
- **See:** The picker closes and the chip says "Jayanagar 4th Block". "Nearby" now speaks of that area: "We're still adding verified businesses near Jayanagar 4th Block."
- **Address:** `/en` · **As:** visitor · **Picture:** `w01-04-area-chosen`
- **Known problems:** [UX-16](ux-review.md#ux-16)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w01-04-area-chosen.webp" width="620" alt="w01-04-area-chosen, desktop"> | <img src="img/phone/w01-04-area-chosen.webp" width="230" alt="w01-04-area-chosen, phone width"> |

## Outside Bengaluru

### Step 5

- **Do:** In a town near Bengaluru, such as Hosur, press the area chip and "Use current location".
- **See:** "… currently covers Bengaluru." and "The nearest area we serve is …, about … km away.", with "Search near …". Searching from where you are still works.
- **Address:** `/en` · **As:** traveller · **Picture:** `w01-19-outside-bengaluru`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w01-19-outside-bengaluru.webp" width="620" alt="w01-19-outside-bengaluru, desktop"> | <img src="img/phone/w01-19-outside-bengaluru.webp" width="230" alt="w01-19-outside-bengaluru, phone width"> |

### Step 6

- **Do:** Press "Search near …".
- **See:** The chip names that area, as if it had been picked, and the notice is gone.
- **Address:** `/en` · **As:** traveller · **Picture:** `w01-20-nearest-served`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w01-20-nearest-served.webp" width="620" alt="w01-20-nearest-served, desktop"> | <img src="img/phone/w01-20-nearest-served.webp" width="230" alt="w01-20-nearest-served, phone width"> |

## Categories

### Step 7

- **Do:** Press the "Home services" tile.
- **See:** One group's categories, each a link.
- **Address:** `/en/categories?cluster=HOME_SERVICES` · **As:** visitor · **Picture:** `w01-05-cluster`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w01-05-cluster.webp" width="620" alt="w01-05-cluster, desktop"> | <img src="img/phone/w01-05-cluster.webp" width="230" alt="w01-05-cluster, phone width"> |

### Step 8

- **Do:** Go back and press "All categories".
- **See:** Every group with its categories, and a box to search them.
- **Address:** `/en/categories` · **As:** visitor · **Picture:** `w01-06-all-categories`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w01-06-all-categories.webp" width="620" alt="w01-06-all-categories, desktop"> | <img src="img/phone/w01-06-all-categories.webp" width="230" alt="w01-06-all-categories, phone width"> |

### Step 9

- **Do:** Open "Home services", then "Carpentry".
- **See:** The results page for a category with no business yet: "No matches within 10 km", "Widen search to 20 km" and "Browse categories".
- **Address:** `/en/search?lat=…&lon=…&categoryId={id}` · **As:** visitor · **Picture:** `w01-07-category-empty`
- **Known problems:** [UX-21](ux-review.md#ux-21)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w01-07-category-empty.webp" width="620" alt="w01-07-category-empty, desktop"> | <img src="img/phone/w01-07-category-empty.webp" width="230" alt="w01-07-category-empty, phone width"> |

## A search that finds nothing

### Step 10

- **Do:** On the home page type `fan` in the search box.
- **See:** Suggestions open under the box, in groups: Categories, Products, Places.
- **Address:** `/en` · **As:** visitor · **Picture:** `w01-08-suggestions`
- **Known problems:** [UX-17](ux-review.md#ux-17)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w01-08-suggestions.webp" width="620" alt="w01-08-suggestions, desktop"> | <img src="img/phone/w01-08-suggestions.webp" width="230" alt="w01-08-suggestions, phone width"> |

### Step 11

- **Do:** Change it to `havells fan` and press Search.
- **See:** "No matches within 50 km", with what to try next.
- **Address:** `/en/search?q=havells+fan&lat=…&lon=…` · **As:** visitor · **Picture:** `w01-09-no-results`
- **Known problems:** [UX-21](ux-review.md#ux-21)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w01-09-no-results.webp" width="620" alt="w01-09-no-results, desktop"> | <img src="img/phone/w01-09-no-results.webp" width="230" alt="w01-09-no-results, phone width"> |

## The legal pages

### Step 12

- **Do:** Press "Privacy Notice" at the foot of the page.
- **See:** The Privacy Notice, marked "Draft: legal review pending". The logo leads back to the home page.
- **Address:** `/en/legal/privacy` · **As:** visitor · **Picture:** `w01-10-privacy`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w01-10-privacy.webp" width="620" alt="w01-10-privacy, desktop"> | <img src="img/phone/w01-10-privacy.webp" width="230" alt="w01-10-privacy, phone width"> |

### Step 13

- **Do:** Press "Terms of Use" at the foot of the page.
- **See:** The Terms of Use, marked as a draft.
- **Address:** `/en/legal/terms` · **As:** visitor · **Picture:** `w01-11-terms`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w01-11-terms.webp" width="620" alt="w01-11-terms, desktop"> | <img src="img/phone/w01-11-terms.webp" width="230" alt="w01-11-terms, phone width"> |

### Step 14

- **Do:** Press "Grievance Officer" at the foot of the page.
- **See:** Who to complain to and by when they answer. The officer's name is still "To be appointed".
- **Address:** `/en/legal/grievance-officer` · **As:** visitor · **Picture:** `w01-12-grievance-officer`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w01-12-grievance-officer.webp" width="620" alt="w01-12-grievance-officer, desktop"> | <img src="img/phone/w01-12-grievance-officer.webp" width="230" alt="w01-12-grievance-officer, phone width"> |

## A complaint

### Step 15

- **Do:** Press "Raise or check a grievance" at the foot of the page.
- **See:** Two forms on one page: "Raise a grievance" and "Check a ticket".
- **Address:** `/en/grievance` · **As:** visitor · **Picture:** `w01-13-grievance-form`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w01-13-grievance-form.webp" width="620" alt="w01-13-grievance-form, desktop"> | <img src="img/phone/w01-13-grievance-form.webp" width="230" alt="w01-13-grievance-form, phone width"> |

### Step 16

- **Do:** Press Send with nothing filled in.
- **See:** A red message under each thing that is missing: what it is about, what happened, and how we can reply.
- **Address:** `/en/grievance` · **As:** visitor · **Picture:** `w01-14-grievance-errors`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w01-14-grievance-errors.webp" width="620" alt="w01-14-grievance-errors, desktop"> | <img src="img/phone/w01-14-grievance-errors.webp" width="230" alt="w01-14-grievance-errors, phone width"> |

### Step 17

- **Do:** Choose "Something else", write what happened, give an email, press Send.
- **See:** "We have your complaint", a ticket number such as `GRV-8F8X3YVK`, and the two dates by which it is acknowledged and resolved.
- **Address:** `/en/grievance` · **As:** visitor · **Picture:** `w01-15-grievance-sent`
- **Known problems:** [UX-29](ux-review.md#ux-29)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w01-15-grievance-sent.webp" width="620" alt="w01-15-grievance-sent, desktop"> | <img src="img/phone/w01-15-grievance-sent.webp" width="230" alt="w01-15-grievance-sent, phone width"> |

### Step 18

- **Do:** Type the ticket number and the same email under "Check a ticket", press Check.
- **See:** The ticket's status, what it is about, and the date an answer is due.
- **Address:** `/en/grievance` · **As:** visitor · **Picture:** `w01-16-grievance-status`
- **Known problems:** [UX-29](ux-review.md#ux-29)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w01-16-grievance-status.webp" width="620" alt="w01-16-grievance-status, desktop"> | <img src="img/phone/w01-16-grievance-status.webp" width="230" alt="w01-16-grievance-status, phone width"> |

## Wrong addresses

### Step 19

- **Do:** Open an address that doesn't exist, such as `/en/nothing-here`.
- **See:** "We can't find this page" with a link to search.
- **Address:** `/en/no-such-page` · **As:** visitor · **Picture:** `w01-17-not-found`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w01-17-not-found.webp" width="620" alt="w01-17-not-found, desktop"> | <img src="img/phone/w01-17-not-found.webp" width="230" alt="w01-17-not-found, phone width"> |

## For a shop or a service

### Step 20

- **Do:** Press "For businesses" in the header.
- **See:** "List your shop or service for free": for businesses in Bengaluru, four promises, four steps to start with the documents we take, who can join and who can't yet, and "List your business".
- **Address:** `/en/for-business` · **As:** visitor · **Picture:** `w01-18-for-businesses`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w01-18-for-businesses.webp" width="620" alt="w01-18-for-businesses, desktop"> | <img src="img/phone/w01-18-for-businesses.webp" width="230" alt="w01-18-for-businesses, phone width"> |
