import type { Lookup } from "@/lib/api";
import type { Locale } from "@/lib/i18n";
import type { SpecialHours, WeeklyHours } from "@/lib/opening-hours";
import { guestRead } from "@/lib/server-api";

// API-21.1 PublicBranchDto, the part the profile page shows (ST-042 design §3). Read on the server
// as a guest only, so contacts are always [] here (S-1); the browser reads them with the session
// (ContactActions).

export type LocationType = "STOREFRONT" | "SERVICE_AREA_ONLY" | "HYBRID";
export type OperationalStatus = "OPERATIONAL" | "TEMPORARILY_CLOSED" | "PERMANENTLY_CLOSED";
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
  serviceArea?: { summary: string; localityNames: string[]; approxRadiusKm?: number };
  contacts: PublicContact[];
  contactAccess: "AVAILABLE" | "SIGN_IN_REQUIRED";
  directionsAvailable: boolean;
  hours: {
    regular: WeeklyHours[];
    special: (SpecialHours & { note: string | null })[];
    openNow: boolean | null;
    nextChange: { at: string; isOpenAfter: boolean } | null;
  };
  liveStatus?: { status: LiveStatusValue; isCurrent: boolean; setAt: string; expiresAt: string };
  isVerifiedProvider: boolean;
  managementStatus: "MANAGED" | "UNMANAGED";
  operationalStatus: OperationalStatus;
  lastUpdatedAt: string;
};

/**
 * The cache tag of a branch's answers, for the refresh hook when providers can edit (DEC-035:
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

/** The branch's and the business's names in the page language (UX-I18N-03): Kannada when given. */
export function namesOf(
  branch: PublicBranch,
  locale: Locale,
): { name: string; businessName: string } {
  return locale === "kn"
    ? {
        name: branch.nameKn ?? branch.name,
        businessName: branch.businessNameKn ?? branch.businessName,
      }
    : { name: branch.name, businessName: branch.businessName };
}

/** A category's name in the page language. */
export function categoryName(category: PublicBranch["categories"][number], locale: Locale): string {
  return locale === "kn" ? (category.nameKn ?? category.name) : category.name;
}

/** 01 §4.6: a temporarily or permanently closed business is closed whatever its hours. */
export function isBusinessClosed(branch: Pick<PublicBranch, "operationalStatus">): boolean {
  return branch.operationalStatus !== "OPERATIONAL";
}
