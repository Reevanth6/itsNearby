import AxeBuilder from "@axe-core/playwright";
import {
  BRANCH_ID,
  branchReadsOf,
  BUSINESS_ID,
  fan,
  NO_STORE,
  openCatalog,
  pastTheWidth,
  PRIVATE_LINE,
  signedInAs,
} from "./catalog-kit";
import type { ScriptedApi } from "./scripted-api";
import { expect, test, type BrowserContext, type Page } from "./watched";

// ST-097a (SCR-WP-01, SCR-MP-01, DEC-082): the owner's day on one screen, on the built site against
// the scripted API: a branch's live status is set and its products are seen without leaving it.

const OVERVIEW = `/provider/b/${BUSINESS_ID}`;
const HOUR_MS = 3_600_000;

async function ownerApi(context: BrowserContext, roles = ["OWNER"]): Promise<ScriptedApi> {
  let live: { status: string; setAt: string; expiresAt: string; isCurrent: boolean } | null = null;
  const api = await signedInAs(context, roles);
  return api
    .on(`GET /v1/provider/branches/${BRANCH_ID}/schedule`, () => ({
      status: 200,
      headers: NO_STORE,
      body: {
        branchId: BRANCH_ID,
        name: "Jayanagar",
        nameKn: null,
        version: 4,
        regularHours: [
          { scheduleKind: "OPENING", dayOfWeek: 1, opensAt: "09:00", closesAt: "18:00" },
        ],
        specialHours: [],
        liveStatus: live,
        liveStatusTag: live === null ? "tag-1" : "tag-2",
        isOpenNow: true,
        untilClosingEndsAt: new Date(Date.now() + 3 * HOUR_MS).toISOString(),
      },
    }))
    .on("GET /v1/provider/live-status-options", () => ({
      status: 200,
      body: { durationsHours: [1, 2, 4, 8, 12, 24], defaultHours: 4, maxHours: 24 },
    }))
    .on(`PUT /v1/provider/branches/${BRANCH_ID}/live-status`, () => {
      const setAt = new Date().toISOString();
      const expiresAt = new Date(Date.now() + 4 * HOUR_MS).toISOString();
      live = { status: "BUSY", setAt, expiresAt, isCurrent: true };
      return { status: 200, body: { status: "BUSY", setAt, expiresAt, tag: "tag-2" } };
    })
    .on(`GET /v1/provider/branches/${BRANCH_ID}/offers`, () => ({
      status: 200,
      headers: NO_STORE,
      body: { items: [fan()], nextCursor: null },
    }));
}

async function expectAccessible(page: Page) {
  for (const colorScheme of ["light", "dark"] as const) {
    await page.emulateMedia({ colorScheme });
    const { violations } = await new AxeBuilder({ page })
      .withTags(["wcag2a", "wcag2aa", "wcag21a", "wcag21aa", "wcag22aa"])
      .analyze();
    expect(
      violations.map(({ id, nodes }) => `${id}: ${nodes.map((node) => node.html).join(" | ")}`),
      colorScheme,
    ).toEqual([]);
  }
}

test("Busy is set from the overview, for four hours unless another length is chosen", async ({
  context,
}) => {
  const api = await ownerApi(context);
  const [page] = await openCatalog(context, OVERVIEW);
  const busy = page.getByRole("button", { name: "Busy" });
  await expect(page.getByRole("link", { name: "Ceiling fan" })).toBeVisible();

  await busy.click();

  await expect(busy).toHaveAttribute("aria-pressed", "true");
  await expect(page.getByText(/^Showing: Busy, until/)).toBeVisible();
  const [set] = api.callsTo("PUT", `/v1/provider/branches/${BRANCH_ID}/live-status`);
  expect(set.body).toEqual({ status: "BUSY", durationHours: 4 });
  // LOC-05: the branches' answer holds a private address, which no page draws.
  expect(await page.content()).not.toContain(PRIVATE_LINE);
});

test("S-77: a catalog editor's overview asks for no schedule", async ({ context }) => {
  await ownerApi(context, ["CATALOG_EDITOR"]);
  const [page, watch] = await openCatalog(context, OVERVIEW);

  await expect(page.getByRole("link", { name: "Ceiling fan" })).toBeVisible();
  await expect(page.getByRole("button", { name: "Busy" })).toHaveCount(0);
  expect(branchReadsOf(watch)).toEqual([]);
});

for (const [name, path, shows] of [
  ["the overview", OVERVIEW, "Ceiling fan"],
  ["the hours", `${OVERVIEW}/branches/${BRANCH_ID}/hours`, "Copy Monday to all days"],
  ["the registration steps", "/provider/onboarding", "Step 1 of 3"],
] as const)
  test(`axe finds nothing on ${name}, which fits 320 px`, async ({ context }) => {
    await ownerApi(context);
    const [page] = await openCatalog(context, path);
    await expect(page.getByText(shows).first()).toBeVisible();

    await expectAccessible(page);
    await page.setViewportSize({ width: 320, height: 640 });
    expect(await pastTheWidth(page)).toEqual([]);
  });
