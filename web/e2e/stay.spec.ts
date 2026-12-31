import AxeBuilder from "@axe-core/playwright";
import {
  BRANCH_ID,
  BUSINESS_ID,
  CATALOG_PATH,
  fan,
  openCatalog,
  pastTheWidth,
  signedInAs,
} from "./catalog-kit";
import { FANS_URL } from "./results-helpers";
import { ScriptedApi } from "./scripted-api";
import { expect, test, type Page } from "./watched";

// ST-114 (DEC-091) on the built site: a PG's owner adds a kind of room and a branch that shows only
// its area, and a customer finds it, with who can stay and never an address. The customer's profile
// and room are the stub API's, which wrongly sends the address; the other calls are scripted.

const PG = "/en/b/shop-8-0193b000-0000-7000-8000-0000000000e8";
const ROOM = `${PG}/o/tap-68-0193b000-0000-7000-8000-0000000f0068`;

const fact = (key: string, label: string, choices: Record<string, string> | null = null) => ({
  key,
  dataType: choices === null ? "BOOLEAN" : "ENUM",
  label,
  unit: null,
  isRequired: key === "stay_for" || key === "stay_sharing",
  isIdentity: false,
  ...(choices !== null && {
    enumOptions: Object.entries(choices).map(([value, label]) => ({ value, label })),
  }),
});
const pgs = {
  id: "category-1",
  name: "PG, hostels & co-living",
  kind: "SERVICE",
  ancestors: [],
  attributes: [
    fact("rental_address_proof", "Address proof"),
    fact("rental_id_proof", "ID proof"),
    { ...fact("rental_min", "Shortest stay"), dataType: "NUMBER" },
    fact("rental_min_period", "Shortest stay, counted in", {
      DAY: "Days",
      WEEK: "Weeks",
      MONTH: "Months",
    }),
    { ...fact("rental_deposit", "Deposit"), dataType: "TEXT" },
    { ...fact("rental_bring", "Anything else to bring"), dataType: "TEXT" },
    fact("stay_ac", "AC"),
    fact("stay_attached_bathroom", "Attached bathroom"),
    fact("stay_food", "Food"),
    fact("stay_for", "Who can stay", { WOMEN: "Women", MEN: "Men", ANYONE: "Anyone" }),
    fact("stay_housekeeping", "Housekeeping"),
    fact("stay_laundry", "Laundry"),
    fact("stay_sharing", "Sharing", {
      SINGLE: "Single",
      DOUBLE: "Double",
      TRIPLE: "Triple",
      FOUR_OR_MORE: "Four or more",
    }),
    fact("stay_wifi", "Wi-Fi"),
  ],
  profile: {
    allowedPriceTypes: ["FIXED", "STARTING_AT"],
    isStockTracked: false,
    areBatchesAllowed: false,
    isDirectoryOnly: false,
    isRestricted: false,
  },
};

async function expectAccessible(page: Page) {
  expect(await pastTheWidth(page)).toEqual([]);
  for (const colorScheme of ["light", "dark"] as const) {
    await page.emulateMedia({ colorScheme });
    const { violations } = await new AxeBuilder({ page }).analyze();
    expect(
      violations.map(({ id, nodes }) => `${id}: ${nodes.map((node) => node.html).join(" | ")}`),
      colorScheme,
    ).toEqual([]);
  }
}

/** The address and the point the stub API wrongly sends are nowhere, not even in the source. */
async function expectNoAddress(page: Page) {
  const source = await page.content();
  for (const secret of ["9th Block private", "12.9111", "77.5999"])
    expect(source).not.toContain(secret);
  await expect(page.getByText(/Directions/)).toHaveCount(0);
  await expect(page.getByText(/\bkm\b/)).toHaveCount(0);
}

test("an owner adds a double sharing room for women, by the month", async ({ context }) => {
  const api = await signedInAs(context, ["OWNER"]);
  api
    .on("GET /v1/categories/category-1", () => ({ status: 200, body: pgs }))
    .on(`GET /v1/provider/branches/${BRANCH_ID}/offers`, () => ({
      status: 200,
      body: { items: [], nextCursor: null },
    }))
    .on("POST /v1/provider/offers", () => ({
      status: 201,
      body: fan({ kind: "SERVICE", title: "Double sharing room", stock: null }),
    }));
  const [page] = await openCatalog(context, `${CATALOG_PATH}/new`);
  await page.getByRole("button", { name: "Choose PG, hostels & co-living" }).click();
  await expect(page.getByRole("heading", { level: 1 })).toHaveText("Add a room type");
  await page.getByLabel("Double", { exact: true }).check();
  await page.getByLabel("Women", { exact: true }).check();
  await page.getByLabel("Month", { exact: true }).check();
  await page.getByRole("textbox", { name: /^Rent \(₹\)/ }).fill("8500");
  await page.getByLabel("Food", { exact: true }).check();
  await page.getByLabel(/^ID proof/).check();
  await expect(page.getByRole("textbox", { name: /^Name \(Required\)/ })).toHaveValue(
    "Double sharing room",
  );
  await expect(page.getByText("Customers will see:")).toContainText("₹8,500 / month");
  await expectAccessible(page);

  await page.getByRole("button", { name: "Save and publish" }).click();

  await expect(page).toHaveURL(new RegExp(`${CATALOG_PATH}$`));
  const [create] = api.callsTo("POST", "/v1/provider/offers");
  expect(create?.body).toMatchObject({
    publish: true,
    newItem: { name: "Double sharing room" },
    priceAmount: 8500,
    priceUnit: "month",
    attributes: {
      stay_sharing: "DOUBLE",
      stay_for: "WOMEN",
      stay_food: true,
      rental_id_proof: true,
    },
  });
});

test("a PG's owner is asked what customers see of the address", async ({ context }) => {
  const api = await signedInAs(context, ["OWNER"]);
  api.on("GET /v1/categories/category-1", () => ({ status: 200, body: pgs }));
  const [page] = await openCatalog(context, `/provider/b/${BUSINESS_ID}/branches/new`);

  const choice = page.getByRole("group", { name: "What do customers see of your address?" });
  await expect(choice.getByRole("radio")).toHaveCount(2);
  await choice.getByLabel("Only the area. Choose this for a women's PG.").check();
  await expect(page.getByText(/Customers see your area, not this address/)).toBeVisible();
  await expectAccessible(page);
});

test("a PG's owner reads of rooms, not of products (BUG-054)", async ({ context }) => {
  const api = await signedInAs(context, ["OWNER"]);
  api
    .on("GET /v1/categories/category-1", () => ({ status: 200, body: pgs }))
    .on(`GET /v1/provider/branches/${BRANCH_ID}/offers`, () => ({
      status: 200,
      body: { items: [], nextCursor: null },
    }));
  const [page] = await openCatalog(context, CATALOG_PATH);

  await expect(page.getByRole("heading", { level: 1 })).toHaveText(/^Rooms: /);
  await expect(page).toHaveTitle(/^Rooms – /);
  await expect(page.getByText("No rooms here yet.")).toBeVisible();
  await expect(page.getByRole("link", { name: "Add your first room type" })).toBeVisible();
  await expect(page.locator("body")).not.toContainText(/product/i);
  await expectAccessible(page);
});

test("a customer reads a women-only PG's rooms, its area, and no address", async ({ page }) => {
  await new ScriptedApi().attach(page);
  await page.goto(PG);

  const rooms = page.getByRole("region", { name: "Rooms" });
  await expect(rooms.getByRole("listitem")).toHaveCount(2);
  await expect(rooms.getByRole("listitem").first()).toContainText("Women only");
  await expect(rooms).toContainText("₹8,500 / month");
  await expect(page.getByText("In Koramangala. Call for the address.")).toBeVisible();
  await expectNoAddress(page);
  await expectAccessible(page);
});

test("a customer reads a room: who can stay, what is included, and who runs it", async ({
  page,
}) => {
  await new ScriptedApi().attach(page);
  await page.goto(ROOM);

  const article = page.getByRole("article");
  for (const text of [
    "Women only",
    "₹8,500 / month",
    "for one person",
    "Staying here",
    "Two people share it",
    "Food",
    "Wi-Fi",
    "One month's rent",
    "Paid to the PG",
    "Run by",
    "Availability not recently confirmed",
  ])
    await expect(article).toContainText(text);
  await expect(page.getByRole("button", { name: /book|reserve|pay/i })).toHaveCount(0);
  await expectNoAddress(page);
  await expectAccessible(page);
});

test("a room in the results says who can stay, and to call for the address", async ({ page }) => {
  const confirmedAt = new Date().toISOString();
  const room = {
    resultKind: "EXACT_OFFER",
    group: "NAMED",
    source: "FIRST_PARTY",
    offerId: "0193b000-0000-7000-8000-0000000f1010",
    title: "Double sharing room",
    name: "Lakshmi Ladies PG",
    slug: "lakshmi-ladies-pg",
    localityName: "Koramangala",
    branchId: "0193b000-0000-7000-8000-0000000000e8",
    businessId: "b",
    locationType: "SERVICE_AREA_ONLY",
    coversYourArea: true,
    categories: [],
    price: { type: "FIXED", amount: 8500, unit: "month", confirmedAt, freshness: "FRESH" },
    rental: {
      state: "AVAILABLE",
      confirmedAt,
      minimum: 1,
      minimumPeriod: "MONTH",
      papers: ["ID_PROOF"],
      stay: { for: "WOMEN", included: ["FOOD", "WIFI"] },
    },
    isStay: true,
    isVerifiedProvider: true,
    managementStatus: "MANAGED",
  };
  const answer = {
    query: { interpretedLocation: null, didYouMean: null },
    location: { radiusKm: 5 },
    results: [room],
    nextCursor: null,
    notices: [],
  };
  await new ScriptedApi().on("GET /v1/search", () => ({ status: 200, body: answer })).attach(page);
  await page.goto(FANS_URL);

  const card = page.locator(".result").first();
  for (const text of [
    "Women only",
    "Food and Wi-Fi · At least 1 month · Bring ID proof",
    "Call for the address",
  ])
    await expect(card).toContainText(text);
  await expect(card).not.toContainText("Serves your area");
  await expectAccessible(page);
});
