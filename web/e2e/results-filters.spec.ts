import AxeBuilder from "@axe-core/playwright";
import { expect, test, type Page } from "@playwright/test";
import { pastTheWidth } from "./catalog-kit";
import { chooseKoramangala, chooseTenKm, FANS_URL, scriptApi } from "./results-helpers";

// ST-097b: the results page's filters (SRCH-08, DEC-082). A phone has a sheet and four quick
// buttons; a wide window has the same form at the side.

const filterButton = (page: Page) => page.getByRole("button", { name: /^Filters/ });
const sheet = (page: Page) => page.getByRole("dialog", { name: "Filters" });

async function expectAccessible(page: Page) {
  for (const colorScheme of ["light", "dark"] as const) {
    await page.emulateMedia({ colorScheme });
    const { violations } = await new AxeBuilder({ page })
      .withTags(["wcag2a", "wcag2aa", "wcag21a", "wcag21aa", "wcag22aa"])
      .analyze();
    expect(
      violations.map(({ id, nodes }) => `${id}: ${nodes.map((node) => node.html).join(" | ")}`),
      colorScheme,
    ).toEqual([]);
  }
}

test.beforeEach(async ({ page }) => {
  await chooseKoramangala(page);
});

test("a radius chosen with Show results is another search, taken off with one tap", async ({
  page,
}) => {
  const asked = await scriptApi(page);
  await page.goto(FANS_URL);

  await chooseTenKm(page);

  await expect(page).toHaveURL(`${FANS_URL}&r=10`);
  await expect.poll(() => asked.at(-1)!.searchParams.get("radiusKm")).toBe("10");
  await page.getByRole("button", { name: "Remove filter: Within 10 km" }).click();
  await expect(page).toHaveURL(FANS_URL);
});

test.describe("on a phone", () => {
  test.skip(({ isMobile }) => !isMobile, "a wide window has the form at the side");

  test("Open now asks the API with one tap, and a second takes it off", async ({ page }) => {
    const asked = await scriptApi(page);
    await page.goto(FANS_URL);
    const openNow = page.getByRole("button", { name: "Open now" });

    await openNow.click();

    await expect(page).toHaveURL(`${FANS_URL}&openNow=true`);
    await expect(openNow).toHaveAttribute("aria-pressed", "true");
    await expect(filterButton(page)).toHaveText("Filters (1)");
    await expect.poll(() => asked.at(-1)!.searchParams.get("openNow")).toBe("true");
    await openNow.click();
    await expect(page).toHaveURL(FANS_URL);
  });

  test("the sheet keeps the focus, and Esc gives it back with nothing searched", async ({
    page,
  }) => {
    const asked = await scriptApi(page);
    await page.goto(FANS_URL);
    await expect(page.getByRole("article").first()).toBeVisible();
    const askedBefore = asked.length;

    await filterButton(page).click();
    await expect(sheet(page).locator(":focus")).toHaveCount(1);
    await sheet(page).getByRole("radio", { name: "10 km" }).check();
    await page.keyboard.press("Escape");

    await expect(sheet(page)).toBeHidden();
    await expect(filterButton(page)).toBeFocused();
    expect(asked).toHaveLength(askedBefore);
  });

  test("the first result shows without scrolling", async ({ page }) => {
    await scriptApi(page);
    await page.goto(FANS_URL);

    await expect(page.getByRole("article").first()).toBeInViewport({ ratio: 1 });
  });

  test("axe finds nothing on the open sheet, and it fits 320 px", async ({ page }) => {
    await scriptApi(page);
    await page.goto(FANS_URL);
    await filterButton(page).click();
    await expect(sheet(page)).toBeVisible();

    await expectAccessible(page);
    await page.setViewportSize({ width: 320, height: 640 });
    expect(await pastTheWidth(page)).toEqual([]);
  });
});

test("the page fits 320 px, and axe finds nothing on it", async ({ page }) => {
  await scriptApi(page, { total: 3 });
  await page.goto(FANS_URL);
  await expect(page.getByRole("article").first()).toBeVisible();

  await expectAccessible(page);
  await page.setViewportSize({ width: 320, height: 640 });
  expect(await pastTheWidth(page)).toEqual([]);
});

test("on a wide window Show results is in reach without scrolling", async ({ page, isMobile }) => {
  test.skip(isMobile, "a phone has the filters in a sheet");
  await scriptApi(page);
  await page.goto(FANS_URL);

  await expect(page.getByRole("button", { name: "Show results" })).toBeInViewport({ ratio: 1 });
});

test("on a wide window the search is in the header's bar, and the picker opens over the page", async ({
  page,
  isMobile,
}) => {
  test.skip(isMobile, "a phone has the search under the header");
  await scriptApi(page);
  await page.goto(FANS_URL);
  const search = (await page.getByRole("search").boundingBox())!;
  const link = (await page.getByRole("link", { name: "For businesses" }).boundingBox())!;
  expect(search.y).toBeLessThan(link.y + link.height);
  const result = page.getByRole("article").first();
  const before = (await result.boundingBox())!.y;

  await page.getByRole("button", { name: /search location$/ }).click();

  await expect(page.locator(".location-picker")).toBeInViewport();
  expect((await result.boundingBox())!.y).toBe(before);
});
