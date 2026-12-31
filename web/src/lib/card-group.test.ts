import { describe, expect, it } from "vitest";
import { offerCard, potentialSellerCard, providerCard, searchAnswer } from "@/test/search";
import { searchPageOf } from "./search-answer";

describe("the heading a card comes under (DEC-114)", () => {
  it.each([
    ["the API's own", offerCard({ group: "RELATED" }), "RELATED"],
    ["a business among the related", providerCard({ group: "RELATED" }), "RELATED"],
    ["none said, an offer", offerCard({ group: undefined }), "NAMED"],
    ["none said, a business", providerCard({ group: undefined }), "BUSINESS"],
    ["one the page has no words for", providerCard({ group: "NEARBY" }), "BUSINESS"],
    [
      "never confirmed for a shop that may sell it",
      potentialSellerCard({ group: "NAMED" }),
      "MAY_SELL",
    ],
  ])("%s", (_case, card, group) => {
    expect(searchPageOf(searchAnswer([card]))!.cards[0].group).toBe(group);
  });
});
