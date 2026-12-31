import { card, FANS_URL, scriptApi } from "./results-helpers";
import { expect, test, type Page } from "./watched";

// BUG-075: on a first visit the page is drawn before its scripts and its font are there, and must
// stay where it is when they arrive.

const SHOP = "/en/b/sharma-hardware-0193b000-0000-7000-8000-0000000000aa";
const PAGES = [
  "/en",
  FANS_URL,
  "/en/c/plumbers/jayanagar",
  SHOP,
  "/en/for-business",
  "/en/legal/grievance-officer",
];

/** The widths most phones have; 390 px is in every test above. */
const PHONE_WIDTHS = [320, 360, 375, 384, 393, 412, 430];

/** Up to here a page counts as still (web.dev, "Cumulative Layout Shift": good). */
const STILL_PAGE_SHIFT = 0.1;

type Shifts = { shiftSum: number };

/** Adds up, from the first drawing on, how far the browser saw the page's parts jump. */
const countShifts = (page: Page) =>
  page.addInitScript(() => {
    const counter = window as unknown as Shifts;
    counter.shiftSum = 0;
    new PerformanceObserver((list) => {
      for (const entry of list.getEntries())
        counter.shiftSum += (entry as PerformanceEntry & { value: number }).value;
    }).observe({ type: "layout-shift", buffered: true });
  });

/** The sum is final once it stayed the same this long, some 18 frames: a shift is reported late. */
const QUIET_MS = 300;

/** A page that still moves after this long fails by name, and not by the test's own time limit. */
const SETTLING_LIMIT_MS = 5_000;

/** The sum once nothing has been added to it for a while. */
const shiftSum = (page: Page) =>
  page.evaluate(
    async ({ quietMs, limitMs }) => {
      const counter = window as unknown as Shifts;
      const latest = performance.now() + limitMs;
      while (performance.now() < latest) {
        const before = counter.shiftSum;
        await new Promise((resolve) => setTimeout(resolve, quietMs));
        await new Promise((resolve) => requestAnimationFrame(resolve));
        if (counter.shiftSum === before) return before;
      }
      throw new Error(`The page still moves after ${limitMs} ms (sum ${counter.shiftSum})`);
    },
    { quietMs: QUIET_MS, limitMs: SETTLING_LIMIT_MS },
  );

/** Holds these files of the site back until `letIn` is called, as a slow first visit does. */
async function hold(page: Page, files: string) {
  let letIn = () => {};
  const isLetIn = new Promise<void>((resolve) => {
    letIn = resolve;
  });
  const held: string[] = [];
  await page.route(files, async (route) => {
    held.push(route.request().url());
    await isLetIn;
    await route.continue();
  });
  return { held, letIn };
}

/** How many of Inter's files the page has loaded. */
const loadedInterFaces = (page: Page) =>
  page.evaluate(
    () =>
      [...document.fonts].filter(
        ({ family, status }) => family.replaceAll('"', "") === "Inter" && status === "loaded",
      ).length,
  );

/** How far the page jumps from its first drawing on: its scripts come next, and its font last. */
async function jumpOfFirstVisit(page: Page, path: string): Promise<number> {
  await scriptApi(page);
  await countShifts(page);
  const scripts = await hold(page, "**/_next/**/*.js");
  const fonts = await hold(page, "**/*.woff2");
  await page.goto(path, { waitUntil: "commit" });
  await expect(page.getByRole("heading", { level: 1 })).toBeVisible();
  await expect.poll(() => scripts.held.length).toBeGreaterThan(0);
  await expect.poll(() => fonts.held.length).toBeGreaterThan(0);
  await shiftSum(page);

  scripts.letIn();
  await expect(page.locator("header").getByRole("link", { name: "Sign in" })).toBeVisible();
  if (path === FANS_URL) await expect(card(page, "fan 1")).toBeVisible();
  await shiftSum(page);
  expect(await loadedInterFaces(page)).toBe(0);

  fonts.letIn();
  await expect.poll(() => loadedInterFaces(page)).toBeGreaterThan(0);
  await page.evaluate(async () => {
    await document.fonts.ready;
  });
  return shiftSum(page);
}

for (const path of PAGES)
  test(`BUG-075: ${path} stays where it is on a first visit`, async ({ page, isMobile }) => {
    if (isMobile) await page.setViewportSize({ width: 390, height: 844 });

    expect(await jumpOfFirstVisit(page, path)).toBeLessThan(STILL_PAGE_SHIFT);
  });

// The header's row breaks in two on a small phone, and must not do so after the first drawing.
for (const width of PHONE_WIDTHS)
  test(`BUG-075: a page stays where it is on a phone ${width} px wide`, async ({
    page,
    isMobile,
  }) => {
    test.skip(!isMobile, "a phone's width");
    await page.setViewportSize({ width, height: 844 });

    expect(await jumpOfFirstVisit(page, "/en/for-business")).toBeLessThan(STILL_PAGE_SHIFT);
  });
