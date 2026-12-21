import { expect, test, type BrowserContext } from "@playwright/test";
import { ScriptedApi, signedIn, type Call } from "./scripted-api";

// ST-053 slice c1 (design §33.5): the branch list at a phone's width, and "Add branch" from a GPS
// fix, on the built site against the scripted API. The location is a faked one (security Q4: no
// real point in a trace).

const BUSINESS_ID = "0193b000-0000-7000-8000-0000000000b1";
const BRANCH_ID = "0193b000-0000-7000-8000-0000000000c1";
const SHOP = { latitude: 12.931_234_5, longitude: 77.581_234_5, accuracy: 12 };

const business = {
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
  branchCount: 2,
  publishedBranchCount: 1,
  roles: ["OWNER"],
  permissions: ["business.profile.edit", "branch.profile.edit"],
  version: 1,
};

const summary = (id: string, name: string, extra: Record<string, unknown> = {}) => ({
  id,
  name,
  nameKn: null,
  status: "PUBLISHED",
  locationType: "STOREFRONT",
  localityName: "Jayanagar",
  version: 2,
  publishBlockers: [],
  hasHours: true,
  locationReview: null,
  liveStatus: null,
  ...extra,
});

const created = {
  id: BRANCH_ID,
  businessId: BUSINESS_ID,
  name: "Jayanagar 4th Block",
  nameKn: null,
  locationType: "STOREFRONT",
  status: "DRAFT",
  publicLocation: { lat: SHOP.latitude, lon: SHOP.longitude, addressText: "12, 11th Main Road" },
  localityId: "locality-1",
  locality: { id: "locality-1", name: "Jayanagar", nameKn: null },
  pincode: "560011",
  locationSource: "OWNER_GPS",
  locationAccuracyM: 12,
  isLocationApproximate: false,
  locationReview: null,
  privateAddress: null,
  version: 1,
};

async function signedInOwner(context: BrowserContext): Promise<ScriptedApi> {
  await context.addInitScript(() => localStorage.setItem("itsnearby.signedIn", "1"));
  const api = new ScriptedApi()
    .on("POST /v1/auth/token/refresh", () => ({ status: 200, body: signedIn("access-1") }))
    .on("GET /v1/provider/businesses", () => ({
      status: 200,
      body: { items: [{ ...business, name: business.displayName, nameKn: null }] },
    }))
    .on(`GET /v1/provider/businesses/${BUSINESS_ID}`, () => ({ status: 200, body: business }))
    .on(`GET /v1/provider/businesses/${BUSINESS_ID}/branches`, () => ({
      status: 200,
      body: {
        items: [
          summary("b-1", "Jayanagar"),
          summary("b-2", "Koramangala Home Services and Repairs", {
            status: "DRAFT",
            locationType: "SERVICE_AREA_ONLY",
            publishBlockers: ["phone_missing"],
          }),
        ],
      },
    }))
    .on("GET /v1/localities", () => ({
      status: 200,
      body: {
        items: [
          {
            id: "locality-1",
            name: "Jayanagar",
            area: "South Bengaluru",
            centroid: { lat: 12.93, lon: 77.58 },
          },
        ],
      },
    }))
    .on("POST /v1/provider/branches", () => ({ status: 201, body: created }))
    .on(`GET /v1/provider/branches/${BRANCH_ID}`, () => ({ status: 200, body: created }));
  await api.attach(context);
  return api;
}

test.describe("the branch list at 360 px", () => {
  test.use({ viewport: { width: 360, height: 740 } });

  test("AC-c1: shows each branch as a card, with no sideways scroll", async ({ context }) => {
    await signedInOwner(context);
    const page = await context.newPage();
    await page.goto(`/provider/b/${BUSINESS_ID}/branches`);

    await expect(page.getByRole("heading", { level: 1, name: "Branches" })).toBeVisible();
    await expect(page.getByRole("link", { name: "Add branch" })).toBeVisible();
    const row = page.getByRole("row").filter({ hasText: "Koramangala" });
    await expect(row.getByRole("cell").nth(1)).toHaveText("Draft – not published");
    await expect(row.getByRole("cell").nth(4)).toHaveText("Not ready to publish");
    const widths = await page.evaluate(() => ({
      scroll: document.documentElement.scrollWidth,
      client: document.documentElement.clientWidth,
    }));
    expect(widths.scroll).toBeLessThanOrEqual(widths.client);
  });
});

test("AC-c2: an owner adds a shop from the phone's GPS, asked for only on the tap", async ({
  context,
}) => {
  const api = await signedInOwner(context);
  await context.grantPermissions(["geolocation"], { origin: "http://localhost:3100" });
  await context.setGeolocation(SHOP);
  const page = await context.newPage();
  const consoleLines: string[] = [];
  page.on("console", (message) => consoleLines.push(message.text()));
  await page.goto(`/provider/b/${BUSINESS_ID}/branches/new`);

  await page.getByLabel("Branch name", { exact: true }).fill("Jayanagar 4th Block");
  await page.getByLabel("Shop number, building and street").fill("12, 11th Main Road");
  await page.getByLabel("Pincode").fill("560011");
  await page.getByRole("searchbox", { name: "Search for an area" }).fill("Jaya");
  await page.getByRole("button", { name: /^Jayanagar/ }).click();
  await expect(page.getByText("Locality: Jayanagar")).toBeVisible();

  await page.getByRole("button", { name: "I'm at my shop now – use my location" }).click();
  await expect(page.getByText("Accurate to about 12 m")).toBeVisible();
  await page.getByRole("button", { name: "Add branch" }).click();

  await expect(page).toHaveURL(new RegExp(`/branches/${BRANCH_ID}$`));
  await expect(page.getByRole("heading", { level: 1 })).toHaveText("Jayanagar 4th Block");
  const [create] = api.callsTo("POST", "/v1/provider/branches") as Call[];
  expect(create.body).toEqual({
    businessId: BUSINESS_ID,
    name: "Jayanagar 4th Block",
    nameKn: null,
    locationType: "STOREFRONT",
    publicLocation: {
      source: "OWNER_GPS",
      addressText: "12, 11th Main Road",
      lat: SHOP.latitude,
      lon: SHOP.longitude,
      accuracyM: 12,
    },
    localityId: "locality-1",
    pincode: "560011",
  });
  expect(create.headers["idempotency-key"]).toMatch(/\S{8,}/);
  // Q4, S-64: the point is kept nowhere on the device, not even rounded: storage, the URL and
  // the console.
  const stored = await page.evaluate(() => JSON.stringify({ ...localStorage, ...sessionStorage }));
  for (const where of [stored, page.url(), ...consoleLines]) {
    expect(where).not.toContain(SHOP.latitude.toFixed(3));
    expect(where).not.toContain(SHOP.longitude.toFixed(3));
  }
});
