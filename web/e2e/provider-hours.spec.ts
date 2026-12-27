import { ScriptedApi, signedIn, type Call } from "./scripted-api";
import { expect, test, type BrowserContext, type Page } from "./watched";

// ST-053 slice d (design §36.8 item 9): a branch's weekly hours and a holiday, and its live
// status, at a phone's width on the built site against the scripted API. Each answer carries a
// private address the pages must never draw, store, put in the URL or log (S-69).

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
  branchCount: 1,
  publishedBranchCount: 1,
  roles: ["OWNER"],
  permissions: ["business.profile.edit", "branch.profile.edit"],
  version: 1,
};

const summary = {
  id: BRANCH_ID,
  name: "Jayanagar",
  nameKn: null,
  status: "PUBLISHED",
  locationType: "STOREFRONT",
  localityName: "Jayanagar",
  version: 4,
  publishBlockers: [],
  hasHours: true,
  locationReview: null,
  liveStatus: null,
  privateAddress,
};

const monday = { scheduleKind: "OPENING", dayOfWeek: 1, opensAt: "09:00", closesAt: "18:00" };

const schedule = (extra: Record<string, unknown> = {}) => ({
  branchId: BRANCH_ID,
  name: "Jayanagar",
  nameKn: null,
  version: 4,
  regularHours: [monday],
  specialHours: [],
  liveStatus: null,
  liveStatusTag: "tag-1",
  isOpenNow: true,
  untilClosingEndsAt: new Date(Date.now() + 3 * 3_600_000).toISOString(),
  privateAddress,
  ...extra,
});

/** A date `days` after today in India, as the date inputs take it. */
function dateInIndia(days: number): string {
  const today = new Intl.DateTimeFormat("en-CA", { timeZone: "Asia/Kolkata" }).format(new Date());
  const date = new Date(`${today}T00:00:00Z`);
  date.setUTCDate(date.getUTCDate() + days);
  return date.toISOString().slice(0, 10);
}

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
      body: { items: [summary] },
    }))
    .on("GET /v1/provider/live-status-options", () => ({
      status: 200,
      body: { durationsHours: [1, 2, 4, 8, 12, 24], defaultHours: 4, maxHours: 24 },
    }));
  await api.attach(context);
  return api;
}

/** S-69: the private address is nowhere the page keeps or shows. */
async function expectNoPrivateAddress(page: Page, consoleLines: string[]) {
  const kept = await page.evaluate(() => ({
    text: document.documentElement.outerHTML,
    stored: JSON.stringify({ ...localStorage }) + JSON.stringify({ ...sessionStorage }),
    url: location.href,
  }));
  for (const secret of [PRIVATE_LINE, PRIVATE_PINCODE]) {
    expect(kept.text).not.toContain(secret);
    expect(kept.stored).not.toContain(secret);
    expect(kept.url).not.toContain(secret);
    expect(consoleLines.join("\n")).not.toContain(secret);
  }
}

test.use({ viewport: { width: 360, height: 740 } });

test("AC-d1, AC-d6: Monday copied to the weekdays and saved, then a holiday added", async ({
  context,
}) => {
  const api = await signedInOwner(context);
  let current = schedule();
  api
    .on(`GET /v1/provider/branches/${BRANCH_ID}/schedule`, () => ({ status: 200, body: current }))
    .on(`PUT /v1/provider/branches/${BRANCH_ID}/hours`, (call) => {
      const { regular } = call.body as { regular: unknown[] };
      current = schedule({ version: 5, regularHours: regular });
      return { status: 200, body: { ...current, id: BRANCH_ID, privateAddress } };
    })
    .on(`POST /v1/provider/branches/${BRANCH_ID}/special-hours`, (call) => {
      const row = { id: "special-1", ...(call.body as object) };
      current = schedule({ version: 6, regularHours: current.regularHours, specialHours: [row] });
      return { status: 201, body: row };
    });
  const page = await context.newPage();
  const consoleLines: string[] = [];
  page.on("console", (message) => consoleLines.push(message.text()));
  await page.goto(`/provider/b/${BUSINESS_ID}/branches/${BRANCH_ID}/hours`);

  await expect(page.getByRole("heading", { level: 1 })).toContainText("Jayanagar");
  await page.getByRole("button", { name: "Copy Monday to Tuesday–Friday" }).click();
  await page.getByRole("button", { name: "Save Opening hours" }).click();
  await expect(page.getByText("Saved").first()).toBeVisible();
  const [save] = api.callsTo("PUT", `/v1/provider/branches/${BRANCH_ID}/hours`) as Call[];
  expect(save.headers["if-match"]).toBe('"4"');
  const days = (save.body as { regular: { dayOfWeek: number }[] }).regular.map(
    (range) => range.dayOfWeek,
  );
  expect(days).toEqual([1, 2, 3, 4, 5]);

  const holiday = dateInIndia(3);
  await page.getByLabel("From", { exact: true }).fill(holiday);
  await page.getByLabel("To", { exact: true }).fill(holiday);
  await page.getByRole("radio", { name: "Closed" }).last().check();
  await page.getByRole("button", { name: "Add", exact: true }).click();
  await expect(page.getByText("Added to this branch.")).toBeVisible();
  const [add] = api.callsTo("POST", `/v1/provider/branches/${BRANCH_ID}/special-hours`) as Call[];
  expect(add.headers["idempotency-key"]).toMatch(/\S{8,}/);
  expect(add.body).toMatchObject({ dateFrom: holiday, dateTo: holiday, kind: "CLOSED" });
  // D-A1: the add moved the version, so the page read the schedule again for the next save.
  await expect(page.getByRole("button", { name: /^Delete / })).toBeVisible();
  await expectNoPrivateAddress(page, consoleLines);
});

test("AC-d9, AC-d11: Busy set for 4 hours with the tag read, then cleared", async ({ context }) => {
  const api = await signedInOwner(context);
  let current = schedule();
  api
    .on(`GET /v1/provider/branches/${BRANCH_ID}/schedule`, () => ({ status: 200, body: current }))
    .on(`PUT /v1/provider/branches/${BRANCH_ID}/live-status`, () => {
      const setAt = new Date().toISOString();
      const expiresAt = new Date(Date.now() + 4 * 3_600_000).toISOString();
      const liveStatus = { status: "BUSY", setAt, expiresAt, isCurrent: true };
      current = schedule({ liveStatus, liveStatusTag: "tag-2" });
      return { status: 200, body: { status: "BUSY", setAt, expiresAt, tag: "tag-2" } };
    })
    .on(`DELETE /v1/provider/branches/${BRANCH_ID}/live-status`, () => {
      current = schedule({ liveStatusTag: "tag-3" });
      return { status: 204 };
    });
  const page = await context.newPage();
  const consoleLines: string[] = [];
  page.on("console", (message) => consoleLines.push(message.text()));
  await page.goto(`/provider/b/${BUSINESS_ID}/branches/${BRANCH_ID}/status`);

  await expect(page.getByText("No live status set. Customers see your hours only.")).toBeVisible();
  await page.getByText("For how long").first().click();
  await expect(page.getByRole("radio", { name: /^4 hours/ })).toBeChecked();
  await page.getByRole("button", { name: "Busy" }).click();
  await expect(page.getByRole("button", { name: "Busy" })).toHaveAttribute("aria-pressed", "true");
  await expect(page.getByText(/^Showing: Busy, until/)).toBeVisible();
  const [set] = api.callsTo("PUT", `/v1/provider/branches/${BRANCH_ID}/live-status`) as Call[];
  expect(set.headers["if-match"]).toBe('"tag-1"');
  expect(set.headers["idempotency-key"]).toMatch(/\S{8,}/);
  expect(set.body).toEqual({ status: "BUSY", durationHours: 4 });

  await page.getByRole("button", { name: "Clear live status" }).click();
  await expect(page.getByText("Live status cleared.")).toBeVisible();
  const [clear] = api.callsTo("DELETE", `/v1/provider/branches/${BRANCH_ID}/live-status`) as Call[];
  expect(clear.headers["if-match"]).toBe('"tag-2"');
  // D-A3: a 204 names no tag, so the page read the schedule again.
  await expect(page.getByText("No live status set. Customers see your hours only.")).toBeVisible();
  await expectNoPrivateAddress(page, consoleLines);
});
