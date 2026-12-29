import AxeBuilder from "@axe-core/playwright";
import { BUSINESS_ID, pastTheWidth, signedInAs } from "./catalog-kit";
import { aClaimedListing, CLAIM } from "./form-kit";
import type { Call } from "./scripted-api";
import { expect, test, type Locator, type Page } from "./watched";
import { aBusiness, aClaimDraft } from "../src/components/provider/fixtures";

// ST-119 slice 7 (PROV-02.1, INV-04, DEC-105): while our team checks a claim, its claimant keeps
// what the listing should say; once verified, they find it in the profile's form and their Save
// publishes it. On the built site, at both widths.

const DRAFT = "/v1/provider/claims/claim-1/listing-draft";
const BUSINESS = `/v1/provider/businesses/${BUSINESS_ID}`;
const TITLE = "You wrote this while we checked your claim";

/** Three lines of a description at a phone's width. */
const THREE_LINES =
  "Groceries, rice and pulses, fresh coconuts and pooja items. Home delivery within Jayanagar.";

/** Whether some of the text lies outside the box, where a person must scroll to read it. */
const isCutOff = (field: Locator) =>
  field.evaluate((area) => area.scrollHeight > area.clientHeight);

async function expectReadable(page: Page) {
  for (const colorScheme of ["light", "dark"] as const) {
    await page.emulateMedia({ colorScheme });
    const { violations } = await new AxeBuilder({ page }).include("main").analyze();
    expect(violations.map(({ id, nodes }) => `${id}: ${nodes[0]!.html}`)).toEqual([]);
  }
  expect(await pastTheWidth(page)).toEqual([]);
}

test("a claimant keeps what the listing should say, and names its version the next time", async ({
  context,
}) => {
  const api = await signedInAs(context, []);
  let version = 0;
  const kept = (call: Call) => ({ keptAt: "2026-12-28T05:40:00Z", ...(call.body as object) });
  api
    .on("GET /v1/provider/claims/claim-1", () => ({ status: 200, body: aClaimedListing }))
    .on(`PUT ${DRAFT}`, (call) => ({ status: 200, body: { ...kept(call), version: ++version } }));
  const page = await context.newPage();
  await page.goto(CLAIM);
  const card = page.getByRole("region", { name: "Get your listing ready" });
  await expect(card.getByLabel("Description")).toHaveValue("Rice and pulses");
  await expectReadable(page);

  await card.getByLabel("Business name").fill("Lakshmi Stores & Provisions");
  await card.getByRole("button", { name: "Keep for later" }).click();
  await expect(card.getByRole("status")).toHaveText("Kept on 28 Dec 2026, 11:10 am");
  await card.getByLabel("Description").fill(THREE_LINES);
  expect(await isCutOff(card.getByLabel("Description"))).toBe(false);
  await expect(card.getByRole("status")).toHaveText("");
  await card.getByRole("button", { name: "Keep for later" }).click();
  await expect(card.getByRole("status")).toHaveText("Kept on 28 Dec 2026, 11:10 am");

  const calls = api.callsTo("PUT", DRAFT);
  expect(calls.map((call) => call.headers["if-match"])).toEqual([undefined, '"1"']);
  expect(calls[1]!.body).toEqual({
    displayName: "Lakshmi Stores & Provisions",
    description: THREE_LINES,
    website: "",
  });
});

test("the verified owner finds those words in the form, and their Save publishes them", async ({
  context,
}) => {
  const api = await signedInAs(context, ["OWNER"]);
  let business = aBusiness({ id: BUSINESS_ID, claimDraft: aClaimDraft() });
  api
    .on(`GET ${BUSINESS}`, () => ({ status: 200, body: business }))
    .on(`PATCH ${BUSINESS}`, (call) => {
      business = { ...business, ...(call.body as object), version: business.version + 1 };
      return { status: 200, body: business };
    })
    .on(`DELETE ${DRAFT}`, () => {
      business = { ...business, claimDraft: undefined };
      return { status: 204 };
    });
  const page = await context.newPage();
  await page.goto(`/provider/b/${BUSINESS_ID}/profile`);
  await expect(page.getByRole("region", { name: TITLE })).toBeVisible();
  await expect(page.getByLabel("Business name")).toHaveValue("Meera Boutique");
  await expectReadable(page);

  await page.getByRole("button", { name: "Save", exact: true }).click();
  await expect(page.getByText("Saved", { exact: true })).toBeVisible();
  await expect(page.getByRole("region", { name: TITLE })).toHaveCount(0);
  await expect.poll(() => api.callsTo("DELETE", DRAFT)).toHaveLength(1);
  expect(api.callsTo("PATCH", BUSINESS).map((call) => call.body)).toEqual([
    { displayName: "Meera Boutique", description: "Blouses, alterations and pickup" },
  ]);
  await page.reload();
  await expect(page.getByLabel("Business name")).toHaveValue("Meera Boutique");
  await expect(page.getByRole("region", { name: TITLE })).toHaveCount(0);
});
