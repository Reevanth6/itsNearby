import { expect, type Page } from "@playwright/test";
import { SITE } from "./addresses";

// What the journeys of the results page share: a scripted API, as the browser calls it, visitors
// with a place chosen earlier, and the cards.

const API = "http://localhost:5080";
export const KORAMANGALA = { lat: 12.935, lon: 77.624 };
export const RICHMOND_TOWN = {
  id: "locality-1",
  name: "Richmond Town",
  centroid: { lat: 12.9634, lon: 77.6046 },
  area: null,
};
export const FANS_URL = "/en/search?q=fan&lat=12.935&lon=77.624";

const offer = (query: string, number: number) => ({
  resultKind: "EXACT_OFFER",
  group: "NAMED",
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
  /** What a card says of calling and directions (ADR-12); none, and it shows no buttons. */
  contact?: Record<string, unknown>;
  refuse?: (url: URL) => number | null;
  area?: unknown;
  localities?: unknown[];
  /** What the API offers for a query (SRCH-03.2). */
  didYouMean?: (url: URL) => unknown;
  /** The place the API took from the words (SRCH-03.1). */
  interpretedLocation?: (url: URL) => unknown;
  /** What it asks to rent, and the category that rents it out (ST-113). */
  rental?: { rental: "HOME" | "ITEM"; interpretedCategory: { id: string; name: string } };
};

/** Answers searches with numbered offers, page by page, and records what was asked. */
export async function scriptApi(page: Page, script: Script = {}) {
  const { total = 60, refuse, area = null, localities = [], contact = {} } = script;
  const { didYouMean = () => null, interpretedLocation = () => null, rental = {} } = script;
  const asked: URL[] = [];
  await page.route(`${API}/**`, async (route) => {
    const url = new URL(route.request().url());
    const headers = { "Access-Control-Allow-Origin": SITE };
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
        query: {
          interpretedLocation: interpretedLocation(url),
          didYouMean: didYouMean(url),
          ...rental,
        },
        location: { radiusKm: Number(url.searchParams.get("radiusKm") ?? 5) },
        results: Array.from({ length: to - from }, (_, index) => ({
          ...offer(q, from + index + 1),
          ...contact,
        })),
        nextCursor: to < total ? String(to) : null,
        notices: [],
      },
    });
  });
  return asked;
}

/** The visitor chose Koramangala on an earlier visit. */
export const chooseKoramangala = (page: Page) =>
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

/**
 * The visitor chose their saved Home on an earlier visit. Only while nothing is kept, so a test
 * can change the place and reload.
 */
export const chooseSavedHome = (page: Page, point: { lat: number; lon: number }) =>
  page.addInitScript((home) => {
    if (localStorage.getItem("itsnearby.location") !== null) return;
    const lastUsed = {
      source: "SAVED",
      point: home,
      localityId: null,
      place: { label: "HOME", customName: null },
      chosenAt: "2026-12-10T10:00:00.000Z",
    };
    const kept = JSON.stringify({ version: 1, lastUsed, savedPlaces: [] });
    localStorage.setItem("itsnearby.location", kept);
  }, point);

/** The visitor chooses Indiranagar by name now, in this document: a reload reads it. */
export const chooseIndiranagarNow = (page: Page) =>
  page.evaluate(() => {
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

/** The point kept with the current history entry (DEC-026 item 7). */
export const keptOrigin = (page: Page) =>
  page.evaluate(() => window.history.state.itsnearbyOrigin as unknown);

/** Whether the current history entry has the mark of a search that has run (SRCH-06). */
export const isMarked = (page: Page) =>
  page.evaluate(() => window.history.state?.itsnearbySearched === true);

type MarkCount = { marksDropped: number };

/**
 * Counts, in every document the page loads from now on, the writes of an entry's state with
 * Next.js's fields and without the mark (design note, section 4b): the page can't see Next.js's.
 */
export const countDroppedMarks = (page: Page) =>
  page.addInitScript(() => {
    const replaceState = History.prototype.replaceState;
    const counter = window as unknown as MarkCount;
    counter.marksDropped = 0;
    History.prototype.replaceState = function (state: unknown, unused: string, url?: string | URL) {
      const fields = (state ?? {}) as Record<string, unknown>;
      if ("__NA" in fields && !("itsnearbySearched" in fields)) counter.marksDropped += 1;
      replaceState.call(this, state, unused, url);
    };
  });

/** How many marks were dropped since the document loaded or the count was reset. */
export const marksDropped = (page: Page) =>
  page.evaluate(() => (window as unknown as MarkCount).marksDropped);

export const resetDroppedMarks = (page: Page) =>
  page.evaluate(() => {
    (window as unknown as MarkCount).marksDropped = 0;
  });

/** The point a search request was sent from. */
export const pointOf = (url: URL | undefined) => [
  url?.searchParams.get("lat"),
  url?.searchParams.get("lon"),
];

export const card = (page: Page, name: string) =>
  page.getByRole("heading", { level: 3, name, exact: true });
export const scrollY = (page: Page) => page.evaluate(() => Math.round(window.scrollY));

/** Scrolls until the second page of results is there, then to card 25. */
export async function scrollToCard25(page: Page): Promise<number> {
  await card(page, "fan 18").scrollIntoViewIfNeeded();
  await expect(card(page, "fan 40")).toBeAttached();
  await card(page, "fan 25").evaluate((element) => element.scrollIntoView({ block: "center" }));
  await expect(card(page, "fan 25")).toBeInViewport();
  return scrollY(page);
}

/** How far a scroll position may be from the one kept: the browser rounds it to device pixels. */
const SCROLL_TOLERANCE_PX = 5;

/** The page is scrolled to `scrollYPx`, give or take the browser's rounding. */
export async function expectScrolledTo(page: Page, scrollYPx: number): Promise<void> {
  expect(Math.abs((await scrollY(page)) - scrollYPx)).toBeLessThan(SCROLL_TOLERANCE_PX);
}

/** Chooses 10 km: in the form at the side, or on a phone in the sheet that "Filters" opens. */
export async function chooseTenKm(page: Page) {
  const filters = page.getByRole("button", { name: /^Filters/ });
  if (await filters.isVisible()) await filters.click();
  // The visible one of the two forms.
  await page.getByRole("radio", { name: "10 km" }).check();
  await page.getByRole("button", { name: "Show results" }).click();
}

/**
 * Takes Verified from the page itself, without Playwright's scroll into view: the quick button is
 * in the document on every width.
 */
export const tapVerified = (page: Page) =>
  page.evaluate(() =>
    [...document.querySelectorAll<HTMLButtonElement>(".quick-filters button")].at(-1)!.click(),
  );
