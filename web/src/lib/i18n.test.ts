import { describe, expect, it } from "vitest";
import { format, isLocale, locales, otherLocale, t } from "./i18n";

describe("i18n (D013)", () => {
  it("supports exactly English and Kannada", () => {
    expect(locales).toEqual(["en", "kn"]);
  });

  it.each([
    ["en", true],
    ["kn", true],
    ["fr", false],
    ["", false],
  ])("recognises %j as a locale: %s", (value, expected) => {
    expect(isLocale(value)).toBe(expected);
  });

  it("returns the copy for the requested language", () => {
    expect(t("en", "search.button")).toBe("Search");
    expect(t("kn", "search.button")).toBe("ಹುಡುಕಿ");
  });

  it("carries the profile copy in both languages (ST-042)", () => {
    expect(t("en", "common.action.call")).toBe("Call");
    expect(t("kn", "common.action.call")).toBe("ಕರೆ ಮಾಡಿ");
  });

  it("labels the language switch in the language it switches to", () => {
    expect(t("en", "nav.otherLanguage")).toBe("ಕನ್ನಡ");
    expect(t("kn", "nav.otherLanguage")).toBe("English");
  });

  it("fills placeholders and leaves unknown ones visible", () => {
    expect(format(t("en", "err.OTP_INVALID"), { n: 3 })).toBe("Incorrect code. 3 attempts left.");
    expect(format(t("kn", "err.OTP_INVALID"), { n: 3 })).toBe("ತಪ್ಪಾದ ಕೋಡ್. ಇನ್ನೂ 3 ಪ್ರಯತ್ನಗಳು ಉಳಿದಿವೆ.");
    expect(format("{a} and {b}", { a: "x" })).toBe("x and {b}");
    expect(format("{constructor}", {})).toBe("{constructor}"); // inherited keys are not values
  });

  it.each([
    ["en", "kn"],
    ["kn", "en"],
  ] as const)("switches from %s to %s", (from, to) => {
    expect(otherLocale(from)).toBe(to);
  });
});
