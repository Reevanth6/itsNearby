import AxeBuilder from "@axe-core/playwright";
import { expect, test, type BrowserContext, type Page } from "@playwright/test";
import { BRANCH_ID, BUSINESS_ID, openCatalog, pastTheWidth, signedInAs } from "./catalog-kit";
import { ScriptedApi, signedIn } from "./scripted-api";
import { aReportCase, aReportSummary } from "../src/components/admin/reports/fixtures";
import { aShopReport } from "../src/components/provider/today/shop-report-fixtures";

// ST-071 (DEC-093) on the built site: a customer reports what is wrong, its owner answers, and
// staff have what is left. The shop and the item are the stub API's; the other calls are scripted.

const SHOP_ID = "0193b000-0000-7000-8000-0000000000aa";
const SHOP = `/en/b/sharma-hardware-${SHOP_ID}`;
const ITEM = `${SHOP}/o/tap-5-0193b000-0000-7000-8000-0000000f0005`;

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

test("a customer reports a shop's phone number, and nothing sent leads to them", async ({
  context,
}) => {
  // Signed in, and known by the id that signing in uses: neither may go with a report.
  await context.addInitScript(() => {
    localStorage.setItem("itsnearby.signedIn", "1");
    localStorage.setItem("itsnearby.deviceId", "the-sign-in-device");
  });
  const api = new ScriptedApi()
    .on("POST /v1/auth/token/refresh", () => ({ status: 200, body: signedIn("access-1") }))
    .on("POST /v1/reports", () => ({ status: 202, body: { isShopAsked: true } }));
  await api.attach(context);
  const page = await context.newPage();
  await page.goto(SHOP);
  await page.getByRole("link", { name: "Report wrong info" }).click();
  await expect(page.getByRole("heading", { level: 1 })).toHaveText("What is wrong?");
  await page.getByLabel("The phone number").check();
  await page.getByLabel("What should it be? (optional)").fill("98450 12345");
  await expectAccessible(page);

  await page.getByRole("button", { name: "Send report" }).click();

  await expect(page.getByRole("heading", { name: "Thank you" })).toBeFocused();
  await expect(page.getByText("We asked the shop to check its phone number.")).toBeVisible();
  await expectAccessible(page);
  const [sent] = api.callsTo("POST", "/v1/reports");
  expect(sent?.body).toEqual({
    branchId: SHOP_ID,
    reason: "WRONG_PHONE",
    details: "98450 12345",
  });
  expect(sent?.headers).not.toHaveProperty("authorization");
  expect(sent?.headers).not.toHaveProperty("cookie");
  expect(sent?.headers["x-device-id"]).toMatch(/^[0-9a-f-]{36}$/);
  await page.getByRole("link", { name: /^Back to/ }).click();
  await expect(page).toHaveURL(new RegExp(`${SHOP}$`));
});

test("a possible fraud about an item needs words, and only the team hears of it", async ({
  page,
}) => {
  const api = new ScriptedApi().on("POST /v1/reports", () => ({
    status: 202,
    body: { isShopAsked: false },
  }));
  await api.attach(page);
  await page.goto(ITEM);
  await page.getByRole("link", { name: "Report wrong info" }).click();
  await page.getByLabel("This may be a fraud").check();
  await expect(page.getByText("Only our team reads this. The shop isn’t told.")).toBeVisible();
  await page.getByRole("button", { name: "Send report" }).click();
  await expect(page.getByLabel("What happened?")).toBeFocused();
  expect(api.callsTo("POST", "/v1/reports")).toHaveLength(0);

  await page.getByLabel("What happened?").fill("They took money and never came.");
  await page.getByRole("button", { name: "Send report" }).click();

  await expect(page.getByText("Our team looks at it.")).toBeVisible();
  expect(api.callsTo("POST", "/v1/reports")[0]?.body).toMatchObject({
    offerId: "0193b000-0000-7000-8000-0000000f0005",
    reason: "SUSPICIOUS_BEHAVIOR",
  });
});

test("an owner answers what customers say, first in what needs attention", async ({ context }) => {
  const api = await signedInAs(context, ["OWNER"]);
  let items = [
    aShopReport({ branchId: BRANCH_ID, answerBy: new Date(Date.now() + 86_400_000).toISOString() }),
  ];
  api
    .on("GET /v1/provider/reports", () => ({ status: 200, body: { items } }))
    .on("POST /v1/provider/reports/report-1/response", () => {
      items = [];
      return { status: 204 };
    })
    .on(`GET /v1/provider/branches/${BRANCH_ID}/offers`, () => ({
      status: 200,
      body: { items: [], nextCursor: null },
    }));
  const [page] = await openCatalog(context, `/provider/b/${BUSINESS_ID}`);
  await expect(page.getByText("Customers say the phone number is wrong")).toBeVisible();
  await expect(page.getByText("+91 98450 12340")).toBeVisible();
  await expect(page.getByRole("link", { name: "Change the phone number" })).toHaveAttribute(
    "href",
    `/provider/b/${BUSINESS_ID}/branches/${BRANCH_ID}#branch-contacts`,
  );
  await expectAccessible(page);

  await page.getByRole("button", { name: "I have fixed it" }).click();

  await expect(page.getByText("Your answer is sent.")).toBeVisible();
  await expect(page.getByText("Customers say the phone number is wrong")).toHaveCount(0);
  const [answered] = api.callsTo("POST", "/v1/provider/reports/report-1/response");
  expect([answered?.body, answered?.headers["if-match"]]).toEqual([{ answer: "FIXED" }, '"3"']);
});

async function asModerator(context: BrowserContext, api: ScriptedApi): Promise<Page> {
  await context.addInitScript(() => localStorage.setItem("itsnearby.signedIn", "1"));
  await api
    .on("POST /v1/auth/token/refresh", () => ({ status: 200, body: signedIn("access-1") }))
    .attach(context);
  return context.newPage();
}

test("staff see what needs them and why, and close a case", async ({ context }) => {
  const fraud = aReportSummary({
    id: "case-2",
    businessName: "Quick Gas Repair",
    reason: "SUSPICIOUS_BEHAVIOR",
    why: "STAFF_ONLY",
    people: 1,
    isOverdue: true,
  });
  let current = aReportCase();
  const api = new ScriptedApi()
    .on("GET /v1/admin/reports", () => ({
      status: 200,
      body: { items: [fraud, aReportSummary()], nextCursor: null },
    }))
    .on("GET /v1/admin/reports/counts", () => ({ status: 200, body: { staff: 2, shop: 5 } }))
    .on("GET /v1/admin/reports/case-1", () => ({ status: 200, body: current }))
    .on("POST /v1/admin/reports/case-1/decision", () => {
      const closedAt = new Date().toISOString();
      current = aReportCase(
        { canAskShop: false },
        { outcome: "FIXED", closedAt, why: null, version: 5 },
      );
      return { status: 200, body: current };
    });
  const page = await asModerator(context, api);
  await page.goto("/admin");
  await page
    .getByRole("navigation", { name: "Staff pages" })
    .getByRole("link", { name: "Reports" })
    .click();
  await expect(page.getByRole("button", { name: "Needs you (2)" })).toBeVisible();
  await expect(page.getByText("Only you see it: the shop isn't told")).toBeVisible();
  await expectAccessible(page);

  await page.getByRole("link", { name: "Phone number" }).click();

  await expect(page.getByText("“It should be 98450 12345”")).toBeVisible();
  await expectAccessible(page);
  await page.getByLabel("The shop fixed it").check();
  await page.getByRole("button", { name: "Close the report" }).click();
  await expect(page.getByText("The report is closed.")).toBeFocused();
  const [decided] = api.callsTo("POST", "/v1/admin/reports/case-1/decision");
  expect([decided?.body, decided?.headers["if-match"]]).toEqual([
    { outcome: "FIXED", note: "" },
    '"4"',
  ]);
});
