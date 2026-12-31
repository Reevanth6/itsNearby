import AxeBuilder from "@axe-core/playwright";
import { BRANCH_ID, CATALOG_PATH, fan, openCatalog, pastTheWidth, signedInAs } from "./catalog-kit";
import { FANS_URL } from "./results-helpers";
import { ScriptedApi } from "./scripted-api";
import { expect, test, type Page } from "./watched";

// ST-110 (RENT-02, DEC-085) on the built site: an owner adds a rental, and a customer reads its
// rent and terms. The customer's page is the stub API's; the owner's calls are scripted.

const RENTAL_PATH =
  "/en/b/shop-7-0193b000-0000-7000-8000-0000000000e7/o/tap-67-0193b000-0000-7000-8000-0000000f0067";

const term = (key: string, dataType: string, label: string, more = {}) => ({
  key,
  dataType,
  label,
  unit: null,
  isRequired: false,
  isIdentity: false,
  ...more,
});
const rentals = {
  id: "category-1",
  name: "Self-drive rentals",
  kind: "SERVICE",
  ancestors: [{ id: "category-0", name: "Vehicles" }],
  attributes: [
    term("rental_address_proof", "BOOLEAN", "Address proof"),
    term("rental_bring", "TEXT", "Anything else to bring"),
    term("rental_deposit", "TEXT", "Deposit"),
    term("rental_driving_licence", "BOOLEAN", "Driving licence"),
    term("rental_id_proof", "BOOLEAN", "ID proof"),
    term("rental_min", "NUMBER", "Shortest rental"),
    term("rental_min_period", "ENUM", "Shortest rental, counted in", {
      enumOptions: ["Hours", "Days", "Weeks", "Months"].map((label) => ({
        value: label.toUpperCase().slice(0, -1),
        label,
      })),
    }),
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
  for (const colorScheme of ["light", "dark"] as const) {
    await page.emulateMedia({ colorScheme });
    const { violations } = await new AxeBuilder({ page }).analyze();
    expect(
      violations.map(({ id, nodes }) => `${id}: ${nodes.map((node) => node.html).join(" | ")}`),
      colorScheme,
    ).toEqual([]);
  }
}

test("an owner adds a scooter for rent by the day", async ({ context }) => {
  const api = await signedInAs(context, ["OWNER"]);
  api
    .on("GET /v1/categories/category-1", () => ({ status: 200, body: rentals }))
    .on(`GET /v1/provider/branches/${BRANCH_ID}/offers`, () => ({
      status: 200,
      body: { items: [], nextCursor: null },
    }))
    .on("POST /v1/provider/offers", () => ({
      status: 201,
      body: fan({ kind: "SERVICE", title: "Honda Activa 6G", stock: null }),
    }));
  const [page] = await openCatalog(context, `${CATALOG_PATH}/new`);
  await page.getByRole("button", { name: "Choose Self-drive rentals" }).click();
  await page.getByRole("textbox", { name: /^Name \(Required\)/ }).fill("Honda Activa 6G");
  await page.getByLabel("Day", { exact: true }).check();
  await page.getByRole("textbox", { name: /^Rent \(₹\)/ }).fill("400");
  await page.getByLabel("Shortest rental (optional)").fill("1");
  await page.getByLabel("Counted in").selectOption("DAY");
  await page.getByLabel("Deposit (optional)").fill("₹2,000, returned the same day");
  await page.getByLabel("Driving licence").check();
  await expect(page.getByText("Customers will see:")).toContainText("₹400 / day");
  expect(await pastTheWidth(page)).toEqual([]);
  await expectAccessible(page);

  await page.getByRole("button", { name: "Save and publish" }).click();

  await expect(page).toHaveURL(new RegExp(`${CATALOG_PATH}$`));
  const [create] = api.callsTo("POST", "/v1/provider/offers");
  expect(create?.body).toMatchObject({
    publish: true,
    priceAmount: 400,
    priceUnit: "day",
    attributes: {
      rental_min: 1,
      rental_min_period: "DAY",
      rental_deposit: "₹2,000, returned the same day",
      rental_driving_licence: true,
    },
  });
});

test("a customer reads the rent, the terms and who rents it", async ({ page }) => {
  await new ScriptedApi().attach(page);
  await page.goto(RENTAL_PATH);

  const article = page.getByRole("article");
  for (const text of ["₹400 / day", "2 days", "Paid to the shop", "Driving licence", "Rented by"])
    await expect(article).toContainText(text);
  // ST-111: said six days ago, so it isn't shown as available (INV-06, DEC-086).
  await expect(article).toContainText("Availability not recently confirmed");
  await expect(article).not.toContainText("Available now");
  // The provider's markup is text, and nothing runs.
  await expect(article).toContainText("Refunded");
  expect(await page.evaluate(() => "hacked" in window)).toBe(false);
  // Nothing is booked or paid here (INV-01).
  await expect(page.getByRole("button", { name: /book|reserve|pay/i })).toHaveCount(0);
  expect(await pastTheWidth(page)).toEqual([]);
  await expectAccessible(page);
});

test("an owner answers for a rental on the overview, then in the list (ST-111)", async ({
  context,
}) => {
  const api = await signedInAs(context, ["OWNER"]);
  const said = (state: string, version: number, more = {}) =>
    fan({
      kind: "SERVICE",
      title: "Honda Activa 6G",
      stock: null,
      version,
      availability: { state, availableFrom: null, confirmedAt: null, currentUntil: null, ...more },
    });
  const day = 86_400_000;
  const confirmedAt = new Date().toISOString();
  const currentUntil = new Date(Date.now() + 5 * day).toISOString();
  let current = said("NOT_CONFIRMED", 5);
  api
    .on("GET /v1/categories/category-1", () => ({ status: 200, body: rentals }))
    .on(`GET /v1/provider/branches/${BRANCH_ID}/offers`, () => ({
      status: 200,
      body: { items: [current], nextCursor: null },
    }))
    .on(`POST /v1/provider/offers/${String(current.id)}/confirm`, (call) => {
      const { availability } = call.body as { availability: string };
      const until = availability === "AVAILABLE" ? { currentUntil } : {};
      current = said(availability, current.version + 1, { confirmedAt, ...until });
      return { status: 200, body: current };
    });
  const [page] = await openCatalog(context, CATALOG_PATH.replace(/\/branches.*/, ""));
  await expect(page.getByRole("heading", { name: /Needs your attention/ })).toContainText("(1)");
  await expectAccessible(page);
  await page.getByRole("button", { name: "Available now" }).click();
  await expect(page.getByRole("heading", { name: /Needs your attention/ })).toContainText("(0)");

  await page.getByRole("link", { name: "See all items for rent" }).click();
  const available = page.getByRole("button", { name: "Available now" });
  await expect(available).toHaveAttribute("aria-pressed", "true");
  await expect(page.getByText(/Customers see it until/)).toBeVisible();
  await page.getByRole("button", { name: "From a date" }).click();
  expect(await pastTheWidth(page)).toEqual([]);
  await expectAccessible(page);
  await page.getByRole("button", { name: "Not available" }).click();
  await expect(page.getByText("Stays this way until you change it.")).toBeVisible();

  const confirms = api.callsTo("POST", `/v1/provider/offers/${String(current.id)}/confirm`);
  expect(confirms.map((call) => call.body)).toEqual([
    { fields: ["AVAILABILITY"], availability: "AVAILABLE" },
    { fields: ["AVAILABILITY"], availability: "UNAVAILABLE" },
  ]);
  expect(confirms.map((call) => call.headers["if-match"])).toEqual(['"5"', '"6"']);
});

test("a rental in the results says if it can be had and what to bring (ST-112)", async ({
  page,
}) => {
  const confirmedAt = new Date().toISOString();
  const card = (number: number, title: string, rental: object) => ({
    resultKind: "EXACT_OFFER",
    group: "NAMED",
    source: "FIRST_PARTY",
    offerId: `0193b000-0000-7000-8000-0000000f10${number}0`,
    title,
    name: "Koramangala Bikes",
    slug: "koramangala-bikes",
    localityName: "Koramangala",
    branchId: "0193b000-0000-7000-8000-0000000000e7",
    businessId: "b",
    locationType: "STOREFRONT",
    distanceKm: 0.6,
    categories: [],
    price: {
      type: "FIXED",
      amount: 400,
      unit: "day",
      currency: "INR",
      confirmedAt,
      freshness: "FRESH",
    },
    rental: { confirmedAt, papers: ["DRIVING_LICENCE", "ID_PROOF"], ...rental },
    isVerifiedProvider: true,
    managementStatus: "MANAGED",
  });
  const answer = {
    query: { interpretedLocation: null, didYouMean: null },
    location: { radiusKm: 5 },
    results: [
      card(1, "Honda Dio", { state: "UNAVAILABLE" }),
      card(2, "Honda Activa 6G", { state: "AVAILABLE", minimum: 1, minimumPeriod: "DAY" }),
    ],
    nextCursor: null,
    notices: [],
  };
  await new ScriptedApi().on("GET /v1/search", () => ({ status: 200, body: answer })).attach(page);
  await page.goto(FANS_URL);

  const cards = page.locator(".result");
  // DEC-088: one that isn't available keeps its place.
  await expect(cards.nth(0)).toContainText("Not available for now");
  await expect(cards.nth(1)).toContainText("Available now · Confirmed");
  await expect(cards.nth(1)).toContainText("At least 1 day · Bring a driving licence and ID proof");
  expect(await pastTheWidth(page)).toEqual([]);
  await expectAccessible(page);
});
