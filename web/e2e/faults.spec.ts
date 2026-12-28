import { AxeBuilder } from "@axe-core/playwright";
import { SITE, STUB_API } from "./addresses";
import { expect, test, type Page } from "./watched";
import { BRAND_NAME } from "../src/lib/brand";

// ST-088 (design §4, §7; DEC-080): a page that fails in a real browser, from a production build:
// what the person sees, that they can get out of it, and what our API is told.

type Report = Record<string, unknown> & { frames: { file: string }[] };

/** Makes reading the address's query fail while `window.isBroken`, as a fault of ours would. */
async function breakable(page: Page) {
  await page.addInitScript(() => {
    const scope = window as unknown as { isBroken: boolean };
    scope.isBroken = true;
    const getAll = URLSearchParams.prototype.getAll;
    const get = URLSearchParams.prototype.get;
    URLSearchParams.prototype.get = function (name: string) {
      if (scope.isBroken && name === "returnTo") throw new RangeError("Not a word of this");
      return get.call(this, name);
    };
    URLSearchParams.prototype.getAll = function (name: string) {
      if (scope.isBroken && name === "q")
        throw new TypeError("Cannot read properties of undefined (reading 'offers')");
      return getAll.call(this, name);
    };
  });
  const reports: Report[] = [];
  await page.route("**/v1/**", (route) => {
    if (route.request().url().endsWith("/v1/events/client-error")) {
      if (route.request().method() === "POST") {
        reports.push(route.request().postDataJSON() as Report);
        expect(route.request().headers()).not.toHaveProperty("authorization");
        expect(route.request().headers()).not.toHaveProperty("cookie");
      }
      return route.fulfill({
        status: 202,
        headers: {
          "Access-Control-Allow-Origin": SITE,
          "Access-Control-Allow-Headers": "content-type",
        },
      });
    }
    return route.abort();
  });
  return reports;
}

test("a page that fails says so, is told to us without what was typed, and can be tried again", async ({
  page,
}) => {
  const reports = await breakable(page);
  await page.goto("/en/search?q=ramesh+98450");
  const title = page.getByRole("heading", { level: 1, name: "Something went wrong" });
  await expect(title).toBeFocused();
  await expect(page).toHaveTitle(`Something went wrong | ${BRAND_NAME}`);
  expect((await new AxeBuilder({ page }).analyze()).violations).toEqual([]);

  await expect.poll(() => reports.length).toBeGreaterThan(0);
  const report = reports.find(({ kind }) => kind === "render") as Report;
  expect(report).toMatchObject({
    route: "/[locale]/search",
    name: "TypeError",
    problem: "read-of-undefined",
    symbol: "offers",
    release: "local",
    isSignedIn: false,
  });
  expect(report.frames.length).toBeGreaterThan(0);
  for (const { file } of report.frames) expect(file).toMatch(/^chunks\/.+[.-][0-9a-f]{16}\.js$/);
  expect(JSON.stringify(reports)).not.toMatch(/ramesh|98450/i);

  await page.evaluate(() => ((window as unknown as { isBroken: boolean }).isBroken = false));
  await page.keyboard.press("Tab");
  await expect(page.getByRole("button", { name: "Try again" })).toBeFocused();
  await page.keyboard.press("Enter");
  await expect(title).toHaveCount(0);
  await expect(page.getByRole("heading", { level: 1, name: /ramesh/ })).toBeFocused();
  await expect(page.getByRole("searchbox").or(page.getByRole("combobox")).first()).toBeVisible();
});

test("the way out leads home", async ({ page }) => {
  await breakable(page);
  await page.goto("/en/search?q=x");
  await expect(page.getByRole("link", { name: "Go to the home page" })).toHaveAttribute(
    "href",
    "/en",
  );
});

test("a console page that fails says unsaved changes may be lost, and is told to us", async ({
  page,
}) => {
  const reports = await breakable(page);
  await page.goto("/admin/authenticator?returnTo=%2Fadmin");
  await expect(page.getByRole("heading", { level: 1, name: "Something went wrong" })).toBeFocused();
  expect((await new AxeBuilder({ page }).analyze()).violations).toEqual([]);
  await expect(page.getByText("Changes you hadn't saved may be lost.")).toBeVisible();
  await expect(page.getByRole("link", { name: "Go to the home page" })).toHaveAttribute(
    "href",
    "/admin",
  );
  // The console's frame stays, with the menu and the way out of it (BUG-063).
  await expect(page.getByRole("navigation", { name: "Staff pages" })).toBeVisible();
  await expect(page.getByRole("link", { name: "Back to customer site" })).toBeVisible();
  await expect
    .poll(() => reports.find(({ kind }) => kind === "render"))
    .toMatchObject({ route: "/admin/authenticator", name: "RangeError" });
  const report = reports.find(({ kind }) => kind === "render") as Report;
  // The page's own script, in a folder whose name has brackets (review H-1).
  expect(report.frames[0]?.file).toMatch(/^chunks\/app\/\(console\)\/admin\/authenticator\/page-/);
  expect(JSON.stringify(reports)).not.toContain("Not a word");
});

test("a page that differs from what the server sent is told to us (review M-3)", async ({
  page,
}) => {
  const reports = await breakable(page);
  await page.route("**/en", async (route) => {
    const answer = await route.fetch();
    const body = (await answer.text()).replace(/<h1>[^<]+/, "<h1>Not what the browser draws");
    await route.fulfill({ response: answer, body });
  });
  await page.goto("/en");
  await expect
    .poll(() => reports)
    .toContainEqual(
      expect.objectContaining({ kind: "script", problem: "hydration", reactCode: 418 }),
    );
  await expect(page.getByText("Not what the browser draws")).toHaveCount(0);
});

test("the web server tells Grafana of a read that failed", async ({ page, request }) => {
  await page.goto("/en/categories");
  await expect
    .poll(async () => (await request.get(`${STUB_API}/test/logs`)).text())
    .toContain("/v1/category-clusters");
});
