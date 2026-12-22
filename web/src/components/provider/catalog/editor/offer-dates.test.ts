import { describe, expect, it } from "vitest";
import { longDateText, validityWindowAt } from "./offer-dates";

// ST-053 slice e2 (D-E2-8): "today" turns at midnight in Bengaluru, not in UTC, and the last day
// is 364 days on, so its end stays within the API's 365 days.

describe("validityWindowAt", () => {
  it.each([
    ["2026-12-21T18:29:59Z", "2026-12-21", "2027-12-20"],
    ["2026-12-21T18:30:00Z", "2026-12-22", "2027-12-21"],
    ["2027-12-31T20:00:00Z", "2028-01-01", "2028-12-30"],
  ])("at %s runs from %s to %s", (moment, firstDay, lastDay) => {
    expect(validityWindowAt(new Date(moment))).toEqual({ firstDay, lastDay });
  });
});

describe("longDateText", () => {
  it("names the day, the month and the year", () => {
    expect(longDateText("en", "2027-12-20")).toBe("20 December 2027");
    expect(longDateText("kn", "2027-12-20")).toContain("2027");
  });
});
