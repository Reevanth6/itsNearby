import { expect, test } from "@playwright/test";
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

// ST-013 web sign-in (SCR-WC-12, ADR-12, DEC-009) against the scripted API of scripted-api.ts.

test("a guest signs in from the home header and comes back signed in", async ({ page }) => {
  const api = new ScriptedApi();
  await api.attach(page);
  await page.goto("/en");

  await page.getByRole("link", { name: "Sign in" }).click();
  await expect(page).toHaveURL(/\/en\/signin\?returnTo=%2Fen$/);
  await requestCode(page, "9999900001");
  await expect(page.getByText("We sent a code to +91******0001.")).toBeVisible();
  await enterCode(page, "000000");
  await expect(page.getByRole("main").getByRole("alert")).toHaveText(
    "Incorrect code. 4 attempts left.",
  );
  await enterCode(page, GOOD_CODE);

  await expect(page).toHaveURL(/\/en$/);
  await expect(page.getByRole("button", { name: "Sign out", exact: true })).toBeVisible();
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

  await expect(first.getByRole("button", { name: "Sign out", exact: true })).toBeVisible();
  await expect(second.getByRole("button", { name: "Sign out", exact: true })).toBeVisible();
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
  await expect(other.getByRole("button", { name: "Sign out", exact: true })).toBeVisible();

  await page.getByRole("button", { name: "Sign out", exact: true }).click();

  await expect(page.getByRole("link", { name: "Sign in" })).toBeVisible();
  await expect(other.getByRole("link", { name: "Sign in" })).toBeVisible();
  const logout = api.callsTo("POST", "/v1/auth/logout");
  expect(logout).toHaveLength(1);
  expect(logout[0].headers.authorization).toBe("Bearer access-1");
});
