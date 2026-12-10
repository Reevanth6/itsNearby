import { expect, test, type Page } from "@playwright/test";

// ST-035 the results page (SCR-WC-02, DEC-026) against a scripted API, as the browser calls it.
// What jsdom can't show: real history entries, real scrolling and Next.js's own URL handling.

const API = "http://localhost:5080";
const KORAMANGALA = { lat: 12.935, lon: 77.624 };
const RICHMOND_TOWN = {
  id: "locality-1",
  name: "Richmond Town",
  centroid: { lat: 12.9634, lon: 77.6046 },
  area: null,
};
const FANS_URL = "/en/search?q=fan&lat=12.935&lon=77.624";

const offer = (query: string, number: number) => ({
  resultKind: "EXACT_OFFER",
  source: "FIRST_PARTY",
  offerId: `${query}-${number}`,
  title: `${query} ${number}`,
  branchId: `branch-${number}`,
  businessId: `business-${number}`,
  locationType: "STOREFRONT",
  distanceKm: number / 10,
  categories: [{ id: "category-1", name: "Fans" }],
  price: { type: "FIXED", amount: 1899, currency: "INR", confirmedAt: null, freshness: "FRESH" },
  isVerifiedProvider: true,
  managementStatus: "MANAGED",
});

type Script = {
  total?: number;
  refuse?: (url: URL) => number | null;
  area?: unknown;
  localities?: unknown[];
};

/** Answers searches with numbered offers, page by page, and records what was asked. */
async function scriptApi(page: Page, script: Script = {}) {
  const { total = 60, refuse, area = null, localities = [] } = script;
  const asked: URL[] = [];
  await page.route(`${API}/**`, async (route) => {
    const url = new URL(route.request().url());
    const headers = { "Access-Control-Allow-Origin": "http://localhost:3100" };
    if (url.pathname === "/v1/geocode/approximate-area") {
      return route.fulfill({ json: { locality: area, attribution: null }, headers });
    }
    if (url.pathname === "/v1/localities") {
      return route.fulfill({ json: { items: localities }, headers });
    }
    if (url.pathname !== "/v1/search") return route.abort();
    asked.push(url);
    const status = refuse?.(url) ?? null;
    if (status !== null) {
      const json = {
        status,
        code: status === 503 ? "dependency_unavailable" : "validation_failed",
      };
      return route.fulfill({ status, json, headers });
    }
    const from = Number(url.searchParams.get("cursor") ?? 0);
    const to = Math.min(total, from + Number(url.searchParams.get("limit")));
    const q = url.searchParams.get("q") ?? "browse";
    return route.fulfill({
      headers,
      json: {
        query: { interpretedLocation: null, didYouMean: null },
        location: { radiusKm: Number(url.searchParams.get("radiusKm") ?? 5) },
        results: Array.from({ length: to - from }, (_, index) => offer(q, from + index + 1)),
        nextCursor: to < total ? String(to) : null,
        notices: [],
      },
    });
  });
  return asked;
}

/** The visitor chose Koramangala on an earlier visit. */
const chooseKoramangala = (page: Page) =>
  page.addInitScript((point) => {
    const lastUsed = {
      source: "LOCALITY",
      point,
      localityId: null,
      label: "Koramangala",
      chosenAt: "2026-12-10T10:00:00.000Z",
    };
    const kept = JSON.stringify({ version: 1, lastUsed, savedPlaces: [] });
    localStorage.setItem("itsnearby.location", kept);
  }, KORAMANGALA);

const card = (page: Page, name: string) =>
  page.getByRole("heading", { level: 3, name, exact: true });
const scrollY = (page: Page) => page.evaluate(() => Math.round(window.scrollY));

/** Scrolls until the second page of results is there, then to card 25. */
async function scrollToCard25(page: Page): Promise<number> {
  await card(page, "fan 18").scrollIntoViewIfNeeded();
  await expect(card(page, "fan 40")).toBeAttached();
  await card(page, "fan 25").evaluate((element) => element.scrollIntoView({ block: "center" }));
  await expect(card(page, "fan 25")).toBeInViewport();
  return scrollY(page);
}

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

test("with no area known, it asks for one before a category's results (DEC-016)", async ({
  page,
}) => {
  const asked = await scriptApi(page);

  await page.goto("/en/search?categoryId=0193b000-0000-7000-8000-000000000011");

  await expect(page.getByText("Choose your area to see results.")).toBeVisible();
  await expect(page.getByRole("heading", { name: "Choose your area" })).toBeVisible();
  expect(asked).toHaveLength(0);
});

test("an area chosen in place of an approximate one starts at the automatic radius", async ({
  page,
}) => {
  const localities = [{ id: "locality-2", name: "Koramangala", centroid: KORAMANGALA, area: null }];
  const asked = await scriptApi(page, { area: RICHMOND_TOWN, localities });
  await page.goto("/en/search?q=fan&r=10");
  await expect(card(page, "fan 1")).toBeVisible();

  await page.getByRole("button", { name: /search location$/ }).click();
  await page.getByRole("searchbox").fill("kora");
  await page.getByRole("button", { name: "Koramangala", exact: true }).click();

  await expect.poll(() => asked.at(-1)!.searchParams.get("lat")).toBe("12.935");
  await expect(card(page, "fan 1")).toBeVisible();
  await expect(page).toHaveURL(FANS_URL);
  expect(asked).toHaveLength(2);
  expect(asked[1].searchParams.has("radiusKm")).toBe(false);
});

test("an approximate area is searched from, and left nowhere (LOC-01.7)", async ({ page }) => {
  const asked = await scriptApi(page, { area: RICHMOND_TOWN });

  await page.goto("/en/search?q=fan");

  await expect(card(page, "fan 1")).toBeVisible();
  expect(asked[0].searchParams.get("lat")).toBe("12.963");
  expect(asked[0].searchParams.has("localityId")).toBe(false);
  await expect(page).toHaveURL("/en/search?q=fan");
  await scrollToCard25(page);
  await page.evaluate(() => window.dispatchEvent(new Event("pagehide")));
  const kept = await page.evaluate(() =>
    JSON.stringify([{ ...localStorage }, { ...sessionStorage }, window.history.state]),
  );
  expect(kept).toContain("searchProgress");
  expect(kept).not.toMatch(/12\.96|77\.60|Richmond|locality-1/);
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

test("the server sends the categories as links, also to a reader without scripts", async ({
  browser,
}) => {
  const context = await browser.newContext({ javaScriptEnabled: false });
  const page = await context.newPage();

  await page.goto("/en/search");

  // Sent after the frame, so without scripts it stays where it arrived: there, if not in place.
  await expect(page.locator('a[href="/en/categories"]')).toHaveCount(1);
  await context.close();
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
