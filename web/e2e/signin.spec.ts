import { expect, test, type BrowserContext, type Page, type Request } from "@playwright/test";

// ST-013 web sign-in (SCR-WC-12, ADR-12, DEC-009) against a scripted API: the browser calls the API
// origin directly with credentials, as in production, and these routes answer in its place (CORS
// included).

const API = "http://localhost:5080";
const SITE = "http://localhost:3100";
const GOOD_CODE = "123456";

type Call = { method: string; path: string; body: unknown; headers: Record<string, string> };
type Reply = { status: number; body?: unknown; headers?: Record<string, string>; delayMs?: number };

const corsHeaders = {
  "Access-Control-Allow-Origin": SITE,
  "Access-Control-Allow-Credentials": "true",
  "Access-Control-Allow-Methods": "GET, POST, PUT, PATCH, DELETE",
  "Access-Control-Allow-Headers": "authorization, content-type, accept-language, x-device-id",
  "Access-Control-Expose-Headers": "Retry-After",
};

function signedIn(accessToken: string) {
  return {
    accessToken,
    accessExpiresAt: new Date(Date.now() + 15 * 60_000).toISOString(),
    refreshToken: null,
    refreshExpiresAt: new Date(Date.now() + 30 * 86_400_000).toISOString(),
    user: {
      id: "0193b000-0000-7000-8000-0000000000aa",
      phoneMasked: "+91******0001",
      displayName: null,
      preferredLocale: "en",
      roles: [],
      hasProviderAccess: false,
    },
    isNewUser: true,
  };
}

/**
 * The sign-in API as the browser sees it; `overrides` replace an endpoint's answer ("POST /v1/…").
 */
class ScriptedApi {
  readonly calls: Call[] = [];
  private readonly overrides = new Map<string, (call: Call) => Reply>();

  on(endpoint: string, reply: (call: Call) => Reply): this {
    this.overrides.set(endpoint, reply);
    return this;
  }

  callsTo(method: string, path: string): Call[] {
    return this.calls.filter((call) => call.method === method && call.path === path);
  }

  async attach(target: Page | BrowserContext): Promise<void> {
    await target.route(`${API}/**`, async (route) => {
      const request = route.request();
      if (request.method() === "OPTIONS")
        return route.fulfill({ status: 204, headers: corsHeaders });
      const call = await this.record(request);
      const reply = (this.overrides.get(`${call.method} ${call.path}`) ?? defaultReply)(call);
      if (reply.delayMs) await new Promise((resolve) => setTimeout(resolve, reply.delayMs));
      await route.fulfill({
        status: reply.status,
        headers: { ...corsHeaders, "Content-Type": "application/json", ...reply.headers },
        body: reply.body === undefined ? "" : JSON.stringify(reply.body),
      });
    });
  }

  private async record(request: Request): Promise<Call> {
    const call = {
      method: request.method(),
      path: new URL(request.url()).pathname,
      body: request.postData() ? request.postDataJSON() : null,
      headers: await request.allHeaders(),
    };
    this.calls.push(call);
    return call;
  }
}

function defaultReply(call: Call): Reply {
  switch (`${call.method} ${call.path}`) {
    case "POST /v1/auth/otp/challenges":
      return {
        status: 202,
        body: {
          challengeId: "challenge-1",
          expiresAt: new Date(Date.now() + 300_000).toISOString(),
          resendAvailableAt: new Date(Date.now() + 30_000).toISOString(),
          maskedPhone: "+91******0001",
        },
      };
    case "POST /v1/auth/otp/challenges/challenge-1/resend":
      return {
        status: 202,
        body: { resendAvailableAt: new Date(Date.now() + 30_000).toISOString() },
      };
    case "POST /v1/auth/otp/verify":
      return (call.body as { code: string }).code === GOOD_CODE
        ? { status: 200, body: signedIn("access-1") }
        : { status: 401, body: { status: 401, code: "otp_invalid" } };
    case "GET /v1/me/consents":
      return {
        status: 200,
        body: {
          consents: [],
          missing: ["TERMS", "PRIVACY", "AGE_18_PLUS"],
          currentVersions: { TERMS: "2026-11", PRIVACY: "2026-11", AGE_18_PLUS: "2026-11" },
        },
      };
    case "PUT /v1/me/consents":
      return { status: 200, body: { consents: [], missing: [], currentVersions: {} } };
    case "POST /v1/auth/logout":
      return { status: 204 };
    default: // includes refresh: no cookie, no session
      return { status: 401, body: { status: 401, code: "unauthenticated" } };
  }
}

async function requestCode(page: Page, mobile: string, labels = english) {
  await page.getByLabel(labels.mobile).fill(mobile);
  await page.getByRole("checkbox", { name: labels.legal }).check();
  await page.getByRole("checkbox", { name: labels.adult }).check();
  await page.getByRole("button", { name: labels.send }).click();
}

async function enterCode(page: Page, code: string, labels = english) {
  await page.getByLabel(labels.code).fill(code);
  await page.getByRole("button", { name: labels.verify }).click();
}

const english = {
  mobile: "Mobile number",
  legal: /Terms of Use/,
  adult: "I am 18 or older",
  send: "Send code",
  code: "6-digit code",
  verify: "Verify and sign in",
};

const kannada = {
  mobile: "ಮೊಬೈಲ್ ಸಂಖ್ಯೆ",
  legal: /ಬಳಕೆಯ ನಿಯಮಗಳು/,
  adult: "ನನಗೆ 18 ಅಥವಾ ಅದಕ್ಕಿಂತ ಹೆಚ್ಚು ವಯಸ್ಸಾಗಿದೆ",
  send: "ಕೋಡ್ ಕಳುಹಿಸಿ",
  code: "6 ಅಂಕಿಯ ಕೋಡ್",
  verify: "ಪರಿಶೀಲಿಸಿ ಮತ್ತು ಸೈನ್ ಇನ್ ಮಾಡಿ",
};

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
  await expect(page.getByRole("button", { name: "Sign out" })).toBeVisible();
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
  await page.goto("/kn/signin");

  await page.getByLabel(kannada.mobile).fill("9999900001");
  await page.getByRole("checkbox", { name: kannada.legal }).check();
  await page.getByRole("button", { name: kannada.send }).click();

  await expect(page.getByRole("status")).toContainText(
    "ಖಾತೆ ತೆರೆಯಲು ನಿಮಗೆ 18 ಅಥವಾ ಅದಕ್ಕಿಂತ ಹೆಚ್ಚು ವಯಸ್ಸಾಗಿರಬೇಕು.",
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

  await expect(first.getByRole("button", { name: "Sign out" })).toBeVisible();
  await expect(second.getByRole("button", { name: "Sign out" })).toBeVisible();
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
  await expect(other.getByRole("button", { name: "Sign out" })).toBeVisible();

  await page.getByRole("button", { name: "Sign out" }).click();

  await expect(page.getByRole("link", { name: "Sign in" })).toBeVisible();
  await expect(other.getByRole("link", { name: "Sign in" })).toBeVisible();
  const logout = api.callsTo("POST", "/v1/auth/logout");
  expect(logout).toHaveLength(1);
  expect(logout[0].headers.authorization).toBe("Bearer access-1");
});
