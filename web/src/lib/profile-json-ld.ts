import { decidingRows } from "@/lib/hours-text";
import type { Locale } from "@/lib/i18n";
import { shopTitleOf, type PublicBranch } from "@/lib/profile-api";

// The profile's LocalBusiness JSON-LD (ST-042 design §1.6). A storefront or hybrid gives its public
// address and point; a service area gives only the localities it serves, never a point or an
// address (LOC-05, UX-WEB-04). Never a telephone (ADR-12: phones are for signed-in users) and no
// rating until platform reviews exist (ST-070). Written into the page with jsonLdText, which
// escapes it (S-4).

const SCHEMA_DAYS = ["Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday", "Sunday"];

export function localBusinessJsonLd(
  branch: PublicBranch,
  locale: Locale,
  url: string,
): Record<string, unknown> {
  const { full: name } = shopTitleOf(branch, locale);
  const place = branch.locationType === "SERVICE_AREA_ONLY" ? undefined : branch.publicLocation;
  return {
    "@context": "https://schema.org",
    "@type": "LocalBusiness",
    "@id": url,
    url,
    name,
    ...(branch.description ? { description: branch.description } : {}),
    ...(place?.addressText
      ? {
          address: {
            "@type": "PostalAddress",
            streetAddress: place.addressText,
            addressLocality: "Bengaluru",
            addressRegion: "Karnataka",
            addressCountry: "IN",
          },
        }
      : {}),
    ...(place
      ? { geo: { "@type": "GeoCoordinates", latitude: place.lat, longitude: place.lon } }
      : {}),
    ...(branch.serviceArea
      ? {
          areaServed: branch.serviceArea.localityNames.map((locality) => ({
            "@type": "Place",
            name: locality,
          })),
        }
      : {}),
    openingHoursSpecification: decidingRows(branch.hours.regular).map((row) => ({
      "@type": "OpeningHoursSpecification",
      dayOfWeek: `https://schema.org/${SCHEMA_DAYS[row.dayOfWeek - 1]}`,
      opens: row.opensAt,
      // schema.org has no 24:00; a day open to midnight closes at 23:59.
      closes: row.closesAt === "24:00" ? "23:59" : row.closesAt,
    })),
  };
}
