<!-- Written by tools/build-pages.mjs from tools/journeys/w06.txt and the pictures in img/. Change those and run it again; don't edit this page. -->

# W-06 · Owners run the shop

The owner's daily work. Publishing a branch, the live status, products with price and stock, the QR standee, a new name, a website, closing; then the three other kinds of business: a home-visit service, a rental and a PG with its rooms.

- **Who:** Ravi (a shop with products), Meena (a plumber who visits homes), Imran (scooters on rent), Lakshmi (a PG for women).
- **Before:** W-05: all four businesses are verified, and Ravi's location is accepted.
- **Script that takes the pictures:** `Docs/testing/workflows/tools/06-owners-run-the-shop.mjs`

[All journeys](README.md) · [What the review found](ux-review.md)

## Publishing the branch

### Step 1

- **Do:** As Ravi, press "Branches".
- **See:** One branch: "Draft – not published", "Ready to publish".
- **Address:** `/provider/b/{id}/branches` · **As:** ravi · **Picture:** `w06-01-branches-draft`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w06-01-branches-draft.webp" width="620" alt="w06-01-branches-draft, desktop"> | <img src="img/phone/w06-01-branches-draft.webp" width="230" alt="w06-01-branches-draft, phone width"> |

### Step 2

- **Do:** Open the branch.
- **See:** "Before you publish": "Everything customers need is here."
- **Address:** `/provider/b/{id}/branches/{id}` · **As:** ravi · **Picture:** `w06-02-ready-to-publish`
- **Known problems:** [UX-06](ux-review.md#ux-06)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w06-02-ready-to-publish.webp" width="620" alt="w06-02-ready-to-publish, desktop"> | <img src="img/phone/w06-02-ready-to-publish.webp" width="230" alt="w06-02-ready-to-publish, phone width"> |

### Step 3

- **Do:** Press "Publish branch".
- **See:** "Now: Published. Customers can find this branch now." The QR standee can now be made, and "View public listing" stands under the links.
- **Address:** `/provider/b/{id}/branches/{id}` · **As:** ravi · **Picture:** `w06-03-published`
- **Known problems:** [UX-35](ux-review.md#ux-35)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w06-03-published.webp" width="620" alt="w06-03-published, desktop"> | <img src="img/phone/w06-03-published.webp" width="230" alt="w06-03-published, phone width"> |

### Step 4

- **Do:** Press "View public listing".
- **See:** The branch's page as customers see it, in a new tab. The owner's page stays open in the first.
- **Address:** `/en/b/sri-balaji-electricals-{id}` · **As:** ravi · **Picture:** `w06-04-public-listing`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w06-04-public-listing.webp" width="620" alt="w06-04-public-listing, desktop"> | <img src="img/phone/w06-04-public-listing.webp" width="230" alt="w06-04-public-listing, phone width"> |

## Live status

### Step 5

- **Do:** Press "Overview".
- **See:** Live status with Available, Busy, Unavailable; "Needs your attention"; "Products and services".
- **Address:** `/provider/b/{id}` · **As:** ravi · **Picture:** `w06-10-overview-today`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w06-10-overview-today.webp" width="620" alt="w06-10-overview-today, desktop"> | <img src="img/phone/w06-10-overview-today.webp" width="230" alt="w06-10-overview-today, phone width"> |

### Step 6

- **Do:** Press Busy.
- **See:** "Showing: Busy, until …" and "Customers now see “Busy” until …"; "Clear live status".
- **Address:** `/provider/b/{id}` · **As:** ravi · **Picture:** `w06-11-live-status-set`
- **Known problems:** [UX-37](ux-review.md#ux-37)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w06-11-live-status-set.webp" width="620" alt="w06-11-live-status-set, desktop"> | <img src="img/phone/w06-11-live-status-set.webp" width="230" alt="w06-11-live-status-set, phone width"> |

### Step 7

- **Do:** Open the branch and press "Live status".
- **See:** The same control on its own page.
- **Address:** `/provider/b/{id}/branches/{id}/status` · **As:** ravi · **Picture:** `w06-12-live-status-page`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w06-12-live-status-page.webp" width="620" alt="w06-12-live-status-page, desktop"> | <img src="img/phone/w06-12-live-status-page.webp" width="230" alt="w06-12-live-status-page, phone width"> |

### Step 8

- **Do:** Press Available.
- **See:** "Showing: Available, until …".
- **Address:** `/provider/b/{id}/branches/{id}/status` · **As:** ravi · **Picture:** `w06-13-live-status-available`
- **Known problems:** [UX-22](ux-review.md#ux-22)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w06-13-live-status-available.webp" width="620" alt="w06-13-live-status-available, desktop"> | <img src="img/phone/w06-13-live-status-available.webp" width="230" alt="w06-13-live-status-available, phone width"> |

### Step 9

- **Do:** Press "For how long".
- **See:** 1, 2, 4, 8, 12 and 24 hours, each with the time it ends ("tomorrow" when it does), and "Until closing" (not offered while the shop is closed). 4 hours is chosen.
- **Address:** `/provider/b/{id}/branches/{id}/status` · **As:** ravi · **Picture:** `w06-14-live-status-durations`
- **Known problems:** [UX-37](ux-review.md#ux-37)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w06-14-live-status-durations.webp" width="620" alt="w06-14-live-status-durations, desktop"> | <img src="img/phone/w06-14-live-status-durations.webp" width="230" alt="w06-14-live-status-durations, phone width"> |

## Products

### Step 10

- **Do:** Open the branch and press "Products and services".
- **See:** "No products or services here yet."
- **Address:** `/provider/b/{id}/branches/{id}/catalog` · **As:** ravi · **Picture:** `w06-20-catalog-empty`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w06-20-catalog-empty.webp" width="620" alt="w06-20-catalog-empty, desktop"> | <img src="img/phone/w06-20-catalog-empty.webp" width="230" alt="w06-20-catalog-empty, phone width"> |

### Step 11

- **Do:** Press "Add your first product or service".
- **See:** The category comes first: the business's own categories, or a search.
- **Address:** `/provider/b/{id}/branches/{id}/catalog/new` · **As:** ravi · **Picture:** `w06-21-offer-category`
- **Known problems:** [BUG-056](../../delivery/bugs.md)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w06-21-offer-category.webp" width="620" alt="w06-21-offer-category, desktop"> | <img src="img/phone/w06-21-offer-category.webp" width="230" alt="w06-21-offer-category, phone width"> |

### Step 12

- **Do:** Press "Fans".
- **See:** The form for a product: price, stock, name, description, brand and model, your own code, valid until.
- **Address:** `/provider/b/{id}/branches/{id}/catalog/new` · **As:** ravi · **Picture:** `w06-22-offer-form`
- **Known problems:** [UX-38](ux-review.md#ux-38), [UX-11](ux-review.md#ux-11)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w06-22-offer-form.webp" width="620" alt="w06-22-offer-form, desktop"> | <img src="img/phone/w06-22-offer-form.webp" width="230" alt="w06-22-offer-form, phone width"> |

### Step 13

- **Do:** Press "Save and publish" with nothing filled in.
- **See:** A red box "This wasn't saved. Fix 3 things:" and a red line at each of the three.
- **Address:** `/provider/b/{id}/branches/{id}/catalog/new` · **As:** ravi · **Picture:** `w06-23-offer-form-errors`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w06-23-offer-form-errors.webp" width="620" alt="w06-23-offer-form-errors, desktop"> | <img src="img/phone/w06-23-offer-form-errors.webp" width="230" alt="w06-23-offer-form-errors, phone width"> |

### Step 14

- **Do:** Choose "Fixed price", ₹2499, MRP ₹2890, "In stock"; name, description, brand and model.
- **See:** "Customers will see: ₹2,499, MRP ₹2,890".
- **Address:** `/provider/b/{id}/branches/{id}/catalog/new` · **As:** ravi · **Picture:** `w06-24-offer-form-filled`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w06-24-offer-form-filled.webp" width="620" alt="w06-24-offer-form-filled, desktop"> | <img src="img/phone/w06-24-offer-form-filled.webp" width="230" alt="w06-24-offer-form-filled, phone width"> |

### Step 15

- **Do:** Press "Save and publish".
- **See:** The list: the item, its price and stock each "Confirmed just now", "Published".
- **Address:** `/provider/b/{id}/branches/{id}/catalog` · **As:** ravi · **Picture:** `w06-25-catalog-one`
- **Known problems:** [UX-39](ux-review.md#ux-39)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w06-25-catalog-one.webp" width="620" alt="w06-25-catalog-one, desktop"> | <img src="img/phone/w06-25-catalog-one.webp" width="230" alt="w06-25-catalog-one, phone width"> |

### Step 16

- **Do:** Add another in "Cables & wires": "Starting price", ₹18, per `metre`, "Low stock".
- **See:** "Customers will see: Starting at ₹18 / metre".
- **Address:** `/provider/b/{id}/branches/{id}/catalog/new` · **As:** ravi · **Picture:** `w06-30-offer-starting-price`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w06-30-offer-starting-price.webp" width="620" alt="w06-30-offer-starting-price, desktop"> | <img src="img/phone/w06-30-offer-starting-price.webp" width="230" alt="w06-30-offer-starting-price, phone width"> |

### Step 17

- **Do:** Press "Save as draft".
- **See:** The new item is "Draft": customers don't see it.
- **Address:** `/provider/b/{id}/branches/{id}/catalog` · **As:** ravi · **Picture:** `w06-31-catalog-with-draft`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w06-31-catalog-with-draft.webp" width="620" alt="w06-31-catalog-with-draft, desktop"> | <img src="img/phone/w06-31-catalog-with-draft.webp" width="230" alt="w06-31-catalog-with-draft, phone width"> |

### Step 18

- **Do:** Press "More for …" on the draft's row.
- **See:** Publish and Delete.
- **Address:** `/provider/b/{id}/branches/{id}/catalog` · **As:** ravi · **Picture:** `w06-32-more-menu`
- **Known problems:** [UX-39](ux-review.md#ux-39)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w06-32-more-menu.webp" width="620" alt="w06-32-more-menu, desktop"> | <img src="img/phone/w06-32-more-menu.webp" width="230" alt="w06-32-more-menu, phone width"> |

### Step 19

- **Do:** Press Publish.
- **See:** "… is published."
- **Address:** `/provider/b/{id}/branches/{id}/catalog` · **As:** ravi · **Picture:** `w06-33-draft-published`
- **Known problems:** [BUG-058](../../delivery/bugs.md)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w06-33-draft-published.webp" width="620" alt="w06-33-draft-published, desktop"> | <img src="img/phone/w06-33-draft-published.webp" width="230" alt="w06-33-draft-published, phone width"> |

### Step 20

- **Do:** On the fan's row choose "Out of stock" and press "Save stock".
- **See:** "Stock saved for …"; the row says "Out of stock".
- **Address:** `/provider/b/{id}/branches/{id}/catalog` · **As:** ravi · **Picture:** `w06-40-stock-changed`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w06-40-stock-changed.webp" width="620" alt="w06-40-stock-changed, desktop"> | <img src="img/phone/w06-40-stock-changed.webp" width="230" alt="w06-40-stock-changed, phone width"> |

### Step 21

- **Do:** Press "Filters".
- **See:** Status, Needs confirming, Category, Stock, and a search by name.
- **Address:** `/provider/b/{id}/branches/{id}/catalog` · **As:** ravi · **Picture:** `w06-41-catalog-filters`
- **Known problems:** [UX-39](ux-review.md#ux-39)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w06-41-catalog-filters.webp" width="620" alt="w06-41-catalog-filters, desktop"> | <img src="img/phone/w06-41-catalog-filters.webp" width="230" alt="w06-41-catalog-filters, phone width"> |

### Step 22

- **Do:** Press the fan's name.
- **See:** Its own page, to change anything but its category and kind.
- **Address:** `/provider/b/{id}/branches/{id}/catalog/{id}` · **As:** ravi · **Picture:** `w06-42-offer-edit`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w06-42-offer-edit.webp" width="620" alt="w06-42-offer-edit, desktop"> | <img src="img/phone/w06-42-offer-edit.webp" width="230" alt="w06-42-offer-edit, phone width"> |

## The QR standee

### Step 23

- **Do:** Open the branch and press "Make a QR standee".
- **See:** The page to print: the shop's name, "Verified business", the code, "Scan for prices and hours". A5 for the counter.
- **Address:** `/provider/b/{id}/branches/{id}/standee` · **As:** ravi · **Picture:** `w06-50-standee-a5`
- **Known problems:** [UX-41](ux-review.md#ux-41)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w06-50-standee-a5.webp" width="620" alt="w06-50-standee-a5, desktop"> | <img src="img/phone/w06-50-standee-a5.webp" width="230" alt="w06-50-standee-a5, phone width"> |

### Step 24

- **Do:** Choose "A4, for the wall".
- **See:** The same page for A4.
- **Address:** `/provider/b/{id}/branches/{id}/standee` · **As:** ravi · **Picture:** `w06-51-standee-a4`
- **Known problems:** [UX-41](ux-review.md#ux-41)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w06-51-standee-a4.webp" width="620" alt="w06-51-standee-a4, desktop"> | <img src="img/phone/w06-51-standee-a4.webp" width="230" alt="w06-51-standee-a4, phone width"> |

## The business: a new name, a website, closing

### Step 25

- **Do:** Press "Business profile", change the name to "Sri Balaji Electricals & Lights", press Save.
- **See:** "Waiting for our team to check the new name … Customers see Sri Balaji Electricals until then." and "Keep the current name".
- **Address:** `/provider/b/{id}/profile` · **As:** ravi · **Picture:** `w06-60-rename-waiting`
- **Known problems:** [UX-43](ux-review.md#ux-43)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w06-60-rename-waiting.webp" width="620" alt="w06-60-rename-waiting, desktop"> | <img src="img/phone/w06-60-rename-waiting.webp" width="230" alt="w06-60-rename-waiting, phone width"> |

### Step 26

- **Do:** Type the shop's website and press Save.
- **See:** "Waiting for our team to check your website … Customers don't see it until then." and "Take the link back".
- **Address:** `/provider/b/{id}/profile` · **As:** ravi · **Picture:** `w06-63-website-waiting`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w06-63-website-waiting.webp" width="620" alt="w06-63-website-waiting, desktop"> | <img src="img/phone/w06-63-website-waiting.webp" width="230" alt="w06-63-website-waiting, phone width"> |

### Step 27

- **Do:** Choose "Temporarily closed".
- **See:** "Why? (required)" and "Reopens on (optional)". Not saved here: W-11 saves it.
- **Address:** `/provider/b/{id}/profile` · **As:** ravi · **Picture:** `w06-61-temporarily-closed`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w06-61-temporarily-closed.webp" width="620" alt="w06-61-temporarily-closed, desktop"> | <img src="img/phone/w06-61-temporarily-closed.webp" width="230" alt="w06-61-temporarily-closed, phone width"> |

### Step 28

- **Do:** Choose "Permanently closed" and press "Save business status".
- **See:** A box asks first: it can't be undone by the owner. Press "Keep it open".
- **Address:** `/provider/b/{id}/profile` · **As:** ravi · **Picture:** `w06-62-permanently-closed-confirm`
- **Known problems:** [BUG-057](../../delivery/bugs.md)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w06-62-permanently-closed-confirm.webp" width="620" alt="w06-62-permanently-closed-confirm, desktop"> | <img src="img/phone/w06-62-permanently-closed-confirm.webp" width="230" alt="w06-62-permanently-closed-confirm, phone width"> |

### Step 29

- **Do:** Open the branch and press "Archive branch".
- **See:** A box asks why, and says it can't be undone. Press "Keep it as it is".
- **Address:** `/provider/b/{id}/branches/{id}` · **As:** ravi · **Picture:** `w06-97-archive-dialog`
- **Known problems:** [BUG-057](../../delivery/bugs.md)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w06-97-archive-dialog.webp" width="620" alt="w06-97-archive-dialog, desktop"> | <img src="img/phone/w06-97-archive-dialog.webp" width="230" alt="w06-97-archive-dialog, phone width"> |

## A home-visit service (Meena)

### Step 30

- **Do:** As Meena, add a branch: "Service at the customer's place", her home address, area, pincode.
- **See:** "Private – never shown to customers."
- **Address:** `/provider/b/{id}/branches/new` · **As:** meena · **Picture:** `w06-70-service-branch-form`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w06-70-service-branch-form.webp" width="620" alt="w06-70-service-branch-form, desktop"> | <img src="img/phone/w06-70-service-branch-form.webp" width="230" alt="w06-70-service-branch-form, phone width"> |

### Step 31

- **Do:** Press "Add branch".
- **See:** "Your address" (private), "Areas you serve", Contacts, and what is missing before publishing.
- **Address:** `/provider/b/{id}/branches/{id}` · **As:** meena · **Picture:** `w06-71-service-branch-page`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w06-71-service-branch-page.webp" width="620" alt="w06-71-service-branch-page, desktop"> | <img src="img/phone/w06-71-service-branch-page.webp" width="230" alt="w06-71-service-branch-page, phone width"> |

### Step 32

- **Do:** Under "Areas you serve" type `8` and Save; add the phone number and Save.
- **See:** "About 8 km around Jayanagar 9th Block".
- **Address:** `/provider/b/{id}/branches/{id}` · **As:** meena · **Picture:** `w06-72-service-areas-saved`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w06-72-service-areas-saved.webp" width="620" alt="w06-72-service-areas-saved, desktop"> | <img src="img/phone/w06-72-service-areas-saved.webp" width="230" alt="w06-72-service-areas-saved, phone width"> |

### Step 33

- **Do:** Press "Publish branch".
- **See:** Published. The preview says "Serves: Jayanagar 9th Block. Up to about 8 km away", never the address.
- **Address:** `/provider/b/{id}/branches/{id}` · **As:** meena · **Picture:** `w06-73-service-published`
- **Known problems:** [UX-40](ux-review.md#ux-40), [BUG-054](../../delivery/bugs.md)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w06-73-service-published.webp" width="620" alt="w06-73-service-published, desktop"> | <img src="img/phone/w06-73-service-published.webp" width="230" alt="w06-73-service-published, phone width"> |

### Step 34

- **Do:** Press "Products and services", add one in "Plumbing".
- **See:** The form for a service: no stock.
- **Address:** `/provider/b/{id}/branches/{id}/catalog/new` · **As:** meena · **Picture:** `w06-74-service-form`
- **Known problems:** [UX-40](ux-review.md#ux-40), [BUG-054](../../delivery/bugs.md)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w06-74-service-form.webp" width="620" alt="w06-74-service-form, desktop"> | <img src="img/phone/w06-74-service-form.webp" width="230" alt="w06-74-service-form, phone width"> |

### Step 35

- **Do:** "Starting price" ₹300 per `visit`; a description; the name.
- **See:** "Customers will see: Starting at ₹300 / visit".
- **Address:** `/provider/b/{id}/branches/{id}/catalog/new` · **As:** meena · **Picture:** `w06-75-service-filled`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w06-75-service-filled.webp" width="620" alt="w06-75-service-filled, desktop"> | <img src="img/phone/w06-75-service-filled.webp" width="230" alt="w06-75-service-filled, phone width"> |

### Step 36

- **Do:** Press "Save and publish".
- **See:** The service in the list.
- **Address:** `/provider/b/{id}/branches/{id}/catalog` · **As:** meena · **Picture:** `w06-76-service-list`
- **Known problems:** [UX-39](ux-review.md#ux-39)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w06-76-service-list.webp" width="620" alt="w06-76-service-list, desktop"> | <img src="img/phone/w06-76-service-list.webp" width="230" alt="w06-76-service-list, phone width"> |

### Step 37

- **Do:** Open the branch's "Hours and holidays", press "Add emergency hours", choose "Open 24 hours" for Monday, "Copy Monday to all days" and "Save Emergency hours".
- **See:** "Saved". Customers see it as "Emergency service" (W-07).
- **Address:** `/provider/b/{id}/branches/{id}/hours` · **As:** meena · **Picture:** `w06-77-emergency-hours`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w06-77-emergency-hours.webp" width="620" alt="w06-77-emergency-hours, desktop"> | <img src="img/phone/w06-77-emergency-hours.webp" width="230" alt="w06-77-emergency-hours, phone width"> |

## Something on rent (Imran)

### Step 38

- **Do:** As Imran, add a shop branch and publish it once staff accept its location; then add an item in "Self-drive rentals".
- **See:** The form for a rental: rent per hour, day, week or month; shortest rental; deposit; what the customer must bring.
- **Address:** `/provider/b/{id}/branches/{id}/catalog/new` · **As:** imran · **Picture:** `w06-80-rental-form`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w06-80-rental-form.webp" width="620" alt="w06-80-rental-form, desktop"> | <img src="img/phone/w06-80-rental-form.webp" width="230" alt="w06-80-rental-form, phone width"> |

### Step 39

- **Do:** Name it, ₹450 per Day, shortest rental 1 day, deposit ₹2000, tick driving licence and ID proof.
- **See:** "Customers will see: ₹450 / day".
- **Address:** `/provider/b/{id}/branches/{id}/catalog/new` · **As:** imran · **Picture:** `w06-81-rental-filled`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w06-81-rental-filled.webp" width="620" alt="w06-81-rental-filled, desktop"> | <img src="img/phone/w06-81-rental-filled.webp" width="230" alt="w06-81-rental-filled, phone width"> |

### Step 40

- **Do:** Press "Save and publish".
- **See:** The rental in the list, with "Available now", "From a date", "Not available".
- **Address:** `/provider/b/{id}/branches/{id}/catalog` · **As:** imran · **Picture:** `w06-82-rental-list`
- **Known problems:** [UX-26](ux-review.md#ux-26)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w06-82-rental-list.webp" width="620" alt="w06-82-rental-list, desktop"> | <img src="img/phone/w06-82-rental-list.webp" width="230" alt="w06-82-rental-list, phone width"> |

### Step 41

- **Do:** Press "From a date".
- **See:** A date to choose, and "Save the date".
- **Address:** `/provider/b/{id}/branches/{id}/catalog` · **As:** imran · **Picture:** `w06-83-rental-from-date`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w06-83-rental-from-date.webp" width="620" alt="w06-83-rental-from-date, desktop"> | <img src="img/phone/w06-83-rental-from-date.webp" width="230" alt="w06-83-rental-from-date, phone width"> |

### Step 42

- **Do:** Press "Available now".
- **See:** "Confirmed just now. Customers see it until …"
- **Address:** `/provider/b/{id}/branches/{id}/catalog` · **As:** imran · **Picture:** `w06-84-rental-available`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w06-84-rental-available.webp" width="620" alt="w06-84-rental-available, desktop"> | <img src="img/phone/w06-84-rental-available.webp" width="230" alt="w06-84-rental-available, phone width"> |

### Step 43

- **Do:** Press "Overview".
- **See:** The rental owner's overview.
- **Address:** `/provider/b/{id}` · **As:** imran · **Picture:** `w06-85-rental-overview`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w06-85-rental-overview.webp" width="620" alt="w06-85-rental-overview, desktop"> | <img src="img/phone/w06-85-rental-overview.webp" width="230" alt="w06-85-rental-overview, phone width"> |

## A PG and its rooms (Lakshmi)

### Step 44

- **Do:** As Lakshmi, press "Add branch".
- **See:** For a PG the first question is "What do customers see of your address?": the address with directions, or only the area.
- **Address:** `/provider/b/{id}/branches/new` · **As:** lakshmi · **Picture:** `w06-90-pg-branch-form`
- **Known problems:** [UX-40](ux-review.md#ux-40), [BUG-054](../../delivery/bugs.md)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w06-90-pg-branch-form.webp" width="620" alt="w06-90-pg-branch-form, desktop"> | <img src="img/phone/w06-90-pg-branch-form.webp" width="230" alt="w06-90-pg-branch-form, phone width"> |

### Step 45

- **Do:** Choose "Only the area. Choose this for a women's PG." and fill in the address.
- **See:** The address becomes private: "Customers see your area, not this address, and call you for it."
- **Address:** `/provider/b/{id}/branches/new` · **As:** lakshmi · **Picture:** `w06-91-pg-branch-area-only`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w06-91-pg-branch-area-only.webp" width="620" alt="w06-91-pg-branch-area-only, desktop"> | <img src="img/phone/w06-91-pg-branch-area-only.webp" width="230" alt="w06-91-pg-branch-area-only, phone width"> |

### Step 46

- **Do:** Press "Add branch".
- **See:** The branch's page, with "Where people find you".
- **Address:** `/provider/b/{id}/branches/{id}` · **As:** lakshmi · **Picture:** `w06-92-pg-branch-page`
- **Known problems:** [UX-40](ux-review.md#ux-40), [BUG-054](../../delivery/bugs.md)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w06-92-pg-branch-page.webp" width="620" alt="w06-92-pg-branch-page, desktop"> | <img src="img/phone/w06-92-pg-branch-page.webp" width="230" alt="w06-92-pg-branch-page, phone width"> |

### Step 47

- **Do:** Set 5 km, add the phone, press "Publish branch".
- **See:** Published: the preview shows the area, never the address.
- **Address:** `/provider/b/{id}/branches/{id}` · **As:** lakshmi · **Picture:** `w06-93-pg-published`
- **Known problems:** [BUG-054](../../delivery/bugs.md)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w06-93-pg-published.webp" width="620" alt="w06-93-pg-published, desktop"> | <img src="img/phone/w06-93-pg-published.webp" width="230" alt="w06-93-pg-published, phone width"> |

### Step 48

- **Do:** Press "Products and services" and add one in "PG, hostels & co-living".
- **See:** "Add a room type": sharing, who can stay, rent for one person, what is included, what to bring.
- **Address:** `/provider/b/{id}/branches/{id}/catalog/new` · **As:** lakshmi · **Picture:** `w06-94-room-form`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w06-94-room-form.webp" width="620" alt="w06-94-room-form, desktop"> | <img src="img/phone/w06-94-room-form.webp" width="230" alt="w06-94-room-form, phone width"> |

### Step 49

- **Do:** Double, Women, ₹9500 per Month, shortest stay 3 months, deposit ₹10000, Food and Wi-Fi.
- **See:** "Customers will see: ₹9,500 / month".
- **Address:** `/provider/b/{id}/branches/{id}/catalog/new` · **As:** lakshmi · **Picture:** `w06-95-room-filled`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w06-95-room-filled.webp" width="620" alt="w06-95-room-filled, desktop"> | <img src="img/phone/w06-95-room-filled.webp" width="230" alt="w06-95-room-filled, phone width"> |

### Step 50

- **Do:** Press "Save and publish".
- **See:** The room type in the list.
- **Address:** `/provider/b/{id}/branches/{id}/catalog` · **As:** lakshmi · **Picture:** `w06-96-room-list`
- **Known problems:** [UX-26](ux-review.md#ux-26), [BUG-054](../../delivery/bugs.md)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w06-96-room-list.webp" width="620" alt="w06-96-room-list, desktop"> | <img src="img/phone/w06-96-room-list.webp" width="230" alt="w06-96-room-list, phone width"> |
