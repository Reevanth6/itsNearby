import { describe, expect, it } from "vitest";
import { dayText, needsAnswer, rentalAvailabilityOf } from "./rental-availability";

// ST-111 (RENT-04, DEC-086): the API's availability, checked before a page says it.

const said = { confirmedAt: "2026-12-20T08:00:00Z" };
const empty = { availableFrom: null, confirmedAt: null, currentUntil: null };

describe("rentalAvailabilityOf", () => {
  it("is nothing for an item that is no rental, and for the API before it", () => {
    expect(rentalAvailabilityOf(null)).toBeNull();
    expect(rentalAvailabilityOf(undefined)).toBeNull();
  });

  it("copies each state's own fields", () => {
    const currentUntil = "2026-12-25T08:00:00Z";
    expect(rentalAvailabilityOf({ state: "AVAILABLE", ...said, currentUntil, note: "x" })).toEqual({
      state: "AVAILABLE",
      availableFrom: null,
      ...said,
      currentUntil,
    });
    for (const state of ["FROM_DATE", "DUE_BACK"])
      expect(rentalAvailabilityOf({ state, ...said, availableFrom: "2026-12-28" })).toEqual({
        ...empty,
        ...said,
        state,
        availableFrom: "2026-12-28",
      });
  });

  it.each([
    ["a state it doesn't know", { state: "MAYBE" }],
    ["no state", {}],
    ["no object", "AVAILABLE"],
    ["a date that is missing", { state: "FROM_DATE" }],
    ["a date in another form", { state: "FROM_DATE", availableFrom: "28 Dec 2026" }],
    ["a date there isn't", { state: "DUE_BACK", availableFrom: "2026-13-45" }],
  ])("never reads as available with %s (INV-06)", (_, value) => {
    expect(rentalAvailabilityOf(value)).toEqual({ ...empty, state: "NOT_CONFIRMED" });
  });

  it("leaves out a time it can't read", () => {
    const read = rentalAvailabilityOf({ state: "UNAVAILABLE", confirmedAt: "soon" });
    expect(read).toEqual({ ...empty, state: "UNAVAILABLE" });
  });
});

describe("needsAnswer", () => {
  it.each([
    ["AVAILABLE", false],
    ["FROM_DATE", false],
    ["UNAVAILABLE", false],
    ["DUE_BACK", true],
    ["NOT_CONFIRMED", true],
  ] as const)("%s: %s", (state, isAsked) => {
    expect(needsAnswer({ ...empty, state })).toBe(isAsked);
  });

  it("asks nothing of an item that is no rental", () => {
    expect(needsAnswer(null)).toBe(false);
  });
});

describe("dayText", () => {
  /** 31 December 2026, 11:30 pm in India. */
  const now = Date.parse("2026-12-31T18:00:00Z");

  it("says a day of this year without it, and one of another with it", () => {
    expect(dayText("en", "2026-12-28", now)).toBe("28 Dec");
    expect(dayText("en", "2027-01-03", now)).toBe("3 Jan 2027");
  });

  it("says the day it is in India at a moment", () => {
    expect(dayText("en", "2026-12-27T18:30:00Z", now)).toBe("28 Dec");
  });

  it("speaks Kannada", () => {
    expect(dayText("kn", "2026-12-28", now)).toMatch(/ಡಿಸೆಂ/);
  });
});
