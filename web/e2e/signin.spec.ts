import AxeBuilder from "@axe-core/playwright";
import { pastTheWidth } from "./catalog-kit";
import { needsKannada } from "./languages";
import {
  enterCode,
  GOOD_CODE,
  english,
  kannada,
  requestCode,
  ScriptedApi,
  signedIn,
  SITE,
} from "./scripted-api";
import { expect, test, type Page } from "./watched";

// ST-013 web sign-in (SCR-WC-12, ADR-12, DEC-009) against the scripted API of scripted-api.ts.

test("a guest signs in from the home header, over the page, and stays on it", async ({ page }) => {
  const api = new ScriptedApi();
  await api.attach(page);
  await page.goto("/en");

  await page.getByRole("link", { name: "Sign in" }).click();
  const sheet = page.getByRole("dialog", { name: "Sign in" });
  await expect(sheet).toBeVisible();
  await expect(page).toHaveURL(/\/en$/);
  await requestCode(page, "9999900001");
  await expect(page.getByText("We sent a code to +91******0001.")).toBeVisible();
  await enterCode(page, "000000");
  await expect(sheet.getByRole("alert")).toHaveText("Incorrect code. 4 attempts left.");
  await enterCode(page, GOOD_CODE);

  await expect(page.getByRole("button", { name: "Account" })).toBeVisible();
  await expect(sheet).toHaveCount(0);
  await expect(page).toHaveURL(/\/en$/);
  expect(api.callsTo("POST", "/v1/auth/otp/challenges")[0].body).toEqual({
    phone: "+919999900001",
    purpose: "LOGIN",
    locale: "en",
  });
  const verify = api.callsTo("POST", "/v1/auth/otp/verify").at(-1)!;
  expect(verify.body).toMatchObject({ code: GOOD_CODE, clientType: "WEB" });
  expect(verify.headers["x-device-id"]).toMatch(/^[0-9a-f-]{36}$/);
  expect(api.callsTo("PUT", "/v1/me/consents")[0].body).toEqual({
    consents: ["TERMS", "PRIVACY", "AGE_18_PLUS"].map((type) => ({
      type,
      granted: true,
      policyVersion: "2026-11",
    })),
  });
  expect(api.callsTo("PUT", "/v1/me/consents")[0].headers.authorization).toBe("Bearer access-1");
});

test("Kannada sign-in returns to the page the guest came from, query included", async ({
  page,
}) => {
  needsKannada();
  const api = new ScriptedApi();
  await api.attach(page);
  await page.goto(`/kn/signin?returnTo=${encodeURIComponent("/kn/search?q=plumber")}`);

  await expect(page.locator("html")).toHaveAttribute("lang", "kn");
  await requestCode(page, "9999900001", kannada);
  await enterCode(page, GOOD_CODE, kannada);

  await expect(page).toHaveURL(/\/kn\/search\?q=plumber$/);
  expect(api.callsTo("POST", "/v1/auth/otp/challenges")[0].body).toMatchObject({ locale: "kn" });
});

test("a return link to another site lands on the home page instead", async ({ page }) => {
  await new ScriptedApi().attach(page);
  await page.goto(`/en/signin?returnTo=${encodeURIComponent("//evil.example/phish")}`);

  await requestCode(page, "9999900001");
  await enterCode(page, GOOD_CODE);

  await expect(page).toHaveURL(`${SITE}/en`);
});

test("under-18s stay guests and no code is sent (LEG-02)", async ({ page }) => {
  const api = new ScriptedApi();
  await api.attach(page);
  await page.goto("/en/signin");

  await page.getByLabel(english.mobile).fill("9999900001");
  await page.getByRole("checkbox", { name: english.legal }).check();
  await page.getByRole("button", { name: english.send }).click();

  await expect(page.getByRole("status")).toContainText(
    "You need to be 18 or older to create an account.",
  );
  expect(api.calls).toEqual([]);
});

test("a rate-limited send counts down from Retry-After", async ({ page }) => {
  const api = new ScriptedApi().on("POST /v1/auth/otp/challenges", () => ({
    status: 429,
    body: { status: 429, code: "rate_limited" },
    headers: { "Retry-After": "40" },
  }));
  await api.attach(page);
  await page.goto("/en/signin");

  await requestCode(page, "9999900001");

  await expect(page.getByRole("main").getByRole("alert")).toHaveText(
    /^Too many attempts\. Try again in (40|39|38) s\.$/,
  );
  await expect(page.getByRole("button", { name: "Send code" })).toBeDisabled();
});

test("two tabs opened at once both stay signed in, refreshing one at a time (DEC-009)", async ({
  context,
}) => {
  // A browser that signed in before; both tabs restore the session from the shared refresh cookie.
  await context.addInitScript(() => localStorage.setItem("itsnearby.signedIn", "1"));
  let running = 0;
  let mostAtOnce = 0;
  let issued = 0;
  const api = new ScriptedApi().on("POST /v1/auth/token/refresh", () => {
    running++;
    mostAtOnce = Math.max(mostAtOnce, running);
    setTimeout(() => running--, 400);
    return { status: 200, body: signedIn(`access-${++issued}`), delayMs: 400 };
  });
  await api.attach(context);
  const [first, second] = await Promise.all([context.newPage(), context.newPage()]);

  await Promise.all([first.goto("/en"), second.goto("/en")]);

  await expect(first.getByRole("button", { name: "Account" })).toBeVisible();
  await expect(second.getByRole("button", { name: "Account" })).toBeVisible();
  // Overlapping refreshes would present the same cookie twice, which signs the user out everywhere
  // (DB-01.2).
  expect(mostAtOnce).toBe(1);
  expect(api.callsTo("POST", "/v1/auth/token/refresh").length).toBeGreaterThanOrEqual(1);
});

test("signing out ends the session on the API and in every tab", async ({ context }) => {
  await context.addInitScript(() => localStorage.setItem("itsnearby.signedIn", "1"));
  const api = new ScriptedApi().on("POST /v1/auth/token/refresh", () => ({
    status: 200,
    body: signedIn("access-1"),
  }));
  await api.attach(context);
  const page = await context.newPage();
  const other = await context.newPage();
  await page.goto("/en");
  await other.goto("/en");
  await expect(other.getByRole("button", { name: "Account" })).toBeVisible();

  await page.getByRole("button", { name: "Account" }).click();
  await page.getByRole("button", { name: "Sign out", exact: true }).click();

  await expect(page.getByRole("link", { name: "Sign in" })).toBeVisible();
  await expect(other.getByRole("link", { name: "Sign in" })).toBeVisible();
  // The tabs hear of a sign-out before the API is asked for it (auth.ts, `signOut`).
  const logout = () => api.callsTo("POST", "/v1/auth/logout");
  await expect.poll(logout).toHaveLength(1);
  expect(logout()[0].headers.authorization).toBe("Bearer access-1");
});

test.describe("the sheet (ST-097d)", () => {
  const sheet = (page: Page) => page.getByRole("dialog", { name: "Sign in" });

  test("closes with Esc, and the focus goes back", async ({ page }) => {
    const api = new ScriptedApi();
    await api.attach(page);
    await page.goto("/en");
    const link = page.getByRole("link", { name: "Sign in" });

    await link.click();
    await expect(sheet(page).locator(":focus")).toHaveCount(1);
    await page.keyboard.press("Escape");

    await expect(sheet(page)).toHaveCount(0);
    await expect(link).toBeFocused();
    expect(api.callsTo("POST", "/v1/auth/otp/challenges")).toHaveLength(0);
  });

  test("axe finds nothing on either step, and both fit 320 px", async ({ page }) => {
    await new ScriptedApi().attach(page);
    await page.setViewportSize({ width: 320, height: 640 });
    await page.goto("/en");
    await page.getByRole("link", { name: "Sign in" }).click();
    await expect(sheet(page)).toBeVisible();
    await expectAccessible(page);
    expect(await pastTheWidth(page)).toEqual([]);

    await requestCode(page, "9999900001");
    await page.getByLabel(english.code).fill("123456");

    await expectAccessible(page);
    expect(await pastTheWidth(page)).toEqual([]);
    // The sixth digit doesn't push the first out of its box.
    expect(await page.getByLabel(english.code).evaluate((field) => field.scrollLeft)).toBe(0);
  });
});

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
