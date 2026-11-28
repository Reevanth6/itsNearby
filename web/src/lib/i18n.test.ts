import { describe, expect, it } from "vitest";
import { isLocale, locales, otherLocale, t } from "./i18n";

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

  it("labels the language switch in the language it switches to", () => {
    expect(t("en", "nav.otherLanguage")).toBe("ಕನ್ನಡ");
    expect(t("kn", "nav.otherLanguage")).toBe("English");
  });

  it.each([
    ["en", "kn"],
    ["kn", "en"],
  ] as const)("switches from %s to %s", (from, to) => {
    expect(otherLocale(from)).toBe(to);
  });
});
