import AxeBuilder from "@axe-core/playwright";
import { expect, test, type Page } from "@playwright/test";
import { pastTheWidth } from "./catalog-kit";
import { scriptApi } from "./results-helpers";

// ST-113 (RENT-09, DEC-090) on the built site: what a search to rent something says when nobody
// nearby rents it out, and that single homes are never listed. Which words are such a search is the
// API's (RentalQueryTests, RentalQuerySeedTests).

const HOME = {
  rental: "HOME",
  interpretedCategory: { id: "category-9", name: "PG & hostels" },
} as const;
const BIKE = {
  rental: "ITEM",
  interpretedCategory: { id: "category-8", name: "Self-drive rentals" },
} as const;
const urlOf = (words: string, more = "") =>
  `/en/search?q=${encodeURIComponent(words)}&lat=12.935&lon=77.624${more}`;

async function expectAccessible(page: Page) {
  for (const colorScheme of ["light", "dark"] as const) {
    await page.emulateMedia({ colorScheme });
    const { violations } = await new AxeBuilder({ page }).analyze();
    expect(
      violations.map(({ id, nodes }) => `${id}: ${nodes.map((node) => node.html).join(" | ")}`),
      colorScheme,
    ).toEqual([]);
  }
  expect(await pastTheWidth(page)).toEqual([]);
}

test("a house on rent, with nobody nearby: an honest answer, and a way on", async ({ page }) => {
  await scriptApi(page, { total: 0, rental: HOME });
  await page.goto(urlOf("house on rent", "&r=50"));

  await expect(page.getByText("No PG or rental business nearby yet")).toBeVisible();
  await expect(page.getByText("We looked within 50 km.")).toBeVisible();
  await expect(page.getByText("It doesn’t list single houses or rooms.")).toBeVisible();
  await expect(page.getByText(/Did you mean/)).toHaveCount(0);
  await expectAccessible(page);

  await page.getByRole("link", { name: "Browse categories" }).click();
  await expect(page).toHaveURL(/\/en\/categories$/);
});

test("a house on rent, with a PG nearby: a note that single homes aren't listed", async ({
  page,
}) => {
  await scriptApi(page, { total: 2, rental: HOME });
  await page.goto(urlOf("house on rent"));

  await expect(page.getByText(/^Showing PGs, hostels and service apartments\./)).toBeVisible();
  await expect(page.getByRole("heading", { name: "house on rent 1" })).toBeVisible();
  await expectAccessible(page);
});

test("a bike on rent, with no shop nearby: whose category is empty, and a wider search", async ({
  page,
}) => {
  const asked = await scriptApi(page, { total: 0, rental: BIKE });
  await page.goto(urlOf("bike on rent"));

  await expect(page.getByText("No business in “Self-drive rentals” nearby yet")).toBeVisible();
  await expect(page.getByText(/single houses/)).toHaveCount(0);
  await expectAccessible(page);

  await page.getByRole("button", { name: "Widen search to 10 km" }).click();
  await expect(page.getByText("We looked within 10 km.")).toBeVisible();
  expect(asked.at(-1)?.searchParams.get("radiusKm")).toBe("10");
});
