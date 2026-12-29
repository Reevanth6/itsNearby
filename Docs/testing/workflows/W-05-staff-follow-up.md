<!-- Written by tools/build-pages.mjs from tools/journeys/w05.txt and the pictures in img/. Change those and run it again; don't edit this page. -->

# W-05 · Staff follow up

The second round for staff: a shop's location, the reply to a request for more, an appeal a moderator may not decide, and the two cases only a platform admin can take.

- **Who:** Kavya (moderator) and Arjun (platform admin, mobile 99999 00032).
- **Before:** W-04: a shop location waits for a check, Meena replied, Imran appealed, and Green Nest PG is escalated.
- **Script that takes the pictures:** `Docs/testing/workflows/tools/05-staff-follow-up.mjs`

[All journeys](README.md) · [What the review found](ux-review.md)

## A shop location

### Step 1

- **Do:** As Kavya, press "Branches".
- **See:** "Branches to check": shop locations and phone changes. One location waits.
- **Address:** `/admin/branches` · **As:** kavya · **Picture:** `w05-01-branches-queue`
- **Known problems:** [UX-51](ux-review.md#ux-51)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w05-01-branches-queue.webp" width="620" alt="w05-01-branches-queue, desktop"> | <img src="img/phone/w05-01-branches-queue.webp" width="230" alt="w05-01-branches-queue, phone width"> |

### Step 2

- **Do:** Open "Jayanagar".
- **See:** The current and the proposed location side by side, the source ("Owner's phone GPS (±12 m)"), a map link, and the decision.
- **Address:** `/admin/branches/locations/{id}` · **As:** kavya · **Picture:** `w05-02-location-case`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w05-02-location-case.webp" width="620" alt="w05-02-location-case, desktop"> | <img src="img/phone/w05-02-location-case.webp" width="230" alt="w05-02-location-case, phone width"> |

### Step 3

- **Do:** Choose "Accept the location", reason "The location is right", press "Save decision".
- **See:** A line says what will happen, and the button becomes "Confirm".
- **Address:** `/admin/branches/locations/{id}` · **As:** kavya · **Picture:** `w05-03-location-confirm`
- **Known problems:** [UX-47](ux-review.md#ux-47)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w05-03-location-confirm.webp" width="620" alt="w05-03-location-confirm, desktop"> | <img src="img/phone/w05-03-location-confirm.webp" width="230" alt="w05-03-location-confirm, phone width"> |

### Step 4

- **Do:** Press Confirm.
- **See:** "Decision saved. The owner can now publish the branch."
- **Address:** `/admin/branches/locations/{id}` · **As:** kavya · **Picture:** `w05-04-location-accepted`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w05-04-location-accepted.webp" width="620" alt="w05-04-location-accepted, desktop"> | <img src="img/phone/w05-04-location-accepted.webp" width="230" alt="w05-04-location-accepted, phone width"> |

## The reply

### Step 5

- **Do:** Press "Claims" and open "Meena Home Plumbing".
- **See:** The new GST certificate under Evidence, and "Claimant replied … with 1 file: …" at the foot of History.
- **Address:** `/admin/verification/{id}` · **As:** kavya · **Picture:** `w05-10-case-with-reply`
- **Known problems:** [UX-46](ux-review.md#ux-46)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w05-10-case-with-reply.webp" width="620" alt="w05-10-case-with-reply, desktop"> | <img src="img/phone/w05-10-case-with-reply.webp" width="230" alt="w05-10-case-with-reply, phone width"> |

### Step 6

- **Do:** Choose Approve, "Documents verified", press "Record decision".
- **See:** Status "Decided".
- **Address:** `/admin/verification/{id}` · **As:** kavya · **Picture:** `w05-11-case-reply-approved`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w05-11-case-reply-approved.webp" width="620" alt="w05-11-case-reply-approved, desktop"> | <img src="img/phone/w05-11-case-reply-approved.webp" width="230" alt="w05-11-case-reply-approved, phone width"> |

## What a moderator may not decide

### Step 7

- **Do:** Press "Back to the queue".
- **See:** Two cases: Green Nest PG (High risk) and City Bike Rentals (Appeal).
- **Address:** `/admin/verification` · **As:** kavya · **Picture:** `w05-20-queue-appeal`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w05-20-queue-appeal.webp" width="620" alt="w05-20-queue-appeal, desktop"> | <img src="img/phone/w05-20-queue-appeal.webp" width="230" alt="w05-20-queue-appeal, phone width"> |

### Step 8

- **Do:** Open "City Bike Rentals".
- **See:** The appeal's reason, and "Only a Platform Admin takes and decides cases in this queue (Appeal)." No "Take case".
- **Address:** `/admin/verification/{id}` · **As:** kavya · **Picture:** `w05-21-appeal-own-decision`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w05-21-appeal-own-decision.webp" width="620" alt="w05-21-appeal-own-decision, desktop"> | <img src="img/phone/w05-21-appeal-own-decision.webp" width="230" alt="w05-21-appeal-own-decision, phone width"> |

## The platform admin

### Step 9

- **Do:** As Arjun, set up the authenticator as in W-03, open Claims, then "Green Nest PG".
- **See:** "Escalated: … Policy question" and the moderator's internal note.
- **Address:** `/admin/verification/{id}` · **As:** arjun · **Picture:** `w05-30-escalated-case`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w05-30-escalated-case.webp" width="620" alt="w05-30-escalated-case, desktop"> | <img src="img/phone/w05-30-escalated-case.webp" width="230" alt="w05-30-escalated-case, phone width"> |

### Step 10

- **Do:** Take the case, choose Approve, "Documents verified", write an internal note, press "Record decision".
- **See:** Status "Decided".
- **Address:** `/admin/verification/{id}` · **As:** arjun · **Picture:** `w05-31-escalated-approved`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w05-31-escalated-approved.webp" width="620" alt="w05-31-escalated-approved, desktop"> | <img src="img/phone/w05-31-escalated-approved.webp" width="230" alt="w05-31-escalated-approved, phone width"> |

### Step 11

- **Do:** Open "City Bike Rentals" and take it.
- **See:** The decision is now "Uphold the appeal (review again)" or "Deny the appeal".
- **Address:** `/admin/verification/{id}` · **As:** arjun · **Picture:** `w05-40-appeal-case`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w05-40-appeal-case.webp" width="620" alt="w05-40-appeal-case, desktop"> | <img src="img/phone/w05-40-appeal-case.webp" width="230" alt="w05-40-appeal-case, phone width"> |

### Step 12

- **Do:** Choose "Uphold the appeal", reason "The decision was wrong", and write a note to the claimant.
- **See:** The form filled in.
- **Address:** `/admin/verification/{id}` · **As:** arjun · **Picture:** `w05-41-appeal-uphold`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w05-41-appeal-uphold.webp" width="620" alt="w05-41-appeal-uphold, desktop"> | <img src="img/phone/w05-41-appeal-uphold.webp" width="230" alt="w05-41-appeal-uphold, phone width"> |

### Step 13

- **Do:** Press "Record decision".
- **See:** "The decision was saved." and the usual form again: Approve, Reject, Ask for more information.
- **Address:** `/admin/verification/{id}` · **As:** arjun · **Picture:** `w05-42-appeal-upheld`
- **Known problems:** [UX-45](ux-review.md#ux-45)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w05-42-appeal-upheld.webp" width="620" alt="w05-42-appeal-upheld, desktop"> | <img src="img/phone/w05-42-appeal-upheld.webp" width="230" alt="w05-42-appeal-upheld, phone width"> |

### Step 14

- **Do:** Choose Approve, "Documents verified", press "Record decision".
- **See:** Status "Decided"; the listing is "verified".
- **Address:** `/admin/verification/{id}` · **As:** arjun · **Picture:** `w05-43-appeal-approved`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w05-43-appeal-approved.webp" width="620" alt="w05-43-appeal-approved, desktop"> | <img src="img/phone/w05-43-appeal-approved.webp" width="230" alt="w05-43-appeal-approved, phone width"> |

### Step 15

- **Do:** Press "Back to the queue".
- **See:** "No open cases."
- **Address:** `/admin/verification` · **As:** arjun · **Picture:** `w05-44-queue-empty`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w05-44-queue-empty.webp" width="620" alt="w05-44-queue-empty, desktop"> | <img src="img/phone/w05-44-queue-empty.webp" width="230" alt="w05-44-queue-empty, phone width"> |
