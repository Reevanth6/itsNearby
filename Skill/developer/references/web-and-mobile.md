# Web and mobile rules

Read the part for the client you are changing. The code conventions for TypeScript and Dart are in
[coding-standards.md](coding-standards.md), sections 3 and 4.

## Web rules (Next.js 15)

- SSR for `/`, `/search`, `/b/[slug]-[branchId]`, `/c/[categorySlug]` under `/en` and `/kn`. No page is stored, as its scripts carry a one-time key; the API's answers are, for 300 s (ARC-07.1, DEC-094).
- Provider dashboard at `/provider/*` and admin at `/admin/*` (client-rendered, role-gated). The **API is the real enforcement**.
- Every string goes through the i18n dictionary, with `en` and `kn` both present. A missing key is a bug (NFR-11.4).
- Guest state (recents, favourites, saved locations) lives in versioned `localStorage` and is offered for merge on login (ARC-07.2).
- Use the typed API client. Move to the OpenAPI-generated client when it exists (ARC-07.4).

## Mobile rules (Flutter, Android first, then iOS in R1)

- One app with Customer and Provider modes. The switch is visible only with a provider role (ARC-07.7).
- **Foreground location only**, requested on explicit user action. No background-location permission on Android (`AndroidManifest.xml`) or iOS (`Info.plist`: only `NSLocationWhenInUseUsageDescription`) (D029).
- Session tokens in `flutter_secure_storage`. Bundle Noto Sans Kannada (NFR-11).
- **iOS specifics:** test on an iPhone SE2/11-class device or simulator. Set the location usage string in EN + KN. `url_launcher` schemes for `tel:` and Apple Maps (`LSApplicationQueriesSchemes`). Push via APNs through FCM.
- Cold-start budget: p95 ≤ 3 s on mid/low-end Android (NFR-04). Keep home's first frame light.
- Offline cache of the last 20 profiles plus saved items (OD-13 default).
