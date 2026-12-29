<!-- Written by tools/build-pages.mjs from tools/journeys/w02.txt and the pictures in img/. Change those and run it again; don't edit this page. -->

# W-02 · An owner lists a business

An owner signs in for the first time, adds the business in three steps, uploads proof and sends the claim for review.

- **Who:** Ravi, who owns Sri Balaji Electricals (mobile 99999 00021). The same steps are repeated without pictures for Meena, Imran and Lakshmi, but for one of Meena's.
- **Before:** W-01. Nobody has an account yet.
- **Script that takes the pictures:** `Docs/testing/workflows/tools/02-owner-lists-a-business.mjs`

[All journeys](README.md) · [What the review found](ux-review.md)

## Signing in

### Step 1

- **Do:** Press "For businesses", then "List your business".
- **See:** "Sign in to list your business" opens over the page: mobile number, two ticks (Terms and Privacy; 18 or older), Send code.
- **Address:** `/en/for-business` · **As:** ravi · **Picture:** `w02-01-sign-in`
- **Known problems:** [UX-27](ux-review.md#ux-27)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w02-01-sign-in.webp" width="620" alt="w02-01-sign-in, desktop"> | <img src="img/phone/w02-01-sign-in.webp" width="230" alt="w02-01-sign-in, phone width"> |

### Step 2

- **Do:** Press Send code with nothing filled in.
- **See:** Both at once, each in red at its place: "Enter a 10-digit Indian mobile number starting with 6, 7, 8 or 9." under the number, "Accept the Terms of Use and the Privacy Notice to continue." under the first tick.
- **Address:** `/en/for-business` · **As:** ravi · **Picture:** `w02-02-sign-in-empty`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w02-02-sign-in-empty.webp" width="620" alt="w02-02-sign-in-empty, desktop"> | <img src="img/phone/w02-02-sign-in-empty.webp" width="230" alt="w02-02-sign-in-empty, phone width"> |

### Step 3

- **Do:** Type `12345`, tick only the first box, press Send code.
- **See:** The number's message is still there, the other has gone: no code is sent.
- **Address:** `/en/for-business` · **As:** ravi · **Picture:** `w02-03-sign-in-refused`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w02-03-sign-in-refused.webp" width="620" alt="w02-03-sign-in-refused, desktop"> | <img src="img/phone/w02-03-sign-in-refused.webp" width="230" alt="w02-03-sign-in-refused, phone width"> |

### Step 4

- **Do:** Type the mobile number, tick both boxes, press Send code.
- **See:** "We sent a code to +91XXXXXX0021", six boxes for the code, "Resend code in 30 s", "Change number".
- **Address:** `/en/for-business` · **As:** ravi · **Picture:** `w02-04-code`
- **Known problems:** [UX-27](ux-review.md#ux-27)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w02-04-code.webp" width="620" alt="w02-04-code, desktop"> | <img src="img/phone/w02-04-code.webp" width="230" alt="w02-04-code, phone width"> |

### Step 5

- **Do:** Type `000000` and press "Verify and sign in".
- **See:** "Incorrect code. 4 attempts left." under the code.
- **Address:** `/en/for-business` · **As:** ravi · **Picture:** `w02-05-code-wrong`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w02-05-code-wrong.webp" width="620" alt="w02-05-code-wrong, desktop"> | <img src="img/phone/w02-05-code-wrong.webp" width="230" alt="w02-05-code-wrong, phone width"> |

### Step 6

- **Do:** Type the right code (on a test stack: `GET /dev/otp-inbox`): the first step of adding a business opens. To see your own page first, go back to the home page and press "For businesses" again.
- **See:** "You don't run a business on PeekNear yet.", "Create or claim your business" and "What a free listing gives you".
- **Address:** `/provider` · **As:** ravi · **Picture:** `w02-06-no-business`
- **Known problems:** [UX-33](ux-review.md#ux-33)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w02-06-no-business.webp" width="620" alt="w02-06-no-business, desktop"> | <img src="img/phone/w02-06-no-business.webp" width="230" alt="w02-06-no-business, phone width"> |

## Adding the business, in three steps

### Step 7

- **Do:** Press "Create or claim your business".
- **See:** Step 1 of 3, "Find your business": name and phone, Search.
- **Address:** `/provider/onboarding` · **As:** ravi · **Picture:** `w02-10-find-empty`
- **Known problems:** [UX-10](ux-review.md#ux-10)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w02-10-find-empty.webp" width="620" alt="w02-10-find-empty, desktop"> | <img src="img/phone/w02-10-find-empty.webp" width="230" alt="w02-10-find-empty, phone width"> |

### Step 8

- **Do:** Type `Sri Balaji Electricals` and `9845012345`, press Search.
- **See:** "We didn't find your business. You can add it now." and "Add your business".
- **Address:** `/provider/onboarding` · **As:** ravi · **Picture:** `w02-11-find-none`
- **Known problems:** [UX-06](ux-review.md#ux-06)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w02-11-find-none.webp" width="620" alt="w02-11-find-none, desktop"> | <img src="img/phone/w02-11-find-none.webp" width="230" alt="w02-11-find-none, phone width"> |

### Step 9

- **Do:** Press "Add your business".
- **See:** Step 2 of 3, "Basics": name, categories (a search box and every category under it), description.
- **Address:** `/provider/onboarding?step=basics` · **As:** ravi · **Picture:** `w02-12-basics-empty`
- **Known problems:** [UX-31](ux-review.md#ux-31), [UX-11](ux-review.md#ux-11), [BUG-061](../../delivery/bugs.md)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w02-12-basics-empty.webp" width="620" alt="w02-12-basics-empty, desktop"> | <img src="img/phone/w02-12-basics-empty.webp" width="230" alt="w02-12-basics-empty, phone width"> |

### Step 10

- **Do:** Find `fan` and choose "Fans" as the main category; find and tick "Switches, sockets & wiring" and "Cables & wires"; write a description.
- **See:** "More categories (optional): 2 of 5 chosen".
- **Address:** `/provider/onboarding?step=basics` · **As:** ravi · **Picture:** `w02-13-basics-filled`
- **Known problems:** [UX-17](ux-review.md#ux-17)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w02-13-basics-filled.webp" width="620" alt="w02-13-basics-filled, desktop"> | <img src="img/phone/w02-13-basics-filled.webp" width="230" alt="w02-13-basics-filled, phone width"> |

### Step 11

- **Do:** Press Continue.
- **See:** Step 3 of 3, "Your relationship": own it, or run it for the owner; a note for the team.
- **Address:** `/provider/onboarding?step=relationship` · **As:** ravi · **Picture:** `w02-14-relationship-empty`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w02-14-relationship-empty.webp" width="620" alt="w02-14-relationship-empty, desktop"> | <img src="img/phone/w02-14-relationship-empty.webp" width="230" alt="w02-14-relationship-empty, phone width"> |

### Step 12

- **Do:** Choose "I own this business" and write a note.
- **See:** The form filled in.
- **Address:** `/provider/onboarding?step=relationship` · **As:** ravi · **Picture:** `w02-15-relationship-filled`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w02-15-relationship-filled.webp" width="620" alt="w02-15-relationship-filled, desktop"> | <img src="img/phone/w02-15-relationship-filled.webp" width="230" alt="w02-15-relationship-filled, phone width"> |

## The claim and its proof

### Step 13

- **Do:** Press "Start verification".
- **See:** The claim page: "Status: Not submitted yet", what is still needed, "Submit it by …" (90 days from now) and what is deleted after it, "Your documents", Submit for review, Withdraw claim, "What happened".
- **Address:** `/provider/claims/{id}` · **As:** ravi · **Picture:** `w02-20-claim-new`
- **Known problems:** [UX-32](ux-review.md#ux-32)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w02-20-claim-new.webp" width="620" alt="w02-20-claim-new, desktop"> | <img src="img/phone/w02-20-claim-new.webp" width="230" alt="w02-20-claim-new, phone width"> |

### Step 14

- **Do:** Press "Submit for review" before adding any file.
- **See:** "Not submitted. Fix 2 items": a document, and a photo of the shop front or, for someone who has no shop, of the tools or of them at work.
- **Address:** `/provider/claims/{id}` · **As:** ravi · **Picture:** `w02-21-claim-too-early`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w02-21-claim-too-early.webp" width="620" alt="w02-21-claim-too-early, desktop"> | <img src="img/phone/w02-21-claim-too-early.webp" width="230" alt="w02-21-claim-too-early, phone width"> |

### Step 15

- **Do:** Choose "Trade licence", choose the file, tick the permission line, press Upload.
- **See:** "1 of 5 files" and the file in the list with Remove.
- **Address:** `/provider/claims/{id}` · **As:** ravi · **Picture:** `w02-22-claim-one-file`
- **Known problems:** [UX-32](ux-review.md#ux-32)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w02-22-claim-one-file.webp" width="620" alt="w02-22-claim-one-file, desktop"> | <img src="img/phone/w02-22-claim-one-file.webp" width="230" alt="w02-22-claim-one-file, phone width"> |

### Step 16

- **Do:** Choose "Photo of your shop front", choose the photo, tick the line, press Upload.
- **See:** "2 of 5 files": nothing is still needed.
- **Address:** `/provider/claims/{id}` · **As:** ravi · **Picture:** `w02-23-claim-two-files`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w02-23-claim-two-files.webp" width="620" alt="w02-23-claim-two-files, desktop"> | <img src="img/phone/w02-23-claim-two-files.webp" width="230" alt="w02-23-claim-two-files, phone width"> |

### Step 17

- **Do:** Press "Withdraw claim", read the question, then press "Keep my claim".
- **See:** "Withdraw your claim for Sri Balaji Electricals? We'll delete its files and your note, and this can't be undone."
- **Address:** `/provider/claims/{id}` · **As:** ravi · **Picture:** `w02-24-claim-withdraw-asks`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w02-24-claim-withdraw-asks.webp" width="620" alt="w02-24-claim-withdraw-asks, desktop"> | <img src="img/phone/w02-24-claim-withdraw-asks.webp" width="230" alt="w02-24-claim-withdraw-asks, phone width"> |

### Step 18

- **Do:** Press "Submit for review".
- **See:** "Status: Submitted – waiting for review. We usually review within 3 working days."
- **Address:** `/provider/claims/{id}` · **As:** ravi · **Picture:** `w02-25-claim-submitted`
- **Known problems:** [UX-07](ux-review.md#ux-07)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w02-25-claim-submitted.webp" width="620" alt="w02-25-claim-submitted, desktop"> | <img src="img/phone/w02-25-claim-submitted.webp" width="230" alt="w02-25-claim-submitted, phone width"> |

## Afterwards

### Step 19

- **Do:** Press "Your businesses and claims".
- **See:** "Choose a business": the claim with its status, and the business.
- **Address:** `/provider` · **As:** ravi · **Picture:** `w02-30-home-with-claim`
- **Known problems:** [UX-33](ux-review.md#ux-33), [BUG-061](../../delivery/bugs.md)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w02-30-home-with-claim.webp" width="620" alt="w02-30-home-with-claim, desktop"> | <img src="img/phone/w02-30-home-with-claim.webp" width="230" alt="w02-30-home-with-claim, phone width"> |

### Step 20

- **Do:** Press the business.
- **See:** Its overview: "Needs your attention (0)", Verification "Being checked".
- **Address:** `/provider/b/{id}` · **As:** ravi · **Picture:** `w02-31-overview-waiting`
- **Known problems:** [UX-34](ux-review.md#ux-34)

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w02-31-overview-waiting.webp" width="620" alt="w02-31-overview-waiting, desktop"> | <img src="img/phone/w02-31-overview-waiting.webp" width="230" alt="w02-31-overview-waiting, phone width"> |

### Step 21

- **Do:** Press "Account". It is on every page of an owner.
- **See:** "Signed in as" and Ravi's number, masked; "Your data", "Back to customer site" (the shops as people see them), "Sign out", "Sign out of all devices".
- **Address:** `/provider/b/{id}` · **As:** ravi · **Picture:** `w02-32-account-menu`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w02-32-account-menu.webp" width="620" alt="w02-32-account-menu, desktop"> | <img src="img/phone/w02-32-account-menu.webp" width="230" alt="w02-32-account-menu, phone width"> |

## Someone who has no shop

### Step 22

- **Do:** As Meena, a plumber who works from home and goes to customers, come to the claim page the same way and choose "Photo of your tools, or of you at work".
- **See:** "JPG or PNG, up to 10 MB. Leave out other people, and anything that shows where you or a customer lives." The document is still needed.
- **Address:** `/provider/claims/{id}` · **As:** meena · **Picture:** `w02-40-work-photo`

| Desktop, 1280 px wide | Phone width, 412 px |
|---|---|
| <img src="img/desktop/w02-40-work-photo.webp" width="620" alt="w02-40-work-photo, desktop"> | <img src="img/phone/w02-40-work-photo.webp" width="230" alt="w02-40-work-photo, phone width"> |
