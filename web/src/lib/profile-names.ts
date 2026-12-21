import type { Locale } from "@/lib/i18n";
import type { PublicBranch } from "@/lib/profile-api";

// A public profile's names and closed state (ST-042 design §3), with no server read, so the
// customer pages and the provider's preview (ST-053 slice c2) share them.

/** The branch's and the business's names in the page language (UX-I18N-03): Kannada when given. */
export function namesOf(
  branch: Pick<PublicBranch, "name" | "nameKn" | "businessName" | "businessNameKn">,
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
