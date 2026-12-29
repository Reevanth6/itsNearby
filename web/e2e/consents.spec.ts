import AxeBuilder from "@axe-core/playwright";
import { BRANCH_ID, BUSINESS_ID, pastTheWidth, signedInAs } from "./catalog-kit";
import { ScriptedApi, signedIn, untilCallCounted } from "./scripted-api";
import { expect, test, type Page } from "./watched";
import { summaryItem } from "../src/components/admin/verification/fixtures";

// BUG-038 (ID-02.0, DEC-006, LEG-04): new Terms came while people were signed in. The API
// refuses their calls until they accept, and each page asks them and goes on.

const OVERVIEW = `/provider/b/${BUSINESS_ID}`;
const shopId = "0193b000-0000-7000-8000-0000000000aa";
const PHONE = "+919900000001";

const sheet = (page: Page) => page.getByRole("dialog", { name: "Accept our terms to continue" });

async function accept(page: Page) {
  await sheet(page)
    .getByRole("checkbox", { name: /Terms of Use/ })
    .check();
  await sheet(page).getByRole("checkbox", { name: "I am 18 or older" }).check();
  await sheet(page).getByRole("button", { name: "Continue" }).click();
}

test("an owner accepts the new terms, and their page opens", async ({ context }) => {
  const api = (await signedInAs(context, ["OWNER"])).needingConsents("/v1/provider/");
  const page = await context.newPage();
  await page.goto(`${OVERVIEW}/branches`);
  await expect(sheet(page)).toBeVisible();
  await expect(page.getByText("We can't find this page")).toHaveCount(0);

  await accept(page);

  await expect(page.getByRole("link", { name: "Jayanagar" }).first()).toBeVisible();
  await expect(sheet(page)).toHaveCount(0);
  const [put] = api.callsTo("PUT", "/v1/me/consents");
  expect(put.body).toEqual({
    consents: ["TERMS", "PRIVACY", "AGE_18_PLUS"].map((type) => ({
      type,
      granted: true,
      policyVersion: "2026-11",
    })),
  });
});

test("an owner who puts it off is asked again when they try again", async ({ context }) => {
  (await signedInAs(context, ["OWNER"])).needingConsents("/v1/provider/");
  const page = await context.newPage();
  await page.goto(`${OVERVIEW}/branches`);
  await expect(sheet(page)).toBeVisible();

  await page.keyboard.press("Escape");
  await expect(sheet(page)).toHaveCount(0);
  await page.getByRole("button", { name: "Try again" }).click();

  await expect(sheet(page)).toBeVisible();
});

test("a save that is refused keeps what was typed", async ({ context }) => {
  const api = await signedInAs(context, ["OWNER"]);
  const page = await context.newPage();
  await page.goto(`${OVERVIEW}/profile`);
  const about = page.getByLabel(/Description/);
  await about.fill("Fans, wires and switches");
  api.needingConsents("/v1/provider/");

  await page.getByRole("button", { name: "Save" }).first().click();
  await accept(page);

  await expect(sheet(page)).toHaveCount(0);
  await expect(about).toHaveValue("Fans, wires and switches");
  await expect(page.getByText("This didn't go through yet. Try again.")).toBeVisible();
});

test("staff accept them over their queue", async ({ context }) => {
  await context.addInitScript(() => localStorage.setItem("itsnearby.signedIn", "1"));
  await new ScriptedApi()
    .on("POST /v1/auth/token/refresh", () => ({ status: 200, body: signedIn("access-1") }))
    .on("GET /v1/admin/verification/summary", () => ({ status: 200, body: { queues: [] } }))
    .on("GET /v1/admin/verification/cases", () => ({
      status: 200,
      body: { items: [summaryItem], nextCursor: null },
    }))
    .needingConsents("/v1/admin/")
    .attach(context);
  const page = await context.newPage();
  await page.goto("/admin/verification");

  await accept(page);

  await expect(page.getByRole("link", { name: summaryItem.businessName }).first()).toBeVisible();
});

test("a customer who is signed in accepts them to call, with no new code", async ({ page }) => {
  await page.context().addInitScript(() => localStorage.setItem("itsnearby.signedIn", "1"));
  let hasConsents = false;
  const api = new ScriptedApi()
    .on("POST /v1/auth/token/refresh", () => ({ status: 200, body: signedIn("access-1") }))
    .on("PUT /v1/me/consents", () => {
      hasConsents = true;
      return { status: 200, body: {} };
    })
    // The API answers them as a guest until then (ADR-12).
    .on(`GET /v1/branches/${shopId}`, () => ({
      status: 200,
      body: {
        id: shopId,
        slug: "sharma-hardware",
        name: "Sharma Hardware",
        locationType: "STOREFRONT",
        contacts: hasConsents ? [{ kind: "PHONE", value: PHONE, isPrimary: true }] : [],
        contactAccess: hasConsents ? "AVAILABLE" : "SIGN_IN_REQUIRED",
        directionsAvailable: hasConsents,
      },
    }))
    .on("POST /v1/events/contact-click", () => ({ status: 204 }));
  await api.attach(page);
  await page.goto(`/en/b/sharma-hardware-${shopId}`);
  await expect.poll(() => api.callsTo("GET", `/v1/branches/${shopId}`).length).toBe(1);

  await page.getByRole("link", { name: "Sign in to call Sharma Hardware" }).click();
  await untilCallCounted(page, () => accept(page));

  const call = page.getByRole("link", { name: "Call Sharma Hardware" });
  await expect(call).toHaveAttribute("href", `tel:${PHONE}`);
  await expect.poll(() => api.callsTo("POST", "/v1/events/contact-click").length).toBe(1);
  expect(api.callsTo("POST", "/v1/auth/otp/challenges")).toHaveLength(0);
});

test("axe finds nothing on the question, which fits 320 px", async ({ context }) => {
  (await signedInAs(context, ["OWNER"])).needingConsents("/v1/provider/");
  const page = await context.newPage();
  await page.setViewportSize({ width: 320, height: 640 });
  await page.goto(`${OVERVIEW}/branches/${BRANCH_ID}/hours`);
  await expect(sheet(page)).toBeVisible();
  await sheet(page).getByRole("button", { name: "Continue" }).click();
  const terms = sheet(page).getByRole("checkbox", { name: /Terms of Use/ });
  await expect(terms).toBeFocused();
  await expect(terms).toHaveAccessibleDescription(/^Accept the Terms of Use/);
  await expect(sheet(page).getByText(/^Accept the Terms of Use/)).toBeVisible();

  expect(await pastTheWidth(page)).toEqual([]);
  for (const colorScheme of ["light", "dark"] as const) {
    await page.emulateMedia({ colorScheme });
    const { violations } = await new AxeBuilder({ page }).analyze();
    expect(
      violations.map(({ id, nodes }) => `${id}: ${nodes[0].html}`),
      colorScheme,
    ).toEqual([]);
  }
});
