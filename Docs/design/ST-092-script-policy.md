# ST-092: customer pages run only our own scripts

Launch item B6; security S-47 (ST-053 slice f); DEC-059; ReqSec/05 web hardening; ARC-07.1. Status: **draft, before its
reviews.** The owner chose A in §3 on 2026-12-26 (DEC-094).

## 1. The gap

The browser is told which scripts a page may run (the Content Security Policy). The consoles (`/provider`, `/admin`) allow
only scripts that carry a one-time key, made new for each response. Customer pages allow **any** script written into the page
(`'unsafe-inline'`), as Next.js starts a page with such scripts and a page stored ready-made can't carry a new key.

So if someone got a script into a customer page, it would run. It could open a console page on the same address, or ask for
a new access token with the visitor's refresh cookie, and act as them. No way in is known: React escapes text, and the data
for search engines is escaped. The policy is the second line of defence.

## 2. What was measured (2026-12-26, a trial build against today's, both served at once, 200 requests each in turns)

**Most customer pages aren't stored ready-made today.** A shop's page, an item's, a category's and the search page are
rendered for each request, since they read the visitor's address or the query. Only the home page, and the small pages for
all categories, sign-in and complaints, are.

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

On a four-core laptop that was busy with other work, so the comparison counts, not the figures. What the API answered stays in
the same 5-minute cache in both, so the API gets no more requests. Going back to the search results is the same in both.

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
   The rest of the customer policy stays as it is (`object-src 'none'`, no framing).
2. **Every customer page is rendered for its request** (`dynamic = "force-dynamic"` on the `[locale]` layout), or its scripts
   would carry no key.
3. **Unknown addresses.** Next.js stores its own "not found" page, without a key: in the trial all 15 of its scripts were
   refused. Unknown addresses under `/en` get a page of ours that is rendered, and any other goes there.
4. **No address without a policy.** In the trial, addresses that the middleware didn't match had none. What isn't a page
   (`robots.txt`, the sitemaps, `/api`) gets one that allows nothing, from `next.config.ts`. A test asks every kind of address
   and expects exactly one policy.
5. `'unsafe-inline'` stays for **styles**: React writes `style` attributes, and a style can't run code.

## 5. What to watch

- **A page with a key must never be stored by anything in between,** or one key would serve everybody. Next.js already answers
  `no-store` for a rendered page. For ST-084: Cloudflare must not store HTML, and its features that add scripts to a page
  (Rocket Loader, e-mail hiding, Web Analytics) stay off, or their scripts are refused.
- **A script we add later without the key** (`next/script` takes it from the page) is refused. The browser tests fail on any
  refusal, on every page they open.
- An unusual browser that knows no `'strict-dynamic'` falls back to `'self'`, which our own files pass.

## 6. Tests

- Each kind of page: one policy, a key on every script, a new key each time, no refusal, and the page works (hydrated).
- An injected script doesn't run: a test writes one into a page's HTML on its way to the browser, on a shop's page and on the
  home page. It runs under today's policy.
- Unknown addresses, with and without a language, in any letter case; `robots.txt`, the sitemaps and `/api`.
- The whole browser suite, as every page changes its policy.
