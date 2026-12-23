import { branchSegment } from "@/lib/branch-path";
import type { Locale } from "@/lib/i18n";

// An offer's page address (ST-066 design §4, UX-WEB-02):
// /{locale}/b/{business slug}-{branch id}/o/{offer slug}-{offer id}, each slug left out when the
// API gives none. A segment is read back by `parseBranchSegment`, whose shape it shares.

type Named = { id: string; slug: string | null };

/** The page below the locale, as canonical links and the language switch take it. */
export function offerPagePath(branch: Named, offer: Named): string {
  return `/b/${branchSegment(branch.id, branch.slug)}/o/${branchSegment(offer.id, offer.slug)}`;
}

export function offerPath(locale: Locale, branch: Named, offer: Named): string {
  return `/${locale}${offerPagePath(branch, offer)}`;
}
