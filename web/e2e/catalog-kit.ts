import type { BrowserContext, Page } from "@playwright/test";
import { ScriptedApi, signedIn } from "./scripted-api";

// What the catalog's end-to-end tests share (ST-053 slices e1 and e2): a business with one branch
// whose list carries a private address, a fan whose SKU and stock quantity may be drawn but never
// kept, and the scripted API behind them. The branch's own read (40.7) answers with the address,
// so a request for it would find it rather than a 401 (S-77).

export const BUSINESS_ID = "0193b000-0000-7000-8000-0000000000b1";
export const BRANCH_ID = "0193b000-0000-7000-8000-0000000000c1";
export const PRIVATE_LINE = "14, 2nd Cross, Ejipura";
export const PRIVATE_PINCODE = "560047";
const privateAddress = {
  line1: PRIVATE_LINE,
  line2: null,
  landmark: null,
  pincode: PRIVATE_PINCODE,
};
export const SKU = "FAN-SKU-77";
/** Six digits: four stood by chance in the name of one of the site's own files. */
export const QUANTITY = 654321;
export const NO_STORE = { "Cache-Control": "no-store" };
export const CATALOG_PATH = `/provider/b/${BUSINESS_ID}/branches/${BRANCH_ID}/catalog`;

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

export const summary = {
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

/** API-60.2's Fans: a stock-tracked product leaf with no details to fill in. */
const fans = {
  id: "category-1",
  name: "Fans",
  kind: "PRODUCT",
  ancestors: [{ id: "category-0", name: "Home appliances" }],
  attributes: [],
  profile: {
    allowedPriceTypes: ["FIXED", "STARTING_AT", "QUOTE"],
    isStockTracked: true,
    areBatchesAllowed: false,
    isDirectoryOnly: false,
    isRestricted: false,
  },
};

const daysAgo = (days: number) => new Date(Date.now() - days * 86_400_000).toISOString();

export const fan = (extra: Record<string, unknown> = {}) => ({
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

export async function signedInAs(context: BrowserContext, roles: string[]): Promise<ScriptedApi> {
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
    .on("GET /v1/categories/category-1", () => ({ status: 200, body: fans }))
    // A leaf: no category under Fans.
    .on("GET /v1/categories", () => ({ status: 200, body: { items: [] } }));
  await api.attach(context);
  return api;
}

/** What the page logged, every URL it asked for, and each offers answer's Cache-Control. */
export type Watch = { consoleLines: string[]; urls: string[]; offerCaching: string[] };

export async function openCatalog(context: BrowserContext, path: string): Promise<[Page, Watch]> {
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

/** S-77: neither the branch (40.7) nor its schedule was asked for. */
export function branchReadsOf(watch: Watch): string[] {
  const branch = `/v1/provider/branches/${BRANCH_ID}`;
  return watch.urls
    .map((url) => new URL(url).pathname)
    .filter((path) => path === branch || path === `${branch}/schedule`);
}

/**
 * Each element that reaches past the page's width, named so a failure says which. One inside a
 * clipped box (a table's visually hidden header row below 600 px) is never seen, so it is skipped.
 */
export function pastTheWidth(page: Page) {
  return page.evaluate(() => {
    const width = document.documentElement.clientWidth;
    const isClipped = (element: Element) => {
      for (let at: Element | null = element; at !== null; at = at.parentElement)
        if (getComputedStyle(at).clipPath !== "none") return true;
      return false;
    };
    return [...document.querySelectorAll("body *")]
      .filter((element) => element.getBoundingClientRect().right > width + 0.5)
      .filter((element) => !isClipped(element))
      .map(
        (element) =>
          `${element.tagName}.${element.className}: ${element.textContent?.slice(0, 40)}`,
      );
  });
}

/**
 * Each sentence whose words and name are boxes of their own in a flex or grid box: the space
 * between them is lost ("ChooseFans", BUG-056), or they stand in two columns (BUG-061).
 */
export function splitSentences(page: Page) {
  return page.evaluate(() => {
    const hasWords = (node: Node) =>
      node.nodeType === Node.TEXT_NODE && node.textContent?.trim() !== "";
    return [...document.querySelectorAll("bdi")]
      .map((name) => name.parentElement!)
      .filter((around) => /flex|grid/.test(getComputedStyle(around).display))
      .filter((around) => [...around.childNodes].some(hasWords))
      .map((around) => around.textContent);
  });
}
