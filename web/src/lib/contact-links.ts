import { telHref, whatsAppHref } from "@/lib/phone";
import type { PublicBranch } from "@/lib/profile-api";
import { websiteHrefOf } from "@/lib/website-link";

// What a signed-in user's profile actions link to (ST-042 design §4, ADR-12, ADR-13.3), from the
// answer the browser reads with the session. Links are built only from well-formed values (security
// review S-3).

export type ContactLinks = {
  /** The number to show (E.164) and its dialer link; null when the branch has no usable phone. */
  call: { phone: string; href: string } | null;
  whatsAppHref: string | null;
  directionsHref: string | null;
  /** The website staff approved (ST-121). */
  websiteHref: string | null;
};

/**
 * The primary PHONE first, else the first PHONE; WhatsApp from a WHATSAPP contact; Directions only
 * for a branch with a public point (never a service area: LOC-05.1).
 */
export function contactLinksOf(
  branch: Pick<
    PublicBranch,
    "contacts" | "directionsAvailable" | "locationType" | "publicLocation" | "website"
  >,
): ContactLinks {
  const calls = branch.contacts
    .filter((contact) => contact.kind === "PHONE")
    .map((contact) => ({
      isPrimary: contact.isPrimary,
      phone: contact.value,
      href: telHref(contact.value),
    }))
    .filter(
      (call): call is { isPrimary: boolean; phone: string; href: string } => call.href !== null,
    );
  const primary = calls.find((call) => call.isPrimary) ?? calls[0];
  const whatsApp = branch.contacts
    .filter((contact) => contact.kind === "WHATSAPP")
    .map((contact) => whatsAppHref(contact.value))
    .find((href) => href !== null);
  return {
    call: primary ? { phone: primary.phone, href: primary.href } : null,
    whatsAppHref: whatsApp ?? null,
    directionsHref: directionsHrefOf(branch),
    websiteHref: websiteHrefOf(branch.website),
  };
}

/**
 * The Directions deep link to the user's own maps app (ADR-13.3: the only allowed Google
 * touchpoint; no key, no embed). It reveals only the business's public point.
 */
export function directionsHrefOf(
  branch: Pick<PublicBranch, "directionsAvailable" | "locationType" | "publicLocation">,
): string | null {
  const point = branch.publicLocation;
  if (!branch.directionsAvailable || branch.locationType === "SERVICE_AREA_ONLY" || !point)
    return null;
  if (!Number.isFinite(point.lat) || !Number.isFinite(point.lon)) return null;
  return `https://www.google.com/maps/dir/?api=1&destination=${point.lat},${point.lon}`;
}
