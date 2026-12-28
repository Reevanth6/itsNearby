import { describe, expect, it } from "vitest";
import { waitText } from "./wait-text";

// UX §26 U22: a wait in the largest unit that fits, rounded up, never "0 seconds".

describe("waitText", () => {
  it.each([
    [0, "1 second"],
    [1, "1 second"],
    [30, "30 seconds"],
    [59.2, "60 seconds"],
    [60, "1 minute"],
    [61, "2 minutes"],
    [3_599, "60 minutes"],
    [3_600, "1 hour"],
    [10_801, "4 hours"],
  ])("reads %d seconds as %s", (seconds, expected) => {
    expect(waitText(seconds, "en")).toBe(expected);
  });

  it("speaks the page's language", () => {
    expect(waitText(7_200, "kn")).toBe(
      new Intl.NumberFormat("kn-IN", { style: "unit", unit: "hour", unitDisplay: "long" }).format(
        2,
      ),
    );
  });
});
