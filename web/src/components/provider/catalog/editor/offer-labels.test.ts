import { describe, expect, it } from "vitest";
import { isolated } from "../catalog-text";
import { aCategory } from "./editor-fixtures";
import { fieldLabelOf, withoutOptional } from "./offer-labels";

// ST-053 slice e2 (design §41.9 `summary.entry`, E2-UX-B1): the error summary names each field as
// the form labels it, without "optional", the Taxonomy's labels isolated (S-87).

const english = {
  category: aCategory(),
  priceType: null,
  words: "general" as const,
  locale: "en" as const,
};
const kannada = { ...english, locale: "kn" as const };

describe("fieldLabelOf", () => {
  it.each([
    ["newItem.brand", "Brand"],
    ["mrpAmount", "MRP (₹)"],
    ["priceUnitKn", "Per, in Kannada"],
    ["batches[0].startTime", "Batch 1, Starts at"],
    ["batches[2].note", "Batch 3, Note"],
    ["newItem.attributes.fabric", isolated("Fabric")],
    ["attributes.sweep", isolated("Sweep")],
  ])("names %s as %s", (field, label) => {
    expect(fieldLabelOf(field, english)).toBe(label);
  });

  it.each([
    ["newItem.brand", "ಬ್ರ್ಯಾಂಡ್"],
    ["mrpAmount", "ಎಂಆರ್‌ಪಿ (₹)"],
    ["batches[1].note", "ಬ್ಯಾಚ್ 2, ಟಿಪ್ಪಣಿ"],
  ])("names %s in Kannada as %s", (field, label) => {
    expect(fieldLabelOf(field, kannada)).toBe(label);
  });

  it.each([
    [null, "Price (₹)"],
    ["QUOTE", "Price (₹)"],
    ["FIXED", "Price (₹)"],
    ["STARTING_AT", "Starting from (₹)"],
    ["HOURLY", "Price per hour (₹)"],
  ] as const)("names the amount of a %s price as %s", (priceType, label) => {
    expect(fieldLabelOf("priceAmount", { ...english, priceType })).toBe(label);
  });

  it.each([
    "attributes.gone",
    "newItem.attributes.",
    "batches[0].colour",
    "batches.days",
    "unknownField",
  ])("draws no label for %s", (field) => {
    expect(fieldLabelOf(field, english)).toBeNull();
  });

  it("finds no detail without a category", () => {
    expect(fieldLabelOf("attributes.fabric", { ...english, category: null })).toBeNull();
  });
});

describe("withoutOptional", () => {
  it.each([
    ["Brand (optional)", "en", "Brand"],
    ["MRP (₹, optional)", "en", "MRP (₹)"],
    ["Price (₹)", "en", "Price (₹)"],
    ["ಟಿಪ್ಪಣಿ (ಐಚ್ಛಿಕ)", "kn", "ಟಿಪ್ಪಣಿ"],
    ["ಎಂಆರ್‌ಪಿ (₹, ಐಚ್ಛಿಕ)", "kn", "ಎಂಆರ್‌ಪಿ (₹)"],
  ] as const)("reads %s as %s", (label, locale, plain) => {
    expect(withoutOptional(label, locale)).toBe(plain);
  });
});
