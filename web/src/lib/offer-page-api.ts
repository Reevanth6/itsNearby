import type { Lookup } from "@/lib/api";
import type { Locale } from "@/lib/i18n";
import { offerCategoryOf, type OfferCategory } from "@/lib/offer-category";
import { offerDetailOf, type OfferDetail } from "@/lib/offer-detail";
import { branchTag } from "@/lib/profile-api";
import { guestRead } from "@/lib/server-api";

// The guest reads behind an offer's page (ST-066 design §4, §6), through the shared 5-minute cache.

/**
 * API-21.3. Tagged by the branch in the page's path, as tags are set before the answer is known: it
 * is the offer's own on the canonical path, and any other path only redirects (A-3).
 */
export async function getPublicOffer(
  offerId: string,
  pathBranchId: string,
  locale: Locale,
): Promise<Lookup<OfferDetail>> {
  const answer = await guestRead<unknown>({
    path: `/v1/offers/${encodeURIComponent(offerId)}`,
    params: { lang: locale },
    tags: [branchTag(pathBranchId), `offer:${offerId}`],
    isNotFoundAnAnswer: true,
  });
  return checked(answer, offerDetailOf);
}

/** The category's labels and units for the offer's details; charged to the visitor (A-7). */
export async function getOfferCategory(
  categoryId: string,
  locale: Locale,
): Promise<Lookup<OfferCategory>> {
  const answer = await guestRead<unknown>({
    path: `/v1/categories/${encodeURIComponent(categoryId)}`,
    params: { lang: locale },
    tags: ["taxonomy"],
    isNotFoundAnAnswer: true,
  });
  return checked(answer, offerCategoryOf);
}

function checked<T>(answer: Lookup<unknown>, read: (body: unknown) => T | null): Lookup<T> {
  if (answer.status !== "found") return answer;
  const value = read(answer.value);
  return value === null ? { status: "unavailable" } : { status: "found", value };
}
