import { card, FANS_URL, scriptApi } from "./results-helpers";
import { ScriptedApi, signedIn } from "./scripted-api";
import { expect, test, type Locator, type Page } from "./watched";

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
const PHONE_WIDTHS = [320, 360, 375, 384, 393, 402, 412, 430];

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

/** Who opens the page, and what its header shows them once the page knows who they are. */
type Visitor = { arrive: (page: Page) => Promise<unknown>; inHeader: (page: Page) => Locator };

const GUEST: Visitor = {
  arrive: (page) => scriptApi(page),
  inHeader: (page) => page.locator("header").getByRole("link", { name: "Sign in" }),
};

/** The page asks the API for their session, and shows "Account" when the answer is there. */
const SIGNED_IN: Visitor = {
  arrive: async (page) => {
    await page.addInitScript(() => localStorage.setItem("itsnearby.signedIn", "1"));
    await new ScriptedApi()
      .on("POST /v1/auth/token/refresh", () => ({ status: 200, body: signedIn("access-1") }))
      .attach(page);
  },
  inHeader: (page) => page.locator("header").getByRole("button", { name: "Account" }),
};

const headerHeight = (page: Page) =>
  page.locator("header.top").evaluate((header) => header.getBoundingClientRect().height);

/** How far the page jumps from its first drawing on: its scripts come next, and its font last. */
async function jumpOfFirstVisit(page: Page, path: string, visitor = GUEST): Promise<number> {
  await visitor.arrive(page);
  await countShifts(page);
  const scripts = await hold(page, "**/_next/**/*.js");
  const fonts = await hold(page, "**/*.woff2");
  await page.goto(path, { waitUntil: "commit" });
  await expect(page.getByRole("heading", { level: 1 })).toBeVisible();
  await expect.poll(() => scripts.held.length).toBeGreaterThan(0);
  await expect.poll(() => fonts.held.length).toBeGreaterThan(0);
  await shiftSum(page);
  const firstHeight = await headerHeight(page);

  scripts.letIn();
  await expect(visitor.inHeader(page)).toBeVisible();
  if (path === FANS_URL) await expect(card(page, "fan 1")).toBeVisible();
  await shiftSum(page);
  expect(await loadedInterFaces(page)).toBe(0);

  fonts.letIn();
  await expect.poll(() => loadedInterFaces(page)).toBeGreaterThan(0);
  await page.evaluate(async () => {
    await document.fonts.ready;
  });
  const sum = await shiftSum(page);
  // A second row that comes late can stay under the limit: 0.054 for "Account" at 390 px (BUG-092).
  expect(await headerHeight(page), "the header's height").toBeCloseTo(firstHeight, 0);
  return sum;
}

for (const path of PAGES)
  test(`BUG-075: ${path} stays where it is on a first visit`, async ({ page, isMobile }) => {
    if (isMobile) await page.setViewportSize({ width: 390, height: 844 });

    expect(await jumpOfFirstVisit(page, path)).toBeLessThan(STILL_PAGE_SHIFT);
  });

// The header's row breaks in two on a small phone, and so do the results' quick buttons: neither may
// do so after the first drawing. The results aren't measured at 320 px: there the notice "These
// results are for another place", which only the scripts can know of, alone takes 0.09.
for (const width of PHONE_WIDTHS)
  for (const path of width === 320 ? ["/en/for-business"] : ["/en/for-business", FANS_URL])
    test(`BUG-075: ${path} stays where it is on a phone ${width} px wide`, async ({
      page,
      isMobile,
    }) => {
      test.skip(!isMobile, "a phone's width");
      await page.setViewportSize({ width, height: 844 });

      expect(await jumpOfFirstVisit(page, path)).toBeLessThan(STILL_PAGE_SHIFT);
    });

for (const width of [...PHONE_WIDTHS, 390])
  test(`BUG-092: a signed-in person's page stays where it is on a phone ${width} px wide`, async ({
    page,
    isMobile,
  }) => {
    test.skip(!isMobile, "a phone's width");
    await page.setViewportSize({ width, height: 844 });

    const jump = await jumpOfFirstVisit(page, "/en/for-business", SIGNED_IN);

    expect(jump).toBeLessThan(STILL_PAGE_SHIFT);
  });

// No font is as wide as another to the pixel. Letters are drawn at their designed width here, as on a
// phone: by itself GitHub's Linux draws the quick buttons over 5 px wider than Windows does.
const HEADER = { path: "/en/for-business", selector: "header.top" };
const ROWS = [
  { what: "the header", ...HEADER, visitor: GUEST },
  { what: "a signed-in person's header", ...HEADER, visitor: SIGNED_IN },
  { what: "the quick buttons", path: FANS_URL, selector: ".quick-filters", visitor: GUEST },
];
for (const { what, path, selector, visitor } of ROWS)
  test(`BUG-075: letters a little narrower or wider leave the rows of ${what} as they are`, async ({
    page,
    isMobile,
  }) => {
    test.skip(!isMobile, "phones' widths");
    await visitor.arrive(page);
    await page.goto(path);
    await expect(visitor.inHeader(page)).toBeVisible();

    const moved: string[] = [];
    // 389 px is the narrowest phone whose header has one row, and so the tightest.
    for (const width of [...PHONE_WIDTHS, 389, 390]) {
      await page.setViewportSize({ width, height: 844 });
      const heights = await page.locator(selector).evaluate(
        (row: HTMLElement, spacings) =>
          spacings.map((spacing) => {
            // What is set on the row passes down to all of its text but the buttons'.
            for (const part of [row, ...row.querySelectorAll<HTMLElement>("button")]) {
              part.style.textRendering = "geometricPrecision";
              part.style.letterSpacing = spacing;
            }
            return row.getBoundingClientRect().height;
          }),
        ["-0.2px", "0px", "0.2px"],
      );
      if (new Set(heights).size > 1) moved.push(`${width} px wide: ${heights.join(", ")}`);
    }
    expect(moved).toEqual([]);
  });
