import type { Lookup } from "@/lib/api";
import type { Locale } from "@/lib/i18n";
import type { SpecialHours, WeeklyHours } from "@/lib/opening-hours";
import { guestRead } from "@/lib/server-api";

// API-21.1 PublicBranchDto, the part the profile page shows (ST-042 design §3). Read on the server
// as a guest only, so contacts are always [] here (S-1); the browser reads them with the session
// (ContactActions).

export type LocationType = "STOREFRONT" | "SERVICE_AREA_ONLY" | "HYBRID";
export type OperationalStatus = "ACTIVE" | "TEMPORARILY_CLOSED" | "PERMANENTLY_CLOSED";
export type LiveStatusValue = "AVAILABLE" | "BUSY" | "UNAVAILABLE";

export type PublicContact = {
  kind: "PHONE" | "WHATSAPP" | "EMAIL";
  value: string;
  isPrimary: boolean;
};

export type PublicBranch = {
  id: string;
  businessId: string;
  slug: string;
  name: string;
  nameKn: string | null;
  businessName: string;
  businessNameKn: string | null;
  description: string | null;
  categories: { id: string; name: string; nameKn: string | null }[];
  locationType: LocationType;
  publicLocation?: { lat: number; lon: number; addressText: string | null };
  /** A PG, hostel or service apartment (ST-114). */
  isStay?: boolean;
  serviceArea?: { summary: string; localityNames: string[]; approxRadiusKm?: number };
  contacts: PublicContact[];
  contactAccess: "AVAILABLE" | "SIGN_IN_REQUIRED";
  /** Whether there is a number to sign in for (BUG-035); absent (an older API): there may be. */
  hasPhone?: boolean;
  /** Whether there is a website to sign in for (ST-121); absent (an older API): there is none. */
  hasWebsite?: boolean;
  /** The website staff approved: only for a signed-in visitor, as `contacts` (API-21.0). */
  website?: string;
  directionsAvailable: boolean;
  hours: {
    regular: WeeklyHours[];
    special: (SpecialHours & { note: string | null })[];
    openNow: boolean | null;
    nextChange: { at: string; isOpenAfter: boolean } | null;
  };
  liveStatus?: { status: LiveStatusValue; isCurrent: boolean; setAt: string; expiresAt: string };
  isVerifiedProvider: boolean;
  managementStatus: "MANAGED" | "UNMANAGED" | "NEVER_MANAGED";
  operationalStatus: OperationalStatus;
  lastUpdatedAt: string;
  /** Up to 10 offer cards, checked by `publicOffersOf` before they are drawn (ST-066). */
  offersPreview?: unknown;
};

/**
 * The cache tag of a branch's answers, for the refresh hook when providers can edit (DEC-041:
 * ST-051/ST-053).
 */
export function branchTag(id: string): string {
  return `branch:${id}`;
}

/** API-21.1 as a guest through the shared 5-minute cache; `notFound` for anything not public. */
export function getPublicBranch(id: string, locale: Locale): Promise<Lookup<PublicBranch>> {
  return guestRead<PublicBranch>({
    path: `/v1/branches/${encodeURIComponent(id)}`,
    params: { lang: locale },
    tags: [branchTag(id)],
    isNotFoundAnAnswer: true,
  });
}

// The names and the closed state live apart from this file's server read, so client components
// (the provider's preview, ST-053 c2) can use them; they are re-exported here for the pages.
export { categoryName, isBusinessClosed, shopTitleOf } from "@/lib/profile-names";
