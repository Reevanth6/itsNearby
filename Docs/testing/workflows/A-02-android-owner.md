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
- **See:** Today: the business with "Verified business" and your role, its branch, "Verification" with "Message from our team", "Live status" with Available, Busy and Unavailable, Opening hours, Holidays and special hours. What needs an answer comes first: here "Needs your attention (1)", a customer's report about the opening hours.
- **Picture:** `a02-03-today`

<img src="img/android/a02-03-today.webp" width="300" alt="a02-03-today">

## Live status

### Step 4

- **Do:** Press "Change" beside "A new status lasts 4 hours."
- **See:** "For how long?" slides up: 1, 2, 4, 8, 12 or 24 hours, and "Until closing (9:00 PM)" while the branch is open; when the status would end; "Set Available for 4 hours". The length you pick is kept for the next status too.
- **Picture:** `a02-04-status-duration`

<img src="img/android/a02-04-status-duration.webp" width="300" alt="a02-04-status-duration">

### Step 5

- **Do:** Close it and press Busy.
- **See:** Busy has a tick and a colour, "Until …" stands beside "Live status", and "Status set: Busy until …. After this time customers see “Not recently confirmed”."
- **Picture:** `a02-05-status-busy`

<img src="img/android/a02-05-status-busy.webp" width="300" alt="a02-05-status-busy">

## Hours

### Step 6

- **Do:** Press "Opening hours".
- **See:** Each day: Closed, Set times, Open 24 hours; Opens and Closes, "Open until midnight", "+ Add hours"; copying Monday to other days. "Save opening hours" stays at the foot.
- **Picture:** `a02-06-hours`

<img src="img/android/a02-06-hours.webp" width="300" alt="a02-06-hours">

### Step 7

- **Do:** Go back and press "Holidays and special hours".
- **See:** The holidays with their kind, and "Add a holiday or special hours" at the foot.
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
- **See:** "Needs your attention (1)" comes first: "Our team needs more information for your claim. Reply by …", with Reply. "Not verified yet" stands under the name.
- **Picture:** `a02-20-today-claim-open`

<img src="img/android/a02-20-today-claim-open.webp" width="300" alt="a02-20-today-claim-open">

### Step 10

- **Do:** Press Reply.
- **See:** The claim: "We need more from you", "Reply by …", the message from the team, "Add more evidence". "Write your reply" stays at the foot.
- **Picture:** `a02-21-claim-more-info`

<img src="img/android/a02-21-claim-more-info.webp" width="300" alt="a02-21-claim-more-info">

### Step 11

- **Do:** Scroll down.
- **See:** "Choose a file" and "Take a photo", "Your documents", the history, "Withdraw claim".
- **Picture:** `a02-22-claim-more-info-lower`

<img src="img/android/a02-22-claim-more-info-lower.webp" width="300" alt="a02-22-claim-more-info-lower">

### Step 12

- **Do:** Under "What is this file?", choose "Photo of your tools, or of you at work (only if you have no shop)": for someone who works from home or goes to customers.
- **See:** What to leave out of the photo (other people, and anything that shows where you or a customer lives), and "Take a photo" first.
- **Picture:** `a02-23-claim-work-photo`

<img src="img/android/a02-23-claim-work-photo.webp" width="300" alt="a02-23-claim-work-photo">

### Step 13

- **Do:** Press "Write your reply".
- **See:** The reply (up to 1000 characters), how many new files go with it, and "Send to our team". Go back for a file: what you wrote stays.
- **Picture:** `a02-24-claim-reply`

<img src="img/android/a02-24-claim-reply.webp" width="300" alt="a02-24-claim-reply">

## A refused claim

### Step 14

- **Do:** Sign in as Farid and switch to business mode.
- **See:** "Verification: Not approved." with "See details"; "Nothing needs your attention."
- **Picture:** `a02-30-today-claim-refused`
- **Known problems:** [UX-34](ux-review.md#ux-34)

<img src="img/android/a02-30-today-claim-refused.webp" width="300" alt="a02-30-today-claim-refused">

### Step 15

- **Do:** Press "See details".
- **See:** "Not approved", why, "You can appeal until …", the message from the team. "Write your appeal" stays at the foot.
- **Picture:** `a02-31-claim-refused`

<img src="img/android/a02-31-claim-refused.webp" width="300" alt="a02-31-claim-refused">

### Step 16

- **Do:** Scroll down.
- **See:** The files that can go with an appeal, and "Your documents".
- **Picture:** `a02-32-claim-refused-lower`

<img src="img/android/a02-32-claim-refused-lower.webp" width="300" alt="a02-32-claim-refused-lower">

### Step 17

- **Do:** Scroll to the foot.
- **See:** The whole history, oldest first.
- **Picture:** `a02-33-claim-appeal`

<img src="img/android/a02-33-claim-appeal.webp" width="300" alt="a02-33-claim-appeal">

### Step 18

- **Do:** Press "Write your appeal".
- **See:** Why we should look again (20 to 2000 characters), how many new files go with it, and "Send appeal".
- **Picture:** `a02-34-appeal-form`

<img src="img/android/a02-34-appeal-form.webp" width="300" alt="a02-34-appeal-form">
