import type { Lookup } from "@/lib/api";
import type { Locale } from "@/lib/i18n";
import { branchTag } from "@/lib/profile-api";
import { branchOffersRequest, offersPageOf, type OffersPage } from "@/lib/public-offers";
import { guestRead } from "@/lib/server-api";

/**
 * API-21.2's first page, as a guest through the shared 5-minute cache (ST-066 design §3). Only the
 * first: later cursors are asked for by the browser, so a made-up one never fills the cache (S-2).
 */
export async function getBranchOffers(
  branchId: string,
  locale: Locale,
): Promise<Lookup<OffersPage>> {
  const answer = await guestRead<unknown>({
    ...branchOffersRequest(branchId, locale),
    tags: [branchTag(branchId)],
    isNotFoundAnAnswer: true,
  });
  if (answer.status !== "found") return answer;
  const page = offersPageOf(answer.value);
  return page === null ? { status: "unavailable" } : { status: "found", value: page };
}
