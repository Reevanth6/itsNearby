import AxeBuilder from "@axe-core/playwright";
import { SITE } from "./addresses";
import { LOCALES } from "./languages";
import { MIN_TAP_PX, tapHeightOf } from "./tap-area";
import { expect, test, type Page, type Route } from "./watched";

// ST-119 (ENG-01, SCR-MC-03, SCR-MC-04, SRCH-03.1; DEC-104): the businesses near the visitor on the
// home, one recent search removed, and the place read from what is typed, against a scripted API.

const API = "http://localhost:5080";
const HEADERS = { "Access-Control-Allow-Origin": SITE };
const RICHMOND_TOWN = {
  id: "0193a000-0000-7000-8000-000000000099",
  name: "Richmond Town",
  centroid: { lat: 12.9634, lon: 77.6046 },
  area: null,
};
const KORAMANGALA = {
  id: "0193a000-0000-7000-8000-000000000001",
  name: "Koramangala",
  centroid: { lat: 12.935_24, lon: 77.624_48 },
  area: null,
};
const WHITEFIELD = {
  text: "Whitefield",
  kind: "LOCALITY",
  id: "0193a000-0000-7000-8000-000000000002",
  locale: "en",
};

const branchId = (number: number) => `0193b000-0000-7000-8000-0000000000e${number}`;

/** A verified business as the API answers it. */
const shop = (number: number, name: string, change: Record<string, unknown> = {}) => ({
  resultKind: "PROVIDER",
  group: "BUSINESS",
  source: "FIRST_PARTY",
  name,
  branchId: branchId(number),
  businessId: `business-${number}`,
  slug: "shop",
  localityName: "Richmond Town",
  locationType: "STOREFRONT",
  distanceKm: 0.6,
  categories: [],
  isVerifiedProvider: true,
  managementStatus: "MANAGED",
  ...change,
});

const AT_HOME_SERVICE = {
  locationType: "SERVICE_AREA_ONLY",
  distanceKm: null,
  coversYourArea: true,
};
const SHOPS = [
  shop(1, "Sharma Electricals"),
  shop(2, "Asha Plumbing", AT_HOME_SERVICE),
  shop(3, "Ravi Hardware and Paints of Langford Road"),
];

const MORE_SHOPS = [5, 6, 7].map((number) => shop(number, `Shop ${number}`));

type Script = { nearby?: (url: URL) => { status?: number; json: unknown } };

/** Answers the home's requests, and gives back what "Nearby" was asked. */
async function scriptApi(page: Page, script: Script = {}): Promise<URL[]> {
  const { nearby = () => ({ json: { nearby: SHOPS } }) } = script;
  const asked: URL[] = [];
  const answers: Record<string, (url: URL) => { status?: number; json: unknown }> = {
    "/v1/geocode/approximate-area": () => ({
      json: { locality: RICHMOND_TOWN, attribution: "IP Geolocation by DB-IP" },
    }),
    "/v1/localities": () => ({ json: { items: [KORAMANGALA] } }),
    "/v1/search/suggestions": () => ({
      json: { suggestions: [], didYouMean: null, place: WHITEFIELD },
    }),
    "/v1/discovery/home": (url) => {
      asked.push(url);
      return nearby(url);
    },
  };
  await page.route(`${API}/**`, (route: Route) => {
    const url = new URL(route.request().url());
    const answer = answers[url.pathname]?.(url);
    return answer === undefined ? route.abort() : route.fulfill({ ...answer, headers: HEADERS });
  });
  return asked;
}

const nearbyOf = (page: Page) => page.getByRole("region", { name: "Nearby" });

async function chooseKoramangala(page: Page) {
  await page.getByRole("button", { name: /search location/ }).click();
  await page.getByRole("searchbox", { name: "Search for an area" }).fill("kora");
  await page.getByRole("button", { name: "Koramangala" }).click();
}

test("the home shows verified businesses near the visitor's area, in the order they came", async ({
  page,
}) => {
  const asked = await scriptApi(page);
  await page.goto("/en");

  const cards = nearbyOf(page).getByRole("listitem");
  await expect(cards.getByRole("heading")).toHaveText(SHOPS.map((found) => found.name));
  await expect(cards.nth(0)).toContainText("Richmond Town · 600 m");
  // LOC-05: a business that comes to the customer has no distance.
  await expect(cards.nth(1)).toContainText("Serves your area");
  await expect(cards.nth(1)).not.toContainText(/\d+ (m|km)\b/);
  await expect(cards.nth(0).getByRole("link", { name: "Sharma Electricals" })).toHaveAttribute(
    "href",
    `/en/b/shop-${branchId(1)}`,
  );
  // Rounded to 3 decimals before it leaves the browser (LOC-01.4).
  expect(asked[0].search).toBe("?lat=12.963&lon=77.605&lang=en");
});

test("BUG-109: the mark on a card is high enough for a finger, and the name keeps its own", async ({
  page,
}) => {
  await page.setViewportSize({ width: 360, height: 740 });
  await scriptApi(page);
  await page.goto("/en");

  const card = nearbyOf(page).getByRole("listitem").first();
  const name = card.getByRole("link", { name: "Sharma Electricals" });
  await expect(name).toBeVisible();
  expect(
    await tapHeightOf(card.getByRole("link", { name: /^Verified business/ })),
  ).toBeGreaterThanOrEqual(MIN_TAP_PX);
  expect(await tapHeightOf(name)).toBeGreaterThanOrEqual(
    Math.floor((await name.boundingBox())!.height) - 1,
  );
});

test("another area brings the businesses near it", async ({ page }) => {
  const asked = await scriptApi(page, {
    nearby: (url) => ({
      json: { nearby: url.searchParams.get("lat") === "12.935" ? [shop(4, "Kora Fans")] : SHOPS },
    }),
  });
  await page.goto("/en");
  await expect(nearbyOf(page).getByText("Sharma Electricals")).toBeVisible();

  await chooseKoramangala(page);

  await expect(nearbyOf(page).getByRole("listitem")).toHaveCount(1);
  await expect(nearbyOf(page).getByText("Kora Fans")).toBeVisible();
  expect(asked.at(-1)!.search).toBe("?lat=12.935&lon=77.624&lang=en");
});

test("an area without verified businesses says so, and a failure shows nothing", async ({
  page,
}) => {
  await scriptApi(page, {
    nearby: (url) =>
      url.searchParams.get("lat") === "12.935"
        ? { status: 503, json: { code: "dependency_unavailable" } }
        : { json: { nearby: [] } },
  });
  await page.goto("/en");
  await expect(nearbyOf(page)).toContainText(
    "We're still adding verified businesses near Richmond Town. Search to see more listings.",
  );

  await chooseKoramangala(page);

  await expect(nearbyOf(page)).toHaveCount(0);
  await expect(page.getByRole("search")).toBeVisible();
});

for (const width of [360, 1280]) {
  test(`at ${width} px only the row scrolls sideways, and axe finds nothing`, async ({ page }) => {
    await page.setViewportSize({ width, height: 740 });
    await page.addInitScript(() => {
      const items = [{ text: "ceiling fan", searchedAt: "2026-12-14T00:00:00.000Z" }];
      localStorage.setItem("itsnearby.recentSearches", JSON.stringify({ version: 1, items }));
    });
    await scriptApi(page, {
      nearby: () => ({ json: { nearby: [...SHOPS, ...MORE_SHOPS] } }),
    });

    for (const locale of LOCALES) {
      await page.goto(`/${locale}`);
      await expect(page.locator(".nearby li")).toHaveCount(6);

      const isPageWider = await page.evaluate(
        () => document.documentElement.scrollWidth > document.documentElement.clientWidth,
      );
      expect(isPageWider).toBe(false);
      for (const colorScheme of ["light", "dark"] as const) {
        await page.emulateMedia({ colorScheme });
        const { violations } = await new AxeBuilder({ page }).analyze();
        expect(violations.map(({ id }) => id)).toEqual([]);
      }
    }
  });
}

test("one recent search is removed, and the focus goes to the next one", async ({ page }) => {
  await scriptApi(page);
  await page.addInitScript(() => {
    if (sessionStorage.getItem("kept") !== null) return;
    sessionStorage.setItem("kept", "yes");
    const items = ["fan", "plumber"].map((text) => ({
      text,
      searchedAt: "2026-12-14T00:00:00.000Z",
    }));
    localStorage.setItem("itsnearby.recentSearches", JSON.stringify({ version: 1, items }));
  });
  await page.goto("/en");
  const recents = page.getByRole("region", { name: "Your recent searches" });
  const cross = recents.getByRole("button", { name: "Remove fan from your recent searches" });
  const size = (await cross.boundingBox())!;
  expect(Math.min(size.width, size.height)).toBeGreaterThanOrEqual(48);

  await cross.click();

  await expect(recents.getByRole("listitem")).toHaveCount(1);
  await expect(recents.getByRole("button", { name: "Remove plumber from" })).toBeFocused();
  await page.reload();
  await expect(recents.getByRole("listitem")).toHaveCount(1);
  await expect(recents.getByRole("button", { name: "plumber", exact: true })).toBeVisible();
});

test("the place in the words is named while typing, and can be left out", async ({ page }) => {
  await scriptApi(page);
  await page.goto("/en");
  await page.getByRole("combobox").fill("plumber in whitefield");

  await expect(page.getByText("In Whitefield")).toBeVisible();
  await page.getByRole("button", { name: "Use my location instead" }).click();

  await expect(page).toHaveURL("/en/search?q=plumber+in+whitefield&queryPlace=OFF");
});

test("an open list of suggestions doesn't cover the place's line", async ({ page }) => {
  await page.setViewportSize({ width: 360, height: 740 });
  await scriptApi(page);
  await page.route(`${API}/v1/search/suggestions**`, (route) =>
    route.fulfill({
      headers: HEADERS,
      json: {
        suggestions: [{ text: "Plumbing", kind: "CATEGORY", id: "c-1", locale: "en" }],
        didYouMean: null,
        place: { ...WHITEFIELD, text: "Sir M Visvesvaraya Layout 2nd Block" },
      },
    }),
  );
  await page.goto("/en");
  await page.getByRole("combobox").fill("plumber in sir m");

  const option = page.getByRole("option", { name: "Plumbing" });
  await expect(option).toBeVisible();
  const line = (await page.locator(".typed-place").boundingBox())!;
  const list = (await page.locator(".suggestions").boundingBox())!;
  expect(list.y).toBeGreaterThanOrEqual(line.y + line.height);
  // A long name is cut, and the button beside it stays whole.
  const button = (await page
    .getByRole("button", { name: "Use my location instead" })
    .boundingBox())!;
  expect(button.x + button.width).toBeLessThanOrEqual(360);
});
