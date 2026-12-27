<!-- Written by tools/build-pages.mjs from tools/journeys/w04.txt and the pictures in img/. Change those and run it again; don't edit this page. -->

# W-04 · Owners after the decision

What each owner sees after staff decided. Ravi fills in the business: profile, the first branch with its address and location, contacts and hours. Meena answers the reviewer. Imran appeals.

- **Who:** Ravi (approved), Meena (asked for more), Imran (refused).
- **Before:** W-03: one claim approved, one sent back, one refused, one escalated.
- **Script that takes the pictures:** `Docs/testing/workflows/tools/04-owners-after-the-decision.mjs`

[All journeys](README.md) · [What the review found](ux-review.md)

## Approved: the business

### Step 1

- **Do:** As Ravi, open "For businesses".
- **See:** Verification: "Verified – we've confirmed you run this business." and "Customers can't find it yet – it has no shop location."
- **Address:** `/provider/b/{id}` · **As:** ravi · **Picture:** `w04-01-overview-approved`
- **Known problems:** [UX-34](ux-review.md#ux-34)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w04-01-overview-approved.webp" width="620" alt="w04-01-overview-approved, desktop"> | <img src="img/phone/w04-01-overview-approved.webp" width="230" alt="w04-01-overview-approved, phone width"> |

### Step 2

- **Do:** Press "See your claim".
- **See:** "Status: Approved – you're verified", and the four steps under "What happened".
- **Address:** `/provider/claims/{id}` · **As:** ravi · **Picture:** `w04-02-claim-approved`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w04-02-claim-approved.webp" width="620" alt="w04-02-claim-approved, desktop"> | <img src="img/phone/w04-02-claim-approved.webp" width="230" alt="w04-02-claim-approved, phone width"> |

### Step 3

- **Do:** Press "Go to your business", then "Business profile".
- **See:** Name, description, website; categories (changed only through support); "Is your business open?"
- **Address:** `/provider/b/{id}/profile` · **As:** ravi · **Picture:** `w04-03-business-profile`
- **Known problems:** [UX-03](ux-review.md#ux-03), [BUG-049](../../delivery/bugs.md), [UX-43](ux-review.md#ux-43)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w04-03-business-profile.webp" width="620" alt="w04-03-business-profile, desktop"> | <img src="img/phone/w04-03-business-profile.webp" width="230" alt="w04-03-business-profile, phone width"> |

### Step 4

- **Do:** Press "Branches".
- **See:** "No branches yet. Add your first branch so customers can find you."
- **Address:** `/provider/b/{id}/branches` · **As:** ravi · **Picture:** `w04-04-branches-none`
- **Known problems:** [UX-06](ux-review.md#ux-06)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w04-04-branches-none.webp" width="620" alt="w04-04-branches-none, desktop"> | <img src="img/phone/w04-04-branches-none.webp" width="230" alt="w04-04-branches-none, phone width"> |

## The first branch

### Step 5

- **Do:** Press "Add branch".
- **See:** Branch name; how customers reach you (shop, service at the customer's place, both); address; area; pincode; "I'm at my shop now – use my location".
- **Address:** `/provider/b/{id}/branches/new` · **As:** ravi · **Picture:** `w04-10-branch-form`
- **Known problems:** [UX-03](ux-review.md#ux-03), [BUG-049](../../delivery/bugs.md)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w04-10-branch-form.webp" width="620" alt="w04-10-branch-form, desktop"> | <img src="img/phone/w04-10-branch-form.webp" width="230" alt="w04-10-branch-form, phone width"> |

### Step 6

- **Do:** Press "Add branch" with nothing filled in.
- **See:** A message under each box that needs filling.
- **Address:** `/provider/b/{id}/branches/new` · **As:** ravi · **Picture:** `w04-11-branch-form-errors`
- **Known problems:** [UX-04](ux-review.md#ux-04), [BUG-050](../../delivery/bugs.md)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w04-11-branch-form-errors.webp" width="620" alt="w04-11-branch-form-errors, desktop"> | <img src="img/phone/w04-11-branch-form-errors.webp" width="230" alt="w04-11-branch-form-errors, phone width"> |

### Step 7

- **Do:** Choose "Service at the customer's place".
- **See:** The address part changes: "Private – never shown to customers".
- **Address:** `/provider/b/{id}/branches/new` · **As:** ravi · **Picture:** `w04-12-branch-form-service`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w04-12-branch-form-service.webp" width="620" alt="w04-12-branch-form-service, desktop"> | <img src="img/phone/w04-12-branch-form-service.webp" width="230" alt="w04-12-branch-form-service, phone width"> |

### Step 8

- **Do:** Choose "Shop – customers visit" again, fill in the name and address, type `Jayanagar` in "Search for an area".
- **See:** Matching areas, each a button. The earlier messages are still there.
- **Address:** `/provider/b/{id}/branches/new` · **As:** ravi · **Picture:** `w04-13-branch-area`
- **Known problems:** [BUG-050](../../delivery/bugs.md)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w04-13-branch-area.webp" width="620" alt="w04-13-branch-area, desktop"> | <img src="img/phone/w04-13-branch-area.webp" width="230" alt="w04-13-branch-area, phone width"> |

### Step 9

- **Do:** Press "Jayanagar 4th Block", type pincode `560011`, press "I'm at my shop now – use my location".
- **See:** "Locality: Jayanagar 4th Block" and "Accurate to about 12 m".
- **Address:** `/provider/b/{id}/branches/new` · **As:** ravi · **Picture:** `w04-14-branch-located`
- **Known problems:** [BUG-050](../../delivery/bugs.md)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w04-14-branch-located.webp" width="620" alt="w04-14-branch-located, desktop"> | <img src="img/phone/w04-14-branch-located.webp" width="230" alt="w04-14-branch-located, phone width"> |

### Step 10

- **Do:** Press "Add branch".
- **See:** The branch's page: Name, Type, Location ("Waiting for our team to check this location"), Contacts, Before you publish, What customers will see, QR standee, Hide or archive.
- **Address:** `/provider/b/{id}/branches/{id}` · **As:** ravi · **Picture:** `w04-15-branch-page`
- **Known problems:** [UX-35](ux-review.md#ux-35), [BUG-049](../../delivery/bugs.md)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w04-15-branch-page.webp" width="620" alt="w04-15-branch-page, desktop"> | <img src="img/phone/w04-15-branch-page.webp" width="230" alt="w04-15-branch-page, phone width"> |

## Contacts and publishing too early

### Step 11

- **Do:** Type `98450` as the phone number and press Save.
- **See:** "Enter a 10-digit mobile number or a Bengaluru landline."
- **Address:** `/provider/b/{id}/branches/{id}` · **As:** ravi · **Picture:** `w04-20-contacts-refused`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w04-20-contacts-refused.webp" width="620" alt="w04-20-contacts-refused, desktop"> | <img src="img/phone/w04-20-contacts-refused.webp" width="230" alt="w04-20-contacts-refused, phone width"> |

### Step 12

- **Do:** Type the whole number, choose it for WhatsApp, add an email, Save; then press "Publish branch".
- **See:** "This branch can't be published yet: Your location is waiting for a check by our team."
- **Address:** `/provider/b/{id}/branches/{id}` · **As:** ravi · **Picture:** `w04-21-publish-too-early`
- **Known problems:** [UX-35](ux-review.md#ux-35)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w04-21-publish-too-early.webp" width="620" alt="w04-21-publish-too-early, desktop"> | <img src="img/phone/w04-21-publish-too-early.webp" width="230" alt="w04-21-publish-too-early, phone width"> |

## Hours

### Step 13

- **Do:** Press "Hours and holidays".
- **See:** Each day with Closed, Set times, Open 24 hours; every day starts as Closed. Under it, holidays and special hours.
- **Address:** `/provider/b/{id}/branches/{id}/hours` · **As:** ravi · **Picture:** `w04-30-hours-empty`
- **Known problems:** [UX-36](ux-review.md#ux-36), [BUG-049](../../delivery/bugs.md)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w04-30-hours-empty.webp" width="620" alt="w04-30-hours-empty, desktop"> | <img src="img/phone/w04-30-hours-empty.webp" width="230" alt="w04-30-hours-empty, phone width"> |

### Step 14

- **Do:** For Monday choose "Set times", 09:30 to 21:00; press "Copy Monday to all days"; set Sunday to Closed.
- **See:** "Monday's hours copied to all days." with Undo.
- **Address:** `/provider/b/{id}/branches/{id}/hours` · **As:** ravi · **Picture:** `w04-31-hours-filled`
- **Known problems:** [UX-36](ux-review.md#ux-36)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w04-31-hours-filled.webp" width="620" alt="w04-31-hours-filled, desktop"> | <img src="img/phone/w04-31-hours-filled.webp" width="230" alt="w04-31-hours-filled, phone width"> |

### Step 15

- **Do:** Press "Save Opening hours". Then add a holiday: 14 to 15 January, Closed, "Closed for Sankranti".
- **See:** "Saved", and the holiday in the list with a Delete button.
- **Address:** `/provider/b/{id}/branches/{id}/hours` · **As:** ravi · **Picture:** `w04-32-hours-saved`
- **Known problems:** [UX-36](ux-review.md#ux-36)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w04-32-hours-saved.webp" width="620" alt="w04-32-hours-saved, desktop"> | <img src="img/phone/w04-32-hours-saved.webp" width="230" alt="w04-32-hours-saved, phone width"> |

## Asked for more: the reply

### Step 16

- **Do:** As Meena, open the claim.
- **See:** "Status: We need more from you", "Reply by …" (14 days from the request), the message from the team, where to add files, "Your reply".
- **Address:** `/provider/claims/{id}` · **As:** meena · **Picture:** `w04-40-claim-more-info`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w04-40-claim-more-info.webp" width="620" alt="w04-40-claim-more-info, desktop"> | <img src="img/phone/w04-40-claim-more-info.webp" width="230" alt="w04-40-claim-more-info, phone width"> |

### Step 17

- **Do:** Add a GST certificate and write the reply.
- **See:** "1 of 5 new files" and the reply written.
- **Address:** `/provider/claims/{id}` · **As:** meena · **Picture:** `w04-41-claim-reply`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w04-41-claim-reply.webp" width="620" alt="w04-41-claim-reply, desktop"> | <img src="img/phone/w04-41-claim-reply.webp" width="230" alt="w04-41-claim-reply, phone width"> |

### Step 18

- **Do:** Press Send.
- **See:** "Status: Being reviewed".
- **Address:** `/provider/claims/{id}` · **As:** meena · **Picture:** `w04-42-claim-replied`
- **Known problems:** [UX-07](ux-review.md#ux-07)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w04-42-claim-replied.webp" width="620" alt="w04-42-claim-replied, desktop"> | <img src="img/phone/w04-42-claim-replied.webp" width="230" alt="w04-42-claim-replied, phone width"> |

## Refused: the appeal

### Step 19

- **Do:** As Imran, open the claim.
- **See:** "Status: Not approved", why, "You can appeal until …" (30 days from the decision), the message from the team, "Send appeal".
- **Address:** `/provider/claims/{id}` · **As:** imran · **Picture:** `w04-50-claim-refused`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w04-50-claim-refused.webp" width="620" alt="w04-50-claim-refused, desktop"> | <img src="img/phone/w04-50-claim-refused.webp" width="230" alt="w04-50-claim-refused, phone width"> |

### Step 20

- **Do:** Write `Please check.` and press "Send appeal".
- **See:** "Write at least 20 characters."
- **Address:** `/provider/claims/{id}` · **As:** imran · **Picture:** `w04-51-appeal-too-short`
- **Known problems:** [UX-04](ux-review.md#ux-04)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w04-51-appeal-too-short.webp" width="620" alt="w04-51-appeal-too-short, desktop"> | <img src="img/phone/w04-51-appeal-too-short.webp" width="230" alt="w04-51-appeal-too-short, phone width"> |

### Step 21

- **Do:** Write the reason in full and press "Send appeal".
- **See:** "Status: Appeal sent – being reviewed again".
- **Address:** `/provider/claims/{id}` · **As:** imran · **Picture:** `w04-52-appeal-sent`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w04-52-appeal-sent.webp" width="620" alt="w04-52-appeal-sent, desktop"> | <img src="img/phone/w04-52-appeal-sent.webp" width="230" alt="w04-52-appeal-sent, phone width"> |
