<!-- Written by tools/build-pages.mjs from tools/journeys/w03.txt and the pictures in img/. Change those and run it again; don't edit this page. -->

# W-03 · Staff verify the claims

The staff console from the outside in: as a visitor, as someone without the role, setting up the authenticator app, then the queue, and one claim each approved, sent back for more, refused and escalated.

- **Who:** Kavya, a moderator (mobile 99999 00031). An admin gave her the role and a one-time set-up code with the worker's `staff-role grant` and `staff-factor issue` commands.
- **Before:** W-02: four claims are waiting (Sri Balaji Electricals, Meena Home Plumbing, City Bike Rentals, Green Nest PG).
- **Script that takes the pictures:** `Docs/testing/workflows/tools/03-staff-verify-claims.mjs`

[All journeys](README.md) · [What the review found](ux-review.md)

## Getting in

### Step 1

- **Do:** Open `/admin` without signing in.
- **See:** The console's menu and its home tiles show.
- **Address:** `/admin` · **As:** kavya · **Picture:** `w03-01-console-visitor`
- **Known problems:** [UX-44](ux-review.md#ux-44)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w03-01-console-visitor.webp" width="620" alt="w03-01-console-visitor, desktop"> | <img src="img/phone/w03-01-console-visitor.webp" width="230" alt="w03-01-console-visitor, phone width"> |

### Step 2

- **Do:** Press "Claims".
- **See:** "Sign in to review claims."
- **Address:** `/admin/verification` · **As:** kavya · **Picture:** `w03-02-queue-visitor`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w03-02-queue-visitor.webp" width="620" alt="w03-02-queue-visitor, desktop"> | <img src="img/phone/w03-02-queue-visitor.webp" width="230" alt="w03-02-queue-visitor, phone width"> |

### Step 3

- **Do:** Sign in as someone who has no staff role and open Claims.
- **See:** "You don't have the role for this. Ask a Platform Admin."
- **Address:** `/admin/verification` · **As:** kavya · **Picture:** `w03-03-queue-no-role`
- **Known problems:** [UX-44](ux-review.md#ux-44)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w03-03-queue-no-role.webp" width="620" alt="w03-03-queue-no-role, desktop"> | <img src="img/phone/w03-03-queue-no-role.webp" width="230" alt="w03-03-queue-no-role, phone width"> |

### Step 4

- **Do:** After the role is given, open Claims again.
- **See:** "Enter your authenticator code to continue."
- **Address:** `/admin/verification` · **As:** kavya · **Picture:** `w03-04-queue-needs-code`
- **Known problems:** [UX-44](ux-review.md#ux-44)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w03-04-queue-needs-code.webp" width="620" alt="w03-04-queue-needs-code, desktop"> | <img src="img/phone/w03-04-queue-needs-code.webp" width="230" alt="w03-04-queue-needs-code, phone width"> |

### Step 5

- **Do:** Press "Enter your authenticator code".
- **See:** "Confirm it's you": the 6-digit code, or "Set up an authenticator app" for new staff.
- **Address:** `/admin/authenticator?returnTo=%2Fadmin%2Fverification` · **As:** kavya · **Picture:** `w03-05-authenticator`
- **Known problems:** [UX-03](ux-review.md#ux-03), [BUG-049](../../delivery/bugs.md), [UX-12](ux-review.md#ux-12)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w03-05-authenticator.webp" width="620" alt="w03-05-authenticator, desktop"> | <img src="img/phone/w03-05-authenticator.webp" width="230" alt="w03-05-authenticator, phone width"> |

### Step 6

- **Do:** Press "Set up an authenticator app".
- **See:** "Your set-up code" and your mobile number.
- **Address:** `/admin/authenticator?returnTo=%2Fadmin%2Fverification` · **As:** kavya · **Picture:** `w03-06-setup-code`
- **Known problems:** [UX-03](ux-review.md#ux-03), [BUG-049](../../delivery/bugs.md)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w03-06-setup-code.webp" width="620" alt="w03-06-setup-code, desktop"> | <img src="img/phone/w03-06-setup-code.webp" width="230" alt="w03-06-setup-code, phone width"> |

### Step 7

- **Do:** Type the set-up code and the mobile number, press "Send WhatsApp code".
- **See:** "Enter the WhatsApp code".
- **Address:** `/admin/authenticator?returnTo=%2Fadmin%2Fverification` · **As:** kavya · **Picture:** `w03-07-setup-whatsapp`
- **Known problems:** [BUG-049](../../delivery/bugs.md)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w03-07-setup-whatsapp.webp" width="620" alt="w03-07-setup-whatsapp, desktop"> | <img src="img/phone/w03-07-setup-whatsapp.webp" width="230" alt="w03-07-setup-whatsapp, phone width"> |

### Step 8

- **Do:** Type the WhatsApp code, press Continue.
- **See:** A QR code and a key for the authenticator app (blurred in the picture), and a box for the first code from the app.
- **Address:** `/admin/authenticator?returnTo=%2Fadmin%2Fverification` · **As:** kavya · **Picture:** `w03-08-setup-scan`
- **Known problems:** [BUG-049](../../delivery/bugs.md)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w03-08-setup-scan.webp" width="620" alt="w03-08-setup-scan, desktop"> | <img src="img/phone/w03-08-setup-scan.webp" width="230" alt="w03-08-setup-scan, phone width"> |

## The queue

### Step 9

- **Do:** Type the app's code, press "Finish set-up", open Claims.
- **See:** Four numbers (On track, Due soon, Overdue, Not taken), the queues, two filters, and the cases with the oldest due first.
- **Address:** `/admin/verification` · **As:** kavya · **Picture:** `w03-10-queue`
- **Known problems:** [UX-51](ux-review.md#ux-51)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w03-10-queue.webp" width="620" alt="w03-10-queue, desktop"> | <img src="img/phone/w03-10-queue.webp" width="230" alt="w03-10-queue, phone width"> |

### Step 10

- **Do:** Choose "Taken by: Mine".
- **See:** "No cases match."
- **Address:** `/admin/verification` · **As:** kavya · **Picture:** `w03-11-queue-mine-empty`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w03-11-queue-mine-empty.webp" width="620" alt="w03-11-queue-mine-empty, desktop"> | <img src="img/phone/w03-11-queue-mine-empty.webp" width="230" alt="w03-11-queue-mine-empty, phone width"> |

### Step 11

- **Do:** Press the logo.
- **See:** The console's home: a tile for each list.
- **Address:** `/admin` · **As:** kavya · **Picture:** `w03-12-console-home`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w03-12-console-home.webp" width="620" alt="w03-12-console-home, desktop"> | <img src="img/phone/w03-12-console-home.webp" width="230" alt="w03-12-console-home, phone width"> |

### Step 12

- **Do:** Press "Account". It is on every staff page, under the logo.
- **See:** "Signed in as" and Kavya's number, masked; "Your data", "Back to customer site", "Sign out", "Sign out of all devices".
- **Address:** `/admin` · **As:** kavya · **Picture:** `w03-13-account-menu`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w03-13-account-menu.webp" width="620" alt="w03-13-account-menu, desktop"> | <img src="img/phone/w03-13-account-menu.webp" width="230" alt="w03-13-account-menu, phone width"> |

## Approving a claim

### Step 13

- **Do:** Open "Sri Balaji Electricals".
- **See:** The case: queue, status, due date, the claim, the claimant (number masked), risk signals, evidence, history, "Take the case", "Escalate to a platform admin".
- **Address:** `/admin/verification/{id}` · **As:** kavya · **Picture:** `w03-20-case`
- **Known problems:** [UX-08](ux-review.md#ux-08), [UX-06](ux-review.md#ux-06)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w03-20-case.webp" width="620" alt="w03-20-case, desktop"> | <img src="img/phone/w03-20-case.webp" width="230" alt="w03-20-case, phone width"> |

### Step 14

- **Do:** Press "Open file" beside the trade licence.
- **See:** The file opens on the page under a watermark with the staff member's id and the time. The capture browser can't draw a PDF, so the frame is blank here: on a real browser check that the document shows.
- **Address:** `/admin/verification/{id}` · **As:** kavya · **Picture:** `w03-21-case-file-opened`
- **Known problems:** [UX-45](ux-review.md#ux-45)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w03-21-case-file-opened.webp" width="620" alt="w03-21-case-file-opened, desktop"> | <img src="img/phone/w03-21-case-file-opened.webp" width="230" alt="w03-21-case-file-opened, phone width"> |

### Step 15

- **Do:** Press "Take case".
- **See:** "Taken by: You", and the decision form: Approve, Reject, Ask for more information; reason; notes; evidence.
- **Address:** `/admin/verification/{id}` · **As:** kavya · **Picture:** `w03-22-case-taken`
- **Known problems:** [UX-45](ux-review.md#ux-45)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w03-22-case-taken.webp" width="620" alt="w03-22-case-taken, desktop"> | <img src="img/phone/w03-22-case-taken.webp" width="230" alt="w03-22-case-taken, phone width"> |

### Step 16

- **Do:** Press "Record decision" without a reason.
- **See:** "Choose a reason."
- **Address:** `/admin/verification/{id}` · **As:** kavya · **Picture:** `w03-23-decision-no-reason`
- **Known problems:** [UX-04](ux-review.md#ux-04), [BUG-050](../../delivery/bugs.md)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w03-23-decision-no-reason.webp" width="620" alt="w03-23-decision-no-reason, desktop"> | <img src="img/phone/w03-23-decision-no-reason.webp" width="230" alt="w03-23-decision-no-reason, phone width"> |

### Step 17

- **Do:** Choose Approve, reason "Documents verified", write a note to the claimant, mark the evidence Accepted.
- **See:** The form filled in.
- **Address:** `/admin/verification/{id}` · **As:** kavya · **Picture:** `w03-24-decision-approve`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w03-24-decision-approve.webp" width="620" alt="w03-24-decision-approve, desktop"> | <img src="img/phone/w03-24-decision-approve.webp" width="230" alt="w03-24-decision-approve, phone width"> |

### Step 18

- **Do:** Press "Record decision".
- **See:** Status "Decided"; history ends "in review to approved"; "The decision was saved."
- **Address:** `/admin/verification/{id}` · **As:** kavya · **Picture:** `w03-25-case-approved`
- **Known problems:** [UX-07](ux-review.md#ux-07), [UX-08](ux-review.md#ux-08)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w03-25-case-approved.webp" width="620" alt="w03-25-case-approved, desktop"> | <img src="img/phone/w03-25-case-approved.webp" width="230" alt="w03-25-case-approved, phone width"> |

## Asking for more

### Step 19

- **Do:** Open "Meena Home Plumbing", take it, choose "Ask for more information", reason "More evidence needed", and write what is needed.
- **See:** The note to the claimant is now required.
- **Address:** `/admin/verification/{id}` · **As:** kavya · **Picture:** `w03-30-decision-ask`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w03-30-decision-ask.webp" width="620" alt="w03-30-decision-ask, desktop"> | <img src="img/phone/w03-30-decision-ask.webp" width="230" alt="w03-30-decision-ask, phone width"> |

### Step 20

- **Do:** Press "Record decision".
- **See:** Status "Waiting on claimant".
- **Address:** `/admin/verification/{id}` · **As:** kavya · **Picture:** `w03-31-case-asked`
- **Known problems:** [UX-45](ux-review.md#ux-45)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w03-31-case-asked.webp" width="620" alt="w03-31-case-asked, desktop"> | <img src="img/phone/w03-31-case-asked.webp" width="230" alt="w03-31-case-asked, phone width"> |

## Refusing

### Step 21

- **Do:** Open "City Bike Rentals", take it, choose Reject, reason "Not enough evidence", and write the note.
- **See:** The form filled in.
- **Address:** `/admin/verification/{id}` · **As:** kavya · **Picture:** `w03-40-decision-reject`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w03-40-decision-reject.webp" width="620" alt="w03-40-decision-reject, desktop"> | <img src="img/phone/w03-40-decision-reject.webp" width="230" alt="w03-40-decision-reject, phone width"> |

### Step 22

- **Do:** Press "Record decision".
- **See:** Status "Decided"; history ends "in review to rejected".
- **Address:** `/admin/verification/{id}` · **As:** kavya · **Picture:** `w03-41-case-rejected`
- **Known problems:** [UX-08](ux-review.md#ux-08)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w03-41-case-rejected.webp" width="620" alt="w03-41-case-rejected, desktop"> | <img src="img/phone/w03-41-case-rejected.webp" width="230" alt="w03-41-case-rejected, phone width"> |

## Escalating

### Step 23

- **Do:** Open "Green Nest PG" and press Escalate with nothing chosen.
- **See:** "Choose a reason."
- **Address:** `/admin/verification/{id}` · **As:** kavya · **Picture:** `w03-50-escalate-empty`
- **Known problems:** [BUG-050](../../delivery/bugs.md)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w03-50-escalate-empty.webp" width="620" alt="w03-50-escalate-empty, desktop"> | <img src="img/phone/w03-50-escalate-empty.webp" width="230" alt="w03-50-escalate-empty, phone width"> |

### Step 24

- **Do:** Choose "Policy question" and write why.
- **See:** The form filled in. The old "Choose a reason." is still on screen.
- **Address:** `/admin/verification/{id}` · **As:** kavya · **Picture:** `w03-51-escalate-filled`
- **Known problems:** [BUG-050](../../delivery/bugs.md)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w03-51-escalate-filled.webp" width="620" alt="w03-51-escalate-filled, desktop"> | <img src="img/phone/w03-51-escalate-filled.webp" width="230" alt="w03-51-escalate-filled, phone width"> |

### Step 25

- **Do:** Press Escalate.
- **See:** The case is in the "High risk" queue: "Only a Platform Admin takes and decides cases in this queue".
- **Address:** `/admin/verification/{id}` · **As:** kavya · **Picture:** `w03-52-case-escalated`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w03-52-case-escalated.webp" width="620" alt="w03-52-case-escalated, desktop"> | <img src="img/phone/w03-52-case-escalated.webp" width="230" alt="w03-52-case-escalated, phone width"> |

### Step 26

- **Do:** Press "Back to the queue".
- **See:** One case left, in High risk.
- **Address:** `/admin/verification` · **As:** kavya · **Picture:** `w03-53-queue-after`
- **Known problems:** [UX-51](ux-review.md#ux-51)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w03-53-queue-after.webp" width="620" alt="w03-53-queue-after, desktop"> | <img src="img/phone/w03-53-queue-after.webp" width="230" alt="w03-53-queue-after, phone width"> |
