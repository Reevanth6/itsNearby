import { describe, expect, it } from "vitest";
import { apiOfferDetail, offerDetail } from "@/test/offer-detail";
import { serviceArea, storefront } from "@/test/profile";
import { offerMetaDescription } from "./offer-metadata";

// ST-066 (W2-U2, W2-U4): a snippet lives for days, so it says only what stays true.
const said = (change: Record<string, unknown>, branch = storefront()) =>
  offerMetaDescription("en", offerDetail(change), branch);
const price = apiOfferDetail().price;

describe("an offer in a search engine's list", () => {
  it("has its price while that is fresh, or that it is on enquiry", () => {
    expect(said({})).toBe("₹2,499 at Sharma Hardware. Call or get directions on itsNearby.");
    expect(said({ price: { type: "QUOTE", freshness: "STALE" } })).toMatch(/^Price on enquiry at/);
  });

  it.each(["AGING", "STALE"])("has no price once it is %s", (freshness) => {
    expect(said({ price: { ...price, freshness } })).toBe(
      "Ceiling fan at Sharma Hardware. Call or get directions on itsNearby.",
    );
  });

  it("promises no directions to a service area", () => {
    expect(said({}, serviceArea())).toBe("₹2,499 at Sharma Hardware. Call on itsNearby.");
  });
});
