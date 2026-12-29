import AxeBuilder from "@axe-core/playwright";
import { pastTheWidth } from "./catalog-kit";
import { enterCode, GOOD_CODE, requestCode, ScriptedApi } from "./scripted-api";
import { expect, test } from "./watched";

// BUG-051 (02 §4, SCR-WC-13): from "For businesses" to what a listing is, and on to adding one.

const PAGE = "/en/for-business";
const HEADING = "List your shop or service for free";

test("BUG-051: a visitor reads what a listing is, signs in and begins", async ({ page }) => {
  await new ScriptedApi().attach(page);
  await page.goto("/en");
  await page.getByRole("link", { name: "For businesses" }).click();
  await expect(page).toHaveURL(new RegExp(`${PAGE}$`));
  await expect(page.getByRole("heading", { level: 1 })).toHaveText(HEADING);

  await page.getByRole("link", { name: "List your business" }).first().click();
  const sheet = page.getByRole("dialog", { name: "Sign in to list your business" });
  await requestCode(sheet, "9999900001");
  await enterCode(sheet, GOOD_CODE);

  await expect(page).toHaveURL(/\/provider\/onboarding$/);
  await expect(page.getByRole("heading", { name: "Find your business" })).toBeVisible();
});

test("BUG-051: an owner who comes back is one press from their business", async ({ page }) => {
  await new ScriptedApi().attach(page);
  await page.goto(PAGE);
  await page
    .getByRole("link", { name: "Already run your listing here? Manage your business" })
    .click();

  await expect(page).toHaveURL(/\/provider$/);
  await expect(page.locator("html")).toHaveAttribute("lang", "en");
  await expect(page.getByRole("link", { name: "Sign in to manage your business" })).toBeVisible();
});

test("BUG-051: its address without a language leads to it", async ({ page }) => {
  await page.goto("/for-business");
  await expect(page).toHaveURL(new RegExp(`${PAGE}$`));
});

test("BUG-051: everything fits a small phone, and can be pressed", async ({ page }) => {
  await page.setViewportSize({ width: 320, height: 640 });
  await page.goto(PAGE);

  await expect.poll(() => pastTheWidth(page)).toEqual([]);
  for (const link of await page.getByRole("main").getByRole("link").all())
    expect((await link.boundingBox())!.height).toBeGreaterThanOrEqual(48);
});

test("BUG-081: says who can't join yet and why, for who asks, and fits a small phone", async ({
  page,
}) => {
  await page.setViewportSize({ width: 320, height: 640 });
  await page.goto(`${PAGE}#who-can-join`);
  await expect(page.getByRole("heading", { name: "Who can join", exact: true })).toBeInViewport();
  const reason = page.getByText(/We can't check a medical registration yet/);
  await expect(reason).toBeHidden();

  await page.getByText("Who can't join yet, and why").click();

  await expect(reason).toBeVisible();
  await expect.poll(() => pastTheWidth(page)).toEqual([]);
  const { violations } = await new AxeBuilder({ page }).analyze();
  expect(violations.map(({ id }) => id)).toEqual([]);
});

test("BUG-051: search engines may list it, under its own title", async ({ page, request }) => {
  await page.goto(PAGE);
  await expect(page).toHaveTitle(`${HEADING} – PeekNear`);
  await expect(page.locator('link[rel="canonical"]')).toHaveAttribute(
    "href",
    new RegExp(`${PAGE}$`),
  );
  await expect(page.locator('meta[name="robots"]')).toHaveCount(0);

  expect(await (await request.get("/sitemaps/0.xml")).text()).toContain(`${PAGE}</loc>`);
});
