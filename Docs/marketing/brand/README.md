# Brand

**The brand is PeekNear for now (DEC-103, 2026-12-28; StepNear before it, DEC-081).** Its masters are the web's files: the pin (`web/public/brand/pin.svg`),
the app icon (`web/src/app/icon.svg`) and the wordmark (`web/src/components/BrandLogo.tsx`). The app's logo and icons are made
from them by [render-icons.cjs](render-icons.cjs) (DEC-095), run as under "App icons" below; it draws a shared link's picture too. The rest of this page is about
the itsNearBy logo before it, kept until the name is final.

The itsNearBy logo, brand rules and the files made from them. The name and tagline are spelled as the logo
writes them (DEC-028, 2026-12-12).

## The logo: the steps, in saffron and forest green (DEC-029, 2026-12-12)

- **Artwork:** [logo-steps.svg](logo-steps.svg), the owner's SVG as given: the app icon at 512, 64 and 32 px and the
  horizontal lockup (mark, wordmark, tagline). It replaced concept 1, the teal pin (DEC-028's logo); concept 1's
  files are in the history of this folder.
- **Idea:** a dotted path of steps leads to a place, a ring with a filled centre: what you need is a few steps away.
  Saffron, white and green echo the tricolour: proudly Indian, local and positive.
- **Masters in this folder:**
  - [mark.svg](mark.svg): the steps and the place alone (green steps, saffron ring, green centre), for light
    backgrounds;
  - [icon-square.svg](icon-square.svg): the app icon on a full saffron square with **no rounded corners** (Android
    and iOS round them): white steps, green ring and centre;
  - [icon-android-foreground.svg](icon-android-foreground.svg): the same mark on a transparent 108-unit canvas, 40
    units wide and centred, so a launcher's crop (circle, squircle, teardrop) never cuts it.

## Brand rules (owner, 2026-12-12)

| Rule | Spec |
|---|---|
| Colours | Saffron `#F97316` (icon, ring on white), deep saffron `#EA580C` ("its"), forest green `#166534` ("NearBy", steps, centre), white `#FFFFFF`, tagline warm grey `#57534E` |
| Wordmark | "its" in deep saffron and "NearBy" in forest green. Always spelled itsNearBy, never "Its Nearby" or "ITSNEARBY" (DEC-028) |
| Tagline | "Your Neighborhood, Connected." (DEC-028) |
| App icon | White steps and a forest-green ring and centre on saffron |
| Minimum size | The app icon still reads at 32 px (the owner's SVG shows 64 and 32 px). Full horizontal logo 120 px wide; below that, drop the tagline |
| Don't | Stretch or rotate the logo, place it on busy photos, or add shadows |
| Fonts | Poppins 700 for headings, Plus Jakarta Sans 500 for body text (both on Google Fonts, SIL Open Font License) |

Not yet decided for this logo: the clear space around it and how it looks on dark backgrounds (concept 1's rules
were drawn for the pin).

## Making the files

### 1. App icons (done, 2026-12-12)

[render-icons.cjs](render-icons.cjs) draws them from the masters with the web's Chromium; run it again after a
change to a master:

```bash
NODE_PATH=web/node_modules node Docs/marketing/brand/render-icons.cjs
```

- **Android:** `mipmap-*/ic_launcher.png`, the rounded icon as the owner drew it, for launchers before Android 8;
  and the adaptive icon (`mipmap-anydpi-v26/ic_launcher.xml`): `mipmap-*/ic_launcher_foreground.png` over the
  colour `ic_launcher_background`, saffron.
- **iOS:** every size in `AppIcon.appiconset/Contents.json`, from `icon-square.svg`, opaque.
- **Play Store listing icon:** `icon-square.svg` as a 512 × 512 PNG, with ST-087.

### 2. Horizontal lockups (owner, in Figma)

1. Copy the SVG of the logo page, then in a new Figma file paste it (Ctrl+V, Cmd+V on a Mac).
2. Select the "itsNearBy" text and the tagline and use Outline stroke (Ctrl+Shift+O): the text becomes shapes, so
   the font never changes on another device.
3. Save `logo-horizontal.svg` (mark, "itsNearBy", tagline) and `logo-horizontal-notagline.svg` (the same without the
   tagline, for small spaces) in this folder.

### 3. Website

The web has no logo or favicon yet. When it does:

- **Header:** `logo-horizontal.svg` about 36–44 px tall on desktop; on mobile the version without the tagline (or
  the mark alone) at about 32 px.
- **Favicons** from `icon-square`: 32 × 32, 180 × 180 (Apple touch), 192 × 192 and 512 × 512. In the web app
  (Next.js) they go through the metadata files in `app/`, not a hand-written `<head>`.

### 4. Social media profiles

- Export `icon-square` at 800 × 800 PNG. Instagram, WhatsApp, Facebook and X crop profile photos to a circle, so
  make the pin smaller to sit inside it, roughly the middle 60 %.
- Cover banners: `logo-horizontal` on white; on a dark or coloured banner, once the dark-background rule is set.

### 5. Files to hand the developer

`mark.svg`, `icon-square.svg` and the app icons are made. Still to come: `logo-horizontal.svg`,
`logo-horizontal-notagline.svg` and the 800 px social image; put them in this folder.

## Still open

1. **Kannada.** The name in Kannada script and a Kannada tagline (NFR-11.4, ux-localization).
2. **Trademark.** The name is final (marketing strategy §12, decision 5); a trademark search for the name and this
   mark is still to do before printing or filing.
3. **Where the name changes.** DEC-028 lists what a person reads (app display name, page titles, strings, store
   listing); a developer task changes them, keeping code identifiers as they are.
4. **Clear space and dark backgrounds** for this logo (above).

Tagline ideas for copy around the app and in marketing: [taglines.md](taglines.md).
