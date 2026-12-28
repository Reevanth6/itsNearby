import { readFileSync } from "node:fs";
import { join } from "node:path";
import { describe, expect, it } from "vitest";
import { storefront } from "@/test/profile";
import { isBusinessClosed, type PublicBranch } from "./profile-api";
import { openStateNow } from "./profile-state";

// BUG-066: what the API really answers a guest (API-21.1). The recording is the API's own: a
// backend test fails when the API answers anything else. join, not new URL: opening-hours.test.ts.
const recordingPath = join(
  import.meta.dirname,
  "../../../backend/tests/fixtures/public-branch-answers.json",
);
const { answers } = JSON.parse(readFileSync(recordingPath, "utf8")) as {
  answers: Record<"storefront" | "serviceArea" | "temporarilyClosed", PublicBranch>;
};

describe("the API's recorded answers", () => {
  it.each([
    ["storefront", false],
    ["serviceArea", false],
    ["temporarilyClosed", true],
  ] as const)("%s is a closed business: %s", (name, expected) => {
    expect(isBusinessClosed(answers[name])).toBe(expected);
  });

  it("opens in the morning on a page read the night before (01 §4.6)", () => {
    // Read on Monday noon, when it was open until 21:00; the browser works out Tuesday itself.
    const branch = answers.storefront;

    expect(
      openStateNow(branch, new Date("2026-12-15T09:01:00+05:30"), isBusinessClosed(branch)),
    ).toEqual({
      openNow: true,
      nextChange: { at: new Date("2026-12-15T21:00:00+05:30"), isOpenAfter: false },
    });
  });

  it("the tests' own answer says what the API says of an open, managed storefront", () => {
    const own = storefront();
    const recorded = answers.storefront;

    expect(Object.keys(recorded)).toEqual(expect.arrayContaining(Object.keys(own)));
    const wordsOf = (branch: PublicBranch) => [
      branch.locationType,
      branch.contactAccess,
      branch.managementStatus,
      branch.operationalStatus,
    ];
    expect(wordsOf(own)).toEqual(wordsOf(recorded));
  });
});
