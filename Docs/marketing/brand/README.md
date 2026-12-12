# Brand

Logo and brand assets. Saved by the owner's request for later use; nothing here is final until the owner says so
in `Docs/decision-log.md`.

## Logo concept 1: the inside-the-pin emblem (saved 2026-12-12)

- **Artwork:** [logo-concept-1.svg](logo-concept-1.svg), the owner's SVG as given: the app icon at 512, 64 and 32 px,
  the website header lockup, and the lockup in a nav bar.
- **Preview:** [logo-concept-1-preview.jpg](logo-concept-1-preview.jpg), a phone screenshot of the concept page.
- **Idea:** a rounded teal pin works as a window; inside it a blue shopping bag carries an orange spark (shop
  products and home services in one shape); the orange ripple under the tip says "right here".
- **Website header idea:** the lockup (mark, wordmark, tagline) on the left of the nav bar, the links "Services,
  Shops, Offers" and an orange "Get the app" button on the right.

| Colour | Hex | Used for |
|---|---|---|
| Teal | `#0D9488` | Pin, "its" |
| Navy | `#1E3A8A` | App icon background, bag, "NearBy", nav links |
| Orange | `#F97316` | Spark, ripple, "Get the app" |
| Slate | `#475569` | Tagline |

Fonts named in the SVG: Poppins 700 (wordmark), Plus Jakarta Sans 500/600/700 (tagline, labels), Inter as fallback.

## Open before it is used anywhere

1. **The name's spelling.** The wordmark reads "itsNearBy" (capital B); the product, repository and every
   requirement say "itsNearby". Pick one and use it everywhere: app name, store listing, domain, documents.
2. **The tagline's spelling.** "Neighborhood" is US spelling; Indian English writes "neighbourhood", as most
   of the docs do (20 uses against 6). The tagline also needs a Kannada version (NFR-11.4, ux-localization).
3. **Fonts.** The SVG names fonts but doesn't embed them, so it renders differently where they aren't installed.
   Convert the wordmark to outlines for the final files, and check the licences (Poppins and Plus Jakarta Sans are
   under the SIL Open Font License).
4. **The nav bar links.** "Offers" and "Get the app" aren't pages the product has; the web's navigation follows
   `ReqSec/02` (ux-localization review). A "Get the app" button needs the Play listing first.
5. **Trademark.** Marketing strategy §12, decision 5, records the name as final (2026-12-11); a trademark search
   for the name and this mark is still to do before printing or filing.
6. **Icon files.** Android needs an adaptive icon (foreground and background layers, safe zone 66 dp of 108 dp) and
   the Play Store a 512 × 512 PNG; the web a favicon set. Make them from the SVG once the concept is chosen.
