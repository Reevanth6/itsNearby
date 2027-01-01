<!-- Written by tools/build-pages.mjs from tools/journeys/a02.txt and the pictures in img/. Change those and run it again; don't edit this page. -->

# A-02 · Android: an owner

The business side of the Android app: Today, the live status, hours and holidays, and a claim's reply and appeal. Adding a business, branches and products are done on the web.

- **Who:** Ravi (verified owner), Nisha (asked for more information), Farid (refused).
- **Before:** W-10 leaves Nisha's and Farid's claims open for these screens.
- **Script that takes the pictures:** `mobile/tool/walkthrough/provider_walk_test.dart`

[All journeys](README.md) · [What the review found](ux-review.md)

## Business mode

### Step 1

- **Do:** Sign in as Ravi.
- **See:** The customer's home, with an account button in place of "Sign in".
- **Picture:** `a02-01-home-owner`

<img src="img/android/a02-01-home-owner.webp" width="300" alt="a02-01-home-owner">

### Step 2

- **Do:** Press the account button.
- **See:** "Your account": "Switch to business mode", "Your data" (opens the website), "Terms, privacy and grievances", "Sign out", "Sign out of all devices".
- **Picture:** `a02-02-account-menu`

<img src="img/android/a02-02-account-menu.webp" width="300" alt="a02-02-account-menu">

### Step 3

- **Do:** Press "Switch to business mode".
- **See:** Today: verification with "Message from our team", the branch, its status with Available, Busy, Unavailable, Opening hours, Holidays, "Needs your attention".
- **Picture:** `a02-03-today`
- **Known problems:** [UX-57](ux-review.md#ux-57)

<img src="img/android/a02-03-today.webp" width="300" alt="a02-03-today">

## Live status

### Step 4

- **Do:** Press "Change" under the status.
- **See:** "For how long?": 1, 2, 4, 8, 12 or 24 hours; beside it, the length chosen and the time it ends. "Until closing (9:00 PM)" is offered while the branch is open.
- **Picture:** `a02-04-status-duration`

<img src="img/android/a02-04-status-duration.webp" width="300" alt="a02-04-status-duration">

### Step 5

- **Do:** Press Busy.
- **See:** "Status set: Busy until …. After this time customers see “Not recently confirmed”."
- **Picture:** `a02-05-status-busy`

<img src="img/android/a02-05-status-busy.webp" width="300" alt="a02-05-status-busy">

## Hours

### Step 6

- **Do:** Press "Opening hours".
- **See:** Each day: Closed, Set times, Open 24 hours; the opening and closing times; "Add hours for …".
- **Picture:** `a02-06-hours`
- **Known problems:** [UX-58](ux-review.md#ux-58)

<img src="img/android/a02-06-hours.webp" width="300" alt="a02-06-hours">

### Step 7

- **Do:** Go back and press "Holidays and special hours".
- **See:** The holidays, and "Add a holiday or special hours".
- **Picture:** `a02-07-special-days`

<img src="img/android/a02-07-special-days.webp" width="300" alt="a02-07-special-days">

### Step 8

- **Do:** Press "Add a holiday or special hours".
- **See:** From, To, what changes (closed, special hours, emergency service only), a note for customers.
- **Picture:** `a02-08-special-form`

<img src="img/android/a02-08-special-form.webp" width="300" alt="a02-08-special-form">

## A claim that needs more

### Step 9

- **Do:** Sign in as Nisha and switch to business mode.
- **See:** "Verification: We need more information" with Reply, and "Needs your attention (1)".
- **Picture:** `a02-20-today-claim-open`

<img src="img/android/a02-20-today-claim-open.webp" width="300" alt="a02-20-today-claim-open">

### Step 10

- **Do:** Press Reply.
- **See:** The claim: status, "Reply by …", the message from the team, "Add more evidence".
- **Picture:** `a02-21-claim-more-info`
- **Known problems:** [UX-58](ux-review.md#ux-58)

<img src="img/android/a02-21-claim-more-info.webp" width="300" alt="a02-21-claim-more-info">

### Step 11

- **Do:** Scroll down.
- **See:** "Choose a file", "Take a photo", "Your reply", "Send to our team".
- **Picture:** `a02-22-claim-more-info-lower`

<img src="img/android/a02-22-claim-more-info-lower.webp" width="300" alt="a02-22-claim-more-info-lower">

### Step 12

- **Do:** Choose "Photo of your tools, or of you at work (only if you have no shop)": for someone who works from home or goes to customers.
- **See:** What to leave out of the photo (other people, and anything that shows where you or a customer lives), and "Take a photo" first. "Withdraw claim" is at the foot.
- **Picture:** `a02-23-claim-work-photo`

<img src="img/android/a02-23-claim-work-photo.webp" width="300" alt="a02-23-claim-work-photo">

## A refused claim

### Step 13

- **Do:** Sign in as Farid and switch to business mode.
- **See:** "Verification: Not approved." with "See details"; "Needs your attention (0)".
- **Picture:** `a02-30-today-claim-refused`
- **Known problems:** [UX-34](ux-review.md#ux-34)

<img src="img/android/a02-30-today-claim-refused.webp" width="300" alt="a02-30-today-claim-refused">

### Step 14

- **Do:** Press "See details".
- **See:** "Status: Not approved", why, "You can appeal until …", the message from the team.
- **Picture:** `a02-31-claim-refused`

<img src="img/android/a02-31-claim-refused.webp" width="300" alt="a02-31-claim-refused">

### Step 15

- **Do:** Scroll down.
- **See:** "Write your appeal", "Your documents".
- **Picture:** `a02-32-claim-refused-lower`
- **Known problems:** [UX-58](ux-review.md#ux-58)

<img src="img/android/a02-32-claim-refused-lower.webp" width="300" alt="a02-32-claim-refused-lower">

### Step 16

- **Do:** Scroll to the foot.
- **See:** The whole history, newest first.
- **Picture:** `a02-33-claim-appeal`

<img src="img/android/a02-33-claim-appeal.webp" width="300" alt="a02-33-claim-appeal">

### Step 17

- **Do:** Press "Write your appeal".
- **See:** "Send appeal": why we should look again (20 to 2000 characters), and "Send appeal".
- **Picture:** `a02-34-appeal-form`

<img src="img/android/a02-34-appeal-form.webp" width="300" alt="a02-34-appeal-form">
