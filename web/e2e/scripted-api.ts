import type { BrowserContext, Locator, Page, Request } from "@playwright/test";
import { SITE } from "./addresses";

// The API as the browser sees it, for journeys that sign in (ST-013, ST-042): the browser calls the
// API origin directly with credentials, as in production, and these routes answer in its place
// (CORS included).

const API = "http://localhost:5080";
export { SITE };
export const GOOD_CODE = "123456";

export type Call = { method: string; path: string; body: unknown; headers: Record<string, string> };
export type Reply = {
  status: number;
  body?: unknown;
  headers?: Record<string, string>;
  delayMs?: number;
  /** The request never gets an answer: the connection fails, as when the network drops. */
  isLost?: boolean;
};

const corsHeaders = {
  "Access-Control-Allow-Origin": SITE,
  "Access-Control-Allow-Credentials": "true",
  "Access-Control-Allow-Methods": "GET, POST, PUT, PATCH, DELETE",
  "Access-Control-Allow-Headers":
    "authorization, content-type, accept-language, x-device-id, idempotency-key, if-match, " +
    "x-step-up-token",
  // As the API exposes them (`Program.cs`), so a confirm's replay can be scripted (S-114).
  "Access-Control-Expose-Headers": "Retry-After, X-Correlation-Id, Idempotent-Replayed",
};

export function signedIn(accessToken: string) {
  return {
    accessToken,
    accessExpiresAt: new Date(Date.now() + 15 * 60_000).toISOString(),
    refreshToken: null,
    refreshExpiresAt: new Date(Date.now() + 30 * 86_400_000).toISOString(),
    user: {
      id: "0193b000-0000-7000-8000-0000000000ee",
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
export class ScriptedApi {
  private hasCookie = false;
  readonly calls: Call[] = [];
  private readonly overrides = new Map<string, (call: Call) => Reply>();
  private gated: string | null = null;

  /** DEC-006: calls to these paths are refused until the consents are put. */
  needingConsents(pathPrefix: string): this {
    this.gated = pathPrefix;
    return this;
  }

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
      const reply = this.answerTo(call);
      if (reply.delayMs) await new Promise((resolve) => setTimeout(resolve, reply.delayMs));
      if (reply.isLost) return route.abort("failed");
      await route.fulfill({
        status: reply.status,
        headers: { ...corsHeaders, "Content-Type": "application/json", ...reply.headers },
        body: reply.body === undefined ? "" : JSON.stringify(reply.body),
      });
    });
  }

  private answerTo(call: Call): Reply {
    if (`${call.method} ${call.path}` === "PUT /v1/me/consents") this.gated = null;
    if (this.gated !== null && call.path.startsWith(this.gated))
      return { status: 403, body: { status: 403, code: "consent_required" } };
    return (this.overrides.get(`${call.method} ${call.path}`) ?? this.reply)(call);
  }

  /** The default answers, with the refresh cookie a good code sets and a sign-out takes away. */
  private reply = (call: Call): Reply => {
    const name = `${call.method} ${call.path}`;
    if (name === "POST /v1/auth/token/refresh" && this.hasCookie)
      return { status: 200, body: signedIn("access-1") };
    const reply = defaultReply(call);
    if (name === "POST /v1/auth/otp/verify" && reply.status === 200) this.hasCookie = true;
    if (name === "POST /v1/auth/logout") this.hasCookie = false;
    return reply;
  };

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
    default: // includes refresh without a cookie: no session
      return { status: 401, body: { status: 401, code: "unauthenticated" } };
  }
}

/** `page`: or the sheet alone, where the page under it asks for a mobile number too. */
export async function requestCode(page: Page | Locator, mobile: string, labels = english) {
  await page.getByLabel(labels.mobile).fill(mobile);
  await page.getByRole("checkbox", { name: labels.legal }).check();
  await page.getByRole("checkbox", { name: labels.adult }).check();
  await page.getByRole("button", { name: labels.send }).click();
}

export async function enterCode(page: Page | Locator, code: string, labels = english) {
  await page.getByLabel(labels.code).fill(code);
  await page.getByRole("button", { name: labels.verify }).click();
}

/**
 * Signs in or accepts the terms with `act`, and waits until the call asked for before is counted,
 * which only the page loaded after it does. The page under the sheet has the same address and shows
 * the number too, so a check alone passes on that one. The dialer's link can stop "load".
 */
export async function untilCallCounted(page: Page, act: () => Promise<void>) {
  const counted = page.waitForRequest(
    (request) => request.method() === "POST" && request.url().endsWith("/v1/events/contact-click"),
  );
  await act();
  await counted;
}

export const english = {
  mobile: "Mobile number",
  legal: /Terms of Use/,
  adult: "I am 18 or older",
  send: "Send code",
  code: "6-digit code",
  verify: "Verify and sign in",
};

export const kannada = {
  mobile: "ಮೊಬೈಲ್ ಸಂಖ್ಯೆ",
  legal: /ಬಳಕೆಯ ನಿಯಮಗಳು/,
  adult: "ನನಗೆ 18 ಅಥವಾ ಅದಕ್ಕಿಂತ ಹೆಚ್ಚು ವಯಸ್ಸಾಗಿದೆ",
  send: "ಕೋಡ್ ಕಳುಹಿಸಿ",
  code: "6 ಅಂಕಿಯ ಕೋಡ್",
  verify: "ಪರಿಶೀಲಿಸಿ ಮತ್ತು ಸೈನ್ ಇನ್ ಮಾಡಿ",
};
