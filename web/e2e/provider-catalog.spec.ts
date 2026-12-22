import { expect, test, type BrowserContext, type Page } from "@playwright/test";
import { ScriptedApi, signedIn, type Call } from "./scripted-api";

// ST-053 slice e1 (design §38.10; AC-e4 to AC-e6; security S-75, S-77, S-78, S-82): a branch's
// catalog at a phone's width on the built site against the scripted API. 40.6b's list and 40.7
// carry a private address the page must never draw, store, put in the URL or log; the offers carry
// a SKU and a stock quantity, and the search a typed text, that may be drawn but never stored, put
// in the URL or logged. No request may reach 40.7 or the schedule (S-77), and every answer is
// no-store, as the API sends it (S-82).

const BUSINESS_ID = "0193b000-0000-7000-8000-0000000000b1";
const BRANCH_ID = "0193b000-0000-7000-8000-0000000000c1";
const PRIVATE_LINE = "14, 2nd Cross, Ejipura";
const PRIVATE_PINCODE = "560047";
const privateAddress = {
  line1: PRIVATE_LINE,
  line2: null,
  landmark: null,
  pincode: PRIVATE_PINCODE,
};
const SKU = "FAN-SKU-77";
const QUANTITY = 4321;
const SEARCHED = "hill-secret";
const NO_STORE = { "Cache-Control": "no-store" };

const business = (roles: string[]) => ({
  id: BUSINESS_ID,
  displayName: "Lakshmi Stores",
  displayNameKn: null,
  primaryCategoryId: "category-1",
  categoryIds: ["category-1"],
  description: null,
  website: null,
  verificationStatus: "VERIFIED",
  publicationStatus: "PUBLISHED",
  managementStatus: "MANAGED",
  operationalStatus: "ACTIVE",
  operationalReasonCode: null,
  reopensOn: null,
  branchCount: 1,
  publishedBranchCount: 1,
  roles,
  permissions: roles.includes("OWNER") ? ["business.profile.edit"] : [],
  version: 1,
});

const summary = {
  id: BRANCH_ID,
  name: "Jayanagar",
  nameKn: null,
  status: "PUBLISHED",
  locationType: "SERVICE_AREA_ONLY",
  localityName: "Jayanagar",
  version: 4,
  publishBlockers: [],
  hasHours: true,
  locationReview: null,
  liveStatus: null,
  privateAddress,
};

const daysAgo = (days: number) => new Date(Date.now() - days * 86_400_000).toISOString();

const fan = (extra: Record<string, unknown> = {}) => ({
  id: "0193b000-0000-7000-8000-0000000000d1",
  branchId: BRANCH_ID,
  businessId: BUSINESS_ID,
  catalogItemId: "0193b000-0000-7000-8000-0000000000e1",
  kind: "PRODUCT",
  categoryId: "category-1",
  title: "Ceiling fan",
  titleKn: null,
  titleOverride: null,
  titleOverrideKn: null,
  brand: "Breeze",
  model: "Hill 1200",
  gtin: null,
  attributes: {},
  description: null,
  descriptionKn: null,
  sku: SKU,
  status: "PUBLISHED",
  price: {
    type: "FIXED",
    amount: 2499,
    maxAmount: null,
    unit: null,
    unitKn: null,
    minHours: null,
    mrp: null,
    confirmedAt: daysAgo(10),
    freshness: "AGING",
  },
  stock: { status: "IN_STOCK", quantity: QUANTITY, confirmedAt: daysAgo(1), freshness: "FRESH" },
  serviceDetails: null,
  batches: [],
  validUntil: null,
  publishedAt: daysAgo(30),
  version: 5,
  createdAt: daysAgo(30),
  updatedAt: daysAgo(1),
  ...extra,
});

async function signedInAs(context: BrowserContext, roles: string[]): Promise<ScriptedApi> {
  await context.addInitScript(() => localStorage.setItem("itsnearby.signedIn", "1"));
  const owner = business(roles);
  const api = new ScriptedApi()
    .on("POST /v1/auth/token/refresh", () => ({ status: 200, body: signedIn("access-1") }))
    .on("GET /v1/provider/businesses", () => ({
      status: 200,
      body: { items: [{ ...owner, name: owner.displayName, nameKn: null }] },
    }))
    .on(`GET /v1/provider/businesses/${BUSINESS_ID}`, () => ({ status: 200, body: owner }))
    .on(`GET /v1/provider/businesses/${BUSINESS_ID}/branches`, () => ({
      status: 200,
      headers: NO_STORE,
      body: { items: [summary] },
    }))
    // Never asked for (S-77): here so a request would find the address, not a 401.
    .on(`GET /v1/provider/branches/${BRANCH_ID}`, () => ({
      status: 200,
      body: { ...summary, businessId: BUSINESS_ID, privateAddress },
    }))
    .on("GET /v1/categories/category-1", () => ({
      status: 200,
      body: {
        id: "category-1",
        name: "Fans",
        profile: { isDirectoryOnly: false, isRestricted: false, isStockTracked: true },
      },
    }));
  await api.attach(context);
  return api;
}

/** What the page logged, every URL it asked for, and each offers answer's Cache-Control. */
type Watch = { consoleLines: string[]; urls: string[]; offerCaching: string[] };

async function openCatalog(context: BrowserContext, path: string): Promise<[Page, Watch]> {
  const page = await context.newPage();
  const watch: Watch = { consoleLines: [], urls: [], offerCaching: [] };
  page.on("console", (message) => watch.consoleLines.push(message.text()));
  page.on("request", (request) => watch.urls.push(request.url()));
  page.on("response", (response) => {
    if (
      new URL(response.url()).pathname.includes("/offers") &&
      response.request().method() !== "OPTIONS"
    )
      watch.offerCaching.push(response.headers()["cache-control"] ?? "");
  });
  await page.goto(path);
  return [page, watch];
}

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
  const branch = `/v1/provider/branches/${BRANCH_ID}`;
  const reads = watch.urls.map((url) => new URL(url).pathname);
  expect(reads.filter((path) => path === branch || path === `${branch}/schedule`)).toEqual([]);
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
  const path = `/provider/b/${BUSINESS_ID}/branches/${BRANCH_ID}/catalog`;
  const [page, watch] = await openCatalog(context, path);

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
  await expect(page.getByText(/Only the business owner can publish/)).toBeVisible();
  await expect(page.getByRole("link", { name: "Back to branches" })).toBeVisible();
  await expectNothingKept(page, watch, []);
});
