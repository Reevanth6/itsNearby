import { needsKannada } from "./languages";
import { expect, test } from "./watched";

// R0 smoke journey for the web shell. The API is not running here, so the home shows its empty state.
// Its address is refused outright, so a locally running API can't change what the pages show (the
// location chip would search from its approximate area).
test.beforeEach(async ({ page }) => {
  await page.route("http://localhost:5080/**", (route) => route.abort());
});

test("bare root redirects to English by default", async ({ page }) => {
  await page.goto("/");

  await expect(page).toHaveURL(/\/en$/);
  await expect(page.getByRole("search")).toBeVisible();
});

test("Kannada browsers are redirected to /kn", async ({ browser }) => {
  needsKannada();
  const context = await browser.newContext({ locale: "kn-IN" });
  const page = await context.newPage();

  await page.goto("/");

  await expect(page).toHaveURL(/\/kn$/);
  await context.close();
});

test("Kannada home declares lang=kn", async ({ page }) => {
  needsKannada();
  // BUG-001 regression
  await page.goto("/kn");

  await expect(page.locator("html")).toHaveAttribute("lang", "kn");
  await expect(page.getByRole("button", { name: "ಹುಡುಕಿ" })).toBeVisible();
});

test("searching from the home keeps the query on the search page", async ({ page }) => {
  await page.goto("/en");

  await page.getByRole("combobox", { name: "Search a product, service or shop" }).fill("plumber");
  await page.getByRole("button", { name: "Search", exact: true }).click();

  await expect(page).toHaveURL(/\/en\/search\?q=plumber$/);
  await expect(
    page.getByRole("combobox", { name: "Search a product, service or shop" }),
  ).toHaveValue("plumber");
});

test("the home tells search engines and shared links what it is (BUG-043)", async ({ page }) => {
  await page.goto("/en");

  await expect(page.locator('link[rel="canonical"]')).toHaveAttribute("href", /\/en$/);
  const data = await page.locator('script[type="application/ld+json"]').textContent();
  expect(JSON.parse(data!)).toMatchObject({ "@type": "WebSite", name: "StepNear" });
  const picture = await page.locator('meta[property="og:image"]').getAttribute("content");
  const response = await page.request.get(new URL(picture!).pathname);
  expect(response.status()).toBe(200);
  expect(response.headers()["content-type"]).toBe("image/png");
});

test("unsupported locale returns 404", async ({ page }) => {
  const response = await page.goto("/fr");

  expect(response?.status()).toBe(404);
});

test("provider console is in English and reachable from the home", async ({ page }) => {
  await page.goto("/en");

  await page.getByRole("link", { name: "For businesses" }).click();

  await expect(page).toHaveURL(/\/provider$/);
  await expect(page.locator("html")).toHaveAttribute("lang", "en");
});
