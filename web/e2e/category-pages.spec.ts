import { isKannadaOffered, needsKannada, WIDEST_LOCALE } from "./languages";
import { expect, test } from "./watched";

// ST-042 category pages, sitemap and robots.txt (SCR-WC-03/04, design §5 and §7, UX-WEB-01),
// served from the fixtures of stub-api.mjs: three plumbers, one of them a service area, and the
// counted pair plumbers × Jayanagar.

const profileOf = (slug: string, idEnd: string) =>
  `/b/${slug}-0193b000-0000-7000-8000-0000000000${idEnd}`;

test("the city page lists the places, each linking to its profile", async ({ page }) => {
  await page.goto("/en/c/plumbers");

  await expect(page.getByRole("heading", { level: 1 })).toHaveText("Plumbers in Bengaluru");
  const places = page.locator("ul.results > li");
  await expect(places).toHaveCount(3);
  await expect(page.getByRole("link", { name: "Sharma Hardware", exact: true })).toHaveAttribute(
    "href",
    `/en${profileOf("sharma-hardware", "aa")}`,
  );
  // A service area is never given a distance (LOC-05.1).
  const serviceArea = places.filter({ hasText: "Ravi Plumbing" });
  await expect(serviceArea).not.toContainText("km");
});

test("the city page leads to its areas' pages (DEC-043)", async ({ page }) => {
  await page.goto("/en/c/plumbers");

  const areas = page.getByRole("region", { name: "Plumbers by area" });
  await areas.getByRole("link", { name: "Jayanagar" }).click();

  await expect(page).toHaveURL("/en/c/plumbers/jayanagar");
  await expect(page.getByRole("heading", { level: 1 })).toHaveText(
    "Plumbers near Jayanagar, Bengaluru",
  );
  await expect(page.locator("ul.results > li")).toHaveCount(3);
});

test("the pair page names the locality", async ({ page }) => {
  await page.goto("/en/c/plumbers/jayanagar");

  await expect(page.getByRole("heading", { level: 1 })).toContainText("Jayanagar");
});

test("the pair page names the locality, in Kannada too", async ({ page }) => {
  needsKannada();
  await page.goto("/kn/c/plumbers/jayanagar");

  await expect(page.locator("html")).toHaveAttribute("lang", "kn");
  await expect(page.getByRole("heading", { level: 1 })).toContainText("ಜಯನಗರ");
  await expect(page.locator('link[rel="alternate"][hreflang="en-IN"]')).toHaveAttribute(
    "href",
    /\/en\/c\/plumbers\/jayanagar$/,
  );
});

test("a category of 60 shops has three pages, each its own address (ST-119)", async ({ page }) => {
  await page.goto("/en/c/electricians");

  const shops = page.locator("ul.results > li");
  const pager = page.getByRole("navigation", { name: "Pages" });
  await expect(shops).toHaveCount(20);
  await expect(page.getByText("50+ places")).toBeVisible();
  await expect(pager.getByRole("link", { name: "Previous" })).toHaveCount(0);
  await pager.getByRole("link", { name: "Next" }).click();

  await expect(page).toHaveURL("/en/c/electricians?page=2");
  await expect(pager).toContainText("Page 2");
  await expect(shops).toHaveCount(20);
  await expect(shops.first()).toContainText("Electric Works 21");
  await expect(page.locator('link[rel="canonical"]')).toHaveAttribute(
    "href",
    /\/en\/c\/electricians\?page=2$/,
  );
  await pager.getByRole("link", { name: "Next" }).click();

  await expect(page).toHaveURL("/en/c/electricians?page=3");
  await expect(shops.last()).toContainText("Electric Works 60");
  await expect(page.getByText("50+ places")).toBeVisible();
  await expect(pager.getByRole("link", { name: "Next" })).toHaveCount(0);
  await pager.getByRole("link", { name: "Previous" }).click();
  await expect(shops.first()).toContainText("Electric Works 21");
  await pager.getByRole("link", { name: "Previous" }).click();

  await expect(page).toHaveURL("/en/c/electricians");
  await expect(shops.first()).toContainText("Electric Works 1");
});

test("a page past the last place is a 404", async ({ page }) => {
  for (const path of ["/en/c/electricians?page=4", "/en/c/plumbers?page=2"]) {
    expect((await page.goto(path))?.status(), path).toBe(404);
  }
});

test("the questions open and close", async ({ page }) => {
  await page.goto("/en/c/plumbers");

  const answer = page.getByText("No. You call or visit the business");
  await expect(page.getByText("Payment never changes that order.")).toBeVisible();
  await expect(answer).toBeHidden();
  await page.getByText("Does PeekNear charge me?").click();
  await expect(answer).toBeVisible();
});

test("an unknown category is a 404", async ({ page }) => {
  const response = await page.goto("/en/c/no-such-category");

  expect(response?.status()).toBe(404);
});

test("the sitemap lists profiles and category pages in each offered language", async ({
  request,
}) => {
  const index = await request.get("/sitemap.xml");
  expect(index.status()).toBe(200);
  const partUrls = [...(await index.text()).matchAll(/<loc>([^<]+)<\/loc>/g)].map((m) => m[1]);
  expect(partUrls).toEqual([expect.stringMatching(/\/sitemaps\/0\.xml$/)]);

  // The part the index names, read from this server.
  const part = await (await request.get(new URL(partUrls[0]).pathname)).text();
  for (const path of [
    `/en${profileOf("sharma-hardware", "aa")}`,
    `/${WIDEST_LOCALE}${profileOf("ravi-plumbing", "cc")}`,
    "/en/c/plumbers",
    `/${WIDEST_LOCALE}/c/plumbers/jayanagar`,
  ]) {
    expect(part, path).toContain(`${path}</loc>`);
  }
  expect(part.includes('hreflang="kn-IN"')).toBe(isKannadaOffered);
  expect((await request.get("/sitemaps/1.xml")).status()).toBe(404);
});

test("robots.txt keeps crawlers out of the dashboards and names the sitemap", async ({
  request,
}) => {
  const robots = await (await request.get("/robots.txt")).text();

  expect(robots).toMatch(/Disallow: \/provider/);
  expect(robots).toMatch(/Disallow: \/admin/);
  expect(robots).toMatch(/Sitemap: \S+\/sitemap\.xml/);
});
