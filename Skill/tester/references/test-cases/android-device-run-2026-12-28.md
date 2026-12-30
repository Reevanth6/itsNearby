# The Android app on an emulator, 2026-12-28

**App:** debug APK of `main` at 349bb0cd. **Device:** emulator, Android 17 (API 37), 1080 x 2400.
**API:** the same commit, on a stack of its own, with the shops and claims of the workflow journeys W-01 to W-06 and W-10.
**How:** each screen was read from Android's accessibility tree; pictures were taken of some.

**Not covered:** a real phone, a release build, TalkBack, Kannada, start-up time, the shop's and the product's screens
(BUG-047), Share, WhatsApp and Directions, "Sign out of all devices", reporting wrong information.

| Case | Covers | Result |
|---|---|---|
| TC-D-001 First open asks for no permission; the area comes from the network | LOC-01.2, ST-024 | PASS |
| TC-D-002 Location refused once, and for good: said so, the area search has the focus, "Open settings" opens the app's settings | LOC-01.1, ST-024 | PASS |
| TC-D-003 Location off for the phone: "Open settings" opens the phone's location settings | SCR-MC-02 | PASS |
| TC-D-004 Precise gives "Current location", about 2 km gives "Approximate location"; "last used" after a restart | LOC-01.4, LOC-01.8 | PASS, with a position fed by adb: the emulator's GPS gave none |
| TC-D-005 An area chosen by hand | SCR-MC-02 | PASS |
| TC-D-006 Search, a price filter with the keyboard up | ST-036 | PASS |
| TC-D-007 Aeroplane mode: the same search shows the kept results and their time; a new one says offline; Try again recovers | OD-13, ST-036 | PASS |
| TC-D-008 "Don't keep activities" and the process ended: the same results come back | SRCH-06.1, ST-036 | PASS |
| TC-D-009 Sign-in: number keypad, a wrong code counts down, the right one signs in | ST-014 | PASS; BUG-068 |
| TC-D-010 "Sign in to call" on a card: the call opens after the code | ADR-12 | **FAIL:** signed in, but no dialler. The app reads the shop first, which is BUG-047 |
| TC-D-011 Call on a card when signed in opens the dialler with the number | ST-041 | PASS |
| TC-D-012 The code and the claim screens refuse a screenshot; other screens allow it | NFR-08, DEC-098 item 3 | PASS |
| TC-D-013 Today, live status, its lengths (1 to 24 hours, until closing) | ST-054 m1, m2a, DEC-072 | PASS |
| TC-D-014 A status set offline waits, is not shown as current, and is sent on return | ST-054 m2a | PASS |
| TC-D-015 A day set to Closed and saved; a holiday added | ST-054 m2b1, m2b2 | PASS |
| TC-D-016 A claim asked for more: a photo chosen, a PDF, one removed, the reply sent; no copy left in the app's cache | ST-054 m3a to m3c, security ST-054 | PASS. The camera opens and cancels; the emulator's camera never finished a shot |
| TC-D-017 A refused claim: a short reason is refused, then the appeal is sent, without files | PROV-03.2, ST-093 | PASS |
| TC-D-018 200 % text: home, results, a card, Today, hours | NFR-11 | PASS: nothing cut off or over another |
| TC-D-019 Legal: the Privacy Notice opens the browser | LEG-04 | PASS as far as the browser; its page wasn't seen |

## To look at on a real phone

- **Google's "Location Accuracy" box.** With location allowed, the emulator still showed it. "No thanks" ends in "Couldn't get
  location. Choose an area instead.", so that person can't use their location. How often phones show it isn't known.
- The camera, TalkBack, start-up time in a release build, and Call, WhatsApp, Directions and Share.

## Second run, the same day, after BUG-047 and BUG-048 were fixed (#263)

**App and API:** `main` at c01652c4, the same emulator, a new stack with W-01 to W-06 and W-10. TC-D-010 passes now.
TC-D-010's failure had a second cause beside BUG-047, found by its fixer: signing in read the results again, and the card
that waited to call went away with the old list.

| Case | Covers | Result |
|---|---|---|
| TC-D-020 A product, then its shop, as a guest: price, stock, status, address, hours, holidays; no phone number shown | ST-043, ST-066 | PASS: BUG-047 and BUG-048 closed. BUG-053 seen: the branch's name stands first |
| TC-D-010 "Sign in to call" on a card: the dialler opens after the code | ADR-12 | PASS |
| TC-D-021 The shop's page signed in: Call opens the dialler, Directions opens Google Maps | ST-041 | PASS. WhatsApp's link opens the browser: the emulator has no WhatsApp |
| TC-D-022 A home-visit service: the areas served and emergency hours; no address and no Directions | ST-043, LOC-05 | PASS |
| TC-D-023 A rental: rent, availability, shortest rental, what to bring | ST-110, ST-111, ST-112 | PASS; the deposit reads "2000" (BUG-059) |
| TC-D-024 A PG and its room: who can stay, what is included, "Call for the address" | ST-114 | PASS; the deposit reads "10000" (BUG-059) |
| TC-D-025 "house for rent" says that single houses aren't listed | ST-113 | PASS |
| TC-D-026 All categories, a group, a category's results | ST-022 | PASS |
| TC-D-027 A wrong price reported | ST-071 | PASS |
| TC-D-028 An appeal with a new photo; no copy left in the app's cache | ST-093 | PASS |

**Still not covered:** Share (hidden unless the build names an https web site, as designed), "See all" of a shop with more than
10 items, and the list of a real phone's checks above. ST-051 has no screen of its own in the app; ST-096 was only seen in
passing: every screen was in English.

**"StepNear isn't responding"** came twice, when the script pressed a key before the app had a window. Google's own apps did
the same on this loaded laptop, so it isn't filed as a bug; watch the start on a real phone.

## Third run, 2026-12-29: the fixed bugs of the app

**App and API:** `main` at 3025c59a, the same emulator, a new stack with W-01 to W-06 and W-10.

| Case | Covers | Result |
|---|---|---|
| TC-D-029 The number's and the Terms' errors go when each is put right | BUG-068, NFR-11 | PASS |
| TC-D-030 The number and code boxes are as large as drawn in the accessibility tree | BUG-069, NFR-11 | PASS |
| TC-D-031 Codes paused for a number: said so, held, and free for another number | BUG-064, DEC-005 | PASS, with the two failed sends written to the database |
| TC-D-032 The business is the title of a shop's and a PG's page | BUG-053, DEC-084 | PASS |
| TC-D-033 A room's and a rental's deposit read as money; an endless one is left as stored | BUG-059, BUG-074 | PASS |
| TC-D-034 The appeal's hint is read to its end, also at 200 % text | BUG-060 | PASS |

"Sign in to call" was slow here: the dialler opened well after the code was accepted, on a laptop at full load. Watch it on a real phone.

## Fourth run, 2026-12-30: a photo from someone who has no shop (ST-120)

**App and API:** `main` at 689accbf, the same emulator, a new stack with W-01 to W-06. The photo sent holds a location, written into it for
the test.

| Case | Covers | Result |
|---|---|---|
| TC-D-035 Asked for more, a claimant without a shop picks "Photo of your tools, or of you at work", reads what to leave out, sends it and replies | ST-120, SCR-MP-03 | PASS |
| TC-D-036 The work photo reaches the server without its location | ST-120, LOC-05 | PASS: `NO_GPS`. Android's photo picker had taken the location out already, so the app's own step was run on the same photo as well: location gone, picture whole |
| TC-D-037 An upload to a store the build doesn't name is refused | ST-053 S-9 | PASS, met by chance: "This file couldn't be uploaded. Try again." |

**A shop front's location** was `NO_GPS` too: the picker of Android 17 leaves none for the check against the shop's place (S-8). The check is a
signal and never proof, so nothing breaks.

**Still not covered:** a work photo taken with a real phone's camera.
