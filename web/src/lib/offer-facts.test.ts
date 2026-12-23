import { describe, expect, it } from "vitest";
import { fanCategory, offerDetail } from "@/test/offer-detail";
import { attributeFacts, batchDaysText, descriptionOf } from "./offer-facts";

// ST-066 design §4 (U-9, AC-12): what the page says of an offer's details.

describe("the details", () => {
  const values = (attributes: Record<string, unknown>, locale: "en" | "kn" = "en") =>
    attributeFacts(offerDetail({ attributes }).attributes, fanCategory, locale).map(
      ({ label, value }) => `${label}: ${value}`,
    );

  it("are in the category's order, with labels, units and words for codes", () => {
    expect(values({ remote: false, fabric: "COTTON_SILK", sweep: 1200, finish: "Matt" })).toEqual([
      "Sweep: 1200 mm",
      "Fabric: Cotton silk",
      "Remote: No",
      "Finish: Matt",
    ]);
    expect(values({ remote: true }, "kn")).toEqual(["Remote: ಹೌದು"]);
  });

  it("never say a key the category lacks, or a code with no words", () => {
    expect(values({ secret: "x", fabric: "LINEN" })).toEqual([]);
    expect(values({ fabric: "NYLON", constructor: "x" })).toEqual([]);
  });
});

describe("the description", () => {
  const both = { description: "Quiet", descriptionKn: "ಶಾಂತ" };
  it.each([
    [both, "en", { text: "Quiet", lang: "en" }],
    [both, "kn", { text: "ಶಾಂತ", lang: "kn" }],
    [{ ...both, descriptionKn: null }, "kn", { text: "Quiet", lang: "en" }],
    [{ ...both, description: null }, "en", { text: "ಶಾಂತ", lang: "kn" }],
    [{ description: null, descriptionKn: null }, "en", null],
  ] as const)("%j in %s", (offer, locale, said) => {
    expect(descriptionOf(offer, locale)).toEqual(said);
  });
});

it("a batch's days are in the week's order, an unknown one left out", () => {
  expect(batchDaysText(["SUN", "MON", "NOON"], "en")).toBe("Monday, Sunday");
});
