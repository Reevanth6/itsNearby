import AxeBuilder from "@axe-core/playwright";
import { ScriptedApi, signedIn } from "./scripted-api";
import { expect, test, type BrowserContext, type Page } from "./watched";
import { BRAND_NAME } from "../src/lib/brand";

// ST-081 slice 3 (design §7; UX-AD-03, UX-A11Y-01): an admin finds a business and suspends it, on
// the built site against the scripted API, and its owner then reads pages that take nothing. No
// phone number is ever in an address (security S-13).

const BUSINESS_ID = "0193b000-0000-7000-8000-0000000000b1";
const BRANCH_ID = "0193b000-0000-7000-8000-0000000000c1";
const PERSON_ID = "0193b000-0000-7000-8000-0000000000d1";
const WCAG = ["wcag2a", "wcag2aa", "wcag21a", "wcag21aa", "wcag22aa"];
const NOTE = "Two callers never got what they paid for.";

const statuses = (operational: string) => ({
  verification: "VERIFIED",
  publication: "PUBLISHED",
  operational,
  management: "MANAGED",
  isArchived: false,
});

const staffBusiness = (isSuspended: boolean) => ({
  id: BUSINESS_ID,
  name: "Lakshmi Stores and Home Appliances",
  previousNames: null,
  statuses: statuses(isSuspended ? "SUSPENDED" : "ACTIVE"),
  suspension: isSuspended ? { reasonCode: "FRAUD", note: NOTE, at: "2026-12-23T06:00:00Z" } : null,
  hasRenameWaiting: false,
  website: { current: null, previous: null, isWaiting: false },
  version: isSuspended ? 5 : 4,
  people: [
    {
      userId: PERSON_ID,
      maskedPhone: "+91XXXXXX3210",
      accountStatus: "ACTIVE",
      isOwner: true,
      isCreator: true,
    },
  ],
  branches: [
    {
      id: BRANCH_ID,
      name: "Jayanagar 4th Block",
      status: "PUBLISHED",
      locationType: "STOREFRONT",
      localityName: "Jayanagar",
      version: 2,
      openFlags: ["PHONE_CHANGE_LIMIT"],
      suspension: null,
    },
  ],
  history: isSuspended
    ? [
        {
          dimension: "OPERATIONAL",
          from: "ACTIVE",
          to: "SUSPENDED",
          reasonCode: "FRAUD",
          at: "2026-12-23T06:00:00Z",
        },
      ]
    : [],
});

const person = {
  id: PERSON_ID,
  maskedPhone: "+91XXXXXX3210",
  status: "ACTIVE",
  isStaff: false,
  createdAt: "2026-11-01T06:00:00Z",
  lock: null,
  businesses: [
    {
      id: BUSINESS_ID,
      name: "Lakshmi Stores and Home Appliances",
      operationalStatus: "ACTIVE",
      roles: ["OWNER"],
      isCreator: true,
      claimStatus: "APPROVED",
      isOwnerRoleMissing: false,
    },
  ],
};

const ok = (body: unknown) => () => ({ status: 200, body });

async function signedInApi(context: BrowserContext): Promise<ScriptedApi> {
  await context.addInitScript(() => localStorage.setItem("itsnearby.signedIn", "1"));
  const api = new ScriptedApi().on(
    "POST /v1/auth/token/refresh",
    ok({ ...signedIn("access-1"), isNewUser: false }),
  );
  await api.attach(context);
  return api;
}

async function asAdmin(context: BrowserContext): Promise<ScriptedApi> {
  const api = await signedInApi(context);
  let isSuspended = false;
  return api
    .on("GET /v1/me", ok({ roles: [{ role: "PLATFORM_ADMIN" }] }))
    .on(
      "GET /v1/admin/businesses",
      ok({
        items: [
          {
            id: BUSINESS_ID,
            name: staffBusiness(false).name,
            localityName: "Jayanagar",
            statuses: statuses("ACTIVE"),
          },
        ],
      }),
    )
    .on(`GET /v1/admin/businesses/${BUSINESS_ID}`, () => ({
      status: 200,
      body: staffBusiness(isSuspended),
    }))
    .on("POST /v1/admin/users/search", ok({ user: person }))
    .on(`GET /v1/admin/users/${PERSON_ID}`, ok(person))
    .on(
      "POST /v1/admin/auth/totp/step-up",
      ok({ stepUpToken: "grant-1", expiresAt: "2026-12-23T06:05:00Z" }),
    )
    .on(`POST /v1/admin/businesses/${BUSINESS_ID}/suspend`, () => {
      isSuspended = true;
      return { status: 200, body: { id: BUSINESS_ID, status: "SUSPENDED", version: 5 } };
    });
}

/** Nothing broken for assistive technology in either scheme, and no sideways scroll. */
async function expectSound(page: Page) {
  for (const colorScheme of ["light", "dark"] as const) {
    await page.emulateMedia({ colorScheme });
    const { violations } = await new AxeBuilder({ page }).withTags(WCAG).analyze();
    const broken = violations.map(
      ({ id, nodes }) => `${id}: ${nodes.map((node) => node.html).join(" | ")}`,
    );
    expect(broken, colorScheme).toEqual([]);
  }
  await page.emulateMedia({ colorScheme: "light" });
  // At its own width, and at 320 px (WCAG 1.4.10): fonts differ, so a page that only just fits here
  // is too wide elsewhere (CI, 2026-12-24).
  const own = page.viewportSize()!;
  for (const width of [own.width, 320]) {
    await page.setViewportSize({ ...own, width });
    const { scroll, client } = await page.evaluate(() => ({
      scroll: document.documentElement.scrollWidth,
      client: document.documentElement.clientWidth,
    }));
    expect(scroll, `${width} px`).toBeLessThanOrEqual(client);
  }
  await page.setViewportSize(own);
}

test("an admin finds a business, suspends it with a new code, and sees why it is", async ({
  context,
}) => {
  const api = await asAdmin(context);
  const page = await context.newPage();
  await page.goto("/admin/businesses");
  await page.getByLabel("Business name or id").fill("lakshmi");
  await page.keyboard.press("Enter");
  await expect(page.getByRole("status")).toHaveText("1 business found.");
  await expectSound(page);

  await page.getByRole("link", { name: /Lakshmi Stores/ }).click();
  await page.getByRole("button", { name: "Suspend this business" }).click();
  await expect(page.getByRole("heading", { name: "Suspend this business" })).toBeFocused();
  await expectSound(page);
  await page.getByLabel("Reason").selectOption("FRAUD");
  await page.getByLabel("Note for other staff (required)").fill(NOTE);
  await page.getByLabel("Code from your authenticator app").fill("123456");
  await page.getByRole("button", { name: "Suspend", exact: true }).click();

  const done = page.getByRole("status").filter({ hasText: "The business is suspended." });
  await expect(done).toBeFocused();
  await expect(page.getByText(NOTE)).toBeVisible();
  const lift = page.getByRole("button", { name: "Lift the suspension" });
  expect((await lift.boundingBox())!.height).toBeGreaterThanOrEqual(48);
  await expectSound(page);
  const [sent] = api.callsTo("POST", `/v1/admin/businesses/${BUSINESS_ID}/suspend`);
  expect(sent.headers["x-step-up-token"]).toBe("grant-1");
  expect(sent.headers["idempotency-key"]).toBeTruthy();
});

test("a moderator opens a shop's website, and stops showing it to customers", async ({
  context,
}) => {
  // ST-121 (design §8 item 4; DEC-107 items 5 and 6). The host is on two lines of the card.
  const url = "https://lakshmi-stores-and-home-appliances.example.in/jayanagar-4th-block/offers";
  const host = "lakshmi-stores-and-home-appliances.example.in";
  let isShown = true;
  const api = (await signedInApi(context))
    .on("GET /v1/me", ok({ roles: [{ role: "MODERATOR" }] }))
    .on(`GET /v1/admin/businesses/${BUSINESS_ID}`, () => ({
      status: 200,
      body: {
        ...staffBusiness(false),
        website: {
          current: isShown ? { url, host } : null,
          previous: isShown ? null : { url, endedAt: "2026-12-29T06:00:00Z" },
          isWaiting: true,
        },
      },
    }))
    .on(`POST /v1/admin/business-websites/${BUSINESS_ID}/removal`, () => {
      isShown = false;
      return { status: 200, body: { businessId: BUSINESS_ID, version: 5 } };
    });
  const page = await context.newPage();
  await page.goto(`/admin/businesses/${BUSINESS_ID}`);

  const card = page.getByRole("region", { name: "Website", exact: true });
  await expect(card.getByRole("link", { name: `Open it in a new tab (${host})` })).toHaveAttribute(
    "rel",
    "noopener noreferrer",
  );
  await expect(card.getByRole("link", { name: "A website waits for a check" })).toBeVisible();
  const stop = card.getByRole("button", { name: "Stop showing it" });
  expect((await stop.boundingBox())!.height).toBeGreaterThanOrEqual(48);
  await expectSound(page);

  await stop.click();
  await expect(card.getByRole("heading", { name: "Stop showing this website" })).toBeFocused();
  await expectSound(page);
  await card.getByLabel("Reason").selectOption("OTHER_BUSINESS");
  await card.getByLabel("Note for other staff (required)").fill("It opens another shop's page.");
  await card.getByRole("button", { name: "Stop showing it" }).click();

  const done = page.getByRole("status").filter({ hasText: "Customers no longer see the website." });
  await expect(done).toBeFocused();
  await expect(card.getByText("No website")).toBeVisible();
  await expect(card.getByText(/, until 29 Dec 2026/)).toBeVisible();
  await expect(card.getByRole("button")).toHaveCount(0);
  await expectSound(page);
  const [sent] = api.callsTo("POST", `/v1/admin/business-websites/${BUSINESS_ID}/removal`);
  expect(sent.body).toEqual({
    website: url,
    reasonCode: "OTHER_BUSINESS",
    note: "It opens another shop's page.",
  });
  expect(sent.headers["idempotency-key"]).toBeTruthy();
});

test("an admin finds a person, with the number in no address", async ({ context }) => {
  await asAdmin(context);
  const page = await context.newPage();
  const addresses: string[] = [];
  page.on("request", (request) => addresses.push(request.url()));
  await page.goto("/admin/users");
  await page.getByLabel("Mobile number").fill("98765 43210");
  await page.keyboard.press("Enter");
  await page.getByRole("link", { name: "+91XXXXXX3210" }).click();
  await expect(page.getByRole("heading", { level: 1 })).toHaveText("Person: +91XXXXXX3210");
  await page.getByRole("button", { name: "Lock this account" }).click();
  await expectSound(page);
  expect([...addresses, page.url()].filter((address) => /9876543210|98765/.test(address))).toEqual(
    [],
  );
});

// ST-122, DEC-109: a thief who holds the number passes a code or a call: neither opens it.
test("an account someone else was using opens with two proofs of its owner", async ({
  context,
}) => {
  const api = await asAdmin(context);
  const lock = { reasonCode: "ACCOUNT_COMPROMISED", note: NOTE, at: "2026-12-23T06:00:00Z" };
  api
    .on(`GET /v1/admin/users/${PERSON_ID}`, ok({ ...person, status: "LOCKED", lock }))
    .on(`POST /v1/admin/users/${PERSON_ID}/unlock`, ok({ id: PERSON_ID, status: "ACTIVE" }));
  const page = await context.newPage();
  await page.goto(`/admin/users/${PERSON_ID}`);
  await page.getByRole("button", { name: "Unlock this account" }).click();
  await page.getByLabel("Reason").selectOption("OWNER_CONFIRMED");
  await page.getByLabel("Note for other staff (required)").fill("The phone company wrote back.");
  await page.getByLabel("Code from your authenticator app").fill("123456");
  await page.getByRole("button", { name: "Unlock", exact: true }).click();
  await expect(page.getByText("Choose at least two. With fewer")).toBeVisible();
  await expectSound(page);

  await page.getByRole("checkbox", { name: /phone company/ }).check();
  await page.getByRole("checkbox", { name: /papers their business/ }).check();
  await page.getByRole("button", { name: "Unlock", exact: true }).click();
  await expect(
    page.getByRole("status").filter({ hasText: "The account is unlocked." }),
  ).toBeFocused();
  const [sent] = api.callsTo("POST", `/v1/admin/users/${PERSON_ID}/unlock`);
  expect(sent.body).toEqual({
    reasonCode: "OWNER_CONFIRMED",
    note: "The phone company wrote back.",
    proofs: ["OPERATOR_CONFIRMED", "CLAIM_EVIDENCE"],
  });
});

test("the owner of a suspended business reads their pages and can change nothing", async ({
  context,
}) => {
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
    operationalStatus: "SUSPENDED",
    operationalReasonCode: null,
    reopensOn: null,
    branchCount: 1,
    publishedBranchCount: 1,
    roles: ["OWNER"],
    permissions: ["business.profile.edit", "branch.profile.edit"],
    version: 5,
  };
  const branch = {
    id: BRANCH_ID,
    businessId: BUSINESS_ID,
    name: "Jayanagar 4th Block",
    nameKn: null,
    locationType: "STOREFRONT",
    status: "PUBLISHED",
    publicLocation: { lat: 12.93, lon: 77.58, addressText: "12, 11th Main Road" },
    localityId: "locality-1",
    locality: { id: "locality-1", name: "Jayanagar", nameKn: null },
    pincode: "560011",
    locationSource: "OWNER_GPS",
    locationAccuracyM: 12,
    isLocationApproximate: false,
    locationReview: null,
    privateAddress: null,
    serviceAreas: [],
    contacts: [],
    version: 2,
  };
  const api = await signedInApi(context);
  api
    .on("GET /v1/provider/businesses", ok({ items: [{ ...business, name: "Lakshmi Stores" }] }))
    .on(`GET /v1/provider/businesses/${BUSINESS_ID}`, ok(business))
    .on(`GET /v1/provider/businesses/${BUSINESS_ID}/branches`, ok({ items: [] }))
    .on(`GET /v1/provider/branches/${BRANCH_ID}`, ok(branch));
  // The page reads more than this test is about; "not found" keeps the session as it is.
  api.on(`GET /v1/provider/branches/${BRANCH_ID}/public-preview`, () => ({
    status: 404,
    body: { status: 404, code: "not_found" },
  }));
  const page = await context.newPage();
  await page.goto(`/provider/b/${BUSINESS_ID}/branches/${BRANCH_ID}`);

  await expect(page.getByRole("note")).toContainText(
    `${BRAND_NAME} has suspended this business. Customers can't see it. Contact support.`,
  );
  await expect(page.getByLabel("Branch name", { exact: true })).toBeDisabled();
  await expect(page.getByRole("button", { name: /^Save/ }).first()).toBeDisabled();
  await expect(page.getByRole("button", { name: "Publish branch" })).toHaveCount(0);
  await expect(page.getByRole("link", { name: "Hours and holidays" })).toBeVisible();
  await expect(page.getByText(/You were signed out/)).toHaveCount(0);
  await expectSound(page);
});
