import { describe, expect, it } from "vitest";
import { apiOfferDetail, offerDetail } from "@/test/offer-detail";
import { offerJsonLd } from "./offer-json-ld";

// ST-066 AC-9, 02 §4.2: what search engines are told, and never more than is sure.

const page = {
  locale: "en",
  url: "https://x.test/en/b/s/o/f",
  sellerUrl: "https://x.test/en/b/s",
  isForSale: true,
  now: Date.parse("2026-12-14T00:00:00Z"),
} as const;
const price = apiOfferDetail().price;
const seller = { "@type": "Organization", name: "Sharma Hardware", url: page.sellerUrl };

describe("an offer's structured data", () => {
  it("a product with a fresh fixed price and stock", () => {
    expect(offerJsonLd(offerDetail(), page)).toEqual({
      "@context": "https://schema.org",
      "@type": "Product",
      "@id": page.url,
      url: page.url,
      name: "Ceiling fan",
      description: "Quiet and strong.",
      brand: { "@type": "Brand", name: "Crompton" },
      offers: {
        "@type": "Offer",
        url: page.url,
        price: 2499,
        priceCurrency: "INR",
        availability: "https://schema.org/InStock",
        seller,
      },
    });
  });

  it("a service names its provider, and no brand", () => {
    const service = offerDetail({
      serviceDetails: { confirmedAt: null, freshness: "FRESH" },
      stock: undefined,
      description: null,
    });
    const data = offerJsonLd(service, page);
    expect(data).toMatchObject({ "@type": "Service", provider: seller });
    expect(data).not.toHaveProperty("brand");
    expect(data).not.toHaveProperty("description");
    expect(data.offers).not.toHaveProperty("availability");
  });

  it("a product without a brand has none", () => {
    expect(offerJsonLd(offerDetail({ brand: null }), page)).not.toHaveProperty("brand");
  });

  it.each([
    ["ageing", { price: { ...price, freshness: "AGING" } }],
    ["stale", { price: { ...price, freshness: "STALE" } }],
    ["a starting price", { price: { ...price, type: "STARTING_AT" } }],
    ["a range", { price: { ...price, maxAmount: 3000 } }],
    ["by a unit", { price: { ...price, unit: "month" } }],
    ["on enquiry", { price: { type: "QUOTE", amount: 5, freshness: "FRESH" } }],
    ["past its end", { validUntil: "2026-12-13T18:29:59Z" }],
  ])("a price that is %s isn't told", (_name, change) => {
    expect(offerJsonLd(offerDetail(change), page)).not.toHaveProperty("offers");
  });

  it("nothing of a closed business is for sale", () => {
    expect(offerJsonLd(offerDetail(), { ...page, isForSale: false })).not.toHaveProperty("offers");
  });

  it.each([
    ["LOW_STOCK", "FRESH", "https://schema.org/LimitedAvailability"],
    ["OUT_OF_STOCK", "FRESH", "https://schema.org/OutOfStock"],
    ["ON_ORDER", "FRESH", "https://schema.org/BackOrder"],
    ["IN_STOCK", "AGING", undefined],
    ["UNKNOWN", "FRESH", undefined],
  ])("stock %s, %s", (status, freshness, availability) => {
    const offer = offerDetail({
      stock: { status, freshness, confirmedAt: null },
      validUntil: "2026-12-31T18:29:59Z",
    });
    expect((offerJsonLd(offer, page).offers as { availability?: string }).availability).toBe(
      availability,
    );
  });
});
