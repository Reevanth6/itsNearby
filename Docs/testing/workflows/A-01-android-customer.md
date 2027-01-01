<!-- Written by tools/build-pages.mjs from tools/journeys/a01.txt and the pictures in img/. Change those and run it again; don't edit this page. -->

# A-01 · Android: a customer

The customer's path in the Android app. The pictures are drawn by the app's own code in Flutter's test engine at a phone's size, against the same API as the web journeys.

- **Who:** A guest on an Android phone, who signs in as Divya (mobile 99999 00012) to call.
- **Before:** W-01 to W-10 on the same data.
- **Script that takes the pictures:** `mobile/tool/walkthrough/customer_walk_test.dart`

[All journeys](README.md) · [What the review found](ux-review.md)

## Start and categories

### Step 1

- **Do:** Open the app.
- **See:** "Find products, shops and services near you in Bengaluru", the search box, "Approximate area: …" from the network with "Change area", "Nearby" with verified businesses of that area (or a line that says there are none yet), eight category tiles, "Sign in" at the top.
- **Picture:** `a01-01-home`
- **Known problems:** [UX-54](ux-review.md#ux-54)

<img src="img/android/a01-01-home.webp" width="300" alt="a01-01-home">

### Step 2

- **Do:** Press "Change area".
- **See:** "Choose your area": "Use current location" and "Search for an area".
- **Picture:** `a01-02-area-picker`

<img src="img/android/a01-02-area-picker.webp" width="300" alt="a01-02-area-picker">

### Step 3

- **Do:** Press "Use current location" and allow it.
- **See:** Home again; the line under the box says "Current location", and "Nearby" shows the verified businesses around it.
- **Picture:** `a01-03-area-current`
- **Known problems:** [UX-16](ux-review.md#ux-16)

<img src="img/android/a01-03-area-current.webp" width="300" alt="a01-03-area-current">

### Step 4

- **Do:** Press "All categories".
- **See:** Every group, and a box to search them.
- **Picture:** `a01-04-all-categories`

<img src="img/android/a01-04-all-categories.webp" width="300" alt="a01-04-all-categories">

### Step 5

- **Do:** Press "Home services".
- **See:** The group's categories.
- **Picture:** `a01-05-category-group`

<img src="img/android/a01-05-category-group.webp" width="300" alt="a01-05-category-group">

### Step 6

- **Do:** Press "Plumbing".
- **See:** Results for the category: its name and how many there are, Filters with the quick choices, the service and the business.
- **Picture:** `a01-06-category-results`
- **Known problems:** [UX-55](ux-review.md#ux-55), [UX-18](ux-review.md#ux-18)

<img src="img/android/a01-06-category-results.webp" width="300" alt="a01-06-category-results">

## Search

### Step 7

- **Do:** Go back to the home screen and press the search box.
- **See:** The search screen with the categories to start from, and the recent searches once there are some.
- **Picture:** `a01-10-search-empty`
- **Known problems:** [UX-54](ux-review.md#ux-54)

<img src="img/android/a01-10-search-empty.webp" width="300" alt="a01-10-search-empty">

### Step 8

- **Do:** Type `hav`.
- **See:** Suggestions: Categories, Products, Places.
- **Picture:** `a01-11-search-suggestions`
- **Known problems:** [UX-17](ux-review.md#ux-17)

<img src="img/android/a01-11-search-suggestions.webp" width="300" alt="a01-11-search-suggestions">

### Step 9

- **Do:** Type `havells fan` and search.
- **See:** "1 result within … km", and the result with its price, stock, whether the shop is open, the shop, its area and distance, "Sign in to call", Directions.
- **Picture:** `a01-12-results`
- **Known problems:** [UX-55](ux-review.md#ux-55)

<img src="img/android/a01-12-results.webp" width="300" alt="a01-12-results">

### Step 10

- **Do:** Press "Open now".
- **See:** The button turns dark and "Filters" says "(1)"; only businesses open at this moment are left. A second press takes it off.
- **Picture:** `a01-17-results-open-now`
- **Known problems:** [UX-55](ux-review.md#ux-55)

<img src="img/android/a01-17-results-open-now.webp" width="300" alt="a01-17-results-open-now">

### Step 11

- **Do:** Press Filters.
- **See:** A sheet: distance, sort, price type, price range, rating, open now, verified only, "Apply filters", "Clear all".
- **Picture:** `a01-13-filters`
- **Known problems:** [UX-55](ux-review.md#ux-55)

<img src="img/android/a01-13-filters.webp" width="300" alt="a01-13-filters">

## A product and a shop

### Step 12

- **Do:** Press the product.
- **See:** The product: price, stock, "Sold by", the shop's status, description.
- **Picture:** `a01-14-product`

<img src="img/android/a01-14-product.webp" width="300" alt="a01-14-product">

### Step 13

- **Do:** Press the shop's name.
- **See:** The shop: its status and address, "Sign in to call", Directions and "Website", products. The business's name is the title, with the branch under it.
- **Picture:** `a01-15-shop`

<img src="img/android/a01-15-shop.webp" width="300" alt="a01-15-shop">

### Step 14

- **Do:** Scroll down.
- **See:** Opening hours for the week, holidays, "Report wrong info".
- **Picture:** `a01-16-shop-lower`

<img src="img/android/a01-16-shop-lower.webp" width="300" alt="a01-16-shop-lower">

## Signing in to call

### Step 15

- **Do:** Press "Sign in to call".
- **See:** Sign-in slides up over the results: "Sign in to call" and the shop's name, +91 and the number, the two ticks.
- **Picture:** `a01-20-sign-in`

<img src="img/android/a01-20-sign-in.webp" width="300" alt="a01-20-sign-in">

### Step 16

- **Do:** Type the number and press "Send code" without the ticks.
- **See:** "Accept the Terms of Use and the Privacy Notice to continue." in red at the tick.
- **Picture:** `a01-21-sign-in-refused`

<img src="img/android/a01-21-sign-in-refused.webp" width="300" alt="a01-21-sign-in-refused">

### Step 17

- **Do:** Tick both and press "Send code".
- **See:** The code step: six boxes, "Resend code in 30 s", "Change number".
- **Picture:** `a01-22-code`

<img src="img/android/a01-22-code.webp" width="300" alt="a01-22-code">

### Step 18

- **Do:** Type `000000` and press "Verify and sign in".
- **See:** "Incorrect code. 4 attempts left."
- **Picture:** `a01-23-code-wrong`

<img src="img/android/a01-23-code-wrong.webp" width="300" alt="a01-23-code-wrong">

### Step 19

- **Do:** Type the right code.
- **See:** Back on the results: the button now says "Call".
- **Picture:** `a01-24-signed-in-results`

<img src="img/android/a01-24-signed-in-results.webp" width="300" alt="a01-24-signed-in-results">

### Step 20

- **Do:** Open the shop.
- **See:** "Call +91 98450 12345", WhatsApp, Directions, and "Website", which opens in the phone's browser.
- **Picture:** `a01-25-shop-signed-in`

<img src="img/android/a01-25-shop-signed-in.webp" width="300" alt="a01-25-shop-signed-in">

## Reporting wrong information

### Step 21

- **Do:** Press "Report wrong info".
- **See:** "What is wrong?" with the six choices.
- **Picture:** `a01-26-report`

<img src="img/android/a01-26-report.webp" width="300" alt="a01-26-report">

### Step 22

- **Do:** Choose "The opening hours".
- **See:** "What should it be? (optional)" and "The shop is told what is wrong, and never who said it."
- **Picture:** `a01-27-report-chosen`

<img src="img/android/a01-27-report-chosen.webp" width="300" alt="a01-27-report-chosen">

### Step 23

- **Do:** Press "Send report".
- **See:** "Thank you. We asked the shop to check its opening hours."
- **Picture:** `a01-28-report-sent`

<img src="img/android/a01-28-report-sent.webp" width="300" alt="a01-28-report-sent">

## A service, a rental, a PG

### Step 24

- **Do:** Search for `plumber`.
- **See:** The plumber, "Serves your area", no Directions; under "Related results", its service.
- **Picture:** `a01-30-results-service`

<img src="img/android/a01-30-results-service.webp" width="300" alt="a01-30-results-service">

### Step 25

- **Do:** Press the service.
- **See:** "Provided by", with the area and no address.
- **Picture:** `a01-31-service`

<img src="img/android/a01-31-service.webp" width="300" alt="a01-31-service">

### Step 26

- **Do:** Search for `scooter on rent`.
- **See:** "₹450 / day", "Available now", what to bring.
- **Picture:** `a01-32-results-rental`

<img src="img/android/a01-32-results-rental.webp" width="300" alt="a01-32-results-rental">

### Step 27

- **Do:** Search for `pg`.
- **See:** The PG; under "Related results", its room: "Women only", "Call for the address".
- **Picture:** `a01-33-results-pg`
- **Known problems:** [UX-26](ux-review.md#ux-26)

<img src="img/android/a01-33-results-pg.webp" width="300" alt="a01-33-results-pg">

### Step 28

- **Do:** Press the PG.
- **See:** "Rooms", "In Jayanagar 3rd Block. Call for the address."
- **Picture:** `a01-34-pg-shop`

<img src="img/android/a01-34-pg-shop.webp" width="300" alt="a01-34-pg-shop">

### Step 29

- **Do:** Search for `xyzzy gadget`.
- **See:** "No matches within 50 km" with "Change area" and "Browse categories".
- **Picture:** `a01-35-results-none`

<img src="img/android/a01-35-results-none.webp" width="300" alt="a01-35-results-none">

### Step 30

- **Do:** Search for `best electrical shop`.
- **See:** "Nothing found for “best electrical shop”. Showing results for “electrical shop”.": no listing says "best", so the search was made again without it.
- **Picture:** `a01-41-results-other-words`

<img src="img/android/a01-41-results-other-words.webp" width="300" alt="a01-41-results-other-words">

## A place in the words, and the recent searches

### Step 31

- **Do:** Press the search box and type `plumber in jp nagar`.
- **See:** "In JP Nagar" with "Use my location instead" above the suggestions: the search would start there.
- **Picture:** `a01-36-typed-place`

<img src="img/android/a01-36-typed-place.webp" width="300" alt="a01-36-typed-place">

### Step 32

- **Do:** Press "Use my location instead", then go back to the home screen.
- **See:** "Your recent searches" with the two searches, each with an × that removes it, and "Clear" beside the title.
- **Picture:** `a01-37-home-recent-searches`

<img src="img/android/a01-37-home-recent-searches.webp" width="300" alt="a01-37-home-recent-searches">

## Outside Bengaluru

### Step 33

- **Do:** In a town near Bengaluru, such as Hosur, press the area and "Use current location".
- **See:** "… currently covers Bengaluru." and "The nearest area we serve is …, about … km away.", with "Search near …".
- **Picture:** `a01-38-outside-bengaluru`

<img src="img/android/a01-38-outside-bengaluru.webp" width="300" alt="a01-38-outside-bengaluru">

### Step 34

- **Do:** Press "Search near …".
- **See:** The area is chosen as if it had been picked, and the notice is gone.
- **Picture:** `a01-39-nearest-served`

<img src="img/android/a01-39-nearest-served.webp" width="300" alt="a01-39-nearest-served">

## Legal

### Step 35

- **Do:** At the foot of the home screen press "Terms, privacy and grievances".
- **See:** Terms of Use, Privacy Notice, Grievance Officer, "Raise a grievance", "Check a ticket": each opens in the browser.
- **Picture:** `a01-40-legal`

<img src="img/android/a01-40-legal.webp" width="300" alt="a01-40-legal">
