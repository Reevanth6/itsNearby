# Dark-pattern self-check: the free service

**Date:** 2027-01-02. **Build:** ad26e49a (main 81b42d46 and two Android fixes), on a stack of its own. **Checked by:** Claude, in the tester
and ux-localization roles. **Language:** English; Kannada is on hold (DEC-031).

**What this is:** our own look at our screens against the 13 patterns in Annexure 1 of the Guidelines for Prevention and Regulation of Dark
Patterns, 2023. We read the list in the reproduction named in `draft-consent-texts.md`. **What it is not:** the yearly audit's certificate
(E-Commerce Rules, rule 4(15)). Who signs that, and where it is shown, is the lawyer's question (pack 2, L-22).

## Result

Nothing in the free service hurries, shames or tricks a person, and nothing is sold. One fault is open: BUG-113, S3. Two points are open
for the lawyer, and one was settled the same day (below).

## How it was checked

| Screens | How |
|---|---|
| Sign-in, the two ticks, "Your data", closing the account, a shop's page, a report, the complaint form (web, 412 px wide) | Opened and used as a new customer; the account was closed |
| The home, results, a shop's page, sign-in, the account sheet, "Your data", business mode, a claim and its reply (Android emulator) | Opened and used |
| Adding a claim's papers, withdrawing a claim, hiding or closing a branch, deleting an item (web and Android) | Their words and the order of their buttons, read in the code |
| Every other English text of the web and the app | Searched for words that hurry, shame or sell |

**Not checked:** the staff's pages, which no customer or shop sees; Kannada; TalkBack; WhatsApp messages, as only codes are sent; anything
paid, as none is built.

## The 13 patterns

| # | Pattern | What we found | Result |
|---|---|---|---|
| 1 | False urgency | No countdown on a choice, no "only 2 left", no count of people looking. The one timer says when a new code can be sent. "Confirmed just now" is the time the shop confirmed a price. A claim's "Reply by …" is its true last day | None |
| 2 | Basket sneaking | No basket, no order, no payment | Doesn't apply |
| 3 | Confirm shaming | Each question names both choices plainly: "Keep my account" and "Send me a code to delete it"; "Keep my claim" and "Withdraw"; "Keep editing" and "Leave" | None |
| 4 | Forced action | Anyone can search and look without an account. A call, directions and a shop's website need a sign-in (ADR-12), and the button says so before the tap. Location is asked only after a tap, and an area can be typed instead. Closing an account from the app needs a second sign-in, and the Terms accepted again | **BUG-113**; point 3 |
| 5 | Subscription trap | Nothing is sold. Leaving the free account is in the account menu, on the web with one code, as joining has | None, but for BUG-113 |
| 6 | Interface interference | Neither box is ticked beforehand. In "Delete your account?" both buttons are as large and as readable; "Keep my account" is the amber one, as the act can't be undone (DEC-092) | None |
| 7 | Bait and switch | "Your listing is free forever" holds: its text names the listing, branches, hours, status and catalog, and no payment is asked | None; read it again before plans are sold |
| 8 | Drip pricing | We charge nothing. A price is the shop's, with "Starting at" and deposits shown beside it | None |
| 9 | Disguised advertisement | There are no advertisements. "For businesses" says that one will be marked "Ad" and stand apart; "How results are ordered" says that payment changes nothing | None; check again before the first advertisement |
| 10 | Nagging | No pop-up on arrival, no request to rate the app, no notification permission. The location is not asked again by itself | None |
| 11 | Trick question | Both boxes are plain statements, without a double negative. One box accepts two documents | Point 2 |
| 12 | SaaS billing | Nothing is billed | Doesn't apply |
| 13 | Rogue malware | The website installs nothing, and the app asks for the internet and the location only | None |

## Joining and leaving, side by side

| | Steps | Codes |
|---|---|---|
| Join | Sign in, number, two ticks, Send code, code | 1 |
| Leave, signed in on the web | Account, Your data, Delete my account, Send me a code to delete it, code, Delete my account | 1 |
| Leave, signed in to the app | Account, Your data, then on the website: sign in with the number, two ticks, Send code and the code, and then the four steps from "Delete my account" | 2 |

## Open points

1. **Withdrawing a consent: settled the same day (DEC-134).** The Privacy Notice said that a person can "withdraw a consent", and no screen
   withdrew one. Today's three consents (the Terms, the Privacy Notice, 18 or older) are ones that an account can't be without, so the notice
   now says that closing the account withdraws them, and links to the page. A control of its own comes with the first consent that a person
   can do without, such as marketing messages.
2. **One box for the Terms and the Privacy Notice (the lawyer).** Pack 1, L-06.
3. **A sign-in before a call (the owner, then the lawyer).** Is it fine to ask for a mobile number before a shop's number is shown, when
   nothing is sold? ADR-12 decided it and gives no reason; the lawyer needs ours. Goes with L-22.

## When to check again

Once a year; and before the first paid plan, advertisement, coupon or marketing message, as patterns 2, 5, 7, 8, 9, 10 and 12 then apply.
