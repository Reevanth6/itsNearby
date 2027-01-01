import { BRANCH_ID, BUSINESS_ID, CATALOG_PATH, pastTheWidth, splitSentences } from "./catalog-kit";
import { BRANCH, CLAIM, signedInBrowser } from "./form-kit";
import { ScriptedApi, signedIn } from "./scripted-api";
import { expect, test, type BrowserContext, type Locator, type Page } from "./watched";
import { aStaffBusiness } from "../src/components/admin/enforcement/fixtures";
import { aSummary } from "../src/components/admin/grievances/fixtures";
import { aCase } from "../src/components/admin/verification/fixtures";
import { aClaim, aClaimSummary, anEvidence } from "../src/components/provider/claim-fixtures";
import { storefront } from "../src/test/profile";

// The small faults of layout found by the screen-by-screen review of 2026-12-27 (BUG-056, BUG-057,
// BUG-061, BUG-062) and while fixes were checked (BUG-088, BUG-107), measured on the built site at both
// widths, as jsdom draws nothing.

const PHONE = { width: 320, height: 800 };
const MIN_GAP_PX = 8;
const MIN_TARGET_PX = 48;
const ok = (body: unknown) => () => ({ status: 200, body });

const boxOf = async (part: Locator) => (await part.boundingBox())!;

/** An owner whose claim is `claim`, on the claim's own page and on "Choose a business". */
async function withClaim(context: BrowserContext, claim: ReturnType<typeof aClaim>) {
  await context.addInitScript(() => localStorage.setItem("itsnearby.signedIn", "1"));
  await new ScriptedApi()
    .on("POST /v1/auth/token/refresh", ok(signedIn("access-1")))
    .on("GET /v1/provider/businesses", ok({ items: [] }))
    .on("GET /v1/provider/claims/claim-1", ok(claim))
    .on(
      "GET /v1/provider/claims",
      ok({ items: [aClaimSummary({ status: claim.status, target: claim.target })] }),
    )
    .on("POST /v1/provider/businesses/duplicate-check", ok({ candidates: [] }))
    .on(
      "GET /v1/categories",
      ok({
        items: ["Waterproofing & leakage repair", "Sofa, carpet & mattress cleaning", "Plumbing"]
          .map((name, index) => ({ id: `category-${index}`, slug: `slug-${index}`, name }))
          .map((category) => ({ ...category, kind: "SERVICE", hasChildren: false })),
      }),
    )
    .attach(context);
  return context.newPage();
}

test("BUG-056: a category's button keeps the space before the name", async ({ context }) => {
  await signedInBrowser(context);
  const page = await context.newPage();
  await page.goto(`${CATALOG_PATH}/new`);
  const button = page.getByRole("button", { name: "Choose Fans" });
  await expect(button).toBeVisible();

  const gap = await button.evaluate((element) => {
    const name = element.querySelector("bdi")!;
    const words = document.createRange();
    words.setStart(element, 0);
    words.setEndBefore(name);
    // The last letter of "Choose": a trailing space that is drawn is wider than it.
    const text = document.createTreeWalker(element, NodeFilter.SHOW_TEXT).nextNode() as Text;
    words.setStart(text, 0);
    words.setEnd(text, text.data.trimEnd().length);
    return name.getBoundingClientRect().left - words.getBoundingClientRect().right;
  });
  expect(gap).toBeGreaterThan(2);
  expect(await splitSentences(page)).toEqual([]);
});

test("BUG-061: a claim's line on 'Choose a business' is one sentence, not two columns", async ({
  context,
}) => {
  const target = { businessId: "business-1", name: "Sri Balaji Electricals and Home Appliances" };
  const page = await withClaim(context, aClaim({ status: "SUBMITTED", target }));
  await page.goto("/provider");
  await expect(page.getByRole("link", { name: /Sri Balaji/ })).toBeVisible();
  for (const width of [page.viewportSize()!.width, PHONE.width]) {
    await page.setViewportSize({ ...PHONE, width });
    expect(await splitSentences(page), `${width} px`).toEqual([]);
  }
});

/** Where an open question stands and how it is framed; nothing when it looks as a sheet does. */
function sheetFaults(page: Page): Promise<string[]> {
  return page.getByRole("dialog").evaluate((sheet) => {
    const faults: string[] = [];
    const style = getComputedStyle(sheet);
    const at = sheet.getBoundingClientRect();
    const { clientWidth, clientHeight } = document.documentElement;
    if (style.borderTopWidth !== "0px") faults.push(`a frame of ${style.borderTopWidth}`);
    if (style.borderTopLeftRadius !== "24px")
      faults.push(`corners of ${style.borderTopLeftRadius}`);
    if (clientWidth > 640) {
      const [over, under] = [at.top, clientHeight - at.bottom];
      if (Math.abs(over - under) > 1) faults.push(`${over} px over it and ${under} px under it`);
    } else {
      if (Math.abs(at.bottom - clientHeight) > 1) faults.push("not at the foot of the screen");
      if (at.left > 0 || at.right < clientWidth) faults.push("narrower than the screen");
    }
    const buttons = [...sheet.querySelectorAll("button")].map((button) => {
      const { left, right } = button.getBoundingClientRect();
      return `${Math.round(left)} to ${Math.round(right)}`;
    });
    if (new Set(buttons).size !== 1) faults.push(`buttons reach from ${buttons.join(", from ")}`);
    return faults;
  });
}

const QUESTIONS: { name: string; path: string; ask: (page: Page) => Promise<void> }[] = [
  {
    name: "archiving a branch",
    path: BRANCH,
    ask: (page) => page.getByRole("button", { name: "Archive branch" }).click(),
  },
  {
    name: "closing for good",
    path: `/provider/b/${BUSINESS_ID}/profile`,
    ask: async (page) => {
      await page.getByRole("radio", { name: "Permanently closed" }).check();
      await page.getByRole("button", { name: "Save business status" }).click();
    },
  },
  {
    name: "withdrawing a claim",
    path: CLAIM,
    ask: (page) => page.getByRole("button", { name: "Withdraw claim" }).click(),
  },
];

for (const { name, path, ask } of QUESTIONS)
  test(`BUG-057: the question before ${name} looks as the sign-in sheet does`, async ({
    context,
  }) => {
    await signedInBrowser(context);
    const page = await context.newPage();
    await page.goto(path);
    await ask(page);
    await expect(page.getByRole("dialog")).toBeVisible();
    expect(await sheetFaults(page)).toEqual([]);

    await page.setViewportSize({ width: 360, height: 640 });
    expect(await sheetFaults(page)).toEqual([]);
    expect(await pastTheWidth(page)).toEqual([]);
  });

test("BUG-057: the editor's buttons that go to a second row start where the first does", async ({
  context,
}) => {
  await signedInBrowser(context);
  const page = await context.newPage();
  await page.setViewportSize({ ...PHONE, width: 412 });
  await page.goto(`${CATALOG_PATH}/new`);
  const cancel = page.getByRole("button", { name: "Cancel" });
  await expect(cancel).toBeVisible();
  const [first, last] = [
    await boxOf(page.getByRole("button", { name: "Save and publish" })),
    await boxOf(cancel),
  ];

  expect(last.x).toBe(first.x);
  expect(last.y - (first.y + first.height)).toBeGreaterThanOrEqual(MIN_GAP_PX);
});

test("BUG-061: each category is one row under its two headings, with no bullet", async ({
  context,
}) => {
  const page = await withClaim(context, aClaim());
  await page.goto("/provider/onboarding");
  await page.getByRole("textbox", { name: "Business name" }).fill("Sri Balaji Electricals");
  await page.getByRole("button", { name: "Search" }).click();
  await page.getByRole("button", { name: "Add your business" }).click();
  await expect(page.getByRole("radio", { name: "Main category: Plumbing" })).toBeVisible();

  for (const width of [page.viewportSize()!.width, PHONE.width]) {
    await page.setViewportSize({ ...PHONE, width });
    const faults = await page.evaluate(() => {
      const found: string[] = [];
      const headings = [...document.querySelectorAll(".provider-category-columns > *")];
      const also = headings[1].getBoundingClientRect();
      const rows = [...document.querySelectorAll("li:has(input[type=radio])")];
      if (rows.length !== 3) found.push(`${rows.length} rows`);
      for (const row of rows) {
        const called = row.textContent;
        const [main, more] = [...row.querySelectorAll("label")].map((label) =>
          label.getBoundingClientRect(),
        );
        if (getComputedStyle(row).listStyleType !== "none") found.push(`a bullet by ${called}`);
        if (more.top >= main.bottom || more.left < main.right) found.push(`${called} on two rows`);
        if (more.left > also.right || more.right < also.left)
          found.push(`"Also" isn't over ${called}`);
      }
      return found;
    });
    expect(faults, `${width} px`).toEqual([]);
    expect(await pastTheWidth(page), `${width} px`).toEqual([]);
  }
});

test("BUG-061: Remove stands apart from its file's line", async ({ context }) => {
  const evidence = [
    anEvidence({ evidenceType: "TRADE_LICENSE" }),
    anEvidence({ id: "evidence-2", evidenceType: "STOREFRONT_PHOTO" }),
  ];
  const page = await withClaim(context, aClaim({ evidence }));
  await page.goto(CLAIM);
  await expect(page.getByRole("button", { name: /^Remove/ })).toHaveCount(2);

  for (const width of [page.viewportSize()!.width, 412, PHONE.width]) {
    await page.setViewportSize({ ...PHONE, width });
    const gaps = await page.getByRole("button", { name: /^Remove/ }).evaluateAll((buttons) =>
      buttons.map((button) => {
        const line = document.createRange();
        line.setStart(button.closest("li")!, 0);
        line.setEndBefore(button);
        const at = button.getBoundingClientRect();
        // Line by line: a button that breaks into the text stands beside or over one of them.
        return Math.min(
          ...[...line.getClientRects()]
            .filter((words) => words.width > 0)
            .map((words) =>
              Math.max(
                at.left - words.right,
                words.left - at.right,
                at.top - words.bottom,
                words.top - at.bottom,
              ),
            ),
        );
      }),
    );
    for (const gap of gaps) expect(gap, `${width} px`).toBeGreaterThanOrEqual(MIN_GAP_PX);
    expect(await pastTheWidth(page), `${width} px`).toEqual([]);
  }
});

/** A platform admin, on a business with a branch and in the complaints. */
async function asPlatformAdmin(context: BrowserContext): Promise<Page> {
  await context.addInitScript(() => localStorage.setItem("itsnearby.signedIn", "1"));
  await new ScriptedApi()
    .on("POST /v1/auth/token/refresh", ok(signedIn("access-1")))
    .on("GET /v1/me", ok({ roles: [{ role: "PLATFORM_ADMIN" }] }))
    .on(
      `GET /v1/admin/businesses/${BUSINESS_ID}`,
      ok(aStaffBusiness({ id: BUSINESS_ID, name: "Lakshmi Stores" })),
    )
    .on("GET /v1/admin/grievances", ok({ items: [aSummary()], nextCursor: null }))
    .attach(context);
  return context.newPage();
}

test("BUG-062: the buttons that suspend are as heavy and as high as every other", async ({
  context,
}) => {
  const page = await asPlatformAdmin(context);
  await page.goto(`/admin/businesses/${BUSINESS_ID}`);
  const buttons = page.locator("main button");
  const lighterOrLower = () =>
    buttons.evaluateAll(
      (all, height) =>
        all
          .filter(
            (one) =>
              Number(getComputedStyle(one).fontWeight) < 600 ||
              one.getBoundingClientRect().height < height,
          )
          .map((one) => one.textContent),
      MIN_TARGET_PX,
    );
  const suspend = page.getByRole("button", { name: "Suspend this business" });
  await expect(suspend).toBeVisible();
  expect(await lighterOrLower()).toEqual([]);

  await suspend.click();
  await expect(page.getByRole("button", { name: "Cancel" })).toBeVisible();
  expect(await lighterOrLower()).toEqual([]);
});

test("BUG-062: 'Overdue only' has its tick beside it", async ({ context }) => {
  const page = await asPlatformAdmin(context);
  await page.goto("/admin/grievances");
  const tick = page.getByRole("checkbox", { name: "Overdue only" });
  await expect(tick).toBeVisible();
  const at = await boxOf(tick);
  const label = await boxOf(page.locator("label", { has: tick }));

  // The label is a target of its own, with the tick at its start and in its middle.
  expect(label.height).toBeGreaterThanOrEqual(MIN_TARGET_PX);
  expect(at.x - label.x).toBeLessThan(at.width);
  expect(Math.abs(at.y + at.height / 2 - (label.y + label.height / 2))).toBeLessThan(2);
  await expect(page.getByRole("row", { name: /On track/ })).toBeVisible();
});

test("BUG-088: the preview's week folds as on the shop's page", async ({ context, isMobile }) => {
  const api = await signedInBrowser(context);
  api.on(
    `GET /v1/provider/branches/${BRANCH_ID}/public-preview`,
    ok(storefront({ id: BRANCH_ID })),
  );
  const page = await context.newPage();
  await page.goto(BRANCH);
  const preview = page.getByRole("region", { name: "What customers will see" });
  await expect(preview.getByRole("heading", { name: "Opening hours" })).toBeVisible();
  const monday = preview.getByText(/^Monday/);
  const button = preview.getByRole("button", { name: "Show all days" });

  if (isMobile) {
    await expect(button).toBeVisible();
    await expect(monday).toBeHidden();
    await button.click();
  } else {
    await expect(button).toBeHidden();
    const { width } = await boxOf(preview.locator(".week"));
    expect(width, "a day and its hours read as one line").toBeLessThanOrEqual(640);
  }
  await expect(monday).toBeVisible();
  expect(await pastTheWidth(page)).toEqual([]);
});

test("BUG-107: 'Delete the file' stands clear of 'Keep the file'", async ({ context }) => {
  const reviewed = aCase();
  const evidence = `/v1/admin/verification/cases/case-1/evidence/${reviewed.evidence[0].id}`;
  await context.addInitScript(() => localStorage.setItem("itsnearby.signedIn", "1"));
  await new ScriptedApi()
    .on("POST /v1/auth/token/refresh", ok(signedIn("access-1")))
    .on("GET /v1/me", ok({ roles: [{ role: "MODERATOR" }] }))
    .on("GET /v1/admin/verification/cases/case-1", ok(reviewed))
    .on(`POST ${evidence}/view`, ok({ reference: null, viewId: "view-1" }))
    .on(`GET ${evidence}/content`, () => ({
      status: 200,
      headers: { "Content-Type": "image/png" },
    }))
    .attach(context);
  const page = await context.newPage();
  await page.goto("/admin/verification/case-1");
  await page
    .getByRole("button", { name: /^Open file/ })
    .first()
    .click();
  await page.getByRole("button", { name: "This file shows an Aadhaar number" }).click();

  for (const width of [page.viewportSize()!.width, 412, PHONE.width]) {
    await page.setViewportSize({ ...PHONE, width });
    const keep = await boxOf(page.getByRole("button", { name: "Keep the file" }));
    const remove = await boxOf(page.getByRole("button", { name: "Delete the file" }));
    // Beside it, or under it where the line is too short.
    const gap = Math.max(remove.x - (keep.x + keep.width), remove.y - (keep.y + keep.height));
    expect(gap, `${width} px`).toBeGreaterThanOrEqual(MIN_GAP_PX);
    expect(await pastTheWidth(page), `${width} px`).toEqual([]);
  }
});
