import { needsKannada } from "./languages";
import { expect, test } from "./watched";

// ST-022 (SCR-MC-12, DEC-011). The e2e server has no API (playwright.config.ts), so the category
// pages show that they couldn't load; the unit tests cover the lists themselves.

test("the home offers All categories last, opening the category page", async ({ page }) => {
  await page.goto("/en");

  const categoryLinks = page.getByRole("main").getByRole("list").getByRole("link");
  await expect(categoryLinks.last()).toHaveText("All categories");
  await categoryLinks.last().click();

  await expect(page).toHaveURL(/\/en\/categories$/);
  await expect(page.getByRole("heading", { level: 1 })).toHaveText("All categories");
  await expect(page.getByText("We couldn't load categories. Try again shortly.")).toBeVisible();
});

test("searching within categories keeps the query", async ({ page }) => {
  await page.goto("/en/categories");

  await page.getByRole("textbox", { name: "Search categories" }).fill("plumber");
  await page.getByRole("button", { name: "Search" }).click();

  await expect(page).toHaveURL(/\/en\/categories\?q=plumber$/);
  await expect(page.getByRole("heading", { level: 1 })).toHaveText("Categories matching “plumber”");
});

test("switching language keeps the page and its query", async ({ page }) => {
  needsKannada();
  await page.goto("/en/categories?q=plumber");

  await page.getByRole("link", { name: "ಕನ್ನಡ" }).click();

  await expect(page).toHaveURL(/\/kn\/categories\?q=plumber$/);
  await expect(page.locator("html")).toHaveAttribute("lang", "kn");
  await expect(page.getByRole("textbox", { name: "ವರ್ಗಗಳನ್ನು ಹುಡುಕಿ" })).toHaveValue("plumber");
});

test("a category id that isn't one is a 404", async ({ page }) => {
  const response = await page.goto("/en/categories?parentId=not-a-category");

  expect(response?.status()).toBe(404);
});
