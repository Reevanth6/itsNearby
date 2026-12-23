import type { Locale } from "@/lib/i18n";
import type { OfferDetail } from "@/lib/offer-detail";
import { descriptionOf } from "@/lib/offer-facts";
import type { StockStatus } from "@/lib/search-answer";

// An offer page's Product or Service JSON-LD (ST-066 design §4; 02 §4.2). A price only when it is
// sure: fixed, one amount, no unit, confirmed fresh, and on sale now; availability only for stock
// confirmed fresh. The seller is a name and an address on this site, never a place (LOC-05), whatever
// its location type. Written with jsonLdText, which escapes it (S-4).

const AVAILABILITY: Partial<Record<StockStatus, string>> = {
  IN_STOCK: "InStock",
  LOW_STOCK: "LimitedAvailability",
  OUT_OF_STOCK: "OutOfStock",
  ON_ORDER: "BackOrder",
};

type Page = {
  locale: Locale;
  url: string;
  sellerUrl: string;
  isForSale: boolean;
  now: number;
};

export function offerJsonLd(offer: OfferDetail, page: Page): Record<string, unknown> {
  const seller = { "@type": "Organization", name: offer.branch.name, url: page.sellerUrl };
  const description = descriptionOf(offer, page.locale);
  const isService = offer.serviceDetails !== null;
  return {
    "@context": "https://schema.org",
    "@type": isService ? "Service" : "Product",
    "@id": page.url,
    url: page.url,
    name: offer.title,
    ...(description === null ? {} : { description: description.text }),
    ...(isService ? { provider: seller } : {}),
    ...(!isService && offer.brand !== null
      ? { brand: { "@type": "Brand", name: offer.brand } }
      : {}),
    ...(hasSurePrice(offer, page)
      ? {
          offers: {
            "@type": "Offer",
            url: page.url,
            price: offer.price.amountInr,
            priceCurrency: "INR",
            ...availabilityOf(offer),
            seller,
          },
        }
      : {}),
  };
}

type SurelyPriced = OfferDetail & { price: { type: "FIXED"; amountInr: number } };

function hasSurePrice(offer: OfferDetail, { isForSale, now }: Page): offer is SurelyPriced {
  const { price, validUntil } = offer;
  return (
    isForSale &&
    price.type === "FIXED" &&
    price.freshness === "FRESH" &&
    price.maxAmountInr === null &&
    price.unit === null &&
    (validUntil === null || Date.parse(validUntil) > now)
  );
}

function availabilityOf({ stock }: OfferDetail) {
  const word = stock?.freshness === "FRESH" ? AVAILABILITY[stock.status] : undefined;
  return word === undefined ? {} : { availability: `https://schema.org/${word}` };
}
