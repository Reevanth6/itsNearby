import AxeBuilder from "@axe-core/playwright";
import { pastTheWidth } from "./catalog-kit";
import { isKannadaOffered, LOCALES, WIDEST_LOCALE } from "./languages";
import { chooseKoramangala, FANS_URL } from "./results-helpers";
import { enterCode, GOOD_CODE, requestCode, ScriptedApi, untilCallCounted } from "./scripted-api";
import { expect, test, type Page } from "./watched";
import { BRAND_NAME } from "../src/lib/brand";

// ST-066 slice s2 (design §4; SCR-WC-07, SCR-MC-08): one product or service, from a search to its
// page and back. The server's reads come from stub-api.mjs, the browser's from the scripted API.

const shopId = "0193b000-0000-7000-8000-0000000000aa";
const shop = `/b/sharma-hardware-${shopId}`;
const idOf = (number: number) =>
  `0193b000-0000-7000-8000-0000000f${String(number).padStart(4, "0")}`;
const pathOf = (number: number) => `${shop}/o/tap-${number}-${idOf(number)}`;
const plumber = "/b/ravi-plumbing-0193b000-0000-7000-8000-0000000000cc";
const service = `${plumber}/o/tap-51-${idOf(51)}`;
const inShop = (of: number, number: number) =>
  `/b/shop-${of}-0193b000-0000-7000-8000-0000000000e${of}/o/tap-${number}-${idOf(number)}`;
const unknown = "0193b000-0000-7000-8000-00000000dead";
const unreadable = "0193b000-0000-7000-8000-0000000fdead";

const jsonLdOf = async (page: Page) =>
  JSON.parse((await page.locator('script[type="application/ld+json"]').textContent())!);

async function expectAccessible(page: Page) {
  for (const colorScheme of ["light", "dark"] as const) {
    await page.emulateMedia({ colorScheme });
    const { violations } = await new AxeBuilder({ page })
      .withTags(["wcag2a", "wcag2aa", "wcag21a", "wcag21aa", "wcag22aa"])
      .analyze();
    expect(
      violations.map(({ id, nodes }) => `${id}: ${nodes.map((node) => node.html).join(" | ")}`),
      colorScheme,
    ).toEqual([]);
  }
}

test("AC-17: a search card opens the offer, and Back returns to the same place", async ({
  page,
}) => {
  const card = (_: unknown, index: number) => ({
    resultKind: "EXACT_OFFER",
    group: "NAMED",
    source: "FIRST_PARTY",
    offerId: idOf(index + 1),
    offerSlug: `tap-${index + 1}`,
    title: `Tap ${index + 1}`,
    name: "Sharma Hardware",
    slug: "sharma-hardware",
    branchId: shopId,
    businessId: "b",
    locationType: "STOREFRONT",
    distanceKm: 1,
    categories: [],
    price: { type: "FIXED", amount: 100, currency: "INR", confirmedAt: null, freshness: "FRESH" },
    isVerifiedProvider: true,
    managementStatus: "MANAGED",
  });
  const answer = {
    query: { interpretedLocation: null, didYouMean: null },
    location: { radiusKm: 5 },
    results: Array.from({ length: 20 }, card),
    nextCursor: null,
    notices: [],
  };
  const api = new ScriptedApi().on("GET /v1/search", () => ({ status: 200, body: answer }));
  await api.attach(page);
  await chooseKoramangala(page);
  await page.goto(FANS_URL);
  const title = page.getByRole("link", { name: "Tap 15", exact: true });
  await title.scrollIntoViewIfNeeded();
  const before = await page.evaluate(() => window.scrollY);
  expect(before).toBeGreaterThan(0);
  await title.click();

  await expect(page).toHaveURL(new RegExp(`/en${pathOf(15)}$`));
  await expect(page.getByRole("heading", { level: 1 })).toHaveText("Tap 15");
  await expect(page.getByRole("article")).toContainText("₹1,500 · Confirmed 2 days ago");
  // ST-097c: the page's own way back does what the browser's does.
  await page.getByRole("button", { name: "Back to results" }).click();
  await expect(page).toHaveURL(FANS_URL);
  await expect(title).toBeInViewport();
  expect(Math.abs((await page.evaluate(() => window.scrollY)) - before)).toBeLessThan(5);
  expect(api.callsTo("GET", "/v1/search")).toHaveLength(1);
});

test("shows the details in words, and a provider's markup only as text", async ({ page }) => {
  await new ScriptedApi().attach(page);
  await page.goto(`/en${pathOf(4)}`);
  const article = page.getByRole("article");
  for (const text of ["Brass", "12 months", "One year's warranty."])
    await expect(article).toContainText(text);
  await expect(article).not.toContainText(/BRASS|never shown|unknownKey/);
  await expect(page.getByRole("heading", { level: 1 })).toContainText("Bad title </script>");
  expect(await page.title()).toContain("Bad title </script>");
  expect((await jsonLdOf(page)).name).toContain("Bad title </script>");
  expect(await page.evaluate(() => "hacked" in window)).toBe(false);
});

test("AC-9, AC-4: what search engines are told is only what is sure", async ({ page }) => {
  await new ScriptedApi().attach(page);
  await page.goto(`/en${pathOf(5)}`);
  expect(await jsonLdOf(page)).toMatchObject({
    "@type": "Product",
    offers: { price: 500, availability: "https://schema.org/InStock" },
  });
  await expect(page.locator('meta[name="robots"]')).toHaveAttribute("content", /^index/);
  // Ageing, stale, and on enquiry.
  for (const number of [1, 2, 3]) {
    await page.goto(`/en${pathOf(number)}`);
    expect(await jsonLdOf(page), String(number)).not.toHaveProperty("offers");
  }
  await expect(page.getByRole("article")).toContainText("Price on enquiry");
  expect(await page.content()).not.toContain("₹");
});

test("AC-8: any other address of it goes to its own once, with a known action", async ({
  page,
}) => {
  await new ScriptedApi().attach(page);
  const redirects: string[] = [];
  page.on("response", (response) => {
    if (response.status() === 308) redirects.push(response.url());
  });
  for (const from of [`${shop}/o/old-words-${idOf(6)}`, `${plumber}/o/${idOf(6)}`]) {
    redirects.length = 0;
    await page.goto(`/${WIDEST_LOCALE}${from}?action=directions`);
    expect(new URL(page.url()).pathname).toBe(`/${WIDEST_LOCALE}${pathOf(6)}`);
    expect(new URL(page.url()).search).toBe("?action=directions");
    expect(redirects).toHaveLength(1);
  }
  if (!isKannadaOffered) return;
  await page.getByRole("link", { name: "English" }).click();
  await expect(page).toHaveURL(new RegExp(`/en${pathOf(6)}$`));
});

test("AC-7: an offer not listed is a 404 that leads to its business, never to blame", async ({
  page,
}) => {
  const branch = { name: "Sharma Hardware", slug: "sharma-hardware" };
  const api = new ScriptedApi();
  await api.on(`GET /v1/branches/${shopId}`, () => ({ status: 200, body: branch })).attach(page);
  const response = await page.goto(`/en${shop}/o/stolen-goods-${unknown}`);
  expect(response?.status()).toBe(404);
  await expect(page.getByRole("heading", { level: 1 })).toHaveText("This isn't listed now");
  await expect(page).toHaveTitle(`This isn't listed now | ${BRAND_NAME}`);
  await expect(page.getByRole("main")).not.toContainText(/stolen|goods/);
  await page.getByRole("link", { name: "See what Sharma Hardware offers" }).click();
  await expect(page).toHaveURL(new RegExp(`/en${shop}$`));
});

test("A-9: an offer that can't be read is a server error with Try again", async ({ page }) => {
  await new ScriptedApi().attach(page);
  const response = await page.goto(`/en${shop}/o/${unreadable}`);
  expect(response?.status()).toBe(500);
  await expect(page.getByRole("heading", { level: 1 })).toHaveText("We couldn't load this page");
  await expect(page).toHaveTitle(`We couldn't load this page | ${BRAND_NAME}`);
  await expect(page.getByRole("link", { name: "Try again" })).toHaveAttribute(
    "href",
    `/en${shop}/o/${unreadable}`,
  );
  await expectAccessible(page);
});

test("AC-11: a guest's Call signs in and comes back here, ready to call", async ({ page }) => {
  const contacts = {
    contacts: [{ kind: "PHONE", value: "+919900000001", isPrimary: true }],
    contactAccess: "AVAILABLE",
    directionsAvailable: false,
    locationType: "STOREFRONT",
  };
  const api = new ScriptedApi()
    .on(`GET /v1/branches/${shopId}`, () => ({ status: 200, body: contacts }))
    .on("POST /v1/events/contact-click", () => ({ status: 204 }));
  await api.attach(page);
  await page.goto(`/en${pathOf(5)}`);
  await page.getByRole("link", { name: "Sign in to call Sharma Hardware" }).click();
  await requestCode(page, "9999900001");
  await untilCallCounted(page, () => enterCode(page, GOOD_CODE));
  await expect(page).toHaveURL(new RegExp(`/en${pathOf(5)}$`));
  await expect(page.getByRole("link", { name: "Call Sharma Hardware" })).toHaveAttribute(
    "href",
    "tel:+919900000001",
  );
  await expect.poll(() => api.callsTo("POST", "/v1/events/contact-click").length).toBe(1);
});

for (const locale of LOCALES) {
  const states = {
    "a product": pathOf(5),
    "a service with batches": service,
    "an offer not listed": `${shop}/o/${unknown}`,
    "a price on enquiry": pathOf(3),
    "a closed business's": inShop(2, 62),
    "one closed for now, its details unreadable": inShop(5, 65),
    "an unmanaged business's": inShop(6, 66),
  };
  for (const [state, path] of Object.entries(states))
    test(`axe finds nothing on ${state}, in ${locale}`, async ({ page }) => {
      await new ScriptedApi().attach(page);
      await page.goto(`/${locale}${path}`);
      await expect(page.getByRole("heading", { level: 1 })).toBeVisible();
      await expectAccessible(page);
    });
}

for (const [name, path] of [
  ["a long name", pathOf(1)],
  ["a service", service],
])
  test(`fits 360 px at 200 % text, nothing under the bar: ${name}`, async ({ page }) => {
    await new ScriptedApi().attach(page);
    await page.setViewportSize({ width: 360, height: 740 });
    await page.goto(`/${WIDEST_LOCALE}${path}`);
    await page.addStyleTag({ content: "html { font-size: 200% !important; }" });
    await expect(page.locator(".contact-bar").getByRole("link").first()).toBeVisible();
    expect(await pastTheWidth(page)).toEqual([]);
    await expect
      .poll(async () => {
        await page.evaluate(() => window.scrollTo(0, document.body.scrollHeight));
        const last = await page.locator(".site-footer a").last().boundingBox();
        const bar = await page.locator(".contact-bar").boundingBox();
        return last!.y + last!.height <= bar!.y;
      })
      .toBe(true);
  });
