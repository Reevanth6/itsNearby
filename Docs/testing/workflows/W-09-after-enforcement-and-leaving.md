<!-- Written by tools/build-pages.mjs from tools/journeys/w09.txt and the pictures in img/. Change those and run it again; don't edit this page. -->

# W-09 · After enforcement, and leaving

What the people on the other side of a staff decision see; the owner's answer to a report; staff undoing a suspension and a lock; and a customer deleting her account.

- **Who:** Imran (his business was suspended), a guest, a locked person, Ravi (asked about a price), Arjun, and Asha (who deletes her account).
- **Before:** W-08: City Bike Rentals is suspended and one account is locked.
- **Script that takes the pictures:** `Docs/testing/workflows/tools/09-after-enforcement-and-leaving.mjs`

[All journeys](README.md) · [What the review found](ux-review.md)

## A suspended business

### Step 1

- **Do:** As Imran, open "For businesses".
- **See:** "PeekNear has suspended this business. Customers can't see it. Contact support."
- **Address:** `/provider/b/{id}` · **As:** imran · **Picture:** `w09-01-suspended-overview`
- **Known problems:** [UX-42](ux-review.md#ux-42)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w09-01-suspended-overview.webp" width="620" alt="w09-01-suspended-overview, desktop"> | <img src="img/phone/w09-01-suspended-overview.webp" width="230" alt="w09-01-suspended-overview, phone width"> |

### Step 2

- **Do:** Open the branch.
- **See:** The same notice; the page can be read, and nothing can be changed.
- **Address:** `/provider/b/{id}/branches/{id}` · **As:** imran · **Picture:** `w09-02-suspended-branch`
- **Known problems:** [UX-42](ux-review.md#ux-42)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w09-02-suspended-branch.webp" width="620" alt="w09-02-suspended-branch, desktop"> | <img src="img/phone/w09-02-suspended-branch.webp" width="230" alt="w09-02-suspended-branch, phone width"> |

### Step 3

- **Do:** Press "Products and services".
- **See:** The list, without its buttons.
- **Address:** `/provider/b/{id}/branches/{id}/catalog` · **As:** imran · **Picture:** `w09-03-suspended-catalog`
- **Known problems:** [UX-42](ux-review.md#ux-42)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w09-03-suspended-catalog.webp" width="620" alt="w09-03-suspended-catalog, desktop"> | <img src="img/phone/w09-03-suspended-catalog.webp" width="230" alt="w09-03-suspended-catalog, phone width"> |

### Step 4

- **Do:** As a guest, search for `scooter on rent`.
- **See:** "No business in “Self-drive rentals” nearby yet."
- **Address:** `/en/search?q=scooter+on+rent` · **As:** guest · **Picture:** `w09-10-search-after-suspension`
- **Known problems:** [UX-21](ux-review.md#ux-21)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w09-10-search-after-suspension.webp" width="620" alt="w09-10-search-after-suspension, desktop"> | <img src="img/phone/w09-10-search-after-suspension.webp" width="230" alt="w09-10-search-after-suspension, phone width"> |

### Step 5

- **Do:** Open the shop's own address.
- **See:** Taken 90 seconds after the suspension, the picture still shows the shop: a guest's page is kept for up to 5 minutes (DEC-041). After that it says "This listing is no longer available".
- **Address:** `/en/b/city-bike-rentals-{id}` · **As:** guest · **Picture:** `w09-11-suspended-shop-page`
- **Known problems:** [UX-30](ux-review.md#ux-30)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w09-11-suspended-shop-page.webp" width="620" alt="w09-11-suspended-shop-page, desktop"> | <img src="img/phone/w09-11-suspended-shop-page.webp" width="230" alt="w09-11-suspended-shop-page, phone width"> |

## A locked account

### Step 6

- **Do:** As the locked person, ask for a code.
- **See:** The code is sent as usual.
- **Address:** `/en/signin` · **As:** troll · **Picture:** `w09-20-locked-sign-in`
- **Known problems:** [UX-28](ux-review.md#ux-28)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w09-20-locked-sign-in.webp" width="620" alt="w09-20-locked-sign-in, desktop"> | <img src="img/phone/w09-20-locked-sign-in.webp" width="230" alt="w09-20-locked-sign-in, phone width"> |

### Step 7

- **Do:** Type the right code.
- **See:** "This account can't sign in."
- **Address:** `/en/signin` · **As:** troll · **Picture:** `w09-21-locked-refused`
- **Known problems:** [UX-28](ux-review.md#ux-28)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w09-21-locked-refused.webp" width="620" alt="w09-21-locked-refused, desktop"> | <img src="img/phone/w09-21-locked-refused.webp" width="230" alt="w09-21-locked-refused, phone width"> |

## The owner answers a report

### Step 8

- **Do:** As Ravi, open the overview.
- **See:** "Needs your attention (1): A customer says the price is wrong", with "Change the price", "I have fixed it", "It is right", and the date to answer by.
- **Address:** `/provider/b/{id}` · **As:** ravi · **Picture:** `w09-30-owner-report`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w09-30-owner-report.webp" width="620" alt="w09-30-owner-report, desktop"> | <img src="img/phone/w09-30-owner-report.webp" width="230" alt="w09-30-owner-report, phone width"> |

### Step 9

- **Do:** Press "It is right".
- **See:** "Your answer is sent."
- **Address:** `/provider/b/{id}` · **As:** ravi · **Picture:** `w09-31-owner-answered`
- **Known problems:** [UX-50](ux-review.md#ux-50)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w09-31-owner-answered.webp" width="620" alt="w09-31-owner-answered, desktop"> | <img src="img/phone/w09-31-owner-answered.webp" width="230" alt="w09-31-owner-answered, phone width"> |

### Step 10

- **Do:** As Arjun, press "Reports".
- **See:** Nothing needs staff, and nothing is with the shop.
- **Address:** `/admin/reports` · **As:** arjun · **Picture:** `w09-40-reports-after-answer`
- **Known problems:** [UX-50](ux-review.md#ux-50)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w09-40-reports-after-answer.webp" width="620" alt="w09-40-reports-after-answer, desktop"> | <img src="img/phone/w09-40-reports-after-answer.webp" width="230" alt="w09-40-reports-after-answer, phone width"> |

### Step 11

- **Do:** Press "Closed".
- **See:** The report, closed as "The shop says it is right".
- **Address:** `/admin/reports` · **As:** arjun · **Picture:** `w09-42-reports-closed`
- **Known problems:** [UX-50](ux-review.md#ux-50)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w09-42-reports-closed.webp" width="620" alt="w09-42-reports-closed, desktop"> | <img src="img/phone/w09-42-reports-closed.webp" width="230" alt="w09-42-reports-closed, phone width"> |

## Undoing

### Step 12

- **Do:** Open City Bike Rentals and press "Lift the suspension".
- **See:** Reason, a note for other staff, a new code.
- **Address:** `/admin/businesses/{id}` · **As:** arjun · **Picture:** `w09-41-lift-form`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w09-41-lift-form.webp" width="620" alt="w09-41-lift-form, desktop"> | <img src="img/phone/w09-41-lift-form.webp" width="230" alt="w09-41-lift-form, phone width"> |

### Step 13

- **Do:** Fill it in and press "Lift the suspension".
- **See:** "The suspension is lifted. Search and its pages follow within a few minutes."
- **Address:** `/admin/businesses/{id}` · **As:** arjun · **Picture:** `w09-43-suspension-lifted`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w09-43-suspension-lifted.webp" width="620" alt="w09-43-suspension-lifted, desktop"> | <img src="img/phone/w09-43-suspension-lifted.webp" width="230" alt="w09-43-suspension-lifted, phone width"> |

### Step 14

- **Do:** Open the locked person and press "Unlock this account".
- **See:** Reason, note and code.
- **Address:** `/admin/users/{id}` · **As:** arjun · **Picture:** `w09-44-unlock-form`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w09-44-unlock-form.webp" width="620" alt="w09-44-unlock-form, desktop"> | <img src="img/phone/w09-44-unlock-form.webp" width="230" alt="w09-44-unlock-form, phone width"> |

### Step 15

- **Do:** Press Unlock.
- **See:** "The account is unlocked. The person can sign in again."
- **Address:** `/admin/users/{id}` · **As:** arjun · **Picture:** `w09-45-unlocked`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w09-45-unlocked.webp" width="620" alt="w09-45-unlocked, desktop"> | <img src="img/phone/w09-45-unlocked.webp" width="230" alt="w09-45-unlocked, phone width"> |

## Deleting an account

### Step 16

- **Do:** As Asha, open "Account", "Your data", and press "What stays, and for how long".
- **See:** What is deleted, and what is kept and for how long: a claim's papers and messages, that a claim was made, your agreement, the security record, the sign-in code's record.
- **Address:** `/en/account` · **As:** asha · **Picture:** `w09-50-delete-what-stays`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w09-50-delete-what-stays.webp" width="620" alt="w09-50-delete-what-stays, desktop"> | <img src="img/phone/w09-50-delete-what-stays.webp" width="230" alt="w09-50-delete-what-stays, phone width"> |

### Step 17

- **Do:** Press "Delete my account".
- **See:** "Delete your account? This can't be undone." with "Keep my account" and "Send me a code to delete it".
- **Address:** `/en/account` · **As:** asha · **Picture:** `w09-51-delete-confirm`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w09-51-delete-confirm.webp" width="620" alt="w09-51-delete-confirm, desktop"> | <img src="img/phone/w09-51-delete-confirm.webp" width="230" alt="w09-51-delete-confirm, phone width"> |

### Step 18

- **Do:** Press "Send me a code to delete it".
- **See:** "Confirm it's you": the code deletes the account and does nothing else.
- **Address:** `/en/account` · **As:** asha · **Picture:** `w09-52-delete-code`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w09-52-delete-code.webp" width="620" alt="w09-52-delete-code, desktop"> | <img src="img/phone/w09-52-delete-code.webp" width="230" alt="w09-52-delete-code, phone width"> |

### Step 19

- **Do:** Type the code and press "Delete my account".
- **See:** "Your account is being deleted. It takes a few minutes."
- **Address:** `/en/account/deleted` · **As:** asha · **Picture:** `w09-53-deleted`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w09-53-deleted.webp" width="620" alt="w09-53-deleted, desktop"> | <img src="img/phone/w09-53-deleted.webp" width="230" alt="w09-53-deleted, phone width"> |
