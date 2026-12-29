<!-- Written by tools/build-pages.mjs from tools/journeys/w11.txt and the pictures in img/. Change those and run it again; don't edit this page. -->

# W-11 · Less common cases

What the main journeys don't reach: the category pages search engines send people to, a shop's full list, a business that already has an owner, withdrawing a claim, a listing that was there before its owner came, a shop closed for a while, a hidden branch, a changed phone number, and a report of possible fraud.

- **Who:** A guest, Divya (a customer, mobile 99999 00012), Nisha (an owner with an open claim), Suresh (mobile 99999 00027), Ravi, and Arjun.
- **Before:** W-10 and the Android journeys: this journey withdraws the claim the app's A-02 needs, so it runs last. A listing without an owner, from `tools/stack/listing-without-owner.sql`: it stands in for an import (ST-083).
- **Script that takes the pictures:** `Docs/testing/workflows/tools/11-less-common-cases.mjs`

[All journeys](README.md) · [What the review found](ux-review.md)

## Pages a search engine lands on

### Step 1

- **Do:** Open `/en/c/plumbing`.
- **See:** "Plumbing in Bengaluru": the places, with no Call or Directions on the cards. Under them "Good to know": four questions, the first two answered, the others open with a tap.
- **Address:** `/en/c/plumbing` · **As:** guest · **Picture:** `w11-01-category-page`
- **Known problems:** [UX-60](ux-review.md#ux-60)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w11-01-category-page.webp" width="620" alt="w11-01-category-page, desktop"> | <img src="img/phone/w11-01-category-page.webp" width="230" alt="w11-01-category-page, phone width"> |

### Step 2

- **Do:** Open `/en/c/plumbing/jayanagar-9th-block`.
- **See:** "Plumbing near Jayanagar 9th Block, Bengaluru": "No places listed here yet" and "Search all of Bengaluru".
- **Address:** `/en/c/plumbing/jayanagar-9th-block` · **As:** guest · **Picture:** `w11-02-category-area-page`
- **Known problems:** [UX-60](ux-review.md#ux-60)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w11-02-category-area-page.webp" width="620" alt="w11-02-category-area-page, desktop"> | <img src="img/phone/w11-02-category-area-page.webp" width="230" alt="w11-02-category-area-page, phone width"> |

### Step 3

- **Do:** Open a shop's address followed by `/offers`.
- **See:** Everything the shop sells, on one page.
- **Address:** `/en/b/sri-balaji-electricals-{id}/offers` · **As:** guest · **Picture:** `w11-03-shop-all-items`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w11-03-shop-all-items.webp" width="620" alt="w11-03-shop-all-items, desktop"> | <img src="img/phone/w11-03-shop-all-items.webp" width="230" alt="w11-03-shop-all-items, phone width"> |

## A business that already has an owner

### Step 4

- **Do:** As Divya, press "For businesses", "Create or claim your business", type `Sri Balaji Electricals`, press Search.
- **See:** "Is it one of these?" The business is listed with "This business already has a verified owner. If it's yours, contact support." and "None of these – create new".
- **Address:** `/provider/onboarding` · **As:** divya · **Picture:** `w11-10-find-found`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w11-10-find-found.webp" width="620" alt="w11-10-find-found, desktop"> | <img src="img/phone/w11-10-find-found.webp" width="230" alt="w11-10-find-found, phone width"> |

## Withdrawing a claim

### Step 5

- **Do:** As Nisha, open the claim and press "Withdraw claim".
- **See:** "Withdraw your claim for Nisha Tailors? We'll stop reviewing it. Your business stays as it is, and you can start a new claim later."
- **Address:** `/provider/claims/{id}` · **As:** nisha · **Picture:** `w11-20-withdraw-confirm`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w11-20-withdraw-confirm.webp" width="620" alt="w11-20-withdraw-confirm, desktop"> | <img src="img/phone/w11-20-withdraw-confirm.webp" width="230" alt="w11-20-withdraw-confirm, phone width"> |

### Step 6

- **Do:** Press Withdraw.
- **See:** "Status: Withdrawn by you".
- **Address:** `/provider/claims/{id}` · **As:** nisha · **Picture:** `w11-21-withdrawn`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w11-21-withdrawn.webp" width="620" alt="w11-21-withdrawn, desktop"> | <img src="img/phone/w11-21-withdrawn.webp" width="230" alt="w11-21-withdrawn, phone width"> |

## A listing that was there before its owner came

### Step 7

- **Do:** As Suresh, press "For businesses", "Create or claim your business", type `Sagar Book Centre`, press Search.
- **See:** "Is it one of these?" with "Claim this" beside the listing.
- **Address:** `/provider/onboarding` · **As:** suresh · **Picture:** `w11-22-find-claimable`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w11-22-find-claimable.webp" width="620" alt="w11-22-find-claimable, desktop"> | <img src="img/phone/w11-22-find-claimable.webp" width="230" alt="w11-22-find-claimable, phone width"> |

### Step 8

- **Do:** Press "Claim this", choose "I own this business", press "Start verification".
- **See:** The claim's page. Under Submit: "Get your listing ready", with the listing's own name and description to start from.
- **Address:** `/provider/claims/{id}` · **As:** suresh · **Picture:** `w11-23-listing-ready-empty`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w11-23-listing-ready-empty.webp" width="620" alt="w11-23-listing-ready-empty, desktop"> | <img src="img/phone/w11-23-listing-ready-empty.webp" width="230" alt="w11-23-listing-ready-empty, phone width"> |

### Step 9

- **Do:** Write a new description and press "Keep for later".
- **See:** "Kept on" with the date and time. It goes away as soon as you type again.
- **Address:** `/provider/claims/{id}` · **As:** suresh · **Picture:** `w11-24-listing-ready-kept`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w11-24-listing-ready-kept.webp" width="620" alt="w11-24-listing-ready-kept, desktop"> | <img src="img/phone/w11-24-listing-ready-kept.webp" width="230" alt="w11-24-listing-ready-kept, phone width"> |

### Step 10

- **Do:** Add a document and a photo of the shop front, press "Submit for review".
- **See:** "Status: Submitted – waiting for review". What he wrote is still there and can still be changed.
- **Address:** `/provider/claims/{id}` · **As:** suresh · **Picture:** `w11-25-listing-ready-submitted`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w11-25-listing-ready-submitted.webp" width="620" alt="w11-25-listing-ready-submitted, desktop"> | <img src="img/phone/w11-25-listing-ready-submitted.webp" width="230" alt="w11-25-listing-ready-submitted, phone width"> |

### Step 11

- **Do:** As a guest, open the shop's page.
- **See:** The listing as it was: "Books and stationery." and "This business isn't currently managed on PeekNear."
- **Address:** `/en/b/sagar-book-centre-{id}` · **As:** guest · **Picture:** `w11-26-customers-see-the-listing`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w11-26-customers-see-the-listing.webp" width="620" alt="w11-26-customers-see-the-listing, desktop"> | <img src="img/phone/w11-26-customers-see-the-listing.webp" width="230" alt="w11-26-customers-see-the-listing, phone width"> |

### Step 12

- **Do:** Arjun approves the claim. As Suresh, press "Business profile".
- **See:** "You wrote this while we checked your claim": his words stand in the form below. "Use the listing's own words" would throw them away.
- **Address:** `/provider/b/{id}/profile` · **As:** suresh · **Picture:** `w11-27-kept-words-offered`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w11-27-kept-words-offered.webp" width="620" alt="w11-27-kept-words-offered, desktop"> | <img src="img/phone/w11-27-kept-words-offered.webp" width="230" alt="w11-27-kept-words-offered, phone width"> |

### Step 13

- **Do:** Press Save.
- **See:** "Saved", and the card above the form is gone: customers see his description from now on.
- **Address:** `/provider/b/{id}/profile` · **As:** suresh · **Picture:** `w11-28-kept-words-saved`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w11-28-kept-words-saved.webp" width="620" alt="w11-28-kept-words-saved, desktop"> | <img src="img/phone/w11-28-kept-words-saved.webp" width="230" alt="w11-28-kept-words-saved, phone width"> |

## Closed for a while, and hidden

### Step 14

- **Do:** As Ravi, press "Business profile", choose "Temporarily closed", reason "Holiday", press "Save business status".
- **See:** Saved: the button goes pale.
- **Address:** `/provider/b/{id}/profile` · **As:** ravi · **Picture:** `w11-30-temporarily-closed-saved`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w11-30-temporarily-closed-saved.webp" width="620" alt="w11-30-temporarily-closed-saved, desktop"> | <img src="img/phone/w11-30-temporarily-closed-saved.webp" width="230" alt="w11-30-temporarily-closed-saved, phone width"> |

### Step 15

- **Do:** As a signed-in customer, open the shop's page.
- **See:** "Temporarily closed" above the shop's status. Afterwards Ravi chooses "Open for business" again.
- **Address:** `/en/b/sri-balaji-electricals-{id}` · **As:** divya · **Picture:** `w11-31-temporarily-closed-customer`
- **Known problems:** [UX-61](ux-review.md#ux-61)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w11-31-temporarily-closed-customer.webp" width="620" alt="w11-31-temporarily-closed-customer, desktop"> | <img src="img/phone/w11-31-temporarily-closed-customer.webp" width="230" alt="w11-31-temporarily-closed-customer, phone width"> |

### Step 16

- **Do:** As Ravi, open the branch and press "Hide from customers".
- **See:** "Hide Jayanagar from customers? Customers won't find this branch until you publish it again." and "Why?"
- **Address:** `/provider/b/{id}/branches/{id}` · **As:** ravi · **Picture:** `w11-40-hide-dialog`
- **Known problems:** [BUG-057](../../delivery/bugs.md)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w11-40-hide-dialog.webp" width="620" alt="w11-40-hide-dialog, desktop"> | <img src="img/phone/w11-40-hide-dialog.webp" width="230" alt="w11-40-hide-dialog, phone width"> |

### Step 17

- **Do:** Choose "Updating its details" and press "Hide branch".
- **See:** "Now: Hidden from customers", with "Publish branch" to show it again. Afterwards Ravi publishes it again.
- **Address:** `/provider/b/{id}/branches/{id}` · **As:** ravi · **Picture:** `w11-41-branch-hidden`
- **Known problems:** [BUG-058](../../delivery/bugs.md)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w11-41-branch-hidden.webp" width="620" alt="w11-41-branch-hidden, desktop"> | <img src="img/phone/w11-41-branch-hidden.webp" width="230" alt="w11-41-branch-hidden, phone width"> |

## A changed phone number

### Step 18

- **Do:** As Ravi, under Contacts change "Phone number 1" and press Save.
- **See:** "Saved". The number chosen for WhatsApp follows it. Staff were not asked to check this change.
- **Address:** `/provider/b/{id}/branches/{id}` · **As:** ravi · **Picture:** `w11-50-phone-changed`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w11-50-phone-changed.webp" width="620" alt="w11-50-phone-changed, desktop"> | <img src="img/phone/w11-50-phone-changed.webp" width="230" alt="w11-50-phone-changed, phone width"> |

## A possible fraud

### Step 19

- **Do:** As Divya, open City Bike Rentals, press "Report wrong info", choose "This may be a fraud" and write what happened.
- **See:** "Only our team reads this. The shop isn't told."
- **Address:** `/en/b/city-bike-rentals-{id}/report` · **As:** divya · **Picture:** `w11-60-report-fraud`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w11-60-report-fraud.webp" width="620" alt="w11-60-report-fraud, desktop"> | <img src="img/phone/w11-60-report-fraud.webp" width="230" alt="w11-60-report-fraud, phone width"> |

### Step 20

- **Do:** Press "Send report".
- **See:** "Thank you. Our team looks at it. The shop isn't told."
- **Address:** `/en/b/city-bike-rentals-{id}/report` · **As:** divya · **Picture:** `w11-61-report-fraud-sent`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w11-61-report-fraud-sent.webp" width="620" alt="w11-61-report-fraud-sent, desktop"> | <img src="img/phone/w11-61-report-fraud-sent.webp" width="230" alt="w11-61-report-fraud-sent, phone width"> |

### Step 21

- **Do:** As Arjun, press "Reports".
- **See:** "Needs you (1)": the report came straight to staff.
- **Address:** `/admin/reports` · **As:** arjun · **Picture:** `w11-62-reports-needs-you`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w11-62-reports-needs-you.webp" width="620" alt="w11-62-reports-needs-you, desktop"> | <img src="img/phone/w11-62-reports-needs-you.webp" width="230" alt="w11-62-reports-needs-you, phone width"> |

### Step 22

- **Do:** Open it.
- **See:** "Only you see it: the shop isn't told", and the date to look at it by.
- **Address:** `/admin/reports/{id}` · **As:** arjun · **Picture:** `w11-63-fraud-case`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w11-63-fraud-case.webp" width="620" alt="w11-63-fraud-case, desktop"> | <img src="img/phone/w11-63-fraud-case.webp" width="230" alt="w11-63-fraud-case, phone width"> |

### Step 23

- **Do:** Choose "Nothing is wrong", write a note for staff, press "Close the report".
- **See:** The report closed, with how it ended.
- **Address:** `/admin/reports/{id}` · **As:** arjun · **Picture:** `w11-64-fraud-case-closed`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w11-64-fraud-case-closed.webp" width="620" alt="w11-64-fraud-case-closed, desktop"> | <img src="img/phone/w11-64-fraud-case-closed.webp" width="230" alt="w11-64-fraud-case-closed, phone width"> |

## A website that turned bad

### Step 24

- **Do:** As Arjun, press "Businesses", type `Sri Balaji`, press Search and open the shop.
- **See:** "Website": what customers see now, the address it opens, and "Stop showing it".
- **Address:** `/admin/businesses/{id}` · **As:** arjun · **Picture:** `w11-65-website-card`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w11-65-website-card.webp" width="620" alt="w11-65-website-card, desktop"> | <img src="img/phone/w11-65-website-card.webp" width="230" alt="w11-65-website-card, phone width"> |

### Step 25

- **Do:** Press "Stop showing it", choose "Unsafe, or meant for adults" and write a note for other staff.
- **See:** "Customers stop seeing this link straight away. The shop itself stays." No authenticator code is asked for, and a moderator can do it too.
- **Address:** `/admin/businesses/{id}` · **As:** arjun · **Picture:** `w11-66-stop-showing`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w11-66-stop-showing.webp" width="620" alt="w11-66-stop-showing, desktop"> | <img src="img/phone/w11-66-stop-showing.webp" width="230" alt="w11-66-stop-showing, phone width"> |

### Step 26

- **Do:** Press "Stop showing it" in the form.
- **See:** "Customers no longer see the website. The shop itself stays." The card says "No website" and, under "Before that", the last link and until when.
- **Address:** `/admin/businesses/{id}` · **As:** arjun · **Picture:** `w11-67-website-gone`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w11-67-website-gone.webp" width="620" alt="w11-67-website-gone, desktop"> | <img src="img/phone/w11-67-website-gone.webp" width="230" alt="w11-67-website-gone, phone width"> |

### Step 27

- **Do:** As a signed-in customer, open the shop's page.
- **See:** Call, WhatsApp and Directions, and no "Website". A guest's page follows within 5 minutes.
- **Address:** `/en/b/sri-balaji-electricals-{id}` · **As:** divya · **Picture:** `w11-68-shop-without-website`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w11-68-shop-without-website.webp" width="620" alt="w11-68-shop-without-website, desktop"> | <img src="img/phone/w11-68-shop-without-website.webp" width="230" alt="w11-68-shop-without-website, phone width"> |

## Signing out on a shared device

### Step 28

- **Do:** As Ravi, on the overview press "Account", then "Sign out".
- **See:** "Sign in to manage your business", and "Back to customer site" where the account was. Nothing of the business is left, here or in another tab.
- **Address:** `/provider/b/{id}` · **As:** ravi · **Picture:** `w11-70-owner-signed-out`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w11-70-owner-signed-out.webp" width="620" alt="w11-70-owner-signed-out, desktop"> | <img src="img/phone/w11-70-owner-signed-out.webp" width="230" alt="w11-70-owner-signed-out, phone width"> |

### Step 29

- **Do:** As Arjun, on the grievances press "Account", then "Sign out".
- **See:** "Sign in to handle grievances." Nothing of the list is left.
- **Address:** `/admin/grievances` · **As:** arjun · **Picture:** `w11-71-staff-signed-out`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w11-71-staff-signed-out.webp" width="620" alt="w11-71-staff-signed-out, desktop"> | <img src="img/phone/w11-71-staff-signed-out.webp" width="230" alt="w11-71-staff-signed-out, phone width"> |
