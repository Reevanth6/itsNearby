import { describe, expect, it } from "vitest";
import { cardPriceInput, offerPriceText, type PriceInput } from "./offer-price";

// ST-053 slice e1 (D-E17, E-UX1, E-UX2; 01 §5.2, ST-060 §4): one price wording for the customer
// card and the provider's catalog, the unit apart so it can be drawn isolated (S-76, S-84).

const price = (overrides: Partial<PriceInput>): PriceInput => ({
  type: "FIXED",
  amount: 1899,
  maxAmount: null,
  unit: null,
  minHours: null,
  mrp: null,
  ...overrides,
});
const line = (input: PriceInput, locale: "en" | "kn" = "en") =>
  offerPriceText(locale, input)
    .parts.map((part) => part.text)
    .join("");

describe("a price by its type", () => {
  it.each<[Partial<PriceInput>, string]>([
    [{ type: "FIXED" }, "₹1,899"],
    [{ type: "STARTING_AT", amount: 150000 }, "Starting at ₹1,50,000"],
    [{ type: "STARTING_AT", amount: 299, maxAmount: 999 }, "₹299–₹999"],
    [{ type: "HOURLY", amount: 249.5 }, "₹249.5/hour"],
    [{ type: "QUOTE", amount: null }, "Price on enquiry"],
  ])("%o", (overrides, text) => expect(line(price(overrides))).toBe(text));

  it("never shows a number for a quote, whatever came with it", () => {
    const words = offerPriceText("en", price({ type: "QUOTE", unit: "kg", mrp: 10, minHours: 2 }));

    expect(words).toEqual({
      parts: [{ text: "Price on enquiry", isProviderText: false }],
      notes: [],
      spoken: "Price on enquiry",
    });
  });

  it("says a price without an amount as a quote", () => {
    expect(line(price({ type: "HOURLY", amount: null }))).toBe("Price on enquiry");
  });

  it("groups rupees the Indian way on the Kannada site too", () => {
    expect(line(price({ amount: 150000 }), "kn")).toBe("₹1,50,000");
  });
});

describe("the provider's unit (S-76, S-84)", () => {
  it("comes after the price as its own part, to be drawn isolated", () => {
    expect(offerPriceText("en", price({ amount: 1500, unit: " month " })).parts).toEqual([
      { text: "₹1,500 / ", isProviderText: false },
      { text: "month", isProviderText: true },
    ]);
    expect(line(price({ type: "STARTING_AT", amount: 299, maxAmount: 999, unit: "kg" }))).toBe(
      "₹299–₹999 / kg",
    );
  });

  it("is taken only by FIXED and STARTING_AT, and never when blank (D-E2)", () => {
    expect(line(price({ type: "HOURLY", amount: 400, unit: "visit" }))).toBe("₹400/hour");
    expect(line(price({ unit: "  " }))).toBe("₹1,899");
  });
});

describe("the notes under a price", () => {
  it("say an hourly price's minimum and a product's MRP, and the spoken text holds them", () => {
    const hourly = offerPriceText("en", price({ type: "HOURLY", amount: 400, minHours: 2 }));
    const mrp = offerPriceText("en", price({ amount: 2499, mrp: 2999 }));

    expect(hourly.notes).toEqual(["Minimum 2 hours"]);
    expect(hourly.spoken).toBe("₹400/hour, Minimum 2 hours");
    expect(mrp.notes).toEqual(["MRP ₹2,999"]);
  });

  it("say one hour in the singular (UX review 13)", () => {
    const one = (locale: "en" | "kn") =>
      offerPriceText(locale, price({ type: "HOURLY", amount: 400, minHours: 1 })).notes;

    expect(one("en")).toEqual(["Minimum 1 hour"]);
    expect(one("kn")).toEqual(["ಕನಿಷ್ಠ 1 ಗಂಟೆ"]);
  });

  it("leave out the minimum hours of a price that isn't hourly", () => {
    expect(offerPriceText("en", price({ minHours: 2 })).notes).toEqual([]);
  });

  it("are in Kannada on a Kannada page", () => {
    const words = offerPriceText("kn", price({ type: "HOURLY", amount: 400, minHours: 3 }));

    expect(words.notes).toEqual(["ಕನಿಷ್ಠ 3 ಗಂಟೆ"]);
  });

  it("put a Kannada starting price first, so a unit after it reads in order (UX review 14)", () => {
    const words = offerPriceText("kn", price({ type: "STARTING_AT", amount: 299, unit: "ತಿಂಗಳು" }));

    expect(words.parts.map((part) => part.text).join("")).toBe("ಆರಂಭಿಕ ಬೆಲೆ ₹299 / ತಿಂಗಳು");
  });
});

describe("a search card's price", () => {
  it("is read without an MRP, and a quote without anything else", () => {
    const fresh = { confirmedAt: null, freshness: "FRESH" } as const;

    expect(
      cardPriceInput({
        type: "STARTING_AT",
        amountInr: 299,
        maxAmountInr: 999,
        unit: "month",
        minHours: null,
        ...fresh,
      }),
    ).toEqual(price({ type: "STARTING_AT", amount: 299, maxAmount: 999, unit: "month" }));
    expect(cardPriceInput({ type: "QUOTE", ...fresh })).toEqual(
      price({ type: "QUOTE", amount: null }),
    );
  });
});
