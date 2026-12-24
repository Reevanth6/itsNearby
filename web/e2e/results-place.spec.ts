import { expect, test } from "@playwright/test";
import {
  card,
  chooseIndiranagarNow,
  chooseSavedHome,
  FANS_URL,
  keptOrigin,
  KORAMANGALA,
  pointOf,
  RICHMOND_TOWN,
  scriptApi,
  scrollToCard25,
} from "./results-helpers";
import { BRAND_NAME } from "../src/lib/brand";

// ST-035 (LOC-01.7, LOC-01.9, DEC-016, DEC-026 items 3 and 7): where a search on the results
// page starts from, and what of that place goes into its link.

/** A catalog category of the seed (Plumbing). */
const CATEGORY_ID = "0193b000-0000-7000-8000-000000000011";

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
  await chooseIndiranagarNow(page);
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

  await page.goto(`/en/search?categoryId=${CATEGORY_ID}`);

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

// DEC-026 item 12: a category offered by "Did you mean" is searched from the place of the results
// it was offered on, as new words typed there are, whatever the visitor's own place is now.
const FANS = { kind: "CATEGORY", id: CATEGORY_ID, name: "Fans" };
const offerFans = (url: URL) => (url.searchParams.get("q") === "fann" ? FANS : null);

test("Did you mean a category opens from the results' saved place, out of the link", async ({
  page,
}) => {
  const asked = await scriptApi(page, { didYouMean: offerFans });
  await chooseSavedHome(page, KORAMANGALA);
  await page.goto("/en/search?q=fann");
  await expect(card(page, "fann 1")).toBeVisible();
  await chooseIndiranagarNow(page);
  await page.reload();
  await expect(page.getByText("These results are for another place.")).toBeVisible();

  await page.getByRole("link", { name: "Fans", exact: true }).click();

  await expect(page).toHaveURL(`/en/search?categoryId=${FANS.id}`);
  await expect(card(page, "browse 1")).toBeVisible();
  await expect(page.getByRole("heading", { level: 1 })).toHaveText("Fans");
  expect(asked.at(-1)?.searchParams.get("categoryId")).toBe(FANS.id);
  expect(pointOf(asked.at(-1))).toEqual(["12.935", "77.624"]);
  await expect.poll(() => keptOrigin(page)).toEqual(KORAMANGALA);
});

test("Did you mean a category opens from the results' named area, in the link", async ({
  page,
}) => {
  const asked = await scriptApi(page, { didYouMean: offerFans });
  await chooseSavedHome(page, KORAMANGALA);
  await page.goto("/en/search?q=fann&lat=12.963&lon=77.605");
  await expect(card(page, "fann 1")).toBeVisible();
  const offered = page.getByRole("link", { name: "Fans", exact: true });
  const there = `/en/search?lat=12.963&lon=77.605&categoryId=${FANS.id}`;
  await expect(offered).toHaveAttribute("href", there);

  await offered.click();

  await expect(page).toHaveURL(there);
  await expect(card(page, "browse 1")).toBeVisible();
  await expect(page.getByRole("heading", { level: 1 })).toHaveText("Fans");
  expect(pointOf(asked.at(-1))).toEqual(["12.963", "77.605"]);
  expect(await keptOrigin(page)).toBeUndefined();

  await test.step("Home and Back: still named, though the server never heard of it", async () => {
    await page.getByRole("link", { name: BRAND_NAME, exact: true }).click();
    await expect(page).toHaveURL("/en");
    await page.goBack();
    await expect(page).toHaveURL(there);
    await expect(page.getByRole("heading", { level: 1 })).toHaveText("Fans");
  });
});

// DEC-026 item 4: the place the words name can be taken off, and a place offered can be taken.
const WHITEFIELD = {
  kind: "LOCATION",
  id: "0193a000-0000-7000-8000-000000000001",
  name: "Whitefield",
};
const choiceOf = (url: URL) => url.searchParams.get("queryPlace");
const tookWhitefield = (url: URL) =>
  /whitefield/.test(url.searchParams.get("q") ?? "") && choiceOf(url) !== "OFF"
    ? { name: "Whitefield" }
    : null;

test("'Use my location instead' searches the same words from the visitor's own place", async ({
  page,
}) => {
  const asked = await scriptApi(page, { interpretedLocation: tookWhitefield });
  await chooseSavedHome(page, KORAMANGALA);
  await page.goto("/en/search?q=fan+near+whitefield");
  await expect(page.getByText("Near Whitefield, from your search")).toBeVisible();

  await page.getByRole("button", { name: "Use my location instead" }).click();

  await expect(page).toHaveURL("/en/search?q=fan+near+whitefield&queryPlace=OFF");
  await expect(page.getByText("Near Whitefield, from your search")).toBeHidden();
  expect(choiceOf(asked.at(-1)!)).toBe("OFF");
  expect(pointOf(asked.at(-1))).toEqual(["12.935", "77.624"]);
  await expect.poll(() => keptOrigin(page)).toEqual(KORAMANGALA);

  await page.goBack();
  await expect(page).toHaveURL("/en/search?q=fan+near+whitefield");
  await expect(page.getByText("Near Whitefield, from your search")).toBeVisible();
});

test("Did you mean a place searches the same words with that place, in the link", async ({
  page,
}) => {
  const asked = await scriptApi(page, {
    didYouMean: (url) => (choiceOf(url) === null ? WHITEFIELD : null),
    interpretedLocation: (url) => (choiceOf(url) === WHITEFIELD.id ? { name: "Whitefield" } : null),
  });
  await chooseSavedHome(page, KORAMANGALA);
  await page.goto("/en/search?q=fan+near+whitefeild");
  const offered = page.getByRole("link", { name: "Whitefield", exact: true });
  const there = `/en/search?q=fan+near+whitefeild&queryPlace=${WHITEFIELD.id}`;
  await expect(offered).toHaveAttribute("href", there);

  await offered.click();

  await expect(page).toHaveURL(there);
  await expect(page.getByText("Near Whitefield, from your search")).toBeVisible();
  await expect(offered).toBeHidden();
  expect(choiceOf(asked.at(-1)!)).toBe(WHITEFIELD.id);
  expect(asked.at(-1)!.searchParams.get("q")).toBe("fan near whitefeild");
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
  await chooseIndiranagarNow(page);
  await page.reload();
  await expect(page.getByText("These results are for another place.")).toBeVisible();
  asked.length = 0;

  await page.goBack();

  await expect(page).toHaveURL("/en/search?q=fan");
  await expect.poll(() => asked.length).toBeGreaterThan(0);
  await expect(page.getByText("These results are for another place.")).toBeVisible();
  // Next.js drops the entry's point and the page writes it back: no second search from the
  // visitor's own place.
  await expect.poll(() => keptOrigin(page)).toEqual(KORAMANGALA);
  expect(asked.map((url) => url.searchParams.get("lat"))).toEqual(["12.935"]);
  await expect(page).toHaveURL("/en/search?q=fan");
});

// Next.js asks the server for the results page on the way back, and writes the entry's state anew.
for (const [kind, url, first] of [
  ["words", "/en/search?q=fan", "fan 1"],
  ["a category", `/en/search?categoryId=${CATEGORY_ID}`, "browse 1"],
]) {
  test(`Back to a search of ${kind} from another page, after a reload, keeps its place`, async ({
    page,
  }) => {
    const asked = await scriptApi(page);
    await chooseSavedHome(page, KORAMANGALA);
    await page.goto(url);
    await expect(card(page, first)).toBeVisible();
    await page.getByRole("link", { name: BRAND_NAME }).click();
    await expect(page).toHaveURL("/en");
    await chooseIndiranagarNow(page);
    await page.reload();
    // Only the hydrated page knows the place, and only then does Next.js listen for Back.
    const chip = page.getByRole("button", { name: "Indiranagar · last used, search location" });
    await expect(chip).toBeVisible();
    asked.length = 0;

    await page.goBack();

    await expect(page).toHaveURL(url);
    await expect.poll(() => asked.length).toBeGreaterThan(0);
    await expect(page.getByText("These results are for another place.")).toBeVisible();
    await expect.poll(() => keptOrigin(page)).toEqual(KORAMANGALA);
    // Settled: no second search from the visitor's own place.
    expect(asked.map((one) => one.searchParams.get("lat"))).toEqual(["12.935"]);
  });
}
