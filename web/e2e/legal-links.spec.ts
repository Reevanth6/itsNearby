import { pastTheWidth } from "./catalog-kit";
import { enterCode, GOOD_CODE, requestCode, ScriptedApi } from "./scripted-api";
import { expect, test, type Page } from "./watched";

// BUG-052 (LEG-01, LEG-04): from every customer page to the Terms, the Privacy Notice, the
// Grievance Officer and the complaint form, and from each of those back to the site.

const SHOP = "/en/b/sharma-hardware-0193b000-0000-7000-8000-0000000000aa";
const LEGAL = [
  { name: "Terms of Use", path: "/en/legal/terms" },
  { name: "Privacy Notice", path: "/en/legal/privacy" },
  { name: "Grievance Officer", path: "/en/legal/grievance-officer" },
  { name: "Raise or check a grievance", path: "/en/grievance" },
  { name: "About and contact", path: "/en/legal/about" },
  { name: "How results are ordered", path: "/en/legal/how-results-are-ordered" },
];
const PAGES = [
  "/en",
  "/en/categories",
  "/en/for-business",
  "/en/search",
  "/en/search?q=plumber",
  "/en/c/plumbers/jayanagar",
  SHOP,
  `${SHOP}/offers`,
  `${SHOP}/o/tap-4-0193b000-0000-7000-8000-0000000f0004`,
  `${SHOP}/report`,
  "/en/signin",
  "/en/account",
  "/en/account/deleted",
  "/en/nothing-here",
  ...LEGAL.map(({ path }) => path),
];

const footer = (page: Page) => page.getByRole("contentinfo");

for (const path of PAGES)
  test(`BUG-052: ${path} ends with the legal links`, async ({ page }) => {
    await new ScriptedApi().attach(page);
    await page.setViewportSize({ width: 320, height: 640 });
    await page.goto(path);

    for (const { name, path: target } of LEGAL) {
      const link = footer(page).getByRole("link", { name, exact: true });
      await expect(link).toHaveAttribute("href", target);
      expect((await link.boundingBox())!.height, name).toBeGreaterThanOrEqual(48);
    }
    await expect.poll(() => pastTheWidth(page)).toEqual([]);
    // Under the page, and never in the middle of a window that the page doesn't fill.
    await page.setViewportSize({ width: 1280, height: 1400 });
    await expect
      .poll(() =>
        footer(page).evaluate((element) => {
          const box = element.getBoundingClientRect();
          const main = document.querySelector("main")!.getBoundingClientRect();
          return { isUnder: box.top >= main.bottom, isLow: box.bottom >= window.innerHeight - 1 };
        }),
      )
      .toEqual({ isUnder: true, isLow: true });
  });

// The Call bar stays at the foot of a phone's window, over whatever is under it.
for (const path of PAGES)
  test(`BUG-052: at the end of ${path} nothing covers the links on a phone`, async ({ page }) => {
    await new ScriptedApi().attach(page);
    await page.setViewportSize({ width: 390, height: 844 });
    await page.goto(path);
    await expect(page.getByRole("heading", { level: 1 })).toBeVisible();

    for (const { name } of LEGAL)
      await expect
        .poll(() =>
          footer(page)
            .getByRole("link", { name, exact: true })
            .evaluate((link) => {
              window.scrollTo(0, document.documentElement.scrollHeight);
              const { left, top, width, height } = link.getBoundingClientRect();
              return document.elementFromPoint(left + width / 2, top + height / 2) === link;
            }),
        )
        .toBe(true);
  });

for (const path of ["/en", "/en/search?q=plumber", SHOP])
  test(`BUG-052: on ${path} the links start under the logo`, async ({ page }) => {
    await new ScriptedApi().attach(page);
    await page.setViewportSize({ width: 1280, height: 900 });
    await page.goto(path);

    const logo = (await page.locator("header .brand").boundingBox())!;
    const first = (await footer(page).getByRole("link").first().boundingBox())!;
    expect(Math.abs(first.x - logo.x)).toBeLessThanOrEqual(1);
  });

for (const path of ["/en", "/en/search?q=plumber", SHOP])
  test(`BUG-110: on ${path} "Run by" starts under the links`, async ({ page }) => {
    await new ScriptedApi().attach(page);
    for (const width of [1280, 800, 360]) {
      await page.setViewportSize({ width, height: 900 });
      await page.goto(path);
      await expect(page.locator(".site-operator")).toHaveText(/^Run by /);

      const words = await page.locator(".site-operator").evaluate((line) => {
        const text = document.createRange();
        text.selectNodeContents(line);
        return text.getClientRects()[0]!.left;
      });
      const first = (await footer(page).getByRole("link").first().boundingBox())!;
      expect(Math.abs(words - first.x), `${width} px`).toBeLessThanOrEqual(1);
    }
  });

for (const { name, path } of LEGAL)
  test(`BUG-052: "${name}" opens from the home page, and leads back to it`, async ({ page }) => {
    await new ScriptedApi().attach(page);
    await page.goto("/en");
    await footer(page).getByRole("link", { name, exact: true }).click();

    await expect(page).toHaveURL(new RegExp(`${path}$`));
    await expect(page.getByRole("heading", { level: 1 })).toHaveText(name);

    await page.locator("header").getByRole("link", { name: "PeekNear" }).click();
    await expect(page).toHaveURL(/\/en$/);
  });

test("BUG-098: every page ends with who runs the service and how to reach them", async ({
  page,
}) => {
  await new ScriptedApi().attach(page);
  for (const path of ["/en", "/en/search?q=plumber", SHOP]) {
    await page.goto(path);

    await expect(page.locator(".site-operator"), path).toHaveText(/^Run by .+ · \S+@\S+$/);
    await expect(footer(page).getByRole("link", { name: /@/ })).toHaveAttribute("href", /^mailto:/);
  }
});

test("BUG-101: the mark on a card leads to what it means", async ({ page }) => {
  await new ScriptedApi().attach(page);
  await page.setViewportSize({ width: 360, height: 740 });
  await page.goto("/en/c/plumbers");
  const mark = page.getByRole("link", { name: "Verified business: What this means" }).first();

  // All of the mark takes the tap: nothing of the card lies over it.
  await mark.scrollIntoViewIfNeeded();
  const isOnTop = await mark.evaluate((link) => {
    const { left, top, width, height } = link.getBoundingClientRect();
    return [0.1, 0.5, 0.9].every((part) =>
      link.contains(document.elementFromPoint(left + width * part, top + height / 2)),
    );
  });
  expect(isOnTop).toBe(true);
  await mark.click();

  await expect(page).toHaveURL(/\/en\/legal\/verified-business$/);
  await expect(page.getByRole("heading", { level: 1 })).toHaveText(
    "What “Verified business” means",
  );
});

test("BUG-101: a shop's page says it beside the mark", async ({ page }) => {
  await new ScriptedApi().attach(page);
  await page.goto(SHOP);

  await expect(page.locator(".verified-note")).toContainText("We checked who runs it");
  await page.getByRole("link", { name: "What this means" }).click();
  await expect(page).toHaveURL(/\/en\/legal\/verified-business$/);
});

for (const path of ["/en/grievance", `${SHOP}/report`])
  test(`BUG-052: signing in on ${path} keeps what was written, until they sign out`, async ({
    page,
  }) => {
    await new ScriptedApi().attach(page);
    await page.goto(path);
    // A report asks for words once a reason is chosen.
    if (path !== "/en/grievance") await page.getByRole("radio").first().check();
    const written = page.getByRole("main").getByRole("textbox").first();
    await written.fill("The shop moved to the next street in November.");

    await page.locator("header").getByRole("link", { name: "Sign in" }).click();
    const sheet = page.getByRole("dialog", { name: "Sign in" });
    await requestCode(sheet, "9999900001");
    await enterCode(sheet, GOOD_CODE);

    await expect(page.getByRole("dialog")).toHaveCount(0);
    await expect(page.getByRole("button", { name: "Account" })).toBeFocused();
    await expect(written).toHaveValue("The shop moved to the next street in November.");

    // And for nobody else (security review S-1).
    await page.getByRole("button", { name: "Account" }).click();
    await page.getByRole("button", { name: "Sign out", exact: true }).click();
    await expect(page.locator("header").getByRole("link", { name: "Sign in" })).toBeFocused();
    const left = page.getByRole("main").getByRole("textbox");
    expect(
      await left.evaluateAll((boxes: HTMLInputElement[]) => boxes.map((box) => box.value)),
    ).toEqual(path === "/en/grievance" ? ["", "", "", "", ""] : []);
  });

test("BUG-052: at sign-in the links open beside the form", async ({ page }) => {
  await new ScriptedApi().attach(page);
  await page.goto("/en/signin");
  await page.getByLabel("Mobile number").fill("9999900001");

  const opened = page.waitForEvent("popup");
  await footer(page).getByRole("link", { name: "Terms of Use" }).click();

  await expect((await opened).getByRole("heading", { level: 1 })).toHaveText("Terms of Use");
  await expect(page.getByLabel("Mobile number")).toHaveValue("9999900001");
});

test("BUG-052: the legal pages are fetched when they are asked for, not ahead", async ({
  page,
}) => {
  await new ScriptedApi().attach(page);
  const asked: string[] = [];
  page.on("request", (request) => {
    const { pathname } = new URL(request.url());
    if (LEGAL.some(({ path }) => path === pathname)) asked.push(pathname);
  });
  await page.goto("/en", { waitUntil: "networkidle" });
  await footer(page).scrollIntoViewIfNeeded();
  await footer(page).getByRole("link", { name: "Terms of Use" }).hover();
  await page.waitForLoadState("networkidle");

  expect(asked).toEqual([]);
});
