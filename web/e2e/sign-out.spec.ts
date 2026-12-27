import AxeBuilder from "@axe-core/playwright";
import { ScriptedApi, signedIn } from "./scripted-api";
import { expect, test, type Page } from "./watched";

// DEC-097: a sign-out our server didn't hear. The refresh cookie outlives it, so the browser must
// not use it again, says so to the person, and asks until the session has ended.

/** A browser that signed in before; `line.isUp` is its connection to the API. */
async function signedInBrowser(page: Page) {
  // The first load only: what the page itself notes about the sign-out must stay.
  await page.addInitScript(() => {
    if (sessionStorage.getItem("began") === null) localStorage.setItem("itsnearby.signedIn", "1");
    sessionStorage.setItem("began", "1");
  });
  const line = { isUp: true };
  let hasCookie = true;
  const api = new ScriptedApi()
    .on("POST /v1/auth/token/refresh", () => {
      if (!line.isUp) return { status: 0, isLost: true };
      return hasCookie
        ? { status: 200, body: signedIn("access-1") }
        : { status: 401, body: { status: 401, code: "session_invalid" } };
    })
    .on("POST /v1/auth/logout", () => {
      if (!line.isUp) return { status: 0, isLost: true };
      hasCookie = false;
      return { status: 204 };
    });
  await api.attach(page);
  await page.goto("/en");
  await page.getByRole("button", { name: "Account" }).click();
  line.isUp = false;
  return { api, line };
}

const signIn = (page: Page) => page.getByRole("link", { name: "Sign in" });
const notice = (page: Page) =>
  page.getByRole("alert").filter({ hasText: "our server hasn't confirmed it yet" });

test("is told, never gives the session back, and ends at the next load", async ({ page }) => {
  const { api, line } = await signedInBrowser(page);

  await page.getByRole("button", { name: "Sign out", exact: true }).click();

  await expect(signIn(page)).toBeVisible();
  await expect(notice(page)).toContainText("If other people use this device");

  await page.reload(); // still no connection
  await expect(signIn(page)).toBeVisible();
  await expect(notice(page)).toBeVisible();

  line.isUp = true;
  const before = api.calls.length;
  await page.reload();
  await expect(signIn(page)).toBeVisible();
  await expect
    .poll(() => {
      const paths = api.calls.slice(before).map((call) => call.path);
      return paths.filter((path) => path.startsWith("/v1/auth/"));
    })
    .toEqual(["/v1/auth/token/refresh", "/v1/auth/logout"]);
  await expect
    .poll(() => page.evaluate(() => localStorage.getItem("itsnearby.signOut")))
    .toBeNull();
  await expect(notice(page)).toHaveCount(0);
});

test("of all devices is finished on the button, without a load", async ({ page }) => {
  const { api, line } = await signedInBrowser(page);
  await page.getByRole("button", { name: "Sign out of all devices" }).click();
  await page.getByRole("button", { name: "Sign out everywhere" }).click();
  await expect(notice(page)).toContainText("Your other phones and browsers may still be signed in");
  const { violations } = await new AxeBuilder({ page }).include(".notice").analyze();
  expect(violations).toEqual([]);

  const again = page.getByRole("button", { name: "Try again" });
  await again.click();
  await expect(page.getByText("That didn't work. Check your connection")).toBeVisible();
  line.isUp = true;
  await again.click();

  await expect(page.getByText("Done. You're signed out on all your devices.")).toBeFocused();
  await expect(notice(page)).toHaveCount(0);
  expect(api.callsTo("POST", "/v1/auth/logout").at(-1)?.body).toEqual({ allDevices: true });
});

test("is finished by another tab when its own is closed before the answer", async ({ context }) => {
  const page = await context.newPage();
  const { api, line } = await signedInBrowser(page);
  line.isUp = true;
  const other = await context.newPage();
  await api.attach(other);
  await other.goto("/en");
  await expect(other.getByRole("button", { name: "Account" })).toBeVisible();
  let asked = 0;
  // The first answer never comes to the tab that asked (24 days, the longest timer); the next does.
  api.on("POST /v1/auth/logout", () =>
    ++asked === 1 ? { status: 204, delayMs: 2 ** 31 - 1 } : { status: 204 },
  );

  await page.getByRole("button", { name: "Sign out", exact: true }).click();
  await expect(signIn(other)).toBeVisible();
  await expect.poll(() => asked).toBe(1);
  await page.close();

  await expect.poll(() => asked).toBe(2);
  await expect
    .poll(() => other.evaluate(() => localStorage.getItem("itsnearby.signOut")))
    .toBeNull();
});
