import AxeBuilder from "@axe-core/playwright";
import { pastTheWidth } from "./catalog-kit";
import { LOCALES, WIDEST_LOCALE } from "./languages";
import { ScriptedApi, signedIn } from "./scripted-api";
import { expect, test, type Page } from "./watched";

// ST-066 slice s1 (design §3; SCR-MC-07's catalog section): what a business sells, on its profile
// and in its whole list. The server's reads come from stub-api.mjs; "Show more" goes to the
// scripted API, as the browser asks for it.

const storefrontId = "0193b000-0000-7000-8000-0000000000aa";
const profile = `/b/sharma-hardware-${storefrontId}`;
const OFFERS = `GET /v1/branches/${storefrontId}/offers`;

const lastOffers = {
  items: ["Tap 21", "Tap 22"].map((title, index) => ({
    id: `more-${index}`,
    title,
    categoryId: "c",
    price: { type: "FIXED", amount: 2100, currency: "INR", freshness: "FRESH" },
    images: [],
  })),
  nextCursor: null,
};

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

test("AC-1: the profile shows ten, See all the whole list, and Show more the rest", async ({
  page,
}) => {
  const api = new ScriptedApi().on(OFFERS, () => ({ status: 200, body: lastOffers }));
  await api.attach(page);
  await page.goto(`/en${profile}`);
  const section = page.getByRole("region", { name: "Products and services" });
  await expect(section.getByRole("listitem")).toHaveCount(10);
  // Each offer as sure as it is, and a provider's markup is only text.
  await expect(section).toContainText(
    "₹299–₹999 / squarefootinstalled · Confirmed 9 days ago – may",
  );
  await expect(section).toContainText("₹450 · Last confirmed price (1 Sept 2026)");
  const isMarkupOnlyText = async () => {
    for (const field of ["title", "brand", "model"])
      await expect(page.getByText(`Bad ${field} </script>`).first()).toBeVisible();
    await expect(page.locator("bdi", { hasText: /^Bad unit/ })).toBeVisible();
    expect(await page.evaluate(() => "hacked" in window)).toBe(false);
  };
  await isMarkupOnlyText();

  await section.getByRole("link", { name: /^See all products and services from/ }).click();
  await expect(page).toHaveURL(new RegExp(`/en${profile}/offers$`));
  await expect(page.getByRole("heading", { level: 2 })).toHaveCount(20);
  await isMarkupOnlyText();
  await page.getByRole("button", { name: "Show more" }).click();
  await expect(page.getByRole("heading", { level: 2, name: "Tap 21" })).toBeFocused();
  await expect(page.getByRole("heading", { level: 2 })).toHaveCount(22);
  await expect(page.getByRole("button", { name: "Show more" })).toHaveCount(0);
  expect(api.callsTo("GET", `/v1/branches/${storefrontId}/offers`)).toHaveLength(1);
  // Loaded by its own address, as a crawler does: after a click, the profile's own tag can still be
  // in the page, because Next.js can stream metadata into the body (developer notes, §3).
  await page.goto(`/en${profile}/offers`);
  await expect(page.locator('meta[name="robots"]')).toHaveAttribute("content", /noindex/);
});

test("S-2: a cursor in the list's own address is ignored", async ({ page }) => {
  await new ScriptedApi().attach(page);
  await page.goto(`/en${profile}/offers?cursor=made-up`);
  await expect(page.getByRole("heading", { level: 2 })).toHaveCount(20);
});

for (const locale of LOCALES)
  for (const path of [profile, `${profile}/offers`])
    test(`axe finds nothing on /${locale}${path.replace(storefrontId, "…")}`, async ({ page }) => {
      await new ScriptedApi().attach(page);
      await page.goto(`/${locale}${path}`);
      await expect(page.locator(".offer-card").first()).toBeVisible();
      await expectAccessible(page);
    });

const shops = [
  { state: "nothing listed", id: "e1", en: /listed yet/, kn: /ಪಟ್ಟಿಯಾಗಿಲ್ಲ/ },
  { state: "a closed business", id: "e2", en: /Permanently closed/, kn: /ಶಾಶ್ವತವಾಗಿ/ },
  { state: "offers that can't be read", id: "e3", en: /We couldn't load/, kn: /ತರಲಾಗಲಿಲ್ಲ/ },
];
for (const locale of LOCALES) {
  for (const { state, id, ...words } of shops)
    for (const page of ["", "/offers"])
      test(`axe finds nothing on ${state}, /${locale}${page}`, async ({ page: tab }) => {
        await new ScriptedApi().attach(tab);
        const shop = `shop-${id.at(-1)}-0193b000-0000-7000-8000-0000000000${id}`;
        await tab.goto(`/${locale}/b/${shop}${page}`);
        await expect(tab.getByText(words[locale]).first()).toBeVisible();
        await expectAccessible(tab);
      });

  test(`axe finds nothing on a page that failed, /${locale}`, async ({ page }) => {
    await new ScriptedApi().on(OFFERS, () => ({ status: 500, body: {} })).attach(page);
    await page.goto(`/${locale}${profile}/offers`);
    await page.locator(".offers-more").click();
    await expect(page.locator(".offers-more")).toHaveText(/Try again|ಮತ್ತೆ ಪ್ರಯತ್ನಿಸಿ/);
    await expectAccessible(page);
  });
}

for (const path of [profile, `${profile}/offers`])
  test(`fits 360 px at 200 % text: ${path.replace(storefrontId, "…")}`, async ({ page }) => {
    await new ScriptedApi().attach(page);
    await page.setViewportSize({ width: 360, height: 740 });
    await page.goto(`/${WIDEST_LOCALE}${path}`);
    await page.addStyleTag({ content: "html { font-size: 200% !important; }" });
    await expect(page.locator(".offer-card").first()).toBeVisible();
    expect(await pastTheWidth(page)).toEqual([]);
  });

/** The most a signed-in customer's bar shows: a phone, WhatsApp, Directions and the website. */
const contacts = {
  id: storefrontId,
  slug: "sharma-hardware",
  name: "Sharma Hardware",
  locationType: "STOREFRONT",
  publicLocation: { lat: 12.9254, lon: 77.5936, addressText: "12, 4th Main, Jayanagar" },
  contacts: [
    { kind: "PHONE", value: "+919900000001", isPrimary: true },
    { kind: "WHATSAPP", value: "+919900000001", isPrimary: false },
  ],
  contactAccess: "AVAILABLE",
  directionsAvailable: true,
  hasWebsite: true,
  website: "https://sharma.example.in/shop",
};

for (const who of ["a guest", "a signed-in customer"])
  test(`U-5: nothing is under the contact bar, however tall, for ${who}`, async ({ page }) => {
    const isSignedIn = who !== "a guest";
    const api = new ScriptedApi();
    if (isSignedIn) {
      await page.context().addInitScript(() => localStorage.setItem("itsnearby.signedIn", "1"));
      api
        .on("POST /v1/auth/token/refresh", () => ({ status: 200, body: signedIn("access-1") }))
        .on(`GET /v1/branches/${storefrontId}`, () => ({ status: 200, body: contacts }));
    }
    await api.attach(page);
    await page.setViewportSize({ width: 360, height: 740 });
    await page.goto(`/${WIDEST_LOCALE}${profile}`);
    const bar = page.locator(".contact-bar");
    await expect(bar.getByRole("link")).toHaveCount(isSignedIn ? 4 : 3);
    const heights: number[] = [];
    for (const size of ["100%", "200%"]) {
      await page.addStyleTag({ content: `html { font-size: ${size} !important; }` });
      await expect
        .poll(async () => {
          await page.evaluate(() => window.scrollTo(0, document.body.scrollHeight));
          const last = await page.locator(".site-footer a").last().boundingBox();
          const over = await bar.boundingBox();
          return last!.y + last!.height <= over!.y;
        })
        .toBe(true);
      heights.push((await bar.boundingBox())!.height);
      // W1-U1: the same for a link reached by keyboard, from a page scrolled to leave it
      // under the bar; and for the last one of the footer (BUG-052).
      for (const target of [".offers-see-all", ".site-footer li:last-child a"]) {
        const link = page.locator(target);
        await link.evaluate((element) => {
          window.scrollTo(0, 0);
          window.scrollTo(0, element.getBoundingClientRect().bottom - window.innerHeight);
          const before = document.createElement("button");
          element.before(before);
          before.focus({ preventScroll: true });
        });
        await page.keyboard.press("Tab");
        await expect(link).toBeFocused();
        const [focused, over] = [await link.boundingBox(), await bar.boundingBox()];
        expect(focused!.y + focused!.height).toBeLessThanOrEqual(over!.y);
      }
    }
    // The taller bar is what a fixed room would have let cover the last line.
    expect(heights[1]).toBeGreaterThan(96);
  });
