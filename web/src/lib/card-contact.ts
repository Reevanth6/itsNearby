import { telHref } from "@/lib/phone";

// What a first-party result card offers to reach its branch (ST-042 design §4, ADR-12, DEC-033,
// API-21.0, LOC-05.1), from the card's own fields in the search answer. A potential seller and a
// permanently closed business offer nothing (03 §4.7, DEC-034, SCR-MC-07).

/**
 * - `SIGN_IN_REQUIRED`: a guest, or a user the API still answers as one: sign-in links only.
 * - `AVAILABLE`: the dialer link from the primary phone (E.164 only, security review S-3), and
 *   whether the card offers Directions, which open the profile, where the point is read.
 */
export type CardContact =
  | { access: "SIGN_IN_REQUIRED"; hasDirections: boolean }
  | { access: "AVAILABLE"; callHref: string | null; hasDirections: boolean };

type CardFields = Record<string, unknown>;

/** The card's contact offer, or null when it has none. */
export function cardContactOf(card: CardFields): CardContact | null {
  if (card.resultKind === "POTENTIAL_SELLER") return null;
  if (card.operationalStatus === "PERMANENTLY_CLOSED") return null;
  // A service area never has Directions, even behind sign-in (LOC-05.1, UX review §13).
  const isServiceArea = card.locationType === "SERVICE_AREA_ONLY";
  if (card.contactAccess === "SIGN_IN_REQUIRED") {
    return { access: "SIGN_IN_REQUIRED", hasDirections: !isServiceArea };
  }
  if (card.contactAccess !== "AVAILABLE") return null;
  return {
    access: "AVAILABLE",
    callHref: typeof card.primaryPhone === "string" ? telHref(card.primaryPhone) : null,
    hasDirections: !isServiceArea && card.directionsAvailable === true,
  };
}

const SLUG = /^[a-z0-9]+(?:-[a-z0-9]+)*$/;

/** The business's slug for the card's profile link; null when absent or not a slug (UX-WEB-02). */
export function cardSlugOf(card: CardFields): string | null {
  return typeof card.slug === "string" && SLUG.test(card.slug) ? card.slug : null;
}
