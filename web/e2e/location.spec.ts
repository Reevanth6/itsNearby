import { SITE } from "./addresses";
import { expect, test, type BrowserContext, type Page } from "./watched";

// ST-024 location chip and picker (SCR-MC-02, LOC-01) against a scripted API: the browser calls the
// location endpoints itself, as in production (LOC-01.7 must see the visitor's IP address).

const API = "http://localhost:5080";

const koramangala = {
  id: "0193a000-0000-7000-8000-000000000001",
  name: "Koramangala",
  centroid: { lat: 12.93524, lon: 77.62448 },
  area: null,
};

const richmondTown = {
  id: "0193a000-0000-7000-8000-000000000099",
  name: "Richmond Town",
  centroid: { lat: 12.9634, lon: 77.6046 },
  area: null,
};

const sarjapura = {
  id: "0193a000-0000-7000-8000-000000000077",
  name: "Sarjapura",
  centroid: { lat: 12.86064, lon: 77.78593 },
  area: null,
};

type Answers = { approximate?: unknown; reverse?: unknown };

/** Answers the location endpoints and records the paths and queries the browser asked for. */
async function scriptApi(target: Page | BrowserContext, answers: Answers = {}): Promise<string[]> {
  const asked: string[] = [];
  const bodies: Record<string, unknown> = {
    "/v1/geocode/approximate-area": answers.approximate ?? {
      locality: richmondTown,
      attribution: "IP Geolocation by DB-IP",
    },
    "/v1/localities": { items: [koramangala] },
    "/v1/geocode/reverse": answers.reverse ?? {
      localityId: koramangala.id,
      localityName: "Koramangala",
      isInServiceRegion: true,
    },
  };
  await target.route(`${API}/**`, async (route) => {
    const url = new URL(route.request().url());
    asked.push(`${url.pathname}${url.search}`);
    const body = bodies[url.pathname];
    await route.fulfill({
      status: body === undefined ? 404 : 200,
      headers: { "Access-Control-Allow-Origin": SITE, "Content-Type": "application/json" },
      body: JSON.stringify(body ?? { code: "not_found" }),
    });
  });
  return asked;
}

function chip(page: Page) {
  return page.getByRole("button", { name: /search location|ಹುಡುಕುವ ಸ್ಥಳ/ });
}

async function search(page: Page, text: string) {
  await page.getByRole("combobox", { name: "Search a product, service or shop" }).fill(text);
  await page.getByRole("button", { name: "Search", exact: true }).click();
}

test("a first visit shows the approximate area with its credit, keeping it out of the URL (AC-LOC-01.7)", async ({
  page,
}) => {
  await scriptApi(page);
  await page.goto("/en");

  await expect(chip(page)).toHaveAccessibleName(
    "Approximate area: Richmond Town · Change, search location",
  );
  await expect(page.getByRole("link", { name: "IP Geolocation by DB-IP" })).toHaveAttribute(
    "href",
    "https://db-ip.com",
  );
  await search(page, "plumber");

  // Derived from the IP, so never in the URL: the search resolves it for that request (LOC-01.7).
  await expect(page).toHaveURL(/\/en\/search\?q=plumber$/);
});

test("a chosen locality is used, then remembered as last used (AC-LOC-01, AC-LOC-01.8)", async ({
  page,
  context,
}) => {
  const asked = await scriptApi(context);
  await page.goto("/en");
  await chip(page).click();
  await page.getByRole("searchbox", { name: "Search for an area" }).fill("kora");
  await page.getByRole("button", { name: "Koramangala" }).click();

  await expect(chip(page)).toHaveAccessibleName("Koramangala, search location");
  await expect(chip(page)).toBeFocused();
  await search(page, "plumber");
  await expect(page).toHaveURL(/lat=12\.935&lon=77\.624$/);
  // The results page searches from there (ST-035).
  await expect
    .poll(() => asked.find((path) => path.startsWith("/v1/search?")))
    .toContain("lat=12.935&lon=77.624");

  // A new tab is a new visit: no location prompt, and no IP lookup either.
  asked.length = 0;
  const later = await context.newPage();
  await later.goto("/en");
  await expect(chip(later)).toHaveAccessibleName("Koramangala · last used, search location");
  // Only the businesses near there (ST-119).
  await expect.poll(() => asked).toEqual(["/v1/discovery/home?lat=12.935&lon=77.624&lang=en"]);
});

test("current location is asked for only on the tap, then used (LOC-01.1)", async ({ browser }) => {
  const context = await browser.newContext({
    permissions: ["geolocation"],
    geolocation: { latitude: 12.935_24, longitude: 77.624_48, accuracy: 20 },
  });
  const page = await context.newPage();
  const asked = await scriptApi(page);
  await page.goto("/en");
  await expect(chip(page)).toHaveAccessibleName(/Richmond Town/);

  await chip(page).click();
  await page.getByRole("button", { name: "Use current location" }).click();

  await expect(chip(page)).toHaveAccessibleName("Current location, search location");
  // Rounded to 3 decimal places before it leaves the browser (LOC-01.4).
  expect(asked).toContain("/v1/geocode/reverse?lat=12.935&lon=77.624&lang=en");
  await context.close();
});

test("a refused location points to the locality search (LOC-01.2 screen)", async ({ page }) => {
  await scriptApi(page);
  await page.goto("/en");
  await chip(page).click();

  await page.getByRole("button", { name: "Use current location" }).click();

  await expect(page.getByText("Location is off. Choose an area instead.")).toBeVisible();
  await expect(page.getByRole("searchbox", { name: "Search for an area" })).toBeFocused();
});

test("asks for an area when it is unknown: there is no default (owner, DEC-016)", async ({
  page,
}) => {
  await scriptApi(page, { approximate: { locality: null, attribution: null } });
  await page.goto("/en");

  await expect(chip(page)).toHaveAccessibleName(/Choose your area/);
  await chip(page).click();
  await expect(page.getByRole("searchbox", { name: "Search for an area" })).toBeVisible();
  await expect(page.getByText(/Bengaluru cent(re|er)/)).toHaveCount(0);
});

test("the open picker fits a phone's width", async ({ page }) => {
  await scriptApi(page);
  await page.goto("/en");
  await chip(page).click();
  await page.getByRole("searchbox", { name: "Search for an area" }).fill("kora");
  await expect(page.getByRole("button", { name: "Koramangala" })).toBeVisible();

  const overflow = await page.evaluate(
    () => document.documentElement.scrollWidth - document.documentElement.clientWidth,
  );

  expect(overflow).toBeLessThanOrEqual(0);
});

test("a place outside Bengaluru leads to the nearest area it serves (LOC-01.6, ST-119)", async ({
  browser,
}) => {
  const context = await browser.newContext({
    permissions: ["geolocation"],
    geolocation: { latitude: 12.7409, longitude: 77.8253 },
  });
  const page = await context.newPage();
  await scriptApi(page, {
    reverse: {
      localityId: null,
      localityName: null,
      isInServiceRegion: false,
      nearestServedArea: { locality: sarjapura, distanceKm: 14 },
    },
  });
  await page.goto("/en");
  await chip(page).click();
  await page.getByRole("button", { name: "Use current location" }).click();
  await expect(
    page.getByText("The nearest area we serve is Sarjapura, about 14 km away."),
  ).toBeVisible();

  await page.getByRole("button", { name: "Search near Sarjapura" }).click();

  await expect(chip(page)).toHaveAccessibleName("Sarjapura, search location");
  await expect(chip(page)).toBeFocused();
  await search(page, "plumber");
  await expect(page).toHaveURL(/lat=12\.861&lon=77\.786$/);
  await context.close();
});
