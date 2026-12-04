// @vitest-environment node
import { describe, expect, it } from "vitest";
import { cutToCodeUnits } from "./text";

/** "ಕಿ": one character of 2 UTF-16 code units, a consonant and its vowel sign. */
const KI = "ಕಿ";

describe("cutToCodeUnits", () => {
  it("keeps text that fits as it is", () => {
    expect(cutToCodeUnits("a".repeat(60), 60)).toBe("a".repeat(60));
    expect(cutToCodeUnits(KI.repeat(30), 60)).toBe(KI.repeat(30));
  });

  it("counts UTF-16 code units, as the API does, not characters", () => {
    // 40 characters, 80 code units.
    expect(cutToCodeUnits(KI.repeat(40), 60)).toBe(KI.repeat(30));
  });

  it("leaves out a character that would cross the limit, never splitting it", () => {
    // 59 code units: the next "ಕಿ" would make 61, and a slice at 60 would leave "ಕ" without "ಿ".
    expect(cutToCodeUnits(`ಅ${KI.repeat(30)}`, 60)).toBe(`ಅ${KI.repeat(29)}`);
  });

  it("never splits a surrogate pair", () => {
    expect(cutToCodeUnits(`${"a".repeat(59)}😀`, 60)).toBe("a".repeat(59));
  });
});
