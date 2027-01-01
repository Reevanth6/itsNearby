# Workflows, step by step, with a picture of every screen

This folder walks through the product the way its people use it: a visitor, a customer, four kinds of business
owner, a moderator and a platform admin. Every step says what to do and what you should see, and shows the
screen at three sizes: the web on a desktop, the web at a phone's width, and the Android app.

Use it to:

- **test by hand:** follow a journey and compare each screen with its picture;
- **find a screen:** the [list of addresses](#every-address-and-where-it-is-pictured) says which step shows it;
- **see what is wrong already:** each step links the problems the review found on it, so they aren't reported
  twice. The whole list is in [ux-review.md](ux-review.md); the defects are also in
  [`Docs/delivery/bugs.md`](../../delivery/bugs.md).

The pictures were taken on 28 December 2026, on a stack of its own with a new database: the web's with BUG-049's fix, the
Android app's with those of BUG-047 and BUG-048. Taken again on 29 December: the web's forms and their messages with
BUG-050's fix, the business profile with ST-119's pages, and with ST-121 (a shop's website) every staff page, W-06's
business profile once more. Both Android journeys, A-01 and A-02, were taken again on 1 January 2027, with the customer's
screens of ST-097 (DEC-125); the owner's screens in A-02 still have their earlier layout.

## The journeys

Run and read them in this order: each one uses what the one before left behind.

<!-- journeys:start -->
| Journey | What it covers | Who | Steps |
|---|---|---|---|
| [W-01](W-01-visitor-first-look.md) | A visitor's first look | A visitor, not signed in. No account is needed. | 20 |
| [W-02](W-02-owner-lists-a-business.md) | An owner lists a business | Ravi, who owns Sri Balaji Electricals (mobile 99999 00021). The same steps are repeated without pictures for Meena, Imran and Lakshmi, but for one of Meena's. | 22 |
| [W-03](W-03-staff-verify-claims.md) | Staff verify the claims | Kavya, a moderator (mobile 99999 00031). An admin gave her the role and a one-time set-up code with the worker's `staff-role grant` and `staff-factor issue` commands. | 26 |
| [W-04](W-04-owners-after-the-decision.md) | Owners after the decision | Ravi (approved), Meena (asked for more), Imran (refused). | 21 |
| [W-05](W-05-staff-follow-up.md) | Staff follow up | Kavya (moderator) and Arjun (platform admin, mobile 99999 00032). | 15 |
| [W-06](W-06-owners-run-the-shop.md) | Owners run the shop | Ravi (a shop with products), Meena (a plumber who visits homes), Imran (scooters on rent), Lakshmi (a PG for women). | 50 |
| [W-07](W-07-customer-finds-a-shop.md) | A customer finds a shop | Asha, a customer near Jayanagar (mobile 99999 00011). A guest until she wants to call. | 37 |
| [W-08](W-08-staff-moderation.md) | Staff keep the listings right | Arjun, a platform admin. | 31 |
| [W-09](W-09-after-enforcement-and-leaving.md) | After enforcement, and leaving | Imran (his business was suspended), a guest, a locked person, Ravi (asked about a price), Arjun, and Asha (who deletes her account). | 19 |
| [W-11](W-11-less-common-cases.md) | Less common cases | A guest, Divya (a customer, mobile 99999 00012), Nisha (an owner with an open claim), Suresh (mobile 99999 00027), Ravi, and Arjun. | 29 |
| [A-01](A-01-android-customer.md) | Android: a customer | A guest on an Android phone, who signs in as Divya (mobile 99999 00012) to call. | 35 |
| [A-02](A-02-android-owner.md) | Android: an owner | Ravi (verified owner), Nisha (asked for more information), Farid (refused). | 17 |
<!-- journeys:end -->

W-10 has no page: it only leaves two claims open (one asked for more, one refused) for the Android journey A-02.

## The people

All are made up. On a test stack the sign-in code for a number is read from `GET /dev/otp-inbox`.

| Who | Mobile | Part |
|---|---|---|
| Asha | 99999 00011 | Customer in Jayanagar. Signs in to call, reports a wrong price, downloads her data, deletes her account |
| Divya | 99999 00012 | Customer. Signs in on the Android app; in W-11 reports a possible fraud |
| Ravi | 99999 00021 | Owns **Sri Balaji Electricals**, a shop that sells fans, switches and wires. His claim is approved |
| Meena | 99999 00022 | Runs **Meena Home Plumbing** from home and visits customers. Asked for one more document |
| Imran | 99999 00023 | Owns **City Bike Rentals**: scooters on rent. Refused, appeals, is approved; later suspended for a while |
| Lakshmi | 99999 00024 | Owns **Green Nest PG**, a PG for women. Her claim is escalated to a platform admin |
| Nisha | 99999 00025 | Owns **Nisha Tailors**. Her claim stays open for the Android app, and is withdrawn in W-11 |
| Farid | 99999 00026 | Owns **Farid Mobile Care**. His claim stays refused for the Android app |
| Suresh | 99999 00027 | Owns **Sagar Book Centre**, which was listed before he came. Claims it in W-11 and prepares what it should say |
| Kavya | 99999 00031 | Staff: moderator |
| Arjun | 99999 00032 | Staff: platform admin |
| — | 99999 00041 | Someone who makes false claims: their account is locked in W-08 |

## What the pictures are, and what they are not

- **Desktop:** the web in Chromium, 1280 × 800. A long page is cut after two to five screens' height.
- **Phone width:** the same page in the same browser at 412 × 915. It shows the layout a phone gets. It is not
  a phone: no touch keyboard, no mobile browser's bars, no slow network.
- **Android:** the app's own code drawn by Flutter's test engine at 412 × 915, talking to the same API as the
  web journeys. No phone or emulator was used for them. Nothing is added or corrected: the fonts are
  the app's own.
- A staff member's QR code and key are blurred. A PDF opened by staff shows as an empty frame, because the
  capture browser has no PDF viewer: check on a real browser that the document shows (W-03 step 13).
- A customer's page for a guest is kept for up to 5 minutes (DEC-041), so a picture taken right after a change
  can still show the page from before (W-09 step 5).
- Times and "today" are those of the run: a Monday night for the web, when the shops in the story are closed, and a
  Monday morning for Android.
- Not covered at all: iOS (not built), a real phone, Kannada (deferred: English only at launch), a screen
  reader, large text, and a slow or missing network.

## Every address, and where it is pictured

<!-- screens:start -->
| Address | Steps |
|---|---|
| `/admin` | w03-01, w03-12, w08-01, w03-13 |
| `/admin/authenticator` | w03-05, w03-06, w03-07, w03-08 |
| `/admin/branches` | w05-01, w08-05 |
| `/admin/branches/locations/{id}` | w05-02, w05-03, w05-04 |
| `/admin/business-renames` | w08-04 |
| `/admin/business-renames/{id}` | w08-20, w08-21, w08-22 |
| `/admin/business-websites` | w08-09 |
| `/admin/business-websites/{id}` | w08-60, w08-61, w08-62 |
| `/admin/businesses` | w08-06, w08-30 |
| `/admin/businesses/{id}` | w08-31, w08-32, w08-33, w08-34, w09-41, w09-43, w11-65, w11-66, w11-67 |
| `/admin/grievances` | w08-03, w11-71 |
| `/admin/grievances/{id}` | w08-10, w08-11, w08-12, w08-13 |
| `/admin/reports` | w08-02, w08-50, w09-40, w09-42, w11-62 |
| `/admin/reports/{id}` | w08-51, w11-63, w11-64 |
| `/admin/users` | w08-07, w08-40 |
| `/admin/users/{id}` | w08-41, w08-42, w08-43, w09-44, w09-45 |
| `/admin/verification` | w03-02, w03-03, w03-04, w03-10, w03-11, w03-53, w05-20, w05-44 |
| `/admin/verification/{id}` | w03-20, w03-21, w03-22, w03-23, w03-24, w03-25, w03-30, w03-31, w03-40, w03-41, w03-50, w03-51, w03-52, w05-10, w05-11, w05-21, w05-30, w05-31, w05-40, w05-41, w05-42, w05-43 |
| `/admin/zero-results` | w08-08 |
| `/en` | w01-01, w01-02, w01-03, w01-04, w01-08, w01-19, w01-20, w07-01, w07-02, w07-07, w07-60, w07-70 |
| `/en/account` | w07-61, w07-62, w07-63, w09-50, w09-51, w09-52 |
| `/en/account/deleted` | w09-53 |
| `/en/b/city-bike-rentals-{id}` | w07-31, w09-11 |
| `/en/b/city-bike-rentals-{id}/report` | w11-60, w11-61 |
| `/en/b/green-nest-pg-{id}` | w07-32 |
| `/en/b/green-nest-pg-{id}/o/double-sharing-room-with-food-{id}` | w07-33 |
| `/en/b/meena-home-plumbing-{id}` | w07-30 |
| `/en/b/sagar-book-centre-{id}` | w11-26 |
| `/en/b/sri-balaji-electricals-{id}` | w06-04, w07-21, w07-22, w07-43, w07-50, w08-63, w11-31, w11-68 |
| `/en/b/sri-balaji-electricals-{id}/o/havells-pacer-ceiling-fan-1200-mm-{id}` | w07-20 |
| `/en/b/sri-balaji-electricals-{id}/o/havells-pacer-ceiling-fan-1200-mm-{id}/report` | w07-52, w07-53, w07-54 |
| `/en/b/sri-balaji-electricals-{id}/offers` | w11-03 |
| `/en/b/sri-balaji-electricals-{id}/report` | w07-51 |
| `/en/c/plumbing` | w11-01 |
| `/en/c/plumbing/jayanagar-9th-block` | w11-02 |
| `/en/categories` | w01-05, w01-06 |
| `/en/for-business` | w01-18, w02-01, w02-02, w02-03, w02-04, w02-05 |
| `/en/grievance` | w01-13, w01-14, w01-15, w01-16 |
| `/en/legal/grievance-officer` | w01-12 |
| `/en/legal/privacy` | w01-10 |
| `/en/legal/terms` | w01-11 |
| `/en/no-such-page` | w01-17 |
| `/en/search` | w01-07, w01-09, w07-03, w07-04, w07-05, w07-06, w07-10, w07-11, w07-12, w07-13, w07-14, w07-15, w07-16, w07-40, w07-41, w07-42, w07-71, w07-72, w09-10 |
| `/en/signin` | w09-20, w09-21 |
| `/provider` | w02-06, w02-30 |
| `/provider/b/{id}` | w02-31, w04-01, w06-10, w06-11, w06-85, w09-01, w09-30, w09-31, w02-32, w11-70 |
| `/provider/b/{id}/branches` | w04-04, w06-01 |
| `/provider/b/{id}/branches/{id}` | w04-15, w04-20, w04-21, w06-02, w06-03, w06-71, w06-72, w06-73, w06-92, w06-93, w06-97, w09-02, w11-40, w11-41, w11-50 |
| `/provider/b/{id}/branches/{id}/catalog` | w06-20, w06-25, w06-31, w06-32, w06-33, w06-40, w06-41, w06-76, w06-82, w06-96, w06-83, w06-84, w09-03 |
| `/provider/b/{id}/branches/{id}/catalog/{id}` | w06-42 |
| `/provider/b/{id}/branches/{id}/catalog/new` | w06-21, w06-22, w06-23, w06-24, w06-30, w06-74, w06-75, w06-80, w06-81, w06-94, w06-95 |
| `/provider/b/{id}/branches/{id}/hours` | w04-30, w04-31, w04-32, w06-77 |
| `/provider/b/{id}/branches/{id}/standee` | w06-50, w06-51 |
| `/provider/b/{id}/branches/{id}/status` | w06-12, w06-13, w06-14 |
| `/provider/b/{id}/branches/new` | w04-10, w04-11, w04-12, w04-13, w04-14, w06-70, w06-90, w06-91 |
| `/provider/b/{id}/profile` | w04-03, w06-60, w06-61, w06-62, w06-63, w11-27, w11-28, w11-30 |
| `/provider/claims/{id}` | w02-20, w02-21, w02-22, w02-23, w02-24, w02-25, w04-02, w04-40, w04-41, w04-42, w04-50, w04-51, w04-52, w11-20, w11-21, w11-23, w11-24, w11-25, w02-40 |
| `/provider/onboarding` | w02-10, w02-11, w02-12, w02-13, w02-14, w02-15, w11-10, w11-22 |
<!-- screens:end -->

## Not walked yet

These exist in the product and have no step here. Test them by hand until a script reaches them.

**Customer**

- [ ] Sort by distance and by price; the 5 km and 10 km choices; "Widen search" pressed
- [ ] "Did you mean …" for a place the search isn't sure of
- [ ] More than one page of results; the 200-result limit for a guest
- [ ] A category with more than 20 shops: "Next", "Page 2", "Previous" (the walkthrough has fewer shops)
- [ ] "Resend code", "Change number", a code that has run out, five wrong codes
- [x] Codes paused after two failed sends to a number: "We can't send codes right now. Try again in …" (BUG-064's fix; seen on the web and Android, 2026-12-29)
- [ ] "Sign out of all devices"
- [ ] Agreeing again after new Terms (BUG-038's fix)
- [ ] "Ask again" for a data file that takes longer than a minute (BUG-036's fix)
- [ ] A service apartment or guest house, whose deposit is "Paid to the host" (BUG-042's fix)
- [ ] The pages when the API is down, and "Search is busy. Try again"
- [ ] WhatsApp and Directions actually opening their apps (needs a phone)
- [ ] A guest who presses "Website", signs in and lands on the site (the browser tests do it with a made-up site)

**Owner**

- [ ] Claiming a listing that a real import made (ST-083): W-11 claims one that a small SQL file made
- [ ] "Use the listing's own words" pressed; the words kept on two devices, and "Reload the latest"
- [ ] A claim closed by time: never submitted for 90 days, or no reply for 14 ("Closed – we didn't hear from you in time")
- [ ] A branch of the kind "Both"; a second branch; archiving a branch for good
- [ ] A shop placed by its typed address: "confirm its location" on the overview and on the app's Today, and the location part it opens (a local stack's stand-in for the address lookup finds no whole address)
- [ ] Service hours beside opening hours; special hours that aren't "Closed"
- [ ] A price "per hour" and "Price on enquiry"; pausing and deleting an item; "Still correct"
- [ ] Marking the business permanently closed (the question is pictured, the answer isn't)
- [ ] A new website while customers still see the approved one; "Take the link back"; an emptied website, which goes at once
- [ ] A phone change that staff must check (the change in W-11 wasn't held), and "No longer kept" for its numbers after 90 days
- [ ] On Android: sending a reply or an appeal with a photo taken by the camera

**Staff**

- [ ] Removing a flagged location; keeping the current name; denying an appeal; rejecting a grievance
- [ ] A website that isn't shown ("Don't show it"), and one the owner changed while staff looked at it
- [ ] Suspending one branch only; "We acted: suspended or hidden" on a report
- [ ] The appeal of a claim that the admin refused themselves: no "Take case", and why (BUG-040's fix)
- [ ] A case whose notes and messages were deleted, 1 or 3 years after it closed ("Notes and messages: Deleted on …")
- [ ] A case that is due soon or overdue; a staff session that has run out after 30 minutes

## Keeping it current

A new or changed workflow or screen isn't finished until this folder shows it. The developer's Definition of
Done says so (`Skill/developer/SKILL.md`). In short:

1. Change or add the step in the journey's script in [`tools/`](tools), or in the app's walkthrough in
   `mobile/tool/walkthrough/`.
2. Run it against the walkthrough stack to take the pictures ([how](tools/README.md)).
3. Add or change the step's line in [`tools/journeys/`](tools/journeys).
4. Run `node Docs/testing/workflows/tools/build-pages.mjs`. It writes the pages, and refuses when a picture
   has no step or a step has no picture.
5. Look at the new pictures yourself before you commit them. A picture named for a state it doesn't show is
   worse than no picture.
