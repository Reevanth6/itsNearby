import {
  card,
  chooseKoramangala,
  chooseSavedHome,
  countDroppedMarks,
  expectScrolledTo,
  FANS_URL,
  isMarked,
  keptOrigin,
  KORAMANGALA,
  marksDropped,
  pointOf,
  resetDroppedMarks,
  scriptApi,
  scrollToCard25,
  scrollY,
  tapVerified,
} from "./results-helpers";
import { MIN_TAP_PX, tapHeightOf } from "./tap-area";
import { expect, test } from "./watched";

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

  await tapVerified(page);
  await expect(page).toHaveURL(`${FANS_URL}&verifiedOnly=true`);
  await expect(card(page, "fan 1")).toBeInViewport();
  expect(asked.at(-1)!.searchParams.get("verifiedOnly")).toBe("true");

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
  // Not by a control that Playwright would first scroll to.
  await tapVerified(page);
  await expect(page).toHaveURL(`${FANS_URL}&verifiedOnly=true`);
  await scrollToCard25(page);

  await page.goBack();

  await expect(page).toHaveURL(FANS_URL);
  await expect(card(page, "fan 1")).toBeAttached();
  await expect.poll(() => scrollY(page)).toBe(0);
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

// Design note, section 4b: Next.js asks the server for an entry it no longer has after a reload,
// and writes the entry's state anew without the mark of a search that has run.

test("Back from another page after a reload there returns to the list's place (race 12)", async ({
  page,
}) => {
  const asked = await scriptApi(page);
  await chooseSavedHome(page, KORAMANGALA);
  await page.goto("/en/search?q=fan");
  const place = await scrollToCard25(page);
  await page.evaluate(() => document.querySelector<HTMLElement>("a.brand")!.click());
  await expect(page).toHaveURL(/\/en$/);
  await page.reload();
  // Only the hydrated page listens for Back, and only it knows the place: the server's page says
  // Bengaluru.
  const chip = page.getByRole("button", { name: "Home · last used, search location" });
  await expect(chip).toBeVisible();
  asked.length = 0;

  await page.goBack();

  await expect(page).toHaveURL("/en/search?q=fan");
  await expect(card(page, "fan 25")).toBeInViewport();
  await expectScrolledTo(page, place);
  expect(pointOf(asked[0])).toEqual(["12.935", "77.624"]);
  await expect.poll(() => keptOrigin(page)).toEqual(KORAMANGALA);
  await expect.poll(() => isMarked(page)).toBe(true);

  await test.step("Forward and Back: a return still, with nothing asked", async () => {
    const askedBefore = asked.length;
    await page.goForward();
    await expect(page).toHaveURL(/\/en$/);
    await page.goBack();
    await expect(card(page, "fan 25")).toBeInViewport();
    await expectScrolledTo(page, place);
    expect(asked).toHaveLength(askedBefore);
  });
});

test("Back to another query after a reload: Forward and Back keep the place (race 13)", async ({
  page,
}) => {
  const asked = await scriptApi(page);
  await chooseKoramangala(page);
  await countDroppedMarks(page);
  // The area in the URL: nothing the page reads changes when the mark goes.
  await page.goto(FANS_URL);
  const place = await scrollToCard25(page);
  // Clicked from the page: Playwright's click would first scroll the button into view.
  await tapVerified(page);
  await expect(page).toHaveURL(`${FANS_URL}&verifiedOnly=true`);
  await expect(card(page, "fan 1")).toBeInViewport();
  await page.reload();
  await expect(card(page, "fan 1")).toBeVisible();
  await resetDroppedMarks(page);

  await page.goBack();

  await expect(page).toHaveURL(FANS_URL);
  await expect(card(page, "fan 25")).toBeInViewport();
  // Next.js's answer comes after the return and drops the mark; the page puts it back.
  await expect.poll(() => marksDropped(page)).toBeGreaterThan(0);
  await expect.poll(() => isMarked(page)).toBe(true);
  const askedBefore = asked.length;

  await page.goForward();
  await expect(page).toHaveURL(`${FANS_URL}&verifiedOnly=true`);
  await page.goBack();

  await expect(page).toHaveURL(FANS_URL);
  await expect(card(page, "fan 25")).toBeInViewport();
  await expectScrolledTo(page, place);
  expect(asked).toHaveLength(askedBefore);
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

test("BUG-109: the mark on a card is high enough for a finger and covers nothing else", async ({
  page,
}) => {
  const contact = { contactAccess: "SIGN_IN_REQUIRED", hasPhone: true };
  await scriptApi(page, { contact });
  await page.setViewportSize({ width: 360, height: 740 });
  await page.goto(FANS_URL);
  const first = page.locator("li.result").first();
  const actions = first.locator(".card-actions").locator("a, button");
  await expect(actions).toHaveCount(2);

  const mark = first.getByRole("link", { name: /^Verified business/ });
  expect(await tapHeightOf(mark)).toBeGreaterThanOrEqual(MIN_TAP_PX);
  for (const other of [first.getByRole("heading").getByRole("link"), ...(await actions.all())])
    expect(await tapHeightOf(other)).toBeGreaterThanOrEqual(
      Math.floor((await other.boundingBox())!.height) - 1,
    );
});
