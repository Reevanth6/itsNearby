# Brand

The itsNearBy logo, brand rules and the files to make from them. The name and tagline are spelled as the logo
writes them (DEC-028, 2026-12-12).

## The logo: concept 1, the inside-the-pin emblem

- **Artwork:** [logo-concept-1.svg](logo-concept-1.svg), the owner's SVG as given: the app icon at 512, 64 and 32 px,
  the website header lockup, and the lockup in a nav bar.
- **Preview:** [logo-concept-1-preview.jpg](logo-concept-1-preview.jpg), a phone screenshot of the concept page.
- **Idea:** a rounded teal pin works as a window; inside it a blue shopping bag carries an orange spark (shop
  products and home services in one shape); the orange ripple under the tip says "right here".
- **Website header idea:** the lockup (mark, wordmark, tagline) on the left of the nav bar, the links and an orange
  "Get the app" button on the right.

## Brand rules (owner, 2026-12-12)

| Rule | Spec |
|---|---|
| Colours | Royal Blue `#1E3A8A`, Teal `#0D9488`, Coral `#F97316`, White `#FFFFFF`, tagline grey `#475569` |
| Wordmark | "its" in Teal and "NearBy" in Royal Blue. Always spelled itsNearBy, never "Its Nearby" or "ITSNEARBY" |
| Tagline | "Your Neighborhood, Connected." (DEC-028) |
| Clear space | Empty space around the logo at least as wide as the white circle inside the pin |
| Minimum size | Pin 24 px tall on screen. Full horizontal logo 120 px wide; below that, drop the tagline |
| On dark backgrounds | Keep the teal pin, turn the wordmark white, keep the orange spark |
| Don't | Stretch or rotate the logo, place it on busy photos, put coral on teal, or add shadows |
| Fonts | Poppins 700 for headings, Plus Jakarta Sans 500 for body text (both on Google Fonts, SIL Open Font License) |

## Making the files (owner's steps, 2026-12-12)

### 1. Master files

1. On the concept 1 page, Copy SVG, then in a new Figma file paste it (Ctrl+V, Cmd+V on a Mac).
2. Select the "itsNearBy" text and the tagline and use Outline stroke (Ctrl+Shift+O): the text becomes shapes, so
   the font never changes on another device.
3. Save four SVG masters:
   - `mark.svg`: the teal pin, white circle, blue bag, orange spark and orange ring only;
   - `icon-square.svg`: the pin on a full Royal Blue square with **no rounded corners** (Android and iOS round
     them);
   - `logo-horizontal.svg`: the pin, "itsNearBy" and the tagline;
   - `logo-horizontal-notagline.svg`: the same without the tagline, for small spaces.

### 2. App icons

- **iOS:** export `icon-square` as a 1024 × 1024 PNG, no transparency, no rounded corners. In Xcode, drop it into
  Assets → AppIcon; recent Xcode makes the other sizes from it.
- **Android:** Android Studio → res → New → Image Asset → Launcher Icons (Adaptive).
  - Foreground: `mark.svg`, resized so the whole pin, orange ring included, sits inside the centre safe zone.
    Launchers crop icons to circles and other shapes, and anything outside the centre can be cut.
  - Background: solid `#1E3A8A`.
- **Play Store listing icon:** `icon-square` as a 512 × 512 PNG.

### 3. Website

- **Header:** `logo-horizontal.svg` about 36–44 px tall on desktop; on mobile the version without the tagline (or
  the pin alone) at about 32 px.
- **Favicons** from `icon-square`: `favicon-32.png` (32 × 32), `apple-touch-icon.png` (180 × 180), `icon-192.png`
  and `icon-512.png` (Android home-screen shortcuts), linked in the page head:
  ```html
  <link rel="icon" href="/favicon-32.png" sizes="32x32">
  <link rel="apple-touch-icon" href="/apple-touch-icon.png">
  ```
  In the web app (Next.js) this goes through the root layout's metadata or files in `app/`, not a hand-written
  `<head>`: the developer chooses.

### 4. Social media profiles

- Export `icon-square` at 800 × 800 PNG. Instagram, WhatsApp, Facebook and X crop profile photos to a circle, so
  make the pin smaller to sit inside it, roughly the middle 60 %.
- Cover banners: `logo-horizontal` on white or on Royal Blue; on blue, the all-white text.

### 5. Files to hand the developer

`mark.svg`, `icon-square.svg`, `logo-horizontal.svg`, `logo-horizontal-notagline.svg`, the 1024 px iOS icon, the
Android adaptive icon folder, the favicons, and the 800 px social image. Put them in this folder; the developer
copies them into `mobile/` and `web/public/`.

## Still open

1. **Kannada.** The name in Kannada script and a Kannada tagline (NFR-11.4, ux-localization).
2. **Nav bar links.** "Offers" and "Get the app" aren't pages the product has; the web's navigation follows
   `ReqSec/02` (ux-localization review). "Get the app" needs the Play listing first.
3. **Trademark.** The name is final (marketing strategy §12, decision 5); a trademark search for the name and this
   mark is still to do before printing or filing.
4. **Where the name changes.** DEC-028 lists what a person reads (app display name, page titles, strings, store
   listing); a developer task changes them, keeping code identifiers as they are.

Tagline ideas for copy around the app and in marketing: [taglines.md](taglines.md).
