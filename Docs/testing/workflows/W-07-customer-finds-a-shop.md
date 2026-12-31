<!-- Written by tools/build-pages.mjs from tools/journeys/w07.txt and the pictures in img/. Change those and run it again; don't edit this page. -->

# W-07 · A customer finds a shop

The customer's whole path: location, search, filters, the pages of a product, a shop, a service, a rental and a PG, signing in to call, reporting a wrong price, her data, and signing out.

- **Who:** Asha, a customer near Jayanagar (mobile 99999 00011). A guest until she wants to call.
- **Before:** W-06: four businesses are published, with products, a service, a rental and a room.
- **Script that takes the pictures:** `Docs/testing/workflows/tools/07-customer-finds-a-shop.mjs`

[All journeys](README.md) · [What the review found](ux-review.md)

## Location and search

### Step 1

- **Do:** Open the home page, press the area chip, then "Use current location", and allow it.
- **See:** The chip says "Current location". "Nearby" shows the verified businesses within 10 km, in a row that scrolls sideways: the area, the distance (none for one that comes to you) and whether it is open.
- **Address:** `/en` · **As:** asha · **Picture:** `w07-01-home-located`
- **Known problems:** [UX-16](ux-review.md#ux-16)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w07-01-home-located.webp" width="620" alt="w07-01-home-located, desktop"> | <img src="img/phone/w07-01-home-located.webp" width="230" alt="w07-01-home-located, phone width"> |

### Step 2

- **Do:** Type `hav` in the search box.
- **See:** Suggestions: Categories, Products ("Havells"), Places.
- **Address:** `/en` · **As:** asha · **Picture:** `w07-02-suggestions`
- **Known problems:** [UX-17](ux-review.md#ux-17)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w07-02-suggestions.webp" width="620" alt="w07-02-suggestions, desktop"> | <img src="img/phone/w07-02-suggestions.webp" width="230" alt="w07-02-suggestions, phone width"> |

### Step 3

- **Do:** Type `havells fan` and press Search.
- **See:** One result under "Confirmed by providers": the product, ₹2,499, the shop, area and distance, stock, "Closed now", "Provider confirmed", "Verified business", "Sign in to call", Directions. Above it: "Showing results within 50 km — few matches nearby".
- **Address:** `/en/search?q=havells+fan` · **As:** asha · **Picture:** `w07-03-results`
- **Known problems:** [UX-18](ux-review.md#ux-18), [UX-19](ux-review.md#ux-19), [UX-23](ux-review.md#ux-23)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w07-03-results.webp" width="620" alt="w07-03-results, desktop"> | <img src="img/phone/w07-03-results.webp" width="230" alt="w07-03-results, phone width"> |

### Step 4

- **Do:** On a phone, press Filters.
- **See:** Filters open as a sheet from the bottom: distance, sort, show only, price, price type, rating; "Clear all" and "Show results".
- **Address:** `/en/search?q=havells+fan` · **As:** asha · **Picture:** `w07-04-filters-phone`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| Only a phone-width window has this. | <img src="img/phone/w07-04-filters-phone.webp" width="230" alt="w07-04-filters-phone, phone width"> |

### Step 5

- **Do:** Choose 20 km, "Verified businesses only" and "Fixed price", press "Show results".
- **See:** The chosen filters as chips with ×; "That is everything within 20 km." and "Widen search to 50 km".
- **Address:** `/en/search?q=havells+fan&r=20&priceType=FIXED&verifiedOnly=true` · **As:** asha · **Picture:** `w07-05-filters-applied`
- **Known problems:** [UX-20](ux-review.md#ux-20)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w07-05-filters-applied.webp" width="620" alt="w07-05-filters-applied, desktop"> | <img src="img/phone/w07-05-filters-applied.webp" width="230" alt="w07-05-filters-applied, phone width"> |

### Step 6

- **Do:** Search for `fan`.
- **See:** The same product; the 20 km filter is still on.
- **Address:** `/en/search?q=fan&r=20` · **As:** asha · **Picture:** `w07-06-results-category-word`
- **Known problems:** [UX-20](ux-review.md#ux-20)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w07-06-results-category-word.webp" width="620" alt="w07-06-results-category-word, desktop"> | <img src="img/phone/w07-06-results-category-word.webp" width="230" alt="w07-06-results-category-word, phone width"> |

### Step 7

- **Do:** On the home page type `wire in jayanagar`, without searching yet.
- **See:** Under the box: "In Jayanagar · Use my location instead". The search would start from Jayanagar; the button searches from your own place.
- **Address:** `/en` · **As:** asha · **Picture:** `w07-07-typed-place`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w07-07-typed-place.webp" width="620" alt="w07-07-typed-place, desktop"> | <img src="img/phone/w07-07-typed-place.webp" width="230" alt="w07-07-typed-place, phone width"> |

## Other kinds of result

### Step 8

- **Do:** Clear the filters and search for `plumber`.
- **See:** The plumber first, under "Businesses and services": "Serves your area", no address, no distance, no Directions. Then its "Tap and pipe leak repair", "Starting at ₹300 / visit", under "Related results", as its name doesn't say plumber.
- **Address:** `/en/search?q=plumber` · **As:** asha · **Picture:** `w07-10-results-service`
- **Known problems:** [UX-19](ux-review.md#ux-19)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w07-10-results-service.webp" width="620" alt="w07-10-results-service, desktop"> | <img src="img/phone/w07-10-results-service.webp" width="230" alt="w07-10-results-service, phone width"> |

### Step 9

- **Do:** Search for `scooter on rent`.
- **See:** "₹450 / day", "Available now", "At least 1 day · Bring a driving licence and ID proof".
- **Address:** `/en/search?q=scooter+on+rent` · **As:** asha · **Picture:** `w07-11-results-rental`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w07-11-results-rental.webp" width="620" alt="w07-11-results-rental, desktop"> | <img src="img/phone/w07-11-results-rental.webp" width="230" alt="w07-11-results-rental, phone width"> |

### Step 10

- **Do:** Search for `house for rent`.
- **See:** "Showing PGs, hostels and service apartments. PeekNear doesn't list single houses or rooms." Then the PG, and its room under "Related results": "Women only", "Call for the address".
- **Address:** `/en/search?q=house+for+rent` · **As:** asha · **Picture:** `w07-12-results-house`
- **Known problems:** [UX-26](ux-review.md#ux-26)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w07-12-results-house.webp" width="620" alt="w07-12-results-house, desktop"> | <img src="img/phone/w07-12-results-house.webp" width="230" alt="w07-12-results-house, phone width"> |

### Step 11

- **Do:** Search for `wire in jayanagar`.
- **See:** "Near Jayanagar, from your search" with "Use my location instead".
- **Address:** `/en/search?q=wire+in+jayanagar` · **As:** asha · **Picture:** `w07-13-results-place-in-query`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w07-13-results-place-in-query.webp" width="620" alt="w07-13-results-place-in-query, desktop"> | <img src="img/phone/w07-13-results-place-in-query.webp" width="230" alt="w07-13-results-place-in-query, phone width"> |

### Step 12

- **Do:** Search for `xyzzy gadget`.
- **See:** "No matches within 50 km" and "Browse categories".
- **Address:** `/en/search?q=xyzzy+gadget` · **As:** asha · **Picture:** `w07-14-results-none`
- **Known problems:** [UX-21](ux-review.md#ux-21)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w07-14-results-none.webp" width="620" alt="w07-14-results-none, desktop"> | <img src="img/phone/w07-14-results-none.webp" width="230" alt="w07-14-results-none, phone width"> |

### Step 13

- **Do:** Search for `best electrical shop`.
- **See:** "Nothing found for “best electrical shop”. Showing results for “electrical shop”.": no listing says "best", so the search was made again without it. A misspelt word is corrected the same way.
- **Address:** `/en/search?q=best+electrical+shop` · **As:** asha · **Picture:** `w07-15-results-other-words`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w07-15-results-other-words.webp" width="620" alt="w07-15-results-other-words, desktop"> | <img src="img/phone/w07-15-results-other-words.webp" width="230" alt="w07-15-results-other-words, phone width"> |

### Step 14

- **Do:** Search for `electrical shop`.
- **See:** The shop itself, not its products one by one. Where shops and products of others are both found, the shops come first.
- **Address:** `/en/search?q=electrical+shop` · **As:** asha · **Picture:** `w07-16-results-shop`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w07-16-results-shop.webp" width="620" alt="w07-16-results-shop, desktop"> | <img src="img/phone/w07-16-results-shop.webp" width="230" alt="w07-16-results-shop, phone width"> |

## The pages

### Step 15

- **Do:** Search for `havells fan` and press the product's name.
- **See:** The product: price and when it was confirmed, MRP, stock, "Sold by", the shop's status, "Sign in to call", Directions, description, "Report wrong info".
- **Address:** `/en/b/sri-balaji-electricals-{id}/o/havells-pacer-ceiling-fan-1200-mm-{id}` · **As:** asha · **Picture:** `w07-20-product-page`
- **Known problems:** [UX-22](ux-review.md#ux-22)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w07-20-product-page.webp" width="620" alt="w07-20-product-page, desktop"> | <img src="img/phone/w07-20-product-page.webp" width="230" alt="w07-20-product-page, phone width"> |

### Step 16

- **Do:** Press the shop's name under "Sold by".
- **See:** The shop: name, branch, categories, "Verified business", status, address, products, opening hours, holidays. No phone number for a guest.
- **Address:** `/en/b/sri-balaji-electricals-{id}` · **As:** asha · **Picture:** `w07-21-shop-page`
- **Known problems:** [UX-22](ux-review.md#ux-22), [UX-24](ux-review.md#ux-24)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w07-21-shop-page.webp" width="620" alt="w07-21-shop-page, desktop"> | <img src="img/phone/w07-21-shop-page.webp" width="230" alt="w07-21-shop-page, phone width"> |

### Step 17

- **Do:** On a phone, press "Show all days".
- **See:** The whole week, with today in bold.
- **Address:** `/en/b/sri-balaji-electricals-{id}` · **As:** asha · **Picture:** `w07-22-shop-hours-open`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| Only a phone-width window has this. | <img src="img/phone/w07-22-shop-hours-open.webp" width="230" alt="w07-22-shop-hours-open, phone width"> |

### Step 18

- **Do:** Search for `plumber` and open "Meena Home Plumbing".
- **See:** "Serves: Jayanagar 9th Block. Up to about 8 km away": no address and no Directions. "Emergency service: Every day: Open 24 hours".
- **Address:** `/en/b/meena-home-plumbing-{id}` · **As:** asha · **Picture:** `w07-30-service-page`
- **Known problems:** [UX-24](ux-review.md#ux-24)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w07-30-service-page.webp" width="620" alt="w07-30-service-page, desktop"> | <img src="img/phone/w07-30-service-page.webp" width="230" alt="w07-30-service-page, phone width"> |

### Step 19

- **Do:** Search for `scooter on rent` and open "City Bike Rentals".
- **See:** The rental shop, with the scooter "Available now".
- **Address:** `/en/b/city-bike-rentals-{id}` · **As:** asha · **Picture:** `w07-31-rental-page`
- **Known problems:** [UX-24](ux-review.md#ux-24)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w07-31-rental-page.webp" width="620" alt="w07-31-rental-page, desktop"> | <img src="img/phone/w07-31-rental-page.webp" width="230" alt="w07-31-rental-page, phone width"> |

### Step 20

- **Do:** Search for `house for rent` and open "Green Nest PG".
- **See:** "Rooms", "Women only", "In Jayanagar 3rd Block. Call for the address."
- **Address:** `/en/b/green-nest-pg-{id}` · **As:** asha · **Picture:** `w07-32-pg-page`
- **Known problems:** [UX-24](ux-review.md#ux-24), [UX-26](ux-review.md#ux-26)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w07-32-pg-page.webp" width="620" alt="w07-32-pg-page, desktop"> | <img src="img/phone/w07-32-pg-page.webp" width="230" alt="w07-32-pg-page, phone width"> |

### Step 21

- **Do:** Press the room's name.
- **See:** The room: rent for one person, "Staying here" (sharing, included, shortest stay, deposit), "Run by".
- **Address:** `/en/b/green-nest-pg-{id}/o/double-sharing-room-with-food-{id}` · **As:** asha · **Picture:** `w07-33-room-page`
- **Known problems:** [UX-25](ux-review.md#ux-25)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w07-33-room-page.webp" width="620" alt="w07-33-room-page, desktop"> | <img src="img/phone/w07-33-room-page.webp" width="230" alt="w07-33-room-page, phone width"> |

## Signing in to call

### Step 22

- **Do:** On the results for `havells fan`, press "Sign in to call".
- **See:** Sign-in opens over the results and names the shop.
- **Address:** `/en/search?q=havells+fan` · **As:** asha · **Picture:** `w07-40-sign-in-to-call`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w07-40-sign-in-to-call.webp" width="620" alt="w07-40-sign-in-to-call, desktop"> | <img src="img/phone/w07-40-sign-in-to-call.webp" width="230" alt="w07-40-sign-in-to-call, phone width"> |

### Step 23

- **Do:** Type the number, tick only the first box, press "Send code".
- **See:** "You need to be 18 or older to create an account. You can still search and browse." and "Continue browsing".
- **Address:** `/en/search?q=havells+fan` · **As:** asha · **Picture:** `w07-41-sign-in-under-18`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w07-41-sign-in-under-18.webp" width="620" alt="w07-41-sign-in-under-18, desktop"> | <img src="img/phone/w07-41-sign-in-under-18.webp" width="230" alt="w07-41-sign-in-under-18, phone width"> |

### Step 24

- **Do:** Tick "I am 18 or older" and press "Send code".
- **See:** The code step, still over the results.
- **Address:** `/en/search?q=havells+fan` · **As:** asha · **Picture:** `w07-42-sign-in-code`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w07-42-sign-in-code.webp" width="620" alt="w07-42-sign-in-code, desktop"> | <img src="img/phone/w07-42-sign-in-code.webp" width="230" alt="w07-42-sign-in-code, phone width"> |

### Step 25

- **Do:** Type the code.
- **See:** Signed in, on the shop's page: "Call +91 98450 12345", WhatsApp, Directions. On a phone the dialler opens.
- **Address:** `/en/b/sri-balaji-electricals-{id}` · **As:** asha · **Picture:** `w07-43-signed-in-results`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w07-43-signed-in-results.webp" width="620" alt="w07-43-signed-in-results, desktop"> | <img src="img/phone/w07-43-signed-in-results.webp" width="230" alt="w07-43-signed-in-results, phone width"> |

### Step 26

- **Do:** Open the shop's page again.
- **See:** The same, signed in: the header says "Account".
- **Address:** `/en/b/sri-balaji-electricals-{id}` · **As:** asha · **Picture:** `w07-50-shop-signed-in`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w07-50-shop-signed-in.webp" width="620" alt="w07-50-shop-signed-in, desktop"> | <img src="img/phone/w07-50-shop-signed-in.webp" width="230" alt="w07-50-shop-signed-in, phone width"> |

## Reporting wrong information

### Step 27

- **Do:** On the shop's page press "Report wrong info".
- **See:** "What is wrong?": the phone number, the address, the opening hours, it has closed for good, this may be a fraud, something else.
- **Address:** `/en/b/sri-balaji-electricals-{id}/report` · **As:** asha · **Picture:** `w07-51-report-shop-form`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w07-51-report-shop-form.webp" width="620" alt="w07-51-report-shop-form, desktop"> | <img src="img/phone/w07-51-report-shop-form.webp" width="230" alt="w07-51-report-shop-form, phone width"> |

### Step 28

- **Do:** Open a product, press "Report wrong info", and press "Send report" with nothing chosen.
- **See:** "Choose what is wrong." in red under the choices. For an item they are the price, it isn't sold here, a fraud, something else.
- **Address:** `/en/b/sri-balaji-electricals-{id}/o/havells-pacer-ceiling-fan-1200-mm-{id}/report` · **As:** asha · **Picture:** `w07-52-report-nothing-chosen`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w07-52-report-nothing-chosen.webp" width="620" alt="w07-52-report-nothing-chosen, desktop"> | <img src="img/phone/w07-52-report-nothing-chosen.webp" width="230" alt="w07-52-report-nothing-chosen, phone width"> |

### Step 29

- **Do:** Choose "The price" and type what it should be.
- **See:** "The shop is told what is wrong, and never who said it."
- **Address:** `/en/b/sri-balaji-electricals-{id}/o/havells-pacer-ceiling-fan-1200-mm-{id}/report` · **As:** asha · **Picture:** `w07-53-report-price`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w07-53-report-price.webp" width="620" alt="w07-53-report-price, desktop"> | <img src="img/phone/w07-53-report-price.webp" width="230" alt="w07-53-report-price, phone width"> |

### Step 30

- **Do:** Press "Send report".
- **See:** "Thank you. We asked the shop to check the price. If it doesn't answer in 3 days, our team looks at it."
- **Address:** `/en/b/sri-balaji-electricals-{id}/o/havells-pacer-ceiling-fan-1200-mm-{id}/report` · **As:** asha · **Picture:** `w07-54-report-sent`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w07-54-report-sent.webp" width="620" alt="w07-54-report-sent, desktop"> | <img src="img/phone/w07-54-report-sent.webp" width="230" alt="w07-54-report-sent, phone width"> |

## The account

### Step 31

- **Do:** On the home page press "Account".
- **See:** "Signed in as" and her number, masked; "Your data", "Sign out", "Sign out of all devices".
- **Address:** `/en` · **As:** asha · **Picture:** `w07-60-account-menu`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w07-60-account-menu.webp" width="620" alt="w07-60-account-menu, desktop"> | <img src="img/phone/w07-60-account-menu.webp" width="230" alt="w07-60-account-menu, phone width"> |

### Step 32

- **Do:** Press "Your data".
- **See:** "Download your data" and "Delete your account".
- **Address:** `/en/account` · **As:** asha · **Picture:** `w07-61-account-page`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w07-61-account-page.webp" width="620" alt="w07-61-account-page, desktop"> | <img src="img/phone/w07-61-account-page.webp" width="230" alt="w07-61-account-page, phone width"> |

### Step 33

- **Do:** Press "Get my data".
- **See:** "Confirm it's you": a fresh code is sent.
- **Address:** `/en/account` · **As:** asha · **Picture:** `w07-62-data-confirm`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w07-62-data-confirm.webp" width="620" alt="w07-62-data-confirm, desktop"> | <img src="img/phone/w07-62-data-confirm.webp" width="230" alt="w07-62-data-confirm, phone width"> |

### Step 34

- **Do:** Type the code.
- **See:** "Your file is ready until …" and Download.
- **Address:** `/en/account` · **As:** asha · **Picture:** `w07-63-data-ready`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w07-63-data-ready.webp" width="620" alt="w07-63-data-ready, desktop"> | <img src="img/phone/w07-63-data-ready.webp" width="230" alt="w07-63-data-ready, phone width"> |

### Step 35

- **Do:** Open the home page.
- **See:** "Your recent searches", each with an × that removes that one alone, and "Clear recent searches" for all.
- **Address:** `/en` · **As:** asha · **Picture:** `w07-70-home-recent-searches`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w07-70-home-recent-searches.webp" width="620" alt="w07-70-home-recent-searches, desktop"> | <img src="img/phone/w07-70-home-recent-searches.webp" width="230" alt="w07-70-home-recent-searches, phone width"> |

### Step 36

- **Do:** Press a recent search, open the product, press "Back to results".
- **See:** The same list as before; the card now says "Call".
- **Address:** `/en/search?q=fan` · **As:** asha · **Picture:** `w07-71-back-to-results`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w07-71-back-to-results.webp" width="620" alt="w07-71-back-to-results, desktop"> | <img src="img/phone/w07-71-back-to-results.webp" width="230" alt="w07-71-back-to-results, phone width"> |

### Step 37

- **Do:** Press "Account", then "Sign out".
- **See:** A guest again, on the same page. The area chosen before is forgotten, as others may use this computer: the chip says "Choose your area", or the approximate one.
- **Address:** `/en/search?q=fan` · **As:** asha · **Picture:** `w07-72-signed-out`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w07-72-signed-out.webp" width="620" alt="w07-72-signed-out, desktop"> | <img src="img/phone/w07-72-signed-out.webp" width="230" alt="w07-72-signed-out, phone width"> |
