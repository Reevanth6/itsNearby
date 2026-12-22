import { expect, test, type Page } from "@playwright/test";
import {
  BRANCH_ID,
  BUSINESS_ID,
  branchReadsOf,
  CATALOG_PATH,
  fan,
  NO_STORE,
  openCatalog,
  QUANTITY,
  signedInAs,
  SKU,
  summary,
  type Watch,
} from "./catalog-kit";
import { signedIn, type Call } from "./scripted-api";

// ST-053 slice e3a (design §43.11; S-82, S-102, S-105, S-110; D-E3; E3-UX4, E3-UX18): an owner
// edits a product at a phone's width on the built site against the scripted API. The list's title
// opens the editor; the first Save meets a newer version (412), the page re-reads, keeps the name
// typed and takes the price saved elsewhere, and the second Save goes at the new version. The SKU,
// the quantity and the typed name are in no URL, `history.state`, storage, console or
// `document.title`; no request reaches 40.7 or the schedule, for an owner and a catalog editor.

const OFFER = fan();
/** The fixture's offer, whose name override the edit sets. */
type Offer = Omit<typeof OFFER, "titleOverride"> & { titleOverride: string | null };
const OFFER_PATH = `/v1/provider/offers/${OFFER.id}`;
const TYPED = "Breeze edit-secret fan";

test.use({ viewport: { width: 360, height: 740 } });

/** S-82, S-110: the SKU, the quantity and what was typed are kept nowhere outside the page. */
async function expectNothingKept(page: Page, watch: Watch) {
  const kept = await page.evaluate(() => ({
    url: location.href,
    history: JSON.stringify(history.state),
    stored: JSON.stringify({ ...localStorage }) + JSON.stringify({ ...sessionStorage }),
    title: document.title,
  }));
  for (const secret of [SKU, String(QUANTITY), TYPED]) {
    expect(kept.url).not.toContain(secret);
    expect(kept.history).not.toContain(secret);
    expect(kept.stored).not.toContain(secret);
    expect(kept.title).not.toContain(secret);
    expect(watch.consoleLines.join("\n")).not.toContain(secret);
    // S-101, S-114: no request carries them in its URL either; they go in bodies only.
    expect(watch.urls.filter((url) => decodeURIComponent(url).includes(secret))).toEqual([]);
  }
  // No-store on the offer reads is the API's, proven in `OfferApiTests.cs`: the scripted API sets
  // the header itself, so a check here could not fail (S-114).
  expect(branchReadsOf(watch)).toEqual([]);
}

/** The offer read, and every PATCH answered: a 412 first, then the saved offer. */
function scriptEdit(api: Awaited<ReturnType<typeof signedInAs>>) {
  let current: Offer = OFFER;
  let patches = 0;
  api
    .on(`GET /v1/provider/branches/${BRANCH_ID}/offers`, () => ({
      status: 200,
      headers: NO_STORE,
      body: { items: [current], nextCursor: null },
    }))
    .on(`GET ${OFFER_PATH}`, () => ({ status: 200, headers: NO_STORE, body: current }))
    .on(`PATCH ${OFFER_PATH}`, (call) => {
      patches += 1;
      if (patches === 1) {
        // Someone else saved a new price meanwhile.
        current = { ...current, version: 6, price: { ...current.price, amount: 2299 } };
        return { status: 412, headers: NO_STORE, body: { status: 412, code: "version_conflict" } };
      }
      const { titleOverride } = call.body as { titleOverride: string };
      current = { ...current, version: 7, title: titleOverride, titleOverride };
      return { status: 200, headers: NO_STORE, body: current };
    });
}

test("D-E3, S-82, S-110: a 412 is rebased, saved at the new version, and nothing kept", async ({
  context,
}) => {
  const api = await signedInAs(context, ["OWNER"]);
  scriptEdit(api);
  const [page, watch] = await openCatalog(context, CATALOG_PATH);

  await page.getByRole("link", { name: "Ceiling fan" }).click();
  await expect(page).toHaveURL(new RegExp(`/catalog/${OFFER.id}$`));
  await expect(page.getByRole("heading", { level: 1 })).toHaveText("Edit Ceiling fan");
  await expect(page).toHaveTitle(/^Edit a product or service – .*Jayanagar.* – itsNearby$/);
  await page.getByRole("textbox", { name: /^Name \(Required\)/ }).fill(TYPED);
  await page.getByRole("button", { name: "Save changes" }).click();

  const summary = page.getByRole("group", {
    name: "This was changed elsewhere while you had it open.",
  });
  await expect(summary).toBeFocused();
  await expect(summary).toContainText("updated to what's saved now.");
  await expect(page.getByRole("textbox", { name: /^Name \(Required\)/ })).toHaveValue(TYPED);
  await expect(page.getByRole("textbox", { name: /^Price \(₹\)/ })).toHaveValue("2299");
  await page.getByRole("button", { name: "Save changes" }).click();

  await expect(page).toHaveURL(new RegExp(`${CATALOG_PATH}$`));
  await expect(page.locator(".offer-saved")).toContainText(`Saved your changes to ${TYPED}.`);
  const [first, second] = api.callsTo("PATCH", OFFER_PATH) as [Call, Call];
  expect([first.headers["if-match"], second.headers["if-match"]]).toEqual(['"5"', '"6"']);
  // D-E3-4: only the name, and only in the language typed.
  expect(second.body).toEqual({ titleOverride: TYPED });
  await expectNothingKept(page, watch);
});

test("S-105, S-110: a catalog editor's edit page reads no branch or schedule", async ({
  context,
}) => {
  const api = await signedInAs(context, ["CATALOG_EDITOR"]);
  scriptEdit(api);
  const [page, watch] = await openCatalog(context, `${CATALOG_PATH}/${OFFER.id}`);

  await expect(page.getByRole("button", { name: "Save changes" })).toBeVisible();
  await expectNothingKept(page, watch);
  expect(api.callsTo("GET", `/v1/provider/branches/${BRANCH_ID}`)).toEqual([]);
});

test("E3-UX18: in Kannada at 200 % text, the stamp line and the 412 summary fit 360 px", async ({
  context,
}) => {
  const api = await signedInAs(context, ["OWNER"]);
  const kannada = signedIn("access-1");
  kannada.user.preferredLocale = "kn";
  api.on("POST /v1/auth/token/refresh", () => ({ status: 200, body: kannada }));
  scriptEdit(api);
  const [page] = await openCatalog(context, `${CATALOG_PATH}/${OFFER.id}`);
  await page.addStyleTag({ content: "html { font-size: 200% !important; }" });

  const name = page.getByRole("textbox", { name: /^ಹೆಸರು/ });
  await name.fill(TYPED);
  // The price is AGING: its stamp line offers "Still correct".
  await expect(page.locator("#edit-stamp-price")).toBeVisible();
  await page.getByRole("button", { name: "ಬದಲಾವಣೆಗಳನ್ನು ಉಳಿಸಿ" }).click();
  await expect(page.locator(".offer-summary[role=group]")).toBeFocused();
  expect(await pastTheWidth(page)).toEqual([]);
});

/**
 * Each element that reaches past the page's width, named so a failure says which. One inside a
 * clipped box (a table's visually hidden header row below 600 px) is never seen, so it is skipped.
 */
function pastTheWidth(page: Page) {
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

// ST-053 slice e3b (S-104, E3-UX9): the list's "Change price" opens the editor at the amount, told
// through the shell's store, not the URL, so a reload of the editor starts at its top.
test("S-104: Change price opens the editor at the amount; the URL says nothing of it", async ({
  context,
}) => {
  const api = await signedInAs(context, ["OWNER"]);
  scriptEdit(api);
  const [page] = await openCatalog(context, CATALOG_PATH);

  await page.getByRole("link", { name: "Change price" }).click();
  const amount = page.getByLabel(/^Price \(₹\)/);
  await expect(amount).toBeFocused();
  expect(new URL(page.url()).pathname).toBe(`${CATALOG_PATH}/${OFFER.id}`);
  expect(new URL(page.url()).search).toBe("");
  await page.reload();
  await expect(page.getByRole("button", { name: "Save changes" })).toBeVisible();
  await expect(amount).not.toBeFocused();
});

// ST-053 slice e3b (E3b-UX-m6): an ended row's "Change price" and "Renew", and the renew box, in
// Kannada at 200 % text, fit 360 px; "Renew" starts at the box's title. The branch's name is one
// long word, too wide for its heading in any font: CI's is wider than Windows' (#181).
test("E3-UX7: in Kannada at 200 % text, an ended row and the renew box fit 360 px", async ({
  context,
}) => {
  const api = await signedInAs(context, ["OWNER"]);
  const kannada = signedIn("access-1");
  kannada.user.preferredLocale = "kn";
  const ended = { ...OFFER, status: "EXPIRED", validUntil: "2026-12-01T18:29:59Z" };
  const branch = { ...summary, name: "Kumaraswamylayoutextension" };
  api
    .on(`GET /v1/provider/businesses/${BUSINESS_ID}/branches`, () => ({
      status: 200,
      headers: NO_STORE,
      body: { items: [branch] },
    }))
    .on("POST /v1/auth/token/refresh", () => ({ status: 200, body: kannada }))
    .on(`GET /v1/provider/branches/${BRANCH_ID}/offers`, () => ({
      status: 200,
      headers: NO_STORE,
      body: { items: [ended], nextCursor: null },
    }))
    .on(`GET ${OFFER_PATH}`, () => ({ status: 200, headers: NO_STORE, body: ended }));
  const [page] = await openCatalog(context, CATALOG_PATH);
  await page.addStyleTag({ content: "html { font-size: 200% !important; }" });

  const renew = page.getByRole("link", { name: "ನವೀಕರಿಸಿ" });
  await expect(page.getByRole("link", { name: "ಬೆಲೆ ಬದಲಿಸಿ" })).toBeVisible();
  await expect(renew).toBeVisible();
  expect(await pastTheWidth(page)).toEqual([]);
  await renew.click();
  const title = page.getByRole("heading", { level: 2, name: "ಗ್ರಾಹಕರಿಗೆ ಮತ್ತೆ ತೋರಿಸಲು:" });
  await expect(title).toBeFocused();
  await page.addStyleTag({ content: "html { font-size: 200% !important; }" });
  expect(await pastTheWidth(page)).toEqual([]);
});
