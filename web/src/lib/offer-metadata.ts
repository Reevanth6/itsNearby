import { format, t, type Locale } from "@/lib/i18n";
import type { OfferDetail } from "@/lib/offer-detail";
import { detailPriceWords, isForSale } from "@/lib/offer-facts";
import type { PublicBranch } from "@/lib/profile-api";

// What a search engine shows of an offer's page (ST-066 design §4, 02 §4.2). It is kept for days, so
// a price is in it only while confirmed fresh, or as "Price on enquiry".

export function offerMetaTitle(locale: Locale, { title, branch }: OfferDetail): string {
  const { name, localityName } = branch;
  return localityName === null
    ? format(t(locale, "offer.metaTitleNoPlace"), { title, name })
    : format(t(locale, "offer.metaTitle"), { title, name, locality: localityName });
}

export function offerMetaDescription(
  locale: Locale,
  offer: OfferDetail,
  branch: Pick<PublicBranch, "operationalStatus" | "locationType">,
): string {
  if (!isForSale(branch)) return t(locale, "profile.permanentlyClosed");
  const { price, title } = offer;
  const { name } = offer.branch;
  const what =
    price.type === "QUOTE" || price.freshness === "FRESH"
      ? format(t(locale, "offer.metaPriced"), {
          price: detailPriceWords(locale, offer).spoken,
          name,
        })
      : format(t(locale, "offer.metaPlain"), { title, name });
  // A service area has no Directions (LOC-05.1).
  const isArea = branch.locationType === "SERVICE_AREA_ONLY";
  return `${what} ${t(locale, isArea ? "offer.metaCall" : "offer.metaReach")}`;
}
