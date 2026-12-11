import { expect, test } from "@playwright/test";
import {
  card,
  chooseKoramangala,
  FANS_URL,
  scriptApi,
  scrollToCard25,
  scrollY,
} from "./results-helpers";

// ST-035 the results page (SCR-WC-02, DEC-026) against a scripted API, as the browser calls it.
// What jsdom can't show: real history entries, real scrolling and Next.js's own URL handling.

test("a search from the home page starts from the chosen area, without a new document", async ({
  page,
}) => {
  const asked = await scriptApi(page);
  await chooseKoramangala(page);
  await page.goto("/en");
  await page.evaluate(() => Object.assign(window, { sameDocument: true }));

  await page.getByRole("combobox").fill("fan");
  await page.getByRole("button", { name: "Search", exact: true }).click();

  await expect(card(page, "fan 1")).toBeVisible();
  await expect(page).toHaveURL(FANS_URL);
  expect(asked).toHaveLength(1);
  expect(await page.evaluate(() => "sameDocument" in window)).toBe(true);
});

test("Back from another page shows the same cards at the same place (AC-SRCH-06)", async ({
  page,
}) => {
  const asked = await scriptApi(page);
  await chooseKoramangala(page);
  await page.goto(FANS_URL);
  const place = await scrollToCard25(page);
  const askedBefore = asked.length;

  await page.evaluate(() => document.querySelector<HTMLElement>("a.brand")!.click());
  await expect(page).toHaveURL(/\/en$/);
  await page.goBack();

  await expect(card(page, "fan 25")).toBeInViewport();
  expect(Math.abs((await scrollY(page)) - place)).toBeLessThan(5);
  expect(asked).toHaveLength(askedBefore);
});

test("a reload loads the cards again and returns to the same place", async ({ page }) => {
  const asked = await scriptApi(page);
  await chooseKoramangala(page);
  await page.goto(FANS_URL);
  await scrollToCard25(page);
  asked.length = 0;

  await page.reload();

  await expect(card(page, "fan 25")).toBeInViewport();
  expect(asked[0].searchParams.get("limit")).toBe("50");
});

test("a filter is another search: Back returns to the list before it, at its place", async ({
  page,
}) => {
  const asked = await scriptApi(page);
  await chooseKoramangala(page);
  await page.goto(FANS_URL);
  await scrollToCard25(page);

  await page.evaluate(() =>
    [...document.querySelectorAll("button")].find((b) => b.textContent === "10 km")!.click(),
  );
  await expect(page).toHaveURL(`${FANS_URL}&r=10`);
  await expect(page.getByRole("button", { name: "10 km" })).toHaveAttribute("aria-pressed", "true");
  await expect(card(page, "fan 1")).toBeInViewport();
  expect(asked.at(-1)!.searchParams.get("radiusKm")).toBe("10");

  const askedBefore = asked.length;
  await page.goBack();
  await expect(page).toHaveURL(FANS_URL);
  await expect(card(page, "fan 25")).toBeInViewport();
  expect(asked).toHaveLength(askedBefore);
});

test("Back to a list that was never scrolled shows its top", async ({ page }) => {
  await scriptApi(page);
  await chooseKoramangala(page);
  await page.goto(FANS_URL);
  await expect(card(page, "fan 1")).toBeVisible();
  await page.getByRole("button", { name: "10 km" }).click();
  await expect(page).toHaveURL(`${FANS_URL}&r=10`);
  await scrollToCard25(page);

  await page.goBack();

  await expect(page.getByRole("button", { name: "Auto" })).toHaveAttribute("aria-pressed", "true");
  await expect(card(page, "fan 1")).toBeAttached();
  expect(await scrollY(page)).toBe(0);
});

test("the same words searched again after going back home ask again, at the top", async ({
  page,
}) => {
  const asked = await scriptApi(page);
  await chooseKoramangala(page);
  await page.goto("/en");
  const search = async () => {
    await page.getByRole("combobox").fill("fan");
    await page.getByRole("button", { name: "Search", exact: true }).click();
    await expect(card(page, "fan 1")).toBeInViewport();
  };
  await search();
  await scrollToCard25(page);
  await page.goBack();
  await expect(page).toHaveURL(/\/en$/);
  asked.length = 0;

  await search();

  expect(asked).toHaveLength(1);
  expect(await scrollY(page)).toBeLessThan(400);
});

test("a new search from the box keeps the area, and Back brings the old words back", async ({
  page,
}) => {
  await scriptApi(page);
  await chooseKoramangala(page);
  await page.goto(FANS_URL);
  await expect(card(page, "fan 1")).toBeVisible();

  await page.getByRole("combobox").fill("light");
  await page.getByRole("button", { name: "Search", exact: true }).click();
  await expect(card(page, "light 1")).toBeVisible();
  await expect(page).toHaveURL("/en/search?q=light&lat=12.935&lon=77.624");

  await page.goBack();
  await expect(card(page, "fan 1")).toBeVisible();
  await expect(page.getByRole("combobox")).toHaveValue("fan");
});

test("with nothing typed, the page offers recent searches and the categories (DEC-027)", async ({
  page,
}) => {
  await scriptApi(page);
  await chooseKoramangala(page);
  await page.addInitScript(() => {
    const items = [{ text: "fan", searchedAt: "2026-12-10T10:00:00.000Z" }];
    localStorage.setItem("itsnearby.recentSearches", JSON.stringify({ version: 1, items }));
  });

  await page.goto("/en/search");

  await expect(page.getByText("Type what you are looking for.")).toBeVisible();
  // The clusters come from the API, which the server asks: without one, only this link shows.
  await expect(page.getByRole("heading", { name: "Browse categories" })).toBeVisible();
  await expect(page.getByRole("link", { name: "All categories" })).toBeVisible();
  const recents = page.getByRole("region", { name: "Your recent searches" });
  await recents.getByRole("button", { name: "fan", exact: true }).click();

  await expect(card(page, "fan 1")).toBeVisible();
  await expect(page).toHaveURL(FANS_URL);
  await expect(page.getByRole("heading", { name: "Browse categories" })).toHaveCount(0);
});

test.describe("with scripts off", () => {
  test.use({ javaScriptEnabled: false });

  test("the categories' link is in the document the server sends (DEC-027 item 1)", async ({
    page,
  }) => {
    await page.goto("/en/search");

    // Sent after the frame: with scripts off it stays where it arrived, hidden but in the document.
    await expect(page.locator('a[href="/en/categories"]')).toHaveCount(1);
  });
});

test("a busy search says so, and never 'no matches' (DEC-025)", async ({ page }) => {
  await scriptApi(page, { refuse: () => 503 });
  await chooseKoramangala(page);

  await page.goto(FANS_URL);

  await expect(page.getByText("Search is busy. Try again in a moment.")).toBeVisible();
  await expect(page.getByRole("button", { name: "Try again" })).toBeDisabled();
  await expect(page.getByText("No matches")).toHaveCount(0);
});

test("a results URL never leaves in a Referer (security review ST-035, S-3)", async ({ page }) => {
  await scriptApi(page);
  await chooseKoramangala(page);

  const response = await page.goto(FANS_URL);

  expect(response!.headers()["referrer-policy"]).toBe("strict-origin-when-cross-origin");
});

test("what a URL can't mean is taken out of it, and the search still runs", async ({ page }) => {
  const asked = await scriptApi(page);
  await chooseKoramangala(page);

  await page.goto(`${FANS_URL}&r=7&utm_source=mail`);

  await expect(card(page, "fan 1")).toBeVisible();
  await expect(page).toHaveURL(FANS_URL);
  expect(asked).toHaveLength(1);
});
