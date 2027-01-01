import AxeBuilder from "@axe-core/playwright";
import {
  BRANCH_ID,
  CATALOG_PATH,
  fan,
  NO_STORE,
  openCatalog,
  pastTheWidth,
  signedInAs,
  splitSentences,
} from "./catalog-kit";
import { LOCALES, WIDEST_LOCALE } from "./languages";
import { signedIn } from "./scripted-api";
import { expect, test, type BrowserContext, type Page } from "./watched";

// UX-A11Y-01, NFR-11.2, ST-053 E3-UX18: axe finds nothing against WCAG 2.2 A and AA on the
// customer's main pages and on every state of a branch's catalog and its editor, in each offered
// language, light and dark. axe can't judge everything: the manual pass of UX-A11Y-01 stays.

type Locale = (typeof LOCALES)[number];
const WCAG = ["wcag2a", "wcag2aa", "wcag21a", "wcag21aa", "wcag22aa"];

const OFFER = fan();
const OFFER_PATH = `/v1/provider/offers/${OFFER.id}`;
const EDIT_PATH = `${CATALOG_PATH}/${OFFER.id}`;
const ENDED = { status: "EXPIRED", validUntil: "2026-12-01T18:29:59Z" };
const SUSPENDED = { status: "SUSPENDED" };

/** Nothing broken in either colour scheme; a failure names each rule and its elements. */
async function expectAccessible(page: Page) {
  for (const colorScheme of ["light", "dark"] as const) {
    // No wait: the site has no CSS transition, so a scheme applies at once. Add one with the first.
    await page.emulateMedia({ colorScheme });
    const { violations } = await new AxeBuilder({ page }).withTags(WCAG).analyze();
    const broken = violations.map(
      ({ id, impact, nodes }) => `${impact} ${id}: ${nodes.map((node) => node.html).join(" | ")}`,
    );
    expect(broken, colorScheme).toEqual([]);
  }
}

/** An owner in `locale` opens a catalog page whose one offer is `change` over the fixture. */
async function openAs(
  context: BrowserContext,
  locale: Locale,
  path: string,
  change: Record<string, unknown> = {},
) {
  const api = await signedInAs(context, ["OWNER"]);
  const session = signedIn("access-1");
  session.user.preferredLocale = locale;
  let current = { ...OFFER, ...change };
  api
    .on("POST /v1/auth/token/refresh", () => ({ status: 200, body: session }))
    .on(`GET /v1/provider/branches/${BRANCH_ID}/offers`, () => ({
      status: 200,
      headers: NO_STORE,
      body: { items: [current], nextCursor: null },
    }))
    .on(`GET ${OFFER_PATH}`, () => ({ status: 200, headers: NO_STORE, body: current }))
    .on(`PATCH ${OFFER_PATH}`, () => {
      current = { ...current, version: 6, price: { ...current.price, amount: 2299 } };
      return { status: 412, headers: NO_STORE, body: { status: 412, code: "version_conflict" } };
    });
  const [page] = await openCatalog(context, path);
  return page;
}

/** What each state draws and no other does, so axe never passes a page still loading. */
const STATES = [
  {
    name: "the catalog list, a row ended",
    path: CATALOG_PATH,
    change: ENDED,
    shows: ".catalog-link",
  },
  {
    name: "the editor's category step",
    path: `${CATALOG_PATH}/new`,
    change: {},
    shows: ".offer-picker-rows",
  },
  { name: "the edit form", path: EDIT_PATH, change: {}, shows: "#edit-stamp-price" },
  { name: "the renew box", path: EDIT_PATH, change: ENDED, shows: "#edit-renew-title" },
  { name: "the read-only view", path: EDIT_PATH, change: SUSPENDED, shows: "main dl" },
];

/** Every customer page that needs no shop: a new one goes here. */
const CUSTOMER_PAGES = [
  "",
  "/categories",
  "/search",
  "/signin",
  "/legal/privacy",
  "/legal/terms",
  "/legal/grievance-officer",
  "/legal/about",
  "/legal/how-results-are-ordered",
  "/legal/verified-business",
  "/grievance",
  "/for-business",
];

for (const locale of LOCALES) {
  test.describe(`axe, in ${locale}`, () => {
    for (const path of CUSTOMER_PAGES) {
      test(`the customer page /${locale}${path}`, async ({ page }) => {
        const response = await page.goto(`/${locale}${path}`);
        expect(response?.status()).toBe(200);
        await expect(page.getByRole("heading", { level: 1 })).toBeVisible();
        await expectAccessible(page);
      });

      // WCAG 1.4.4: large text wraps, and nothing is pushed past the edge of a phone.
      test(`the customer page /${locale}${path} at 200 % text`, async ({ page }) => {
        await page.setViewportSize({ width: 360, height: 740 });
        await page.goto(`/${locale}${path}`);
        await expect(page.getByRole("heading", { level: 1 })).toBeVisible();
        await page.addStyleTag({ content: "html { font-size: 200% !important; }" });
        await expect.poll(() => pastTheWidth(page)).toEqual([]);
      });
    }

    for (const { name, path, change, shows } of STATES)
      test(name, async ({ context }) => {
        const page = await openAs(context, locale, path, change);
        await expect(page.locator(shows).first()).toBeVisible();
        await expectAccessible(page);
        expect(await splitSentences(page)).toEqual([]);
      });

    test("the edit form after a 412", async ({ context }) => {
      const page = await openAs(context, locale, EDIT_PATH);
      await page.getByLabel(locale === "en" ? /^Price \(₹\)/ : /^ಬೆಲೆ \(₹\)/).fill("2199");
      const save = locale === "en" ? "Save changes" : "ಬದಲಾವಣೆಗಳನ್ನು ಉಳಿಸಿ";
      await page.getByRole("button", { name: save }).click();
      await expect(page.locator(".offer-summary[role=group]")).toBeFocused();
      await expect(page.locator(".offer-flag")).toBeVisible();
      await expectAccessible(page);
    });
  });
}

test("E3-UX18: the read-only view at 200 % text fits 360 px", async ({ context }) => {
  const page = await openAs(context, WIDEST_LOCALE, EDIT_PATH, SUSPENDED);
  await page.setViewportSize({ width: 360, height: 740 });
  await page.addStyleTag({ content: "html { font-size: 200% !important; }" });
  await expect(page.locator("main dl").first()).toBeVisible();
  expect(await pastTheWidth(page)).toEqual([]);
});
