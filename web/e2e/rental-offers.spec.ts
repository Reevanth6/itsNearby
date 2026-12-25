import AxeBuilder from "@axe-core/playwright";
import { expect, test, type Page } from "@playwright/test";
import { BRANCH_ID, CATALOG_PATH, fan, openCatalog, pastTheWidth, signedInAs } from "./catalog-kit";
import { ScriptedApi } from "./scripted-api";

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
  // The provider's markup is text, and nothing runs.
  await expect(article).toContainText("Refunded");
  expect(await page.evaluate(() => "hacked" in window)).toBe(false);
  // Nothing is booked or paid here (INV-01).
  await expect(page.getByRole("button", { name: /book|reserve|pay/i })).toHaveCount(0);
  expect(await pastTheWidth(page)).toEqual([]);
  await expectAccessible(page);
});
