import { telHref } from "@/lib/phone";
import { isSlug } from "@/lib/slug";

// What a first-party result card offers to reach its branch (ST-042 design §4, ADR-12, DEC-033,
// API-21.0, LOC-05.1), from the card's own fields in the search answer. A potential seller and a
// permanently closed business offer nothing (03 §4.7, DEC-034, SCR-MC-07).

/**
 * - `SIGN_IN_REQUIRED`: a guest, or a user the API still answers as one: sign-in links only, and to
 *   call only when the business has a number (BUG-035).
 * - `AVAILABLE`: the dialer link from the primary phone (E.164 only, security review S-3), and
 *   whether the card offers Directions, which open the profile, where the point is read.
 */
export type CardContact =
  | { access: "SIGN_IN_REQUIRED"; hasPhone: boolean; hasDirections: boolean }
  | { access: "AVAILABLE"; callHref: string | null; hasDirections: boolean };

type CardFields = Record<string, unknown>;

/** The card's contact offer, or null when it has none. */
export function cardContactOf(card: CardFields): CardContact | null {
  if (card.resultKind === "POTENTIAL_SELLER") return null;
  if (card.operationalStatus === "PERMANENTLY_CLOSED") return null;
  // A service area never has Directions, even behind sign-in (LOC-05.1, UX review §13).
  const isServiceArea = card.locationType === "SERVICE_AREA_ONLY";
  if (card.contactAccess === "SIGN_IN_REQUIRED") {
    // An API that doesn't say it (a release before) may have one.
    const hasPhone = card.hasPhone !== false;
    if (!hasPhone && isServiceArea) return null;
    return { access: "SIGN_IN_REQUIRED", hasPhone, hasDirections: !isServiceArea };
  }
  if (card.contactAccess !== "AVAILABLE") return null;
  return {
    access: "AVAILABLE",
    callHref: typeof card.primaryPhone === "string" ? telHref(card.primaryPhone) : null,
    hasDirections: !isServiceArea && card.directionsAvailable === true,
  };
}

/** The business's slug for the card's profile link; null when absent or not a slug (UX-WEB-02). */
export function cardSlugOf(card: CardFields): string | null {
  return isSlug(card.slug) ? card.slug : null;
}
