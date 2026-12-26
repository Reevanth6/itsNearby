import { readdirSync } from "node:fs";
import { join, relative, sep } from "node:path";
import { describe, expect, it } from "vitest";
import { callTemplate, homeOf, PAGES, pageOf, typedInAddress } from "./pages";

// ST-088 design §3: a fault names its page by a template, never by its address.
describe("pageOf", () => {
  // The catch-all (ST-092) stands for the addresses that no page has: reported as "unknown".
  it("knows every page of the site and no other", () => {
    const app = join(import.meta.dirname, "..", "..", "app");
    const pages = readdirSync(app, { recursive: true, withFileTypes: true })
      .filter((file) => file.name === "page.tsx")
      .map((file) => relative(app, file.parentPath).split(sep))
      .map((parts) => `/${parts.filter((part) => !part.startsWith("(")).join("/")}`)
      .filter((page) => page !== "/[locale]/[...rest]");
    expect([...PAGES].sort()).toEqual(pages.sort());
  });

  it.each([
    ["/en", "/[locale]"],
    ["/kn/search", "/[locale]/search"],
    ["/en/b/meera-tailors-0193b000", "/[locale]/b/[branchPath]"],
    ["/provider/b/1/branches/new", "/provider/b/[businessId]/branches/new"],
    ["/provider/b/1/branches/2", "/provider/b/[businessId]/branches/[branchId]"],
    ["/admin/", "/admin"],
    ["/fr/search", "unknown"],
    ["/en/b/a/b/c/d/e", "unknown"],
  ])("%s is %s", (address, page) => expect(pageOf(address)).toBe(page));
});

describe("what an address holds", () => {
  it.each([
    ["/en/b/meera-tailors/offers?action=call#x", "meera-tailors ?action=call#x"],
    ["/admin/users/98450", "98450 "],
    ["/en/search?q=%E0%B2%95", "?q=ಕ"],
    ["/en/search?q=100%", "?q=100%"],
    ["/ramesh/98450", "ramesh 98450 "], // not one of our pages, so none of it is ours
  ])("a person may have written, in %s: %s", (address, typed) =>
    expect(typedInAddress(address).trim()).toBe(typed.trim()),
  );

  it.each([
    ["/v1/admin/users/9845012345", "/v1/admin/users/{id}"],
    ["/v1/branches/0193b000-0000-7000-8000-0000000000aa/offers?q=1", "/v1/branches/{id}/offers"],
    ["/v1/categories/by-slug/plumbers", "/v1/categories/by-slug/{id}"],
    ["/v1/admin/users/Ramesh%20Kumar", "/v1/admin/users/{id}"],
  ])("a call to our API is told without it: %s", (path, template) =>
    expect(callTemplate(path)).toBe(template),
  );

  it.each([
    ["/admin", "/admin"],
    ["/admin/users", "/admin"],
    ["/provider/b/1", "/provider"],
    ["/providers", "/en"],
    ["/kn/search", "/kn"],
    ["/", "/en"],
  ])("the way home from %s is %s", (address, home) => expect(homeOf(address)).toBe(home));
});
