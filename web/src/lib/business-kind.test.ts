import { describe, expect, it } from "vitest";
import { addressSpeakerOf, businessKindOf, categoryKindOf, tpAs } from "./business-kind";
import { englishOwnerKinds } from "./copy-owner-kinds";
import { isProviderCopyKey, tp, type ProviderCopyKey } from "./copy-provider";

// BUG-054, DEC-112: whose words the owner's pages speak, and that each speaker's words stand in for
// a general sentence that takes the same values.

const category = (kind: string | null, ...keys: string[]) => ({
  kind,
  attributes: keys.map((key) => ({ key })),
});

describe("categoryKindOf", () => {
  it.each([
    [
      "a room, though it is a rental too",
      category("SERVICE", "rental_min_period", "stay_food"),
      "stay",
    ],
    ["a thing for rent", category("SERVICE", "rental_min_period"), "rental"],
    ["a service", category("SERVICE", "duration"), "service"],
    ["a product", category("PRODUCT"), "general"],
    ["both, or not chosen yet", category("MIXED"), "general"],
    ["a kind nobody said", category(null), "general"],
  ] as const)("%s", (_, read, kind) => {
    expect(categoryKindOf(read)).toBe(kind);
  });
});

describe("businessKindOf", () => {
  it.each([
    ["all services", ["service", "service"], "service"],
    ["one place to stay", ["stay"], "stay"],
    ["rooms and bikes, which are both for rent", ["stay", "rental"], "rental"],
    ["bikes for rent and their repair", ["rental", "service"], "general"],
    ["a shop that also repairs", ["general", "service"], "general"],
    ["no category", [], "general"],
  ] as const)("%s", (_, kinds, kind) => {
    expect(businessKindOf(kinds)).toBe(kind);
  });
});

describe("addressSpeakerOf", () => {
  it("is a branch's own only where customers never see its address", () => {
    expect(addressSpeakerOf({ locationType: "SERVICE_AREA_ONLY" })).toBe("areaOnly");
    expect(addressSpeakerOf({ locationType: "STOREFRONT" })).toBe("general");
    expect(addressSpeakerOf({ locationType: "HYBRID" })).toBe("general");
  });
});

describe("tpAs", () => {
  it("says a key in the speaker's words, and in the general ones where it has none", () => {
    expect(tpAs("en", "stay", "wp.catalog.title")).toBe("Rooms");
    expect(tpAs("en", "general", "wp.catalog.title")).toBe("Products and services");
    expect(tpAs("en", "service", "wp.catalog.details")).toBe("Service details");
    expect(tpAs("en", "rental", "wp.catalog.done.details", { title: "Activa" })).toBe(
      "Rental details confirmed for Activa.",
    );
  });
});

describe("each speaker's words", () => {
  const own = Object.keys(englishOwnerKinds) as (keyof typeof englishOwnerKinds)[];
  const placesIn = (text: string) => [...text.matchAll(/\{\w+\}/g)].map(String).sort();

  it.each(own)("%s stands in for a general sentence with the same places", (key) => {
    const general = key.slice(0, key.lastIndexOf("."));

    expect(key).toMatch(/\.(service|rental|stay|areaOnly)$/);
    expect(isProviderCopyKey(general)).toBe(true);
    expect(placesIn(englishOwnerKinds[key])).toEqual(
      placesIn(tp("en", general as ProviderCopyKey)),
    );
  });
});
