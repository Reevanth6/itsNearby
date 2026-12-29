import { readdirSync, readFileSync } from "node:fs";
import { join } from "node:path";
import { describe, expect, it } from "vitest";
import { locales } from "./i18n";
import { isWritingPage } from "./writing-pages";

const PAGES = join(import.meta.dirname, "..", "app", "[locale]");

/** Addresses of the customer pages whose form begins anew for the next person (`ForOnePerson`). */
const forOnePerson = () =>
  readdirSync(PAGES, { recursive: true, encoding: "utf-8" })
    .filter((file) => file.endsWith("page.tsx"))
    .filter((file) => /<(ForOnePerson|ReportForm)\b/.test(readFileSync(join(PAGES, file), "utf-8")))
    .map((file) =>
      file
        .replaceAll("\\", "/")
        .replace("/page.tsx", "")
        .replace(/\[\w+\]/g, "x"),
    );

describe("isWritingPage (BUG-052)", () => {
  it.each(locales)("knows each page in %s whose form is for one person", (locale) => {
    const pages = forOnePerson();
    expect(pages.toSorted()).toEqual(["b/x/o/x/report", "b/x/report", "grievance"]);
    for (const page of pages) expect(isWritingPage(`/${locale}/${page}`), page).toBe(true);
  });

  it("knows sign-in, and no other page", () => {
    expect(isWritingPage("/en/signin")).toBe(true);
    for (const path of ["/en", "/en/b/x", "/en/b/report", "/en/grievance/x", "/fr/grievance"])
      expect(isWritingPage(path), path).toBe(false);
  });
});
