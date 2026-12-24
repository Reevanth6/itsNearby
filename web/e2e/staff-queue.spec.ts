import AxeBuilder from "@axe-core/playwright";
import { expect, test, type BrowserContext, type Page } from "@playwright/test";
import { ScriptedApi, signedIn } from "./scripted-api";
import { aCase, summaryItem } from "../src/components/admin/verification/fixtures";

// ST-097 slice 6 (UX-AD-03, AD-01, AD-02): the staff console's menu, queue and case, on the built
// site against the scripted API. The pages' own rules have their unit tests.

async function asModerator(context: BrowserContext): Promise<Page> {
  await context.addInitScript(() => localStorage.setItem("itsnearby.signedIn", "1"));
  const queues = [{ queue: "STANDARD", onTrack: 4, dueSoon: 2, breached: 1, unassigned: 3 }];
  const items = ["ON_TRACK", "DUE_SOON", "BREACHED"].map((slaState, index) => ({
    ...summaryItem,
    caseId: `case-${index + 1}`,
    slaState,
  }));
  await new ScriptedApi()
    .on("POST /v1/auth/token/refresh", () => ({ status: 200, body: signedIn("access-1") }))
    .on("GET /v1/admin/verification/summary", () => ({ status: 200, body: { queues } }))
    .on("GET /v1/admin/verification/cases", () => ({
      status: 200,
      body: { items, nextCursor: null },
    }))
    .on("GET /v1/admin/verification/cases/case-1", () => ({ status: 200, body: aCase() }))
    .attach(context);
  return context.newPage();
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

test("the queue shows its totals and each case's urgency; a case keeps the menu marked", async ({
  context,
}) => {
  const page = await asModerator(context);
  await page.goto("/admin");
  const menu = page.getByRole("navigation", { name: "Staff pages" });

  await menu.getByRole("link", { name: "Claims" }).click();

  await expect(page.locator(".totals")).toContainText("Overdue1");
  await expect(page.getByRole("cell", { name: /Overdue$/ })).toBeVisible();
  await page.getByRole("link", { name: summaryItem.businessName }).first().click();
  await expect(page).toHaveURL(/\/case-1$/);
  await expect(menu.getByRole("link", { name: "Claims" })).toHaveAttribute("aria-current", "true");
});

for (const path of ["/admin", "/admin/verification", "/admin/verification/case-1"])
  test(`axe finds nothing on ${path}, which fits 320 px`, async ({ context }) => {
    const page = await asModerator(context);
    await page.goto(path);
    await expect(page.getByRole("heading", { level: 1 })).toBeVisible();
    await expect(page.locator("[aria-busy=true]")).toHaveCount(0);

    await expectAccessible(page);
    await page.setViewportSize({ width: 320, height: 640 });
    const { scroll, client } = await page.evaluate(() => ({
      scroll: document.documentElement.scrollWidth,
      client: document.documentElement.clientWidth,
    }));
    expect(scroll).toBeLessThanOrEqual(client);
  });
