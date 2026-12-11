import { expect, test } from "@playwright/test";
import {
  card,
  chooseSavedHome,
  FANS_URL,
  KORAMANGALA,
  RICHMOND_TOWN,
  scriptApi,
  scrollToCard25,
} from "./results-helpers";

// ST-035 (LOC-01.7, LOC-01.9, DEC-016, DEC-026 items 3 and 7): where a search on the results
// page starts from, and what of that place goes into its link.

test("a search from a saved place keeps the place out of the link (DEC-026 item 7)", async ({
  page,
}) => {
  const asked = await scriptApi(page);
  await chooseSavedHome(page, KORAMANGALA);
  await page.goto("/en");

  await page.getByRole("combobox").fill("fan");
  await page.getByRole("button", { name: "Search", exact: true }).click();
  await expect(card(page, "fan 1")).toBeVisible();
  await expect(page).toHaveURL("/en/search?q=fan");
  expect(asked.at(-1)!.searchParams.get("lat")).toBe("12.935");

  // Another search from there, and back.
  await page.getByRole("button", { name: "10 km" }).click();
  await expect(page).toHaveURL("/en/search?q=fan&r=10");
  await expect.poll(() => asked.at(-1)!.searchParams.get("radiusKm")).toBe("10");
  expect(asked.at(-1)!.searchParams.get("lat")).toBe("12.935");
  await page.goBack();
  await expect(page).toHaveURL("/en/search?q=fan");
  await expect(card(page, "fan 1")).toBeVisible();
});

test("a reload searches from the place its entry keeps, whatever the visitor chose since", async ({
  page,
}) => {
  const asked = await scriptApi(page);
  await chooseSavedHome(page, KORAMANGALA);
  await page.goto("/en/search?q=fan");
  await expect(card(page, "fan 1")).toBeVisible();
  await page.evaluate(() => {
    const lastUsed = {
      source: "LOCALITY",
      point: { lat: 12.972, lon: 77.641 },
      localityId: null,
      label: "Indiranagar",
      chosenAt: "2026-12-11T10:00:00.000Z",
    };
    const kept = JSON.stringify({ version: 1, lastUsed, savedPlaces: [] });
    localStorage.setItem("itsnearby.location", kept);
  });
  asked.length = 0;

  await page.reload();

  await expect(card(page, "fan 1")).toBeVisible();
  await expect(page).toHaveURL("/en/search?q=fan");
  expect(asked[0].searchParams.get("lat")).toBe("12.935");
  await expect(page.getByText("These results are for another place.")).toBeVisible();
});

test("the link of a search from a saved place starts from its reader's own place", async ({
  page,
}) => {
  const asked = await scriptApi(page);
  await chooseSavedHome(page, { lat: 12.972, lon: 77.641 });

  await page.goto("/en/search?q=fan");

  await expect(card(page, "fan 1")).toBeVisible();
  expect(asked[0].searchParams.get("lat")).toBe("12.972");
  await expect(page).toHaveURL("/en/search?q=fan");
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

test("a category offered by Did you mean opens from the saved place, kept out of the link", async ({
  page,
}) => {
  const FANS = { kind: "CATEGORY", id: "0193b000-0000-7000-8000-000000000011", name: "Fans" };
  const asked = await scriptApi(page, {
    didYouMean: (url) => (url.searchParams.get("q") === "fann" ? FANS : null),
  });
  await chooseSavedHome(page, KORAMANGALA);
  await page.goto("/en/search?q=fann");
  await expect(card(page, "fann 1")).toBeVisible();

  // A Next.js link: a push the page itself didn't write.
  await page.getByRole("link", { name: "Fans", exact: true }).click();

  await expect(page).toHaveURL(`/en/search?categoryId=${FANS.id}`);
  await expect(card(page, "browse 1")).toBeVisible();
  const last = asked.at(-1);
  expect(last?.searchParams.get("categoryId")).toBe(FANS.id);
  expect([last?.searchParams.get("lat"), last?.searchParams.get("lon")]).toEqual([
    "12.935",
    "77.624",
  ]);
  const origin = () => page.evaluate(() => window.history.state.itsnearbyOrigin as unknown);
  await expect.poll(origin).toEqual(KORAMANGALA);
});

test("Back to an older entry after a reload still searches from the place it keeps", async ({
  page,
}) => {
  const asked = await scriptApi(page);
  await chooseSavedHome(page, KORAMANGALA);
  await page.goto("/en/search?q=fan");
  await expect(card(page, "fan 1")).toBeVisible();
  await page.getByRole("button", { name: "10 km" }).click();
  await expect(page).toHaveURL("/en/search?q=fan&r=10");
  await expect.poll(() => asked.at(-1)?.searchParams.get("radiusKm")).toBe("10");
  // The visitor has chosen another place since: the reloaded page reads it.
  await page.evaluate(() => {
    const lastUsed = {
      source: "LOCALITY",
      point: { lat: 12.972, lon: 77.641 },
      localityId: null,
      label: "Indiranagar",
      chosenAt: "2026-12-11T10:00:00.000Z",
    };
    const kept = JSON.stringify({ version: 1, lastUsed, savedPlaces: [] });
    localStorage.setItem("itsnearby.location", kept);
  });
  await page.reload();
  await expect(page.getByText("These results are for another place.")).toBeVisible();
  asked.length = 0;

  await page.goBack();

  await expect(page).toHaveURL("/en/search?q=fan");
  await expect.poll(() => asked.length).toBeGreaterThan(0);
  await expect(page.getByText("These results are for another place.")).toBeVisible();
  // Next.js drops the entry's point and the page writes it back: no second search from the
  // visitor's own place.
  const origin = () => page.evaluate(() => window.history.state.itsnearbyOrigin as unknown);
  await expect.poll(origin).toEqual(KORAMANGALA);
  expect(asked.map((url) => url.searchParams.get("lat"))).toEqual(["12.935"]);
  await expect(page).toHaveURL("/en/search?q=fan");
});
