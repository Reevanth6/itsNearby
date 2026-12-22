import { expect, test } from "@playwright/test";
import {
  BRANCH_ID,
  branchReadsOf,
  CATALOG_PATH,
  fan,
  NO_STORE,
  openCatalog,
  signedInAs,
} from "./catalog-kit";
import type { Call } from "./scripted-api";

// ST-053 slice e2 (design §41.10; S-75, S-77, S-82, S-91 to S-96): an owner adds a product at a
// phone's width on the built site against the scripted API. The first two creates are lost;
// each "Try again" sends the same key and the same body, and the list says what was saved. What was
// typed (the name and a category search) is drawn but never put in a URL, `history.state` or
// storage; no request reaches 40.7 or the schedule. The create's `no-store` is the API's, proven by
// `OfferApiTests.cs` (the scripted API here sets that header itself, so this spec can't, S-101).

const TITLE = "Breeze quiet-secret fan";
const SEARCHED = "search-secret";

test.use({ viewport: { width: 360, height: 740 } });

test("S-94: a lost create is sent again with the same key, and nothing typed is kept", async ({
  context,
}) => {
  const api = await signedInAs(context, ["OWNER"]);
  let creates = 0;
  const saved = fan({ id: "0193b000-0000-7000-8000-0000000000d2", title: TITLE, status: "DRAFT" });
  api
    .on(`GET /v1/provider/branches/${BRANCH_ID}/offers`, () => ({
      status: 200,
      headers: NO_STORE,
      body: { items: creates < 3 ? [fan()] : [saved, fan()], nextCursor: null },
    }))
    .on("POST /v1/provider/offers", () => {
      creates += 1;
      return creates < 3
        ? { status: 0, isLost: true }
        : { status: 201, headers: NO_STORE, body: saved };
    });
  const [page, watch] = await openCatalog(context, CATALOG_PATH);

  await page.getByRole("link", { name: "Add a product or service" }).click();
  await expect(page).toHaveURL(new RegExp(`/branches/${BRANCH_ID}/catalog/new$`));
  await page.getByLabel("Search categories").fill(SEARCHED);
  await page.getByRole("button", { name: "Search", exact: true }).click();
  await page.getByRole("button", { name: "Choose Fans" }).click();
  await page.getByRole("textbox", { name: /^Name \(Required\)/ }).fill(TITLE);
  await page.getByLabel("Fixed price").check();
  await page.getByRole("textbox", { name: /^Price \(₹\)/ }).fill("1,999");
  await page.getByRole("button", { name: "Save as draft" }).click();

  // Lost twice: each Try again sends the same attempt.
  for (const attempt of [1, 2]) {
    await expect(page.getByText("We couldn't tell whether this was saved.")).toBeVisible();
    await expect.poll(() => api.callsTo("POST", "/v1/provider/offers").length).toBe(attempt);
    await page.getByRole("button", { name: "Try again" }).click();
  }
  await expect(page).toHaveURL(new RegExp(`${CATALOG_PATH}$`));
  await expect(page.locator(".offer-saved")).toContainText(`Saved ${TITLE} as a draft`);

  const [lost, ...again] = api.callsTo("POST", "/v1/provider/offers") as [Call, Call, Call];
  expect(again).toHaveLength(2);
  expect(lost.headers["idempotency-key"]).toMatch(/\S{8,}/);
  for (const sent of again) {
    expect(sent.headers["idempotency-key"]).toBe(lost.headers["idempotency-key"]);
    expect(sent.body).toEqual(lost.body);
  }
  expect(lost.body).toMatchObject({ branchId: BRANCH_ID, publish: false, priceAmount: 1999 });

  const kept = await page.evaluate(() => ({
    url: location.href,
    history: JSON.stringify(history.state),
    stored: JSON.stringify({ ...localStorage }) + JSON.stringify({ ...sessionStorage }),
  }));
  for (const typed of [TITLE, SEARCHED, lost.headers["idempotency-key"] as string]) {
    expect(kept.url).not.toContain(typed);
    expect(kept.history).not.toContain(typed);
    expect(kept.stored).not.toContain(typed);
    expect(watch.consoleLines.join("\n")).not.toContain(typed);
  }
  // S-101: the search went only to the categories API, in its query; no page or RSC request, and
  // no request at all carried the name.
  const searched = watch.urls.filter((url) => url.includes(SEARCHED));
  expect(searched.length).toBeGreaterThan(0);
  for (const url of searched) expect(new URL(url).pathname).toBe("/v1/categories");
  const named = watch.urls.filter((url) => decodeURIComponent(url).includes(TITLE));
  expect(named).toEqual([]);
  expect(branchReadsOf(watch)).toEqual([]);
});

test("S-77: a catalog editor's editor reads neither the branch nor its schedule", async ({
  context,
}) => {
  const api = await signedInAs(context, ["CATALOG_EDITOR"]);
  api.on(`GET /v1/provider/branches/${BRANCH_ID}/offers`, () => ({
    status: 200,
    headers: NO_STORE,
    body: { items: [], nextCursor: null },
  }));
  const [page, watch] = await openCatalog(context, CATALOG_PATH);

  await page.getByRole("link", { name: "Add your first product or service" }).click();
  await page.getByRole("button", { name: "Choose Fans" }).click();
  await expect(page.getByRole("button", { name: "Save and publish" })).toBeVisible();
  expect(branchReadsOf(watch)).toEqual([]);
  expect(api.callsTo("GET", `/v1/provider/branches/${BRANCH_ID}`)).toEqual([]);
});
