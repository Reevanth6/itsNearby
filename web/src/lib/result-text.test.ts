import { describe, expect, it } from "vitest";
import {
  approximateDistanceText,
  confirmedAtText,
  dateText,
  priceConfirmedText,
  stockConfirmedText,
  distanceText,
  priceRangeText,
  relativeTime,
  stockText,
} from "./result-text";
import type { CardStock } from "./search-answer";
import { EMPTY_SEARCH } from "./search-url";

// ST-035 (01 §3.3, 01 §5.2, 02 §1.1): what a result card says, in both languages.

const NOW = Date.parse("2026-12-10T12:00:00Z");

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

describe("stock (01 §3.3)", () => {
  const stock = (status: CardStock["status"], freshness: CardStock["freshness"] = "FRESH") =>
    stockText("en", { status, confirmedAt: null, freshness });

  it("says the status while it is fresh or aging", () => {
    expect(stock("IN_STOCK")).toBe("In stock");
    expect(stock("LOW_STOCK", "AGING")).toBe("Low stock");
    expect(stock("OUT_OF_STOCK")).toBe("Out of stock");
    // DEC-065: no order is taken through itsNearby, so it never reads as "order it here".
    expect(stock("ON_ORDER")).toBe("More stock on the way");
  });

  it("never says In stock once it is stale", () => {
    expect(stock("IN_STOCK", "STALE")).toBe("Stock not recently confirmed");
  });

  it("says nothing for an unknown status", () => expect(stock("UNKNOWN", "STALE")).toBeNull());
});

describe("when it was confirmed (UX-DS-02, UX-DS-03, 01 §5.4)", () => {
  const fixed = {
    type: "FIXED",
    amountInr: 100,
    maxAmountInr: null,
    unit: null,
    minHours: null,
  } as const;
  it.each([
    ["2026-12-08T11:00:00Z", "FRESH", "Confirmed 2 days ago"],
    ["2026-12-09T11:00:00Z", "AGING", "Confirmed yesterday – may have changed"],
    ["2026-12-10T09:30:00Z", "FRESH", "Confirmed 2 hours ago"],
    ["2026-12-10T11:59:00Z", "FRESH", "Confirmed now"],
    // 01:30 the next day in India.
    ["2026-12-08T20:00:00Z", "STALE", "Last confirmed price (9 Dec 2026)"],
    [null, "STALE", "Not recently confirmed"],
    [null, "FRESH", null],
    ["soon", "FRESH", null],
  ] as const)("%s, %s", (confirmedAt, freshness, text) => {
    expect(priceConfirmedText("en", { ...fixed, confirmedAt, freshness }, NOW)).toBe(text);
    // A stock says the same, but a stale one says so in place of its status.
    const stock = { status: "IN_STOCK", confirmedAt, freshness } as const;
    expect(stockConfirmedText("en", stock, NOW)).toBe(freshness === "STALE" ? null : text);
  });

  it.each(["FRESH", "AGING", "STALE"] as const)("a quote says nothing: %s", (freshness) => {
    const quote = { type: "QUOTE", confirmedAt: "2026-12-08T11:00:00Z", freshness } as const;
    expect(priceConfirmedText("en", quote, NOW)).toBeNull();
  });

  it("a day alone is India's, and nothing when it can't be told", () => {
    expect(dateText("en", "2026-12-14T18:29:59Z")).toBe("14 Dec 2026");
    expect(dateText("en", null)).toBeNull();
    expect(dateText("en", "soon")).toBeNull();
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
