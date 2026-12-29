# BUG-063 An account menu for owners and staff: design

Status: being built (2026-12-28).
Requirements: ID-01 and API-10.5 (a person ends their session, or all of them), 02 §4.3, §4.4 and SCR-MC-15 (who is signed in,
sign out), ID-05 (your data), NFR-11. Decisions it follows: DEC-060 item 6 (all devices, asked first), DEC-097 (a sign-out the
server didn't hear), ST-096 (English only for now). Finding: UX-05 of `Docs/testing/workflows/ux-review.md`.

## 1. What is missing

No page under `/provider` or `/admin` says who is signed in, signs out, or leads back to the customer's site. The customer's
header has "Account" with "Your data", "Sign out" and "Sign out of all devices", but doesn't say who is signed in either.

## 2. What is built

| Where | Signed in | Guest |
|---|---|---|
| Customer's site | "Account": **"Signed in as +91XXXXXX0001"**, Your data, Sign out, Sign out of all devices | "Sign in", as today |
| `/provider`, every page and state | "Account": the same, with **"Back to customer site"** after "Your data" | "Back to customer site"; the page itself offers "Sign in" |
| `/admin`, every page | as `/provider` | as `/provider` |

- One menu for all three (`AccountMenu`). `AccountNav` puts it in the customer's header, `ConsoleAccount` in the consoles'.
- The choices open over the page on the customer's site and for owners. In the staff's console they open above the links to its
  pages and move them down: over them they would half cover one, and a tap could go to the wrong page. They stay open there
  until something is chosen, Esc, "Account" again or another page. A press elsewhere doesn't close them: closing them on the
  way to a link would pull the link from under the tap (UX review, U-1).
- A console keeps the button's place until the session is known, so the links under it don't move just as somebody taps one.
- A screen reader hears whose session it is on the way into the choices: the number names their group.
- The number is masked as on "Your data", with the same words. No name: no screen sets one yet.
- **The keyboard after a sign-out** goes to the "Sign in" that took the page's or the menu's place; it was lost before, on the
  customer's site too.
- **A sign-out the server hasn't confirmed** (DEC-097) is told in the consoles too (`SignOutNotice`), inside the page's header.
- `/admin` itself asks a guest to sign in, as every other staff page does, so a sign-out there shows. That isn't a protection:
  the menu beside it lists the same pages to anybody, and the API decides who may use them.
- An owner's page that is still loading has the header too, so a slow read never keeps anybody signed in. So has a page that
  failed (ST-088): "home" on that screen can lead straight back to it. Only when a console's own frame fails is there none.

## 3. What a sign-out must not leave behind

- **Owner:** the pages already begin anew for another person or none (`ProviderLocaleProvider`, S-11, S-28).
- **Staff:** the pages kept what they had read, unseen, until the next person's own read. They now begin anew when a person
  signs out, here or in another tab (`ForOnePerson`), so neither a case nor a half-written decision stays for the next one. They
  don't begin anew when a page load finds its session, or what was typed meanwhile would go.
- **Sent already:** a decision on its way when the person signs out may be carried out, as it was theirs. Its answer is dropped
  with the page, so nobody is told: the case shows it at the next sign-in.
- **Kept by the browser:** Back can show a page as it was left, and such a page heard of no sign-out. If it held a session it
  lets go of the person at once and is loaded anew (`onPageShow` in `auth.ts`), on the customer's site too. Our pages are sent
  `no-store`, so most browsers don't keep them anyway.
- **On the server:** a sign-out while the token is being renewed ended the older session row only, and the renewed one lived on
  without anybody holding its token. It is now the one that is ended.
- **The authenticator** is tied to the session, so the next sign-in asks for a code again (DEC-040).

## 4. What was typed

The offer editor holds typed text, and every way out of it through the shell asks first (E2-UX6). "Sign out" and "Sign out of
all devices" ask with the same sheet, which then says that the person is still signed in, and will be signed out by leaving. For all devices the question about
the devices comes first, so "Cancel" there changes nothing. "Your data" and "Back to customer site" load another page, where the browser's
own question (`beforeunload`) asks already. The logo led home without a question: it now asks as the menu does.

## 5. Not in this change

Other forms (the business profile, a branch, the hours, a staff decision) never asked before leaving, and don't for a sign-out.
The consoles have no footer. The legal links of BUG-052 (UX-14) are at the foot of the customer's pages, by way of "Back to
customer site".

## 6. The UX review (ux-localization, 2026-12-28)

APPROVE WITH CHANGES. Taken in: U-1 (a press on a staff link with the account open landed on nothing: the choices closed and the
link moved), U-2 (the button's place is kept), U-3 (the number names the choices), U-4 (the question says that leaving signs out),
U-7 ("Staff console" on the staff's home, as in its menu), U-8 and U-9 (a clearer border, and spacing), U-10 ("Back to customer
site", as Android says "Back to customer mode").

Left as they are: U-5, a tap on the number itself closes the choices; U-6, an owner's header is built anew when a slow read
ends, so a menu opened meanwhile shuts. Older than this change, and not in it: the staff's console has no skip link, and in
Safari a press elsewhere doesn't close the customer's menu. The Kannada of the leave question waits for a native speaker (ST-106).
