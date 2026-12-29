<!-- Written by tools/build-pages.mjs from tools/journeys/w08.txt and the pictures in img/. Change those and run it again; don't edit this page. -->

# W-08 · Staff keep the listings right

Every list of the staff console, then five pieces of work: a grievance, a new business name, a website, suspending a business, and locking an account.

- **Who:** Arjun, a platform admin.
- **Before:** W-07: a grievance from W-01, a new name and a website from W-06 and a price report wait.
- **Script that takes the pictures:** `Docs/testing/workflows/tools/08-staff-moderation.mjs`

[All journeys](README.md) · [What the review found](ux-review.md)

## The lists

### Step 1

- **Do:** Open `/admin`.
- **See:** A tile for each list.
- **Address:** `/admin` · **As:** arjun · **Picture:** `w08-01-console-home`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w08-01-console-home.webp" width="620" alt="w08-01-console-home, desktop"> | <img src="img/phone/w08-01-console-home.webp" width="230" alt="w08-01-console-home, phone width"> |

### Step 2

- **Do:** Press "Reports".
- **See:** Three tabs: "Needs you", "With the shop", "Closed".
- **Address:** `/admin/reports` · **As:** arjun · **Picture:** `w08-02-reports-queue`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w08-02-reports-queue.webp" width="620" alt="w08-02-reports-queue, desktop"> | <img src="img/phone/w08-02-reports-queue.webp" width="230" alt="w08-02-reports-queue, phone width"> |

### Step 3

- **Do:** Press "Grievances".
- **See:** The tickets, with the date each must be acknowledged or resolved by.
- **Address:** `/admin/grievances` · **As:** arjun · **Picture:** `w08-03-grievances-queue`
- **Known problems:** [UX-51](ux-review.md#ux-51), [BUG-062](../../delivery/bugs.md)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w08-03-grievances-queue.webp" width="620" alt="w08-03-grievances-queue, desktop"> | <img src="img/phone/w08-03-grievances-queue.webp" width="230" alt="w08-03-grievances-queue, phone width"> |

### Step 4

- **Do:** Press "Names".
- **See:** New names of verified businesses waiting for a check.
- **Address:** `/admin/business-renames` · **As:** arjun · **Picture:** `w08-04-names-queue`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w08-04-names-queue.webp" width="620" alt="w08-04-names-queue, desktop"> | <img src="img/phone/w08-04-names-queue.webp" width="230" alt="w08-04-names-queue, phone width"> |

### Step 5

- **Do:** Press "Websites".
- **See:** Websites of verified businesses waiting for a check: the link asked for, and what customers see now.
- **Address:** `/admin/business-websites` · **As:** arjun · **Picture:** `w08-09-websites-queue`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w08-09-websites-queue.webp" width="620" alt="w08-09-websites-queue, desktop"> | <img src="img/phone/w08-09-websites-queue.webp" width="230" alt="w08-09-websites-queue, phone width"> |

### Step 6

- **Do:** Press "Branches".
- **See:** Nothing to check now.
- **Address:** `/admin/branches` · **As:** arjun · **Picture:** `w08-05-branches-queue`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w08-05-branches-queue.webp" width="620" alt="w08-05-branches-queue, desktop"> | <img src="img/phone/w08-05-branches-queue.webp" width="230" alt="w08-05-branches-queue, phone width"> |

### Step 7

- **Do:** Press "Businesses".
- **See:** "Find a business" by name or id.
- **Address:** `/admin/businesses` · **As:** arjun · **Picture:** `w08-06-businesses`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w08-06-businesses.webp" width="620" alt="w08-06-businesses, desktop"> | <img src="img/phone/w08-06-businesses.webp" width="230" alt="w08-06-businesses, phone width"> |

### Step 8

- **Do:** Press "People".
- **See:** "Find a person" by the whole mobile number: "Every search is recorded with your name on it."
- **Address:** `/admin/users` · **As:** arjun · **Picture:** `w08-07-people`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w08-07-people.webp" width="620" alt="w08-07-people, desktop"> | <img src="img/phone/w08-07-people.webp" width="230" alt="w08-07-people, phone width"> |

### Step 9

- **Do:** Press "Searches".
- **See:** "Searches that found nothing", counted without who searched.
- **Address:** `/admin/zero-results` · **As:** arjun · **Picture:** `w08-08-searches`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w08-08-searches.webp" width="620" alt="w08-08-searches, desktop"> | <img src="img/phone/w08-08-searches.webp" width="230" alt="w08-08-searches, phone width"> |

## A grievance

### Step 10

- **Do:** Press "Grievances" and open the ticket.
- **See:** The complaint, the contact (masked), the two dates, "Take the ticket", Acknowledge, and the decision.
- **Address:** `/admin/grievances/{id}` · **As:** arjun · **Picture:** `w08-10-grievance-case`
- **Known problems:** [UX-48](ux-review.md#ux-48)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w08-10-grievance-case.webp" width="620" alt="w08-10-grievance-case, desktop"> | <img src="img/phone/w08-10-grievance-case.webp" width="230" alt="w08-10-grievance-case, phone width"> |

### Step 11

- **Do:** Press Acknowledge.
- **See:** Status "Acknowledged".
- **Address:** `/admin/grievances/{id}` · **As:** arjun · **Picture:** `w08-11-grievance-acknowledged`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w08-11-grievance-acknowledged.webp" width="620" alt="w08-11-grievance-acknowledged, desktop"> | <img src="img/phone/w08-11-grievance-acknowledged.webp" width="230" alt="w08-11-grievance-acknowledged, phone width"> |

### Step 12

- **Do:** Choose Resolved, reason "Resolved another way", and write a note to the complainant.
- **See:** The decision filled in.
- **Address:** `/admin/grievances/{id}` · **As:** arjun · **Picture:** `w08-12-grievance-decision`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w08-12-grievance-decision.webp" width="620" alt="w08-12-grievance-decision, desktop"> | <img src="img/phone/w08-12-grievance-decision.webp" width="230" alt="w08-12-grievance-decision, phone width"> |

### Step 13

- **Do:** Press "Save the decision".
- **See:** Status "Resolved", with the decision and its note.
- **Address:** `/admin/grievances/{id}` · **As:** arjun · **Picture:** `w08-13-grievance-resolved`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w08-13-grievance-resolved.webp" width="620" alt="w08-13-grievance-resolved, desktop"> | <img src="img/phone/w08-13-grievance-resolved.webp" width="230" alt="w08-13-grievance-resolved, phone width"> |

## A new name

### Step 14

- **Do:** Press "Names" and open the new name.
- **See:** What customers see now, what the owner asked for, and the decision.
- **Address:** `/admin/business-renames/{id}` · **As:** arjun · **Picture:** `w08-20-rename-case`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w08-20-rename-case.webp" width="620" alt="w08-20-rename-case, desktop"> | <img src="img/phone/w08-20-rename-case.webp" width="230" alt="w08-20-rename-case, phone width"> |

### Step 15

- **Do:** Choose "Approve the new name", reason "The new name matches the business", press "Save decision".
- **See:** "Customers will see the new name straight away … Press Confirm to save."
- **Address:** `/admin/business-renames/{id}` · **As:** arjun · **Picture:** `w08-21-rename-confirm`
- **Known problems:** [UX-47](ux-review.md#ux-47)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w08-21-rename-confirm.webp" width="620" alt="w08-21-rename-confirm, desktop"> | <img src="img/phone/w08-21-rename-confirm.webp" width="230" alt="w08-21-rename-confirm, phone width"> |

### Step 16

- **Do:** Press Confirm.
- **See:** "Decision saved. The new name is now shown."
- **Address:** `/admin/business-renames/{id}` · **As:** arjun · **Picture:** `w08-22-rename-approved`
- **Known problems:** [UX-62](ux-review.md#ux-62)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w08-22-rename-approved.webp" width="620" alt="w08-22-rename-approved, desktop"> | <img src="img/phone/w08-22-rename-approved.webp" width="230" alt="w08-22-rename-approved, phone width"> |

## A website

### Step 17

- **Do:** Press "Websites" and open the shop's.
- **See:** The link as the owner typed it, the address it opens on a line of its own, "Open it in a new tab", what to look at, and the decision.
- **Address:** `/admin/business-websites/{id}` · **As:** arjun · **Picture:** `w08-60-website-case`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w08-60-website-case.webp" width="620" alt="w08-60-website-case, desktop"> | <img src="img/phone/w08-60-website-case.webp" width="230" alt="w08-60-website-case, phone width"> |

### Step 18

- **Do:** Open the link and look at it, then choose "Show this website to customers" with a reason and press "Save decision".
- **See:** What will happen, and "Press Confirm to save."
- **Address:** `/admin/business-websites/{id}` · **As:** arjun · **Picture:** `w08-61-website-confirm`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w08-61-website-confirm.webp" width="620" alt="w08-61-website-confirm, desktop"> | <img src="img/phone/w08-61-website-confirm.webp" width="230" alt="w08-61-website-confirm, phone width"> |

### Step 19

- **Do:** Press Confirm.
- **See:** "Decision saved. Customers now see this website."
- **Address:** `/admin/business-websites/{id}` · **As:** arjun · **Picture:** `w08-62-website-approved`
- **Known problems:** [UX-62](ux-review.md#ux-62)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w08-62-website-approved.webp" width="620" alt="w08-62-website-approved, desktop"> | <img src="img/phone/w08-62-website-approved.webp" width="230" alt="w08-62-website-approved, phone width"> |

### Step 20

- **Do:** As a signed-in customer, open the shop's page.
- **See:** "Website" beside Call and Directions. It opens in a new tab.
- **Address:** `/en/b/sri-balaji-electricals-{id}` · **As:** asha · **Picture:** `w08-63-website-for-customers`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w08-63-website-for-customers.webp" width="620" alt="w08-63-website-for-customers, desktop"> | <img src="img/phone/w08-63-website-for-customers.webp" width="230" alt="w08-63-website-for-customers, phone width"> |

## Suspending a business

### Step 21

- **Do:** Press "Businesses", type `City Bike`, press Search.
- **See:** One business found.
- **Address:** `/admin/businesses` · **As:** arjun · **Picture:** `w08-30-business-found`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w08-30-business-found.webp" width="620" alt="w08-30-business-found, desktop"> | <img src="img/phone/w08-30-business-found.webp" width="230" alt="w08-30-business-found, phone width"> |

### Step 22

- **Do:** Open it.
- **See:** State, shown to customers, verification, management; People; Branches; History.
- **Address:** `/admin/businesses/{id}` · **As:** arjun · **Picture:** `w08-31-business-page`
- **Known problems:** [BUG-062](../../delivery/bugs.md)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w08-31-business-page.webp" width="620" alt="w08-31-business-page, desktop"> | <img src="img/phone/w08-31-business-page.webp" width="230" alt="w08-31-business-page, phone width"> |

### Step 23

- **Do:** Press "Suspend this business", then Suspend with nothing filled in.
- **See:** What suspending does, and a red message under each of the three boxes: the reason, the note and the code.
- **Address:** `/admin/businesses/{id}` · **As:** arjun · **Picture:** `w08-32-suspend-empty`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w08-32-suspend-empty.webp" width="620" alt="w08-32-suspend-empty, desktop"> | <img src="img/phone/w08-32-suspend-empty.webp" width="230" alt="w08-32-suspend-empty, phone width"> |

### Step 24

- **Do:** Choose a reason, write a note for other staff, and type a new code from the authenticator app.
- **See:** The form filled in.
- **Address:** `/admin/businesses/{id}` · **As:** arjun · **Picture:** `w08-33-suspend-filled`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w08-33-suspend-filled.webp" width="620" alt="w08-33-suspend-filled, desktop"> | <img src="img/phone/w08-33-suspend-filled.webp" width="230" alt="w08-33-suspend-filled, phone width"> |

### Step 25

- **Do:** Press Suspend.
- **See:** "The business is suspended. Search and its pages follow within a few minutes."
- **Address:** `/admin/businesses/{id}` · **As:** arjun · **Picture:** `w08-34-suspended`
- **Known problems:** [UX-52](ux-review.md#ux-52)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w08-34-suspended.webp" width="620" alt="w08-34-suspended, desktop"> | <img src="img/phone/w08-34-suspended.webp" width="230" alt="w08-34-suspended, phone width"> |

## Locking an account

### Step 26

- **Do:** Press "People", type the whole number, press Search.
- **See:** "Account found".
- **Address:** `/admin/users` · **As:** arjun · **Picture:** `w08-40-person-found`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w08-40-person-found.webp" width="620" alt="w08-40-person-found, desktop"> | <img src="img/phone/w08-40-person-found.webp" width="230" alt="w08-40-person-found, phone width"> |

### Step 27

- **Do:** Open it.
- **See:** The account, when it joined, its businesses, "Lock this account".
- **Address:** `/admin/users/{id}` · **As:** arjun · **Picture:** `w08-41-person-page`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w08-41-person-page.webp" width="620" alt="w08-41-person-page, desktop"> | <img src="img/phone/w08-41-person-page.webp" width="230" alt="w08-41-person-page, phone width"> |

### Step 28

- **Do:** For another account (one that made false claims), press "Lock this account": reason "Fraud", a note, a new code.
- **See:** The form filled in.
- **Address:** `/admin/users/{id}` · **As:** arjun · **Picture:** `w08-42-lock-filled`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w08-42-lock-filled.webp" width="620" alt="w08-42-lock-filled, desktop"> | <img src="img/phone/w08-42-lock-filled.webp" width="230" alt="w08-42-lock-filled, phone width"> |

### Step 29

- **Do:** Press Lock.
- **See:** "The account is locked, and the person is signed out everywhere."
- **Address:** `/admin/users/{id}` · **As:** arjun · **Picture:** `w08-43-locked`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w08-43-locked.webp" width="620" alt="w08-43-locked, desktop"> | <img src="img/phone/w08-43-locked.webp" width="230" alt="w08-43-locked, phone width"> |

## A report the shop was asked about

### Step 30

- **Do:** Press "Reports", then "With the shop".
- **See:** The price report, with the date the shop has until.
- **Address:** `/admin/reports` · **As:** arjun · **Picture:** `w08-50-reports-with-shop`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w08-50-reports-with-shop.webp" width="620" alt="w08-50-reports-with-shop, desktop"> | <img src="img/phone/w08-50-reports-with-shop.webp" width="230" alt="w08-50-reports-with-shop, phone width"> |

### Step 31

- **Do:** Open it.
- **See:** What customers see, what people said, where it stands, and the decision.
- **Address:** `/admin/reports/{id}` · **As:** arjun · **Picture:** `w08-51-report-case`
- **Known problems:** [UX-49](ux-review.md#ux-49), [BUG-055](../../delivery/bugs.md)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w08-51-report-case.webp" width="620" alt="w08-51-report-case, desktop"> | <img src="img/phone/w08-51-report-case.webp" width="230" alt="w08-51-report-case, phone width"> |
