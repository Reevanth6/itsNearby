import { describe, expect, it } from "vitest";
import {
  approximateDistanceText,
  confirmedAtText,
  confirmedText,
  distanceText,
  priceRangeText,
  priceText,
  relativeTime,
  stockText,
} from "./result-text";
import type { CardPrice, CardStock } from "./search-answer";
import { EMPTY_SEARCH } from "./search-url";

// ST-035 (01 §3.3, 01 §5.2, 02 §1.1): what a result card says, in both languages.

const NOW = Date.parse("2026-12-10T12:00:00Z");
const fresh = { confirmedAt: null, freshness: "FRESH" } as const;

describe("when a price or stock was confirmed, exactly (UX-DS-02)", () => {
  it.each([
    ["en", "9 Dec 2026"],
    ["kn", "ಡಿಸೆಂ 9, 2026"],
  ] as const)("is India's date and time, in the page's language: %s", (locale, date) => {
    const text = confirmedAtText(locale, "2026-12-08T20:00:00Z");

    expect(text).toContain(date);
    expect(text).toContain("1:30");
  });

  it.each([null, "soon"])("is left out when it can't be told: %s", (confirmedAt) =>
    expect(confirmedAtText("en", confirmedAt)).toBeUndefined(),
  );
});

describe("distances (UX-DS-16)", () => {
  it.each([
    [0.004, "0 m"],
    [0.85, "850 m"],
    [0.994, "990 m"],
    [0.996, "1 km"],
    [1.24, "1.2 km"],
    [12, "12 km"],
  ])("%d km is %s", (km, text) => expect(distanceText("en", km)).toBe(text));

  it("in Kannada", () => expect(distanceText("kn", 1.24)).toBe("1.2 ಕಿ.ಮೀ"));
});

describe("distances to a point found from an address (01 §4.4, ST-051 UX §12/§19)", () => {
  it.each([
    [2.43, "~2.4 km", "About 2.4 km"],
    [0.83, "~0.8 km", "About 0.8 km"],
    [0.02, "~0.1 km", "About 0.1 km"],
    [12, "~12 km", "About 12 km"],
  ])("%d km is shown in kilometres as %s and said as %s", (km, shown, spoken) =>
    expect(approximateDistanceText("en", km)).toEqual({ shown, spoken }),
  );

  it("in Kannada", () =>
    expect(approximateDistanceText("kn", 2.43)).toEqual({
      shown: "~2.4 ಕಿ.ಮೀ",
      spoken: "ಸುಮಾರು 2.4 ಕಿ.ಮೀ",
    }));
});

describe("prices by type (01 §5.2)", () => {
  it.each<[CardPrice, string]>([
    [{ type: "FIXED", amountInr: 1899, ...fresh }, "₹1,899"],
    [{ type: "STARTING_AT", amountInr: 150000, ...fresh }, "Starting at ₹1,50,000"],
    [{ type: "HOURLY", amountInr: 249.5, ...fresh }, "₹249.5/hour"],
    [{ type: "QUOTE", ...fresh }, "Price on enquiry"],
  ])("%o", (price, text) => expect(priceText("en", price)).toBe(text));

  it("groups rupees the Indian way on the Kannada site too", () => {
    expect(priceText("kn", { type: "FIXED", amountInr: 150000, ...fresh })).toBe("₹1,50,000");
  });
});

describe("stock (01 §3.3)", () => {
  const stock = (status: CardStock["status"], freshness: CardStock["freshness"] = "FRESH") =>
    stockText("en", { status, confirmedAt: null, freshness });

  it("says the status while it is fresh or aging", () => {
    expect(stock("IN_STOCK")).toBe("In stock");
    expect(stock("LOW_STOCK", "AGING")).toBe("Low stock");
    expect(stock("OUT_OF_STOCK")).toBe("Out of stock");
    expect(stock("ON_ORDER")).toBe("On order");
  });

  it("never says In stock once it is stale", () => {
    expect(stock("IN_STOCK", "STALE")).toBe("Stock not recently confirmed");
  });

  it("says nothing for an unknown status", () => expect(stock("UNKNOWN", "STALE")).toBeNull());
});

describe("when it was confirmed (UX-DS-02, UX-DS-03)", () => {
  it.each([
    ["2026-12-08T11:00:00Z", "FRESH", "Confirmed 2 days ago"],
    ["2026-12-09T11:00:00Z", "AGING", "Confirmed yesterday"],
    ["2026-12-10T09:30:00Z", "FRESH", "Confirmed 2 hours ago"],
    ["2026-12-10T11:59:00Z", "FRESH", "Confirmed now"],
    ["2026-12-08T11:00:00Z", "STALE", "Not recently confirmed"],
    [null, "STALE", "Not recently confirmed"],
    [null, "FRESH", null],
    ["soon", "FRESH", null],
  ] as const)("%s, %s", (confirmedAt, freshness, text) => {
    expect(confirmedText("en", { confirmedAt, freshness }, NOW)).toBe(text);
  });

  it("a time ahead of this device's clock is now", () => {
    expect(relativeTime("en", NOW + 60_000, NOW)).toBe("now");
  });
});

describe("the price filter in words", () => {
  it.each([
    [null, null, null],
    [500, null, "₹500 or more"],
    [null, 2500, "Up to ₹2,500"],
    [500, 2500, "₹500 to ₹2,500"],
  ])("%s to %s", (minPriceInr, maxPriceInr, text) => {
    expect(priceRangeText("en", { ...EMPTY_SEARCH, minPriceInr, maxPriceInr })).toBe(text);
  });
});
