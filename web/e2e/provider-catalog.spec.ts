import {
  BRANCH_ID,
  branchReadsOf,
  BUSINESS_ID,
  CATALOG_PATH,
  fan,
  NO_STORE,
  openCatalog,
  PRIVATE_LINE,
  PRIVATE_PINCODE,
  QUANTITY,
  signedInAs,
  SKU,
  type Watch,
} from "./catalog-kit";
import type { Call } from "./scripted-api";
import { expect, test, type Page } from "./watched";

// ST-053 slice e1 (design §38.10; AC-e4 to AC-e6; security S-75, S-77, S-78, S-82): a branch's
// catalog at a phone's width on the built site against the scripted API. 40.6b's list and 40.7
// carry a private address the page must never draw, store, put in the URL or log; the offers carry
// a SKU and a stock quantity, and the search a typed text, that may be drawn but never stored, put
// in the URL or logged. No request may reach 40.7 or the schedule (S-77), and every answer is
// no-store, as the API sends it (S-82).

const SEARCHED = "hill-secret";

/** S-82: what the page may draw, and what it must never keep, put in the URL or log. */
async function expectNothingKept(page: Page, watch: Watch, keys: string[]) {
  const kept = await page.evaluate(() => ({
    text: document.documentElement.outerHTML,
    stored: JSON.stringify({ ...localStorage }) + JSON.stringify({ ...sessionStorage }),
    url: location.href,
    history: String(history.length),
  }));
  const logged = watch.consoleLines.join("\n");
  for (const secret of [PRIVATE_LINE, PRIVATE_PINCODE]) {
    expect(kept.text).not.toContain(secret);
    expect(kept.stored).not.toContain(secret);
    expect(kept.url).not.toContain(secret);
    expect(logged).not.toContain(secret);
  }
  for (const secret of [SKU, String(QUANTITY), SEARCHED, ...keys]) {
    expect(kept.stored).not.toContain(secret);
    expect(kept.url).not.toContain(secret);
    expect(logged).not.toContain(secret);
  }
  // S-82: the page keeps no offer the browser could cache; the API says so on each answer.
  expect(watch.offerCaching.length).toBeGreaterThan(0);
  expect(new Set(watch.offerCaching)).toEqual(new Set(["no-store"]));
  // S-77: neither the branch (40.7) nor its schedule was asked for.
  expect(branchReadsOf(watch)).toEqual([]);
}

test.use({ viewport: { width: 360, height: 740 } });

/** The catalog's own status region; the provider shell keeps one for the language. */
const catalogStatus = (page: Page) => page.getByRole("status").and(page.locator(".catalog-status"));

test("AC-e4 to AC-e6: an owner confirms a price, saves stock and filters, nothing kept", async ({
  context,
}) => {
  const api = await signedInAs(context, ["OWNER"]);
  let current = fan();
  api
    .on(`GET /v1/provider/branches/${BRANCH_ID}/offers`, () => ({
      status: 200,
      headers: NO_STORE,
      body: { items: [current], nextCursor: null },
    }))
    .on(`POST /v1/provider/offers/${current.id}/confirm`, (call) => {
      const { fields, stockStatus } = call.body as { fields: string[]; stockStatus?: string };
      const now = new Date().toISOString();
      current =
        fields[0] === "PRICE"
          ? fan({ version: 6, price: { ...current.price, confirmedAt: now, freshness: "FRESH" } })
          : fan({ ...current, version: 7, stock: { ...current.stock, status: stockStatus } });
      return { status: 200, headers: NO_STORE, body: current };
    });
  const [page, watch] = await openCatalog(context, CATALOG_PATH);

  await expect(page.getByRole("heading", { level: 1 })).toContainText("Jayanagar");
  const row = page.getByRole("row").filter({ hasText: "Ceiling fan" });
  await expect(row.getByText("₹2,499")).toBeVisible();
  await expect(row.getByText("Fans")).toBeVisible();
  await row.getByRole("button", { name: "Price still correct" }).click();
  await expect(catalogStatus(page)).toHaveText("Price confirmed for Ceiling fan.");
  await expect(row.getByText(/^Confirmed just now/)).toBeVisible();
  const [confirm] = api.callsTo("POST", `/v1/provider/offers/${current.id}/confirm`) as Call[];
  expect(confirm.headers["if-match"]).toBe('"5"');
  const priceKey = confirm.headers["idempotency-key"];
  expect(priceKey).toMatch(/\S{8,}/);
  expect(confirm.body).toEqual({ fields: ["PRICE"] });

  await row.getByLabel("Stock for Ceiling fan").selectOption("LOW_STOCK");
  await row.getByRole("button", { name: "Save stock" }).click();
  await expect(catalogStatus(page)).toHaveText("Stock saved for Ceiling fan.");
  const stock = api.callsTo("POST", `/v1/provider/offers/${current.id}/confirm`)[1];
  expect(stock.headers["if-match"]).toBe('"6"');
  expect(stock.headers["idempotency-key"]).not.toBe(priceKey);
  expect(stock.body).toEqual({ fields: ["STOCK"], stockStatus: "LOW_STOCK" });

  await page.getByText("Filters").click();
  await page.getByLabel("Status").selectOption("PUBLISHED");
  await page.getByLabel("Search by name, brand, model or SKU").fill(SEARCHED);
  await page.getByRole("button", { name: "Search" }).click();
  await expect(page).toHaveURL(/\?status=PUBLISHED$/);
  await expect.poll(() => watch.urls.some((url) => url.includes(`q=${SEARCHED}`))).toBe(true);
  await expect(row.locator("span", { hasText: /^Low stock$/ })).toBeVisible();
  await expectNothingKept(page, watch, [priceKey, stock.headers["idempotency-key"]]);
});

test("S-77: a catalog editor goes from the branches to the catalog, never the branch", async ({
  context,
}) => {
  const api = await signedInAs(context, ["CATALOG_EDITOR"]);
  api.on(`GET /v1/provider/branches/${BRANCH_ID}/offers`, () => ({
    status: 200,
    headers: NO_STORE,
    body: { items: [fan({ status: "DRAFT" })], nextCursor: null },
  }));
  const [page, watch] = await openCatalog(context, `/provider/b/${BUSINESS_ID}/branches`);

  await page.getByRole("link", { name: "Jayanagar" }).click();
  await expect(page).toHaveURL(new RegExp(`/branches/${BRANCH_ID}/catalog$`));
  // BUG-020: a catalog editor may publish; only a draft's creator waits for verification.
  await page.locator(".catalog-more summary").click();
  await expect(page.getByRole("button", { name: "Publish" })).toBeVisible();
  await expect(page.getByText(/ownership is verified/)).toHaveCount(0);
  await expect(page.getByRole("link", { name: "Back to branches" })).toBeVisible();
  await expectNothingKept(page, watch, []);
});

test("BUG-096: all of an item's card starts at the same distance from its edge", async ({
  context,
}) => {
  const api = await signedInAs(context, ["OWNER"]);
  api.on(`GET /v1/provider/branches/${BRANCH_ID}/offers`, () => ({
    status: 200,
    headers: NO_STORE,
    body: { items: [fan()], nextCursor: null },
  }));
  const [page] = await openCatalog(context, CATALOG_PATH);
  const card = page.locator("tbody tr");
  await expect(card).toHaveCount(1);
  for (const width of [360, 599]) {
    await page.setViewportSize({ width, height: 740 });
    const insets = await card.evaluate((row) =>
      [...row.children].map(
        (cell) =>
          cell.getBoundingClientRect().left -
          row.getBoundingClientRect().left +
          parseFloat(getComputedStyle(cell).paddingLeft),
      ),
    );
    expect(insets, `at ${width} px`).toEqual([16, 16, 16, 16]);
  }
});
