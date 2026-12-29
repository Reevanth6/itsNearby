import { describe, expect, it } from "vitest";
import { websiteHrefOf } from "./website-link";

// ST-121 (design §8): only an https page is ever opened, whatever an answer holds.
describe("a website to open", () => {
  it.each([
    ["https://meera.example.in/shop?a=1", "https://meera.example.in/shop?a=1"],
    ["HTTPS://Meera.example.in", "https://meera.example.in/"],
  ])("%s opens", (website, href) => {
    expect(websiteHrefOf(website)).toBe(href);
  });

  it.each([
    "http://meera.example.in",
    "javascript:alert(1)",
    "tel:+919845012345",
    "intent://scan/#Intent;scheme=zxing;end",
    "//meera.example.in",
    "meera.example.in",
    "https://",
    "",
    null,
    undefined,
  ])("%s opens nothing", (website) => {
    expect(websiteHrefOf(website)).toBeNull();
  });
});
