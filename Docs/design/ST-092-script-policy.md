# ST-092: customer pages run only our own scripts

Launch item B6; security S-47 (ST-053 slice f); DEC-059; ReqSec/05 web hardening; ARC-07.1. Status: **reviewed**
(§7). The owner chose A in §3 on 2026-12-26 (DEC-094).

## 1. The gap

The browser is told which scripts a page may run (the Content Security Policy). The consoles (`/provider`, `/admin`) allow
only scripts that carry a one-time key, made new for each response. Customer pages allow **any** script written into the page
(`'unsafe-inline'`), as Next.js starts a page with such scripts and a page stored ready-made can't carry a new key.

So if someone got a script into a customer page, it would run. It could open a console page on the same address, or ask for
a new access token with the visitor's refresh cookie, and act as them. No way in is known: React escapes text, and the data
for search engines is escaped. The policy is the second line of defence.

## 2. What was measured (2026-12-26, a trial build against today's, both served at once, 200 requests each in turns)

**Most customer pages aren't stored ready-made today.** A shop's page, an item's, a category's and the search page are
rendered for each request, since they read the visitor's address or the query; so are sign-in and "All categories". Only the
home page and the complaint form are stored.

| Page, ms to the whole page (median, p95) | Today | One-time key |
|---|---|---|
| Home | 3.7, 5.0 | 13.5, 21.1 |
| All categories | 11.9, 18.8 | 12.2, 18.5 |
| Search | 11.1, 16.6 | 11.9, 18.0 |
| Sign-in | 7.9, 12.3 | 8.8, 12.9 |
| Complaint form | 2.8, 3.3 | 8.3, 12.1 |
| A shop's page | 20.5, 31.0 | 22.0, 32.6 |

| Pages a second, 16 at once | Today | One-time key |
|---|---|---|
| Home | 378 | 92 |
| Search | 92 | 84 |
| A shop's page | 48 | 44 |

On a four-core laptop that was busy with other work, so the comparison counts, not the figures. Going back to the search
results is the same in both.

**The API's answers** stay in the same 5-minute cache, so while the API answers it gets no more requests. While it doesn't,
nothing is stored: today the home page as it was last drawn hides that for five minutes, and afterwards each view asks the API
again and waits up to 5 seconds before it shows its "couldn't load" state, as every other page does already.

**A tap on the logo** is instant today, as the browser fetches the stored home page ahead of it. A page that isn't stored is
fetched on the tap. §4.6 says what is done about it, and what it was measured to cost.

## 3. The choice

| | A. A one-time key on every page | B. The consoles on their own address | C. Hashes of the scripts |
|---|---|---|---|
| Closes the gap | Yes | **No:** an injected script could still use the refresh cookie | Yes |
| Cost | The home page takes about 10 ms longer, and one server gives a quarter as many of them | A second address, a second sign-in | Each page's scripts hold its own data, so each response would need its own list: a server of our own in front of Next.js |
| Needs | Nothing | The final domain | A piece we would have to look after |

**A, chosen by the owner (DEC-094).** Even then one server gives twice as many home pages a second as shop pages, so the home page doesn't become
the limit, and 10 ms can't be noticed beside a phone's network.

It departs from ARC-07.1, by which pages are stored for five minutes, and from the reason given in DEC-059 (speed). The answers
from the API are still stored; only the page around them is made again.

## 4. How

1. **One policy for every page,** made in the middleware, as the consoles' is: `script-src 'self' 'nonce-…' 'strict-dynamic'`.
   The rest of the customer policy stays as it is (`object-src 'none'`, no framing). Next.js reads the key from the request's own
   policy header, which the middleware overwrites, so a visitor can't choose one.
2. **Every customer page is rendered for its request** (`dynamic = "force-dynamic"` on the `[locale]` layout), or its scripts
   would carry no key. `generateStaticParams` and `dynamicParams` go: with nothing stored they refuse nothing.
3. **Nothing is without a policy.** `next.config.ts` puts a closed one on every address: nothing may load, run, frame or be
   framed (inline styles are allowed, as the logo's file has one for the dark theme). The middleware replaces it on pages. An
   address that both forget is then refused everything, not allowed everything. There is always exactly one header.
4. **The middleware runs on every address** but `/_next/static/` and `/_next/image`, and decides in code, not in its matcher:
   the site's few files by exact name (`robots.txt`, the sitemaps, the icons, the logo, `/api/revalidate`) keep the closed policy;
   everything else is a page. Exact names, so that `/api/other` is a page that isn't there, with a policy, in any letter case
   (S-45).
5. **Unknown addresses** get a page of ours, with 404 and a key: `[locale]/[...rest]` for any address, `[locale]/not-found.tsx` for
   what it shows. That route also catches `/admin/typo` and `/fr`, with a first part that is no language, so the layout draws
   those in English instead of throwing: a throw in a root layout is a blank page. Each page still refuses a language that isn't
   one. It looks like the "no longer available" page of a shop: a title, a sentence and a way on.
6. **The logo's link** asks for the whole home page ahead, once a finger or the pointer is on its way to it, not on every page
   view: that would draw a home page for each page that anyone opens.
7. `'unsafe-inline'` stays for **styles**: React writes `style` attributes, and a style can't run code.

## 5. What to watch

- **A page with a key must never be stored by anything in between,** or one key would serve everybody, and after a new release
  its scripts would be refused with nobody told. Next.js answers `no-store` for a rendered page. **For ST-084:** Cloudflare must
  not store HTML; its features that add scripts to a page (Rocket Loader, e-mail hiding, Web Analytics) stay off; and each
  deploy checks through the public address that a page's header and body hold the same key, and that a second fetch holds
  another.
- **A script we add later without the key** is refused. Every browser test fails on a refusal, on every page it opens: a shared
  `test` listens for them, and the lint refuses the plain one.
- **A malformed address** (`/en/b/%E0%A4%A`) is answered by Next.js before any header is set: a plain 400 without scripts, as today.
  ST-084 sets the headers at the edge.
- An unusual browser that knows no `'strict-dynamic'` falls back to `'self'`, which our own files pass.

## 6. Tests

- **Each kind of page:** one policy, `no-store`, a key on every script that runs (the data for search engines carries none), a new
  key each time, no refusal, and the page works.
- **An injected script doesn't run:** a test writes a script and an `onerror` into the page on its way to the browser. Its control
  writes the same script with that response's key, and it does run, so the test can't pass because nothing was injected.
- **A key the visitor sends** in a header of their own isn't used.
- **Unknown addresses:** the 404 and the words on the page, with and without a language, in any letter case, under `/admin` and
  `/provider`, `/api/other`; and `/kn` with Kannada offered.
- **The matcher** is run by Next.js's own code over every file in `web/public`, every route and every page, so a new file that
  isn't on the list fails.
- Client-side navigation and what the browser fetches ahead; a page that throws (500); the home page with the API slow and with
  it refusing; ten home pages in a row ask the API once.

## 7. Review (architect and security-privacy, one combined, 2026-12-26: APPROVE WITH CHANGES)

Nine findings, no blocker, all taken above. The three that changed the design: unknown addresses under the consoles would have
been a blank page (§4.5); two lists that had to agree would have left files and other letter cases without a policy (§4.3, §4.4);
and several tests couldn't fail for the fault they named (§6). Refused scripts aren't reported from the browser: what would refuse
them (a stored page) also stops the reporter, so the deploy check of §5 looks for it instead.
