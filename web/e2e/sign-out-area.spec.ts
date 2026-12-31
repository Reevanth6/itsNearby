import { KORAMANGALA } from "./results-helpers";
import { ScriptedApi, signedIn } from "./scripted-api";
import { expect, test, type Page } from "./watched";

// LOC-01.8, DEC-101: a computer that others use too. Whoever comes after a sign-out doesn't start
// from the last person's area, nor does the browser's Back take them there.

const card = {
  resultKind: "PROVIDER",
  group: "BUSINESS",
  source: "FIRST_PARTY",
  name: "Sharma Hardware",
  branchId: "0193b000-0000-7000-8000-0000000000aa",
  businessId: "0193b000-0000-7000-8000-0000000000bb",
  slug: "sharma-hardware",
  locationType: "STOREFRONT",
  distanceKm: 1.2,
  categories: [],
  isVerifiedProvider: true,
  managementStatus: "MANAGED",
  contactAccess: "SIGN_IN_REQUIRED",
  hasPhone: true,
  operationalStatus: "ACTIVE",
};

/** Signed in before on this browser, with a saved Home that they searched from last. */
async function signedInAtHome(page: Page): Promise<URL[]> {
  await page.addInitScript((home) => {
    if (sessionStorage.getItem("began") !== null) return;
    sessionStorage.setItem("began", "1");
    localStorage.setItem("itsnearby.signedIn", "1");
    const place = { label: "HOME", customName: null };
    const kept = {
      version: 1,
      lastUsed: {
        source: "SAVED",
        point: home,
        localityId: null,
        place,
        chosenAt: "2026-12-10T10:00:00.000Z",
      },
      savedPlaces: [{ ...place, id: "p1", point: home, localityId: null, localityName: null }],
    };
    localStorage.setItem("itsnearby.location", JSON.stringify(kept));
  }, KORAMANGALA);
  const searches: URL[] = [];
  page.on("request", (request) => {
    const url = new URL(request.url());
    if (url.pathname === "/v1/search" && request.method() === "GET") searches.push(url);
  });
  await new ScriptedApi()
    .on("POST /v1/auth/token/refresh", () => ({ status: 200, body: signedIn("access-1") }))
    .on("GET /v1/geocode/approximate-area", () => ({
      status: 200,
      body: { locality: null, attribution: null },
    }))
    .on("GET /v1/search", () => ({
      status: 200,
      body: {
        query: { interpretedLocation: null, didYouMean: null },
        location: { radiusKm: 5 },
        results: [card],
        nextCursor: null,
        notices: [],
      },
    }))
    .attach(page);
  return searches;
}

const signOut = async (page: Page) => {
  await page.getByRole("button", { name: "Account" }).click();
  await page.getByRole("button", { name: "Sign out", exact: true }).click();
  await expect(page.getByRole("link", { name: "Sign in", exact: true })).toBeVisible();
};
const keptArea = (page: Page) =>
  page.evaluate(() => JSON.parse(localStorage.getItem("itsnearby.location")!) as unknown);
const fromHome = (searches: URL[]) =>
  searches.filter((url) => url.searchParams.get("lat") === String(KORAMANGALA.lat));

test("a sign-out takes the area, and Back doesn't bring it", async ({ page }) => {
  const searches = await signedInAtHome(page);
  await page.goto("/en");
  await page.getByRole("combobox").fill("fan");
  await page.getByRole("button", { name: "Search", exact: true }).click();
  await expect(page.getByText("Sharma Hardware").first()).toBeVisible();
  expect(fromHome(searches)).not.toHaveLength(0);
  searches.length = 0;

  await signOut(page);

  await expect(page.getByRole("button", { name: /Choose your area/ }).first()).toBeVisible();
  expect(await keptArea(page)).toMatchObject({ lastUsed: null, savedPlaces: [{ label: "HOME" }] });
  await page.goBack();
  await expect(page).toHaveURL(/\/en$/);
  await expect(page.getByRole("button", { name: /Choose your area/ })).toBeVisible();
  await page.goForward();
  await expect(page).toHaveURL(/\/en\/search\?q=fan$/);
  await expect(page.getByRole("button", { name: /Choose your area/ }).first()).toBeVisible();
  await page.reload();
  await expect(page.getByRole("button", { name: /Choose your area/ }).first()).toBeVisible();
  expect(fromHome(searches)).toEqual([]);
});

test("the area a guest chooses afterwards stays", async ({ page }) => {
  await signedInAtHome(page);
  await page.goto("/en");
  await signOut(page);

  await page.evaluate((point) => {
    const lastUsed = {
      source: "LOCALITY",
      point,
      localityId: null,
      label: "Koramangala",
      chosenAt: "2026-12-28T10:00:00.000Z",
    };
    const kept = JSON.stringify({ version: 1, lastUsed, savedPlaces: [] });
    localStorage.setItem("itsnearby.location", kept);
  }, KORAMANGALA);
  await page.reload();

  await expect(page.getByRole("button", { name: /Koramangala/ })).toBeVisible();
});
