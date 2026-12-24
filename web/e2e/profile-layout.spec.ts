import { expect, test, type Page } from "@playwright/test";
import { pastTheWidth } from "./catalog-kit";
import { ScriptedApi } from "./scripted-api";

// ST-097c (DEC-082, SCR-MC-07): the shop page's layout. Its axe runs are in
// profile-offers.spec.ts, the way back to the results in offer-page.spec.ts. The page's guest
// read comes from stub-api.mjs.

const shop = "/en/b/sharma-hardware-0193b000-0000-7000-8000-0000000000aa";
const bar = (page: Page) => page.getByRole("group", { name: "Contact Sharma Hardware" });

test("a shared address and a reload offer no way back to a list", async ({ page }) => {
  await new ScriptedApi().attach(page);
  await page.goto(shop);
  await expect(bar(page)).toBeVisible();

  await expect(page.getByRole("button", { name: "Back to results" })).toHaveCount(0);
});

test.describe("on a phone", () => {
  test.skip(({ isMobile }) => !isMobile, "a wide window shows the week and the side");

  test("open or closed and Call show at once; the week opens with a tap", async ({ page }) => {
    await new ScriptedApi().attach(page);
    await page.goto(shop);

    await expect(page.locator(".open-now")).toBeInViewport({ ratio: 1 });
    await expect(bar(page).getByRole("link", { name: /^Sign in to call/ })).toBeInViewport();
    await expect(page.getByText(/^Today: 9:00 am – 6:00 pm$/)).toBeVisible();
    await expect(page.getByText("Monday")).toBeHidden();

    await page.getByRole("button", { name: "Show all days" }).click();

    await expect(page.getByText("Monday")).toBeVisible();
  });

  test("the page fits 320 px, the week open", async ({ page }) => {
    await new ScriptedApi().attach(page);
    await page.setViewportSize({ width: 320, height: 640 });
    await page.goto(shop);
    await page.getByRole("button", { name: "Show all days" }).click();

    expect(await pastTheWidth(page)).toEqual([]);
  });
});

test("without scripts the whole week shows", async ({ browser, baseURL }) => {
  const context = await browser.newContext({ javaScriptEnabled: false, baseURL });
  const page = await context.newPage();
  await page.goto(shop);

  await expect(page.getByText("Monday")).toBeVisible();
  await context.close();
});

test("a wide window has Call and the week beside what the shop sells", async ({
  page,
  isMobile,
}) => {
  test.skip(isMobile, "a phone has them one after the other");
  await new ScriptedApi().attach(page);
  await page.goto(shop);

  const offers = (await page.getByRole("region", { name: "Products and services" }).boundingBox())!;
  const contact = (await bar(page).boundingBox())!;
  expect(contact.x).toBeGreaterThan(offers.x + offers.width);
  await expect(page.getByText("Monday")).toBeInViewport();
  await expect(page.getByRole("button", { name: "Show all days" })).toBeHidden();
});
