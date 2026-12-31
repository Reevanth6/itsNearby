import { readdirSync } from "node:fs";
import { join } from "node:path";
import AxeBuilder from "@axe-core/playwright";
import {
  BRANCH_ID,
  BUSINESS_ID,
  CATALOG_PATH,
  fan,
  NO_STORE,
  pastTheWidth,
  signedInAs,
} from "./catalog-kit";
import { signedIn } from "./scripted-api";
import { expect, test, type BrowserContext, type Page } from "./watched";
import { aCase, summaryItem } from "../src/components/admin/verification/fixtures";

// BUG-063: an owner and a staff member see who is signed in, sign out, and get back to the
// customer's site from every page of theirs, on the built site against the scripted API.
// The customer's header has the same menu, so where it opens is tested there too (BUG-093).

const OVERVIEW = `/provider/b/${BUSINESS_ID}`;
const CASE = "/admin/verification/case-1";
const CUSTOMER_PAGE = "/en/for-business";
const NUMBER = "Signed in as +91******0001";

/** The menu opens 4 px under its button; in the staff's header the row's own gap is added. */
const FARTHEST_BELOW_PX = 8;

/**
 * One browser, signed in as somebody who owns a business and is staff too, until the API hears of a
 * sign-out and takes the cookie away.
 */
async function signedInBrowser(context: BrowserContext) {
  const api = await signedInAs(context, ["OWNER"]);
  let hasCookie = true;
  return api
    .on("POST /v1/auth/token/refresh", () =>
      hasCookie
        ? { status: 200, body: signedIn("access-1") }
        : { status: 401, body: { status: 401, code: "unauthenticated" } },
    )
    .on("POST /v1/auth/logout", () => {
      hasCookie = false;
      return { status: 204 };
    })
    .on("GET /v1/admin/verification/cases/case-1", () => ({ status: 200, body: aCase() }))
    .on(`GET /v1/provider/branches/${BRANCH_ID}/offers`, () => ({
      status: 200,
      headers: NO_STORE,
      body: { items: [fan()], nextCursor: null },
    }));
}

const account = (page: Page) => page.getByRole("button", { name: "Account" });
const signOut = (page: Page) => page.getByRole("button", { name: "Sign out", exact: true });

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

/** Where the open menu lies: past the window's sides, or not right under its button; else null. */
async function strayMenu(page: Page, width: number): Promise<string | null> {
  const choices = await page.locator(".account-choices").boundingBox();
  const button = await account(page).boundingBox();
  if (!choices || !button) throw new Error("the menu is closed");
  const [left, right] = [choices.x, choices.x + choices.width];
  const below = choices.y - (button.y + button.height);
  const isInPlace = left >= 0 && right <= width && below >= 0 && below <= FARTHEST_BELOW_PX;
  return isInPlace ? null : `from ${left} to ${right} px, ${below} px below the button`;
}

/** Every page there is of both consoles, so a new one can't be without it. */
function consolePages(e2eFolder: string): string[] {
  const root = join(e2eFolder, "../src/app/(console)");
  return readdirSync(root, { recursive: true, encoding: "utf8" })
    .map((file) => file.replaceAll("\\", "/"))
    .filter((file) => file.endsWith("/page.tsx"))
    .map((file) =>
      `/${file.slice(0, -"/page.tsx".length)}`
        .replace("[businessId]", BUSINESS_ID)
        .replace("[branchId]", BRANCH_ID)
        .replace(/\[\w+\]/g, "0193b000-0000-7000-8000-0000000000e9"),
    );
}

test("the account is on every page of both consoles", async ({ context }, { config }) => {
  test.slow();
  await signedInBrowser(context);
  const page = await context.newPage();
  const pages = consolePages(config.rootDir);
  expect(pages).toEqual(expect.arrayContaining(["/provider", "/admin", "/admin/authenticator"]));

  for (const path of pages) {
    await page.goto(path);
    await expect(account(page), path).toBeVisible();
  }
});

for (const [who, path, shown] of [
  ["an owner", OVERVIEW, "Lakshmi Stores"],
  ["a staff member", CASE, summaryItem.businessName],
] as const)
  test(`${who} sees who is signed in, and a sign-out leaves nothing in any tab`, async ({
    context,
  }) => {
    const api = await signedInBrowser(context);
    const [page, other] = [await context.newPage(), await context.newPage()];
    for (const tab of [page, other]) {
      await tab.goto(path);
      await expect(tab.getByText(shown).first()).toBeVisible();
    }

    await account(page).click();
    await expect(page.getByText(NUMBER)).toBeVisible();
    await expect(page.getByRole("link", { name: "Your data" })).toHaveAttribute(
      "href",
      "/en/account",
    );
    await signOut(page).click();

    await expect(page.getByRole("link", { name: /^Sign in/ })).toBeFocused();
    for (const tab of [page, other]) {
      await expect(tab.getByRole("link", { name: /^Sign in/ })).toBeVisible();
      await expect(tab.getByText(shown)).toHaveCount(0);
      await expect(account(tab)).toHaveCount(0);
    }
    await expect.poll(() => api.callsTo("POST", "/v1/auth/logout").length).toBe(1);
    await page.getByRole("link", { name: "Back to customer site" }).click();
    await expect(page).toHaveURL(/\/en$/);

    await page.goBack();
    await expect(page).toHaveURL(path);
    await expect(page.getByRole("link", { name: /^Sign in/ })).toBeVisible();
    await expect(page.getByText(shown)).toHaveCount(0);
  });

test("a staff page left for the customer's site and signed out there is empty on Back", async ({
  context,
}) => {
  await signedInBrowser(context);
  const page = await context.newPage();
  await page.goto(CASE);
  await account(page).click();
  await page.getByRole("link", { name: "Back to customer site" }).click();
  await expect(page).toHaveURL(/\/en$/);
  await account(page).click();
  await signOut(page).click();
  await expect(page.getByRole("link", { name: "Sign in" })).toBeFocused();

  await page.goBack();

  await expect(page).toHaveURL(CASE);
  await expect(page.getByRole("main").getByRole("link", { name: "Sign in" })).toBeVisible();
  await expect(page.getByText(summaryItem.businessName)).toHaveCount(0);
});

for (const path of [OVERVIEW, CASE, CUSTOMER_PAGE])
  test(`the open menu of ${path} fits the window and axe finds nothing`, async ({ context }) => {
    test.slow();
    await signedInBrowser(context);
    const page = await context.newPage();
    for (const width of [320, 412, 1023, 1024, 1280]) {
      await page.setViewportSize({ width, height: 800 });
      await page.goto(path);
      await account(page).click();
      expect(await strayMenu(page, width), `${width} px`).toBeNull();
      expect(await pastTheWidth(page), `${width} px`).toEqual([]);
      if (width === 412 || width === 1280) await expectAccessible(page);
    }
  });

// WCAG 1.4.4: with larger text the header takes more rows, and the button stands elsewhere in them.
for (const path of [OVERVIEW, CASE, CUSTOMER_PAGE])
  test(`BUG-093: the open menu of ${path} is in the window at larger text`, async ({ context }) => {
    await signedInBrowser(context);
    const page = await context.newPage();
    await page.goto(path);
    await account(page).click();

    const strays: string[] = [];
    for (const size of ["125%", "150%", "200%"]) {
      await page.addStyleTag({ content: `html { font-size: ${size} !important; }` });
      for (const width of [320, 360, 390, 412, 640]) {
        await page.setViewportSize({ width, height: 800 });
        const stray = await strayMenu(page, width);
        if (stray) strays.push(`${size}, ${width} px wide: ${stray}`);
      }
    }
    expect(strays).toEqual([]);
  });

test("a staff member's page opens with one press while the account is open", async ({
  context,
}) => {
  await signedInBrowser(context);
  const page = await context.newPage();
  for (const width of [412, 1280]) {
    await page.setViewportSize({ width, height: 800 });
    await page.goto(CASE);
    await account(page).click();
    await expect(signOut(page)).toBeVisible();

    await page.getByRole("link", { name: "Reports", exact: true }).click();

    await expect(page).toHaveURL("/admin/reports");
    await expect(signOut(page), `${width} px`).toBeHidden();
  }
});

test("a sign-out the server didn't hear is told in the consoles too (DEC-097)", async ({
  context,
}) => {
  const api = await signedInBrowser(context);
  api.on("POST /v1/auth/logout", () => ({ status: 0, isLost: true }));
  const page = await context.newPage();
  await page.goto(CASE);
  await account(page).click();
  await signOut(page).click();
  const notice = page
    .getByRole("banner")
    .getByRole("alert")
    .filter({ hasText: "our server hasn't confirmed it yet" });
  await expect(notice).toBeVisible();
  await expectAccessible(page);

  await page.goto(OVERVIEW);
  await expect(notice).toBeVisible();
  await expect(page.getByText("Lakshmi Stores")).toHaveCount(0);

  api.on("POST /v1/auth/logout", () => ({ status: 204 }));
  await page.getByRole("button", { name: "Try again" }).click();
  await expect(page.getByText("Done. You're signed out.")).toBeFocused();
});

test("what an owner typed in the product form isn't lost to a tap on the account", async ({
  context,
}) => {
  const api = await signedInBrowser(context);
  const page = await context.newPage();
  await page.goto(`${CATALOG_PATH}/new`);
  await page.getByLabel("Search categories").fill("fan");
  await page.getByRole("button", { name: "Search", exact: true }).click();
  await page.getByRole("button", { name: "Choose Fans" }).click();
  const name = page.getByRole("textbox", { name: /^Name \(Required\)/ });
  await name.fill("Ceiling fan");

  // The customer's site is another page load: the browser itself asks.
  const asked = page.waitForEvent("dialog");
  await account(page).click();
  const leaving = page.getByRole("link", { name: "Back to customer site" }).click();
  const question = await asked;
  expect(question.type()).toBe("beforeunload");
  await question.dismiss();
  await leaving;
  await expect(name).toHaveValue("Ceiling fan");

  await account(page).click();
  await signOut(page).click();
  await expect(page.getByRole("dialog", { name: "Leave without saving?" })).toBeVisible();
  await page.getByRole("button", { name: "Keep editing" }).click();
  await expect(name).toHaveValue("Ceiling fan");
  expect(api.callsTo("POST", "/v1/auth/logout")).toHaveLength(0);

  await account(page).click();
  await signOut(page).click();
  await page.getByRole("button", { name: "Leave" }).click();
  await expect(page.getByRole("link", { name: /^Sign in/ })).toBeFocused();
});
